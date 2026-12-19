using System;
using System.Threading.Tasks;
using Tritone.Messaging;

namespace Tritone.Networking
{
    /// <summary>
    /// Configures optional protocol-specific behavior for one network session.
    /// </summary>
    public sealed class NetworkSessionOptions
    {
        internal const int DefaultMaxFramesPerUpdate = 4096;

        internal int MaxFramesPerUpdate { get; private set; } = DefaultMaxFramesPerUpdate;

        // Creates the configured heartbeat behavior.
        private Func<IMessageSerializer, INetworkTransport, IHeartbeatSession> mHeartbeatFactory;

        /// <summary>
        /// Stores optional connection validation executed after transport connection.
        /// </summary>
        internal INetworkConnectionHandshake Handshake { get; private set; }

        // Stores optional automatic reconnection behavior.
        internal NetworkReconnectOptions Reconnect { get; private set; }

        /// <summary>
        /// Limits receive dispatch per update. Remaining frames stay queued in arrival order.
        /// </summary>
        /// <param name="maxFramesPerUpdate">A positive frame limit. The default is 4096.</param>
        /// <returns>This session options instance.</returns>
        public NetworkSessionOptions UseDispatchLimit(int maxFramesPerUpdate)
        {
            if (maxFramesPerUpdate < 1)
                throw new ArgumentOutOfRangeException(nameof(maxFramesPerUpdate));

            MaxFramesPerUpdate = maxFramesPerUpdate;
            return this;
        }

        /// <summary>
        /// Configures heartbeat request and response message types.
        /// </summary>
        public NetworkSessionOptions UseHeartbeat<TPing, TPong>(Func<TPing> pingFactory,
                                                               double intervalSeconds = 10.0,
                                                               double timeoutSeconds = 30.0)
            where TPing : class
            where TPong : class
        {
            if (pingFactory == null)
                throw new ArgumentNullException(nameof(pingFactory));
            if (!IsFinite(intervalSeconds) || intervalSeconds <= 0.0)
                throw new ArgumentOutOfRangeException(nameof(intervalSeconds));
            if (!IsFinite(timeoutSeconds) || timeoutSeconds <= intervalSeconds)
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            if (mHeartbeatFactory != null)
                throw new InvalidOperationException("Heartbeat is already configured.");

            mHeartbeatFactory = (serializer, transport) =>
                new HeartbeatSession<TPing, TPong>(serializer,
                                                   transport,
                                                   pingFactory,
                                                   intervalSeconds,
                                                   timeoutSeconds);
            return this;
        }

        /// <summary>
        /// Enables automatic reconnection with bounded exponential backoff.
        /// </summary>
        public NetworkSessionOptions UseReconnect(int maximumAttempts = 5,
                                                 double initialDelaySeconds = 1.0,
                                                 double delayMultiplier = 2.0,
                                                 double maximumDelaySeconds = 15.0)
        {
            if (maximumAttempts <= 0)
                throw new ArgumentOutOfRangeException(nameof(maximumAttempts));
            if (!IsFinite(initialDelaySeconds) || initialDelaySeconds < 0.0)
                throw new ArgumentOutOfRangeException(nameof(initialDelaySeconds));
            if (!IsFinite(delayMultiplier) || delayMultiplier < 1.0)
                throw new ArgumentOutOfRangeException(nameof(delayMultiplier));
            if (!IsFinite(maximumDelaySeconds) || maximumDelaySeconds < initialDelaySeconds)
                throw new ArgumentOutOfRangeException(nameof(maximumDelaySeconds));
            if (Reconnect != null)
                throw new InvalidOperationException("Automatic reconnection is already configured.");

            Reconnect = new NetworkReconnectOptions(maximumAttempts,
                                                    initialDelaySeconds,
                                                    delayMultiplier,
                                                    maximumDelaySeconds);
            return this;
        }

