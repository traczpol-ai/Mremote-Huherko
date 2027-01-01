using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using Microsoft.Win32.SafeHandles;

namespace HuherkoRemote.Connection.Protocol
{
    /// <summary>
    /// Hands a private key from a password vault to one PuTTY process, as a named pipe in the place of a key file. So the key
    /// never gets onto the disk. PuTTY reads the key only after the user has accepted the key of the server, opens it several
    /// times, and reads it again when the session is restarted. The pipe therefore stays until the session ends.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class PuttyKeyPipe : IDisposable
    {
        private readonly string _name = PuttyBase.CreateSecretPipeName();
        private readonly byte[] _key;
        private readonly CancellationTokenSource _ended = new();
        private readonly TaskCompletionSource<int> _reader = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <param name="key">The content of the key file. It is cleared when the pipe ends.</param>
        internal PuttyKeyPipe(byte[] key)
        {
            _key = key;
            NamedPipeServerStream first;
            try
            {
                first = CreateServer();
            }
            catch
            {
                CryptographicOperations.ZeroMemory(key);
                throw;
            }

            Ended = ServeAsync(first, _ended.Token);
        }

        /// <summary>What PuTTY gets as the name of the key file.</summary>
        internal string Path => @"\\.\pipe\" + _name;

        /// <summary>Ends without an error once the pipe is closed and the key is cleared.</summary>
        internal Task Ended { get; }

        /// <summary>Names the only process that gets the key. Until then a reader waits.</summary>
        internal void AllowReader(int processId) => _reader.TrySetResult(processId);

        /// <summary>Does not wait for <see cref="Ended"/>.</summary>
        public void Dispose()
        {
            _ended.Cancel();
            _ended.Dispose();
        }

        private NamedPipeServerStream CreateServer() => PuttyBase.CreatePipeServer(_name, NamedPipeServerStream.MaxAllowedServerInstances);

        private async Task ServeAsync(NamedPipeServerStream server, CancellationToken ended)
        {
            try
            {
                while (true)
                {
                    bool isConnected = await WaitForReaderAsync(server, ended).ConfigureAwait(false);
                    NamedPipeServerStream current = server;
                    // Before the key is sent: PuTTY opens the next one as soon as it has read this one.
                    server = CreateServer();
                    await using (current.ConfigureAwait(false))
                    {
                        if (isConnected) await SendAsync(current, ended).ConfigureAwait(false);
                    }
                }
            }
            catch (Exception) when (ended.IsCancellationRequested)
            {
                // The session has ended, so nobody needs the key any longer.
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(Language.VaultKeyPipeFailed, ex, MessageClass.WarningMsg, false);
            }
            finally
            {
                await server.DisposeAsync().ConfigureAwait(false);
                CryptographicOperations.ZeroMemory(_key);
            }
        }

        private static async Task<bool> WaitForReaderAsync(NamedPipeServerStream server, CancellationToken ended)
        {
            try
            {
                await server.WaitForConnectionAsync(ended).ConfigureAwait(false);
                return true;
            }
            catch (IOException)
            {
                // The reader has gone again already. The next one needs another instance.
                return false;
            }
        }

        private async Task SendAsync(NamedPipeServerStream client, CancellationToken ended)
        {
            int allowed = await _reader.Task.WaitAsync(ended).ConfigureAwait(false);
            if (!GetNamedPipeClientProcessId(client.SafePipeHandle, out uint process) || process != (uint)allowed)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.VaultKeyPipeRefused, true);
                return;
            }

            try
            {
                await client.WriteAsync(_key, ended).ConfigureAwait(false);
            }
            catch (IOException)
            {
                // PuTTY first reads only the beginning, to see what kind of file it is.
            }
        }

        [DllImport("kernel32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);
    }
}
