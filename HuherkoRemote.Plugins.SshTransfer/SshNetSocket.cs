using System;
using System.Net.Sockets;
using System.Reflection;
using Renci.SshNet;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary>
/// Closes the socket of an SSH.NET client from outside. A send which is stuck, because the other side
/// no longer reads, holds the locks which disposing the client needs, and SSH.NET offers no public way
/// to reach the socket. This relies on internals of the referenced SSH.NET version: a test fails if
/// they change.
/// </summary>
internal static class SshNetSocket
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>The internal property of <see cref="BaseClient"/> which holds the session.</summary>
    internal static PropertyInfo? SessionProperty => typeof(BaseClient).GetProperty("Session", Hidden);

    /// <summary>The private field of the session which holds the socket.</summary>
    internal static FieldInfo? SocketField(Type sessionType) => sessionType.GetField("_socket", Hidden);

    /// <summary>Returns false, and logs why, if the socket could not be closed.</summary>
    public static bool TryClose(BaseClient client, Action<string> log)
    {
        try
        {
            object? session = SessionProperty?.GetValue(client);
            if (session is null || SocketField(session.GetType())?.GetValue(session) is not Socket socket)
            {
                log("The SSH socket could not be reached.");
                return false;
            }

            socket.Dispose();
            return true;
        }
        catch (Exception ex)
        {
            log($"Closing the SSH socket failed: {ex.Message}");
            return false;
        }
    }
}