        /// <summary>
        /// Enables generated protocol exchange before application messages may be sent.
        /// </summary>
        /// <param name="protocol">The local generated protocol descriptor.</param>
        /// <param name="timeoutSeconds">The maximum server response wait duration.</param>
        /// <returns>This session options instance.</returns>
        public NetworkSessionOptions UseProtocolHandshake(in NetworkProtocolDescriptor protocol,
                                                          double timeoutSeconds = 10.0)
        {
            if (Handshake != null)
                throw new InvalidOperationException("A connection handshake is already configured.");
            if (!IsFinite(timeoutSeconds) || timeoutSeconds <= 0.0)
                throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));

            Handshake = new NetworkProtocolHandshake(in protocol, TimeSpan.FromSeconds(timeoutSeconds));
            return this;
        }

        /// <summary>
        /// Enables one custom transport connection handshake.
        /// </summary>
        /// <param name="handshake">The connection validation strategy.</param>
        /// <returns>This session options instance.</returns>
        public NetworkSessionOptions UseHandshake(INetworkConnectionHandshake handshake)
        {
            if (handshake == null)
                throw new ArgumentNullException(nameof(handshake));
            if (Handshake != null)
                throw new InvalidOperationException("A connection handshake is already configured.");

            Handshake = handshake;
            return this;
        }

        private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        internal IHeartbeatSession CreateHeartbeat(IMessageSerializer serializer,
                                                   INetworkTransport transport)
        {
            return mHeartbeatFactory?.Invoke(serializer, transport);
        }
    }

    internal sealed class NetworkReconnectOptions
    {
        internal int MaximumAttempts { get; }
        internal double InitialDelay { get; }
        internal double DelayMultiplier { get; }
        internal double MaximumDelay { get; }

        internal NetworkReconnectOptions(int maximumAttempts,
                                         double initialDelay,
                                         double delayMultiplier,
                                         double maximumDelay)
        {
            MaximumAttempts = maximumAttempts;
            InitialDelay    = initialDelay;
            DelayMultiplier = delayMultiplier;
            MaximumDelay    = maximumDelay;
        }
    }

    internal interface IHeartbeatSession
    {
        void Update(double deltaTime);
        void Observe(object message);
        void Reset();
    }

    internal sealed class HeartbeatSession<TPing, TPong> : IHeartbeatSession
        where TPing : class
        where TPong : class
    {
        private readonly IMessageSerializer mSerializer;
        private readonly INetworkTransport mTransport;
        private readonly Func<TPing> mPingFactory;
        private readonly double mInterval;
        private readonly double mTimeout;

        private double mSendElapsed;
        private double mReceiveElapsed;
        private bool mSending;
        private bool mReceivedPong;
        private int mGeneration;

        internal HeartbeatSession(IMessageSerializer serializer,
                                  INetworkTransport transport,
                                  Func<TPing> pingFactory,
                                  double interval,
                                  double timeout)
        {
            mSerializer  = serializer;
            mTransport   = transport;
            mPingFactory = pingFactory;
            mInterval    = interval;
            mTimeout     = timeout;
        }

        public void Update(double deltaTime)
        {
            if (mTransport.State != ENetworkState.Connected)
            {
                Reset();
                return;
            }

            mSendElapsed    += deltaTime;
            mReceiveElapsed = mReceivedPong ? 0.0 : mReceiveElapsed + deltaTime;
            mReceivedPong   = false;
            if (mReceiveElapsed >= mTimeout)
            {
                _ = mTransport.DisconnectAsync();
                Reset();
                return;
            }
            if (mSendElapsed < mInterval || mSending)
                return;

            mSendElapsed = 0.0;
            mSending     = true;
            _ = SendAsync(mGeneration);
        }

        public void Observe(object message)
        {
            if (message is TPong)
                mReceivedPong = true;
        }

        public void Reset()
        {
            mGeneration++;
            mSendElapsed    = 0.0;
            mReceiveElapsed = 0.0;
            mReceivedPong   = false;
            mSending        = false;
        }

        private async Task SendAsync(int generation)
        {
            try
            {
                await mTransport.SendAsync(mSerializer.Serialize(mPingFactory.Invoke()));
            }
            catch
            {
                if (generation == mGeneration)
                    await mTransport.DisconnectAsync();
            }
            finally
            {
                if (generation == mGeneration)
                    mSending = false;
            }
        }
    }
}
