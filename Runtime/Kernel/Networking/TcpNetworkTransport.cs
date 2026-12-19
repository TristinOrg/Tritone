using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Tritone.Networking
{
    /// <summary>
    /// Transfers length-prefixed message frames over one TCP connection.
    /// </summary>
    public sealed class TcpNetworkTransport : INetworkTransport
    {
        private readonly object mLifecycleLock = new();
        private readonly int mMaximumFrameSize;
        private Connection mConnection;
        private volatile ENetworkState mState;
        private bool mDisposed;

        public ENetworkState State => mState;
        public event Action<byte[]> Received;
        public event Action<Exception> Faulted;

        public TcpNetworkTransport(int maximumFrameSize = 4 * 1024 * 1024)
        {
            if (maximumFrameSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(maximumFrameSize));
            mMaximumFrameSize = maximumFrameSize;
        }

        public async Task ConnectAsync(string host, int port)
        {
            if (string.IsNullOrWhiteSpace(host))
                throw new ArgumentException("A network host is required.", nameof(host));
            if (port <= 0 || port > ushort.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(port));
            Connection connection;
            lock (mLifecycleLock)
            {
                if (mDisposed)
                    throw new ObjectDisposedException(nameof(TcpNetworkTransport));
                if (mConnection != null)
                    throw new InvalidOperationException("The network transport is already active.");

                connection  = new Connection();
                mConnection = connection;
                mState      = ENetworkState.Connecting;
            }

            try
            {
                await connection.Client.ConnectAsync(host, port);
                lock (mLifecycleLock)
                {
                    connection.Token.ThrowIfCancellationRequested();
                    connection.Stream = connection.Client.GetStream();
                    mState = ENetworkState.Connected;
                }
                _ = ReceiveLoopAsync(connection);
            }
            catch
            {
                Close(connection);
                throw;
            }
        }

        public async Task SendAsync(byte[] frame)
        {
            if (frame == null)
                throw new ArgumentNullException(nameof(frame));
            if (frame.Length == 0 || frame.Length > mMaximumFrameSize)
                throw new InvalidDataException("The outgoing network frame has an invalid length.");

            Connection connection;
            lock (mLifecycleLock)
            {
                if (mState != ENetworkState.Connected)
                    throw new InvalidOperationException("The network transport is not connected.");
                connection = mConnection;
                connection.Writers++;
            }

            try
            {
                await connection.SendLock.WaitAsync(connection.Token);
                try
                {
                    var header = connection.SendHeader;
                    WriteLength(header, frame.Length);
                    await connection.Stream.WriteAsync(header, 0, header.Length, connection.Token);
                    await connection.Stream.WriteAsync(frame, 0, frame.Length, connection.Token);
                }
                finally
                {
                    connection.SendLock.Release();
                }
            }
            finally
            {
                lock (mLifecycleLock)
                {
                    if (--connection.Writers == 0 && mConnection != connection)
                        connection.SendLock.Dispose();
                }
            }
        }

        public Task DisconnectAsync()
        {
            Close(null);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            lock (mLifecycleLock)
                mDisposed = true;
            Close(null);
        }

        private async Task ReceiveLoopAsync(Connection connection)
        {
            var header = new byte[4];
            try
            {
                while (!connection.Token.IsCancellationRequested)
                {
                    await ReadExactlyAsync(connection, header);
                    var count = ReadLength(header);
                    if (count <= 0 || count > mMaximumFrameSize)
                        throw new InvalidDataException("The incoming network frame has an invalid length.");
                    var frame = new byte[count];
                    await ReadExactlyAsync(connection, frame);
                    connection.Token.ThrowIfCancellationRequested();
                    Received?.Invoke(frame);
                }
            }
            catch (Exception exception)
            {
                if (!connection.Token.IsCancellationRequested)
                    Faulted?.Invoke(exception);
            }
            finally
            {
                Close(connection);
            }
        }

        private static async Task ReadExactlyAsync(Connection connection, byte[] buffer)
        {
            var offset = 0;
            while (offset < buffer.Length)
            {
                var count = await connection.Stream.ReadAsync(buffer, offset, buffer.Length - offset, connection.Token);
                if (count == 0)
                    throw new EndOfStreamException("The remote endpoint closed the connection.");
                offset += count;
            }
        }

        private void Close(Connection expected)
        {
            Connection connection;
            lock (mLifecycleLock)
            {
                connection = mConnection;
                // A late receive loop must never tear down a replacement connection.
                if (connection == null || (expected != null && expected != connection))
                    return;
                mConnection = null;
                mState = ENetworkState.Disconnected;
                if (connection.Writers == 0)
                    connection.SendLock.Dispose();
            }

            using (connection.Cancellation)
            using (connection.Client)
                connection.Cancellation.Cancel();
        }

        private sealed class Connection
        {
            internal readonly TcpClient Client = new();
            internal readonly CancellationTokenSource Cancellation = new();
            internal readonly CancellationToken Token;
            internal readonly SemaphoreSlim SendLock = new(1, 1);
            internal readonly byte[] SendHeader = new byte[4];
            internal NetworkStream Stream;
            internal int Writers;

            internal Connection() => Token = Cancellation.Token;
        }

        private static int ReadLength(byte[] header)
        {
            return header[0] |
                   header[1] << 8 |
                   header[2] << 16 |
                   header[3] << 24;
        }

        private static void WriteLength(byte[] header, int value)
        {
            header[0] = (byte)value;
            header[1] = (byte)(value >> 8);
            header[2] = (byte)(value >> 16);
            header[3] = (byte)(value >> 24);
        }
    }
}
