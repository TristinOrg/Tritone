using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Tritone.Kernel;
using Tritone.Messaging;

namespace Tritone.Networking
{
    /// <summary>
    /// Converts framed bytes to typed messages and dispatches them on the game thread.
    /// </summary>
    public sealed class NetworkModule : ModuleBase, INetworkService, IUpdateSystem
    {
        // Converts typed messages to deterministic binary frames.
        private readonly IMessageSerializer mSerializer;

        // Performs the replaceable physical transport work.
        private readonly INetworkTransport mTransport;

        // Manages optional protocol-specific heartbeat behavior.
        private readonly IHeartbeatSession mHeartbeat;

        // Configures bounded automatic reconnection.
        private readonly NetworkReconnectOptions mReconnect;

        private readonly int mMaxFramesPerUpdate;

        /// <summary>
        /// Validates every new transport connection before application traffic begins.
        /// </summary>
        private readonly INetworkConnectionHandshake mHandshake;

        // Each connection attempt owns its validation and any late continuations.
        private CancellationTokenSource mConnection;
        private volatile bool mStopped;
        private int mFaulted;

        // Protects frames received from a background transport thread.
        private readonly object mQueueLock = new();

        // Stores frames waiting for game-thread dispatch.
        private readonly Queue<byte[]> mReceived = new();

        // Stores callbacks grouped by their exact message type.
        private readonly Dictionary<Type, NetworkBinding> mBindings = new();

        // Stores pending request continuations by request identifier.
        private readonly Dictionary<int, PendingRequest> mRequests = new();

        // Produces positive request identifiers without reflection or random allocation.
        private int mNextRequestId;

        public ENetworkState State =>
            mHandshakeRunning
                ? ENetworkState.Handshaking
                : mReconnectPending || mReconnectRunning
                ? ENetworkState.Reconnecting
                : mTransport.State;
        public event Action<ENetworkState> StateChanged;
        public int Order => -900;

        public NetworkModule(IMessageSerializer serializer,
                             INetworkTransport transport,
                             NetworkSessionOptions options = null)
        {
            mSerializer         = serializer ?? throw new ArgumentNullException(nameof(serializer));
            mTransport          = transport ?? throw new ArgumentNullException(nameof(transport));
            mHeartbeat          = options?.CreateHeartbeat(mSerializer, mTransport);
            mReconnect          = options?.Reconnect;
            mHandshake          = options?.Handshake;
            mMaxFramesPerUpdate = options?.MaxFramesPerUpdate ?? NetworkSessionOptions.DefaultMaxFramesPerUpdate;
            mLastState          = State;
        }

        // Stores the last state delivered to listeners.
        private ENetworkState mLastState;

        // Stores the most recently requested endpoint.
        private string mHost;
        private int mPort;
        private volatile bool mManualDisconnect;
        private bool mReconnectPending;
        private bool mReconnectRunning;
        private int mReconnectAttempts;
        private double mReconnectElapsed;
        private double mReconnectDelay;

        /// <summary>
        /// Stores whether connection validation is currently executing.
        /// </summary>
        private bool mHandshakeRunning;

        /// <summary>
        /// Stores whether the current transport connection passed validation.
        /// </summary>
        private bool mHandshakeComplete;

        protected override void OnConfigure(IServiceRegistry services)
        {
            services.AddSingleton<INetworkService>(this);
            mTransport.Received += OnReceived;
            mTransport.Faulted  += OnFaulted;
        }

        public INetworkScope CreateScope()
        {
            ThrowIfStopped();
            return new NetworkScope(this);
        }

        public async Task ConnectAsync(string host, int port)
        {
            ThrowIfStopped();
            if (mConnection != null && mTransport.State != ENetworkState.Disconnected)
                throw new InvalidOperationException("The network connection is already active.");

            mHost             = host;
            mPort             = port;
            mManualDisconnect = false;
            ResetReconnect();
            ResetSession();
            await ConnectTransportAsync(false);
        }

        public Task DisconnectAsync()
        {
            ThrowIfStopped();
            mManualDisconnect = true;
            ResetReconnect();
            ResetSession();
            return mTransport.DisconnectAsync();
        }

        public Task SendAsync<T>(T message) where T : class
        {
            EnsureHandshakeComplete();
            return mTransport.SendAsync(mSerializer.Serialize(message));
        }

        public Task<TResponse> RequestAsync<TRequest, TResponse>(
            TRequest request,
            TimeSpan timeout,
            CancellationToken cancellationToken)
            where TRequest : class, INetworkRequest
            where TResponse : class, INetworkResponse
        {
            return RequestCoreAsync<TResponse>(request, timeout, cancellationToken);
        }

        public Task<TResponse> RequestAsync<TResponse>(
            INetworkRequest<TResponse> request,
            TimeSpan timeout,
            CancellationToken cancellationToken)
            where TResponse : class, INetworkResponse
        {
            return RequestCoreAsync<TResponse>(request, timeout, cancellationToken);
        }

        private async Task<TResponse> RequestCoreAsync<TResponse>(
            INetworkRequest request,
            TimeSpan timeout,
            CancellationToken cancellationToken)
            where TResponse : class, INetworkResponse
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            if (timeout <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(timeout));
            EnsureHandshakeComplete();

