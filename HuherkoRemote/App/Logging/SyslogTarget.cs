using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NLog;
using NLog.Targets;

namespace HuherkoRemote.App.Logging
{
    /// <summary>
    /// Sends each message in a UDP packet to a syslog server, in the format of RFC 3164: &lt;priority&gt;identity: message.
    /// The server adds the time and the name of the sender, which the packet leaves out.
    /// </summary>
    public class SyslogTarget : TargetWithLayout
    {
        /// <summary>The most that fits into a UDP packet over IPv4.</summary>
        internal const int MaxPacketSize = 65507;

        private const int UserFacility = 1;
        private const string TruncationMark = "...[truncated]";

        private readonly IPEndPoint _server;
        private readonly string _identity;
        private UdpClient _client;

        internal SyslogTarget(string name, IPEndPoint server, string identity)
        {
            Name = name;
            _server = server;
            _identity = identity;
            Layout = "${level:uppercase=true:padding=-6}- ${message}${onexception:inner=${exception:format=tostring}${newline}}";
        }

        internal IPEndPoint Server => _server;

        protected override void InitializeTarget()
        {
            base.InitializeTarget();
            _client = new UdpClient(_server.AddressFamily);
        }

        protected override void CloseTarget()
        {
            _client?.Dispose();
            _client = null;
            base.CloseTarget();
        }

        protected override void Write(LogEventInfo logEvent)
        {
            byte[] packet = BuildPacket(logEvent.Level, _identity, RenderLogEvent(Layout, logEvent));
            _client?.Send(packet, packet.Length, _server);
        }

        internal static byte[] BuildPacket(LogLevel level, string identity, string message)
        {
            StringBuilder text = new();
            text.Append(CultureInfo.InvariantCulture, $"<{UserFacility * 8 + GetSeverity(level)}>{identity}: ");

            // RFC 3164 allows only visible ASCII characters and spaces. A line break as it is would also let a message forge another one.
            foreach (char c in message)
            {
                switch (c)
                {
                    case '\r': text.Append("\\r"); break;
                    case '\n': text.Append("\\n"); break;
                    case >= ' ' and <= '~': text.Append(c); break;
                    default: text.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"); break;
                }
            }

            if (text.Length > MaxPacketSize)
            {
                text.Length = MaxPacketSize - TruncationMark.Length;
                text.Append(TruncationMark);
            }

            return Encoding.ASCII.GetBytes(text.ToString());
        }

        private static int GetSeverity(LogLevel level)
        {
            if (level >= LogLevel.Fatal) return 1; // Alert
            if (level >= LogLevel.Error) return 3;
            if (level >= LogLevel.Warn) return 4;
            return level >= LogLevel.Info ? 6 : 7;
        }
    }
}
