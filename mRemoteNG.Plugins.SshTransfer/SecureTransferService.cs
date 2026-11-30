using System;
using System.IO;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace mRemoteNG.Plugins.SshTransfer;

internal sealed class SecureTransferService : ITransferService
{
    /// <summary>
    /// How long SSH.NET waits for an answer of the server while an SFTP connection is being opened.
    /// The default of the library is no limit. An upload sets its own limit, see
    /// <see cref="TransferLimits.Confirmation"/>.
    /// </summary>
    private static readonly TimeSpan SftpConnectTimeout = TimeSpan.FromSeconds(60);

    private readonly string _host;
    private readonly string _user;
    private readonly string _password;
    private readonly int _port;
    private volatile bool _sftpAborted;

    public SecureTransferService(string host, string user, string password, int port, SshTransferProtocol protocol, string sourceFile, string destinationFile)
    {
        _host = host;
        _user = user;
        _password = password;
        _port = port;
        Protocol = protocol;
        SourceFile = sourceFile;
        DestinationFile = destinationFile;
    }

    public SshTransferProtocol Protocol { get; }

    public string SourceFile { get; }

    public string DestinationFile { get; }

    public ScpClient? ScpClient { get; private set; }

    public SftpClient? SftpClient { get; private set; }

    public void Connect()
    {
        if (Protocol == SshTransferProtocol.Scp)
        {
            ScpClient = new ScpClient(_host, _port, _user, _password);
            ScpClient.Connect();
            return;
        }

        SftpClient = new SftpClient(_host, _port, _user, _password)
        {
            OperationTimeout = SftpConnectTimeout,
            KeepAliveInterval = TransferLimits.KeepAliveInterval,
        };
        SftpClient.Connect();
    }

    public void Disconnect()
    {
        if (Protocol == SshTransferProtocol.Scp)
        {
            ScpClient?.Disconnect();
            return;
        }

        // An aborted client is being closed by AbortSftp already.
        if (!_sftpAborted)
        {
            SftpClient?.Disconnect();
        }
    }

    public void Upload(Action<ulong, ulong> progress, Action<string> log, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Protocol == SshTransferProtocol.Scp)
        {
            if (ScpClient?.IsConnected != true)
            {
                throw new InvalidOperationException("SCP Not Connected!");
            }

            UploadWithScp(ScpClient, progress);
            return;
        }

        if (SftpClient?.IsConnected != true)
        {
            throw new InvalidOperationException("SFTP Not Connected!");
        }

        SftpUpload.Run(new SshNetSftpUploadClient(SftpClient, () => AbortSftp(log)), SourceFile, DestinationFile, progress, log, cancellationToken);
    }

    public void Dispose()
    {
        ScpClient?.Dispose();
        if (!_sftpAborted)
        {
            SftpClient?.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    private void UploadWithScp(ScpClient client, Action<ulong, ulong> progress)
    {
        void OnUploading(object? sender, ScpUploadEventArgs e) =>
            progress((ulong)Math.Max(0, e.Uploaded), (ulong)Math.Max(0, e.Size));

        client.Uploading += OnUploading;
        try
        {
            client.Upload(new FileInfo(SourceFile), DestinationFile);
        }
        finally
        {
            client.Uploading -= OnUploading;
        }
    }

    /// <summary>
    /// Closes the socket, which never blocks and ends a pending send as well as the waits for the
    /// server. The client is then disconnected and disposed as usual. If the socket cannot be reached,
    /// only disposing the client is left, and that may block.
    /// </summary>
    private void AbortSftp(Action<string> log)
    {
        if (SftpClient is not null && SshNetSocket.TryClose(SftpClient, log))
        {
            return;
        }

        _sftpAborted = true;
        SftpClient?.Dispose();
    }
}