            cancellationToken.ThrowIfCancellationRequested();
            using var timeoutSource = cancellationToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                : new CancellationTokenSource();
            timeoutSource.CancelAfter(timeout);

            int requestId;
            PendingRequest<TResponse> pending;
            lock (mRequests)
            {
                requestId = NextRequestId();
                pending = new PendingRequest<TResponse>(requestId);
                mRequests.Add(requestId, pending);
            }

            try
            {
                request.RequestId = requestId;
                using var registration = timeoutSource.Token.Register(pending.Cancel);
                timeoutSource.Token.ThrowIfCancellationRequested();
                var send = mTransport.SendAsync(mSerializer.SerializeObject(request));
                if (!send.IsCompleted && await Task.WhenAny(send, pending.Task).ConfigureAwait(false) != send)
                {
                    // A blocked transport must not hold up cancellation or a completed response.
                    _ = send.ContinueWith(task => { _ = task.Exception; },
                                          CancellationToken.None,
                                          TaskContinuationOptions.OnlyOnFaulted,
                                          TaskScheduler.Default);
                }
                else
                    await send.ConfigureAwait(false);
                return await pending.Task.ConfigureAwait(false);
            }
            finally
            {
                lock (mRequests)
                    mRequests.Remove(requestId);
            }
        }

        public void Update(in FrameTime time)
        {
            NotifyState();
            UpdateReconnect(time.UnscaledDeltaTime);
            if (!CanDispatch)
                return;
            for (int i = 0; i < mMaxFramesPerUpdate; i++)
            {
                byte[] frame;
                lock (mQueueLock)
                {
                    if (mReceived.Count == 0)
                        break;
                    frame = mReceived.Dequeue();
                }
                Dispatch(mSerializer.Deserialize(frame));
                if (!CanDispatch)
                    return;
            }
            mHeartbeat?.Update(time.UnscaledDeltaTime);
        }

        protected override void OnStop()
        {
            mTransport.Received -= OnReceived;
            mTransport.Faulted  -= OnFaulted;
            mStopped = true;
            mBindings.Clear();
            StateChanged = null;
            mManualDisconnect = true;
            ResetReconnect();
            try
            {
                ResetSession();
            }
            finally
            {
                mTransport.Dispose();
            }
        }

        private bool CanDispatch => !mStopped && !mManualDisconnect &&
                                    mTransport.State == ENetworkState.Connected &&
                                    (mHandshake == null || mHandshakeComplete);

        private void ResetSession()
        {
            var connection = mConnection;
            mConnection        = null;
            mHandshakeComplete = false;
            mHandshakeRunning  = false;
            Interlocked.Exchange(ref mFaulted, 0);
            mHeartbeat?.Reset();
            lock (mQueueLock)
                mReceived.Clear();
            CancelRequests();
            if (connection == null)
                return;
            using (connection)
                connection.Cancel();
        }

        internal void Add(NetworkBinding binding)
        {
            ThrowIfStopped();
            if (mBindings.TryGetValue(binding.MessageType, out var head))
            {
                binding.Next = head;
                head.Previous = binding;
            }
            mBindings[binding.MessageType] = binding;
        }

        internal void Remove(NetworkBinding binding)
        {
            if (binding.Previous != null)
                binding.Previous.Next = binding.Next;
            else if (binding.Next == null)
                mBindings.Remove(binding.MessageType);
            else if (mBindings.ContainsKey(binding.MessageType))
                mBindings[binding.MessageType] = binding.Next;

            if (binding.Next != null)
                binding.Next.Previous = binding.Previous;
            // Keep Next intact so an in-progress dispatch can continue past a removed node.
            binding.Callback = null;
            binding.Previous = null;
        }

        private void OnReceived(byte[] frame)
        {
            if (frame == null || (mHandshake != null && mHandshake.IsControlFrame(frame)))
                return;
            lock (mQueueLock)
            {
                if (!mStopped && !mManualDisconnect)
                    mReceived.Enqueue(frame);
            }
        }

        private void OnFaulted(Exception exception)
        {
            Interlocked.Exchange(ref mFaulted, 1);
            Logger.Error("Network transport failed.", exception);
        }

        private void Dispatch(object message)
        {
            mHeartbeat?.Observe(message);
            if (message is INetworkResponse response)
            {
                PendingRequest request;
                lock (mRequests)
                    mRequests.TryGetValue(response.RequestId, out request);
                if (request != null)
                {
                    request.Complete(message);
                    return;
                }
            }
            mBindings.TryGetValue(message.GetType(), out var binding);
            while (binding != null && CanDispatch)
            {
                binding.Callback?.Invoke(message);
                binding = binding.Next;
            }
        }

        private void NotifyState()
        {
            var faulted = Interlocked.Exchange(ref mFaulted, 0) != 0;
            if (faulted || (mTransport.State == ENetworkState.Disconnected &&
                            (mHandshakeComplete || mLastState == ENetworkState.Connected)))
            {
                if (mHandshakeRunning)
                    mConnection?.Cancel();
                else if (!mReconnectRunning)
                {
                    ResetSession();
                    BeginReconnect();
                }
            }
            var state = State;
            if (state == mLastState)
                return;
            mLastState = state;
            StateChanged?.Invoke(state);
        }

