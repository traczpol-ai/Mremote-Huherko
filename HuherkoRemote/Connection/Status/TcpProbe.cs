using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace HuherkoRemote.Connection.Status
{
    /// <summary>Opens a TCP connection to a port and closes it again, without sending anything.</summary>
    internal static class TcpProbe
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public static async Task<ServerStatus> CheckAsync(string host, int port, CancellationToken cancellation)
        {
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(Timeout);

            IPAddress[] addresses;
            try
            {
                addresses = await Dns.GetHostAddressesAsync(host, limit.Token).ConfigureAwait(false);
            }
            // The name server does not know whether the server runs.
            catch (Exception ex) when (ex is SocketException or ArgumentException || IsTimeout(ex))
            {
                return ServerStatus.Unknown;
            }

            if (addresses.Length == 0) return ServerStatus.Unknown;

            try
            {
                using Socket socket = new(SocketType.Stream, ProtocolType.Tcp);
                await socket.ConnectAsync(addresses, port, limit.Token).ConfigureAwait(false);
                return ServerStatus.Available;
            }
            catch (SocketException ex)
            {
                return StatusOf(ex.SocketErrorCode);
            }
            catch (Exception ex) when (IsTimeout(ex))
            {
                return ServerStatus.Unavailable;
            }

            bool IsTimeout(Exception ex) => ex is OperationCanceledException && !cancellation.IsCancellationRequested;
        }

        /// <summary>Only an answer, or none, from the other side says something about the server.</summary>
        internal static ServerStatus StatusOf(SocketError error) =>
            error is SocketError.ConnectionRefused or SocketError.ConnectionReset or SocketError.ConnectionAborted or SocketError.TimedOut
                or SocketError.HostDown or SocketError.HostUnreachable
                ? ServerStatus.Unavailable
                : ServerStatus.Unknown;
    }
}