        private void BeginReconnect()
        {
            if (mReconnect == null ||
                mManualDisconnect ||
                string.IsNullOrEmpty(mHost) ||
                mReconnectPending ||
                mReconnectRunning)
                return;
            mReconnectPending = true;
            mReconnectElapsed = 0.0;
            mReconnectDelay   = mReconnect.InitialDelay;
        }

        private void UpdateReconnect(double deltaTime)
        {
            if (!mReconnectPending || mReconnectRunning)
                return;
            mReconnectElapsed += deltaTime;
            if (mReconnectElapsed < mReconnectDelay)
                return;
            mReconnectPending = false;
            mReconnectRunning = true;
            _ = ConnectTransportAsync(true);
        }

        private async Task ConnectTransportAsync(bool reconnect)
        {
            var connection = new CancellationTokenSource();
            var token = connection.Token;
            mConnection = connection;
            try
            {
                await mTransport.ConnectAsync(mHost, mPort);
                token.ThrowIfCancellationRequested();
                if (mHandshake != null)
                {
                    mHandshakeRunning = true;
                    await mHandshake.ExecuteAsync(mTransport, token);
                    token.ThrowIfCancellationRequested();
                }
                mHandshakeRunning  = false;
                mHandshakeComplete = true;
                ResetReconnect();
            }
            catch (Exception exception)
            {
                // A transport can finish ConnectAsync after a manual disconnect. Close
                // that late socket only if a newer connection has not taken ownership.
                if (mConnection == connection ||
                    (mManualDisconnect && !mStopped && mConnection == null &&
                     mTransport.State == ENetworkState.Connected))
                {
                    mHandshakeRunning = false;
                    try
                    {
                        await mTransport.DisconnectAsync();
                    }
                    catch (Exception cleanup)
                    {
                        Logger.Error("Could not close the failed network connection.", cleanup);
                    }
                }

                if (mConnection != connection)
                {
                    if (!reconnect)
                        throw;
                    return;
                }

                ResetSession();
                if (!reconnect)
                    throw;
                Logger.Error("Network reconnect attempt failed.", exception);
                mReconnectRunning = false;
                if (exception is NetworkProtocolHandshakeException ||
                    ++mReconnectAttempts >= mReconnect.MaximumAttempts)
                    return;

                mReconnectElapsed = 0.0;
                mReconnectDelay   = Math.Min(mReconnect.MaximumDelay, mReconnectDelay * mReconnect.DelayMultiplier);
                mReconnectPending = true;
            }
        }

        private void ResetReconnect()
        {
            mReconnectPending  = false;
            mReconnectRunning  = false;
            mReconnectAttempts = 0;
            mReconnectElapsed  = 0.0;
            mReconnectDelay    = 0.0;
        }

        private void ThrowIfStopped()
        {
            if (mStopped)
                throw new ObjectDisposedException(nameof(NetworkModule));
        }

        /// <summary>
        /// Rejects application traffic until the configured connection handshake succeeds.
        /// </summary>
        private void EnsureHandshakeComplete()
        {
            ThrowIfStopped();
            if (mHandshake != null && !mHandshakeComplete)
                throw new InvalidOperationException("Network application traffic is unavailable before the connection handshake completes.");
        }

        private int NextRequestId()
        {
            do
            {
                mNextRequestId++;
                if (mNextRequestId <= 0)
                    mNextRequestId = 1;
            }
            while (mRequests.ContainsKey(mNextRequestId));
            return mNextRequestId;
        }

        private void CancelRequests()
        {
            PendingRequest[] pending;
            lock (mRequests)
            {
                if (mRequests.Count == 0)
                    return;
                pending = new PendingRequest[mRequests.Count];
                mRequests.Values.CopyTo(pending, 0);
                mRequests.Clear();
            }
            foreach (var request in pending)
                request.Cancel();
        }
    }

    internal abstract class PendingRequest
    {
        internal abstract void Complete(object response);
        internal abstract void Cancel();
    }

    internal sealed class PendingRequest<TResponse> : PendingRequest
        where TResponse : class, INetworkResponse
    {
        private readonly TaskCompletionSource<TResponse> mCompletion = new();
        private readonly int mRequestId;

        internal Task<TResponse> Task => mCompletion.Task;

        internal PendingRequest(int requestId)
        {
            mRequestId = requestId;
        }

        internal override void Complete(object response)
        {
            if (response is TResponse typedResponse)
                mCompletion.TrySetResult(typedResponse);
            else
                mCompletion.TrySetException(
                    new InvalidOperationException(
                        $"Request '{mRequestId}' received an unexpected response type."));
        }

        internal override void Cancel()
        {
            mCompletion.TrySetCanceled();
        }
    }

    internal sealed class NetworkBinding
    {
        internal Type MessageType;
        internal Action<object> Callback;

        internal NetworkBinding Previous;
        internal NetworkBinding Next;
    }
}
