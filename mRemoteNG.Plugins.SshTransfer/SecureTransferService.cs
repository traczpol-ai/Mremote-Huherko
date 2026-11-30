using System;
using System.IO;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Sftp;
using static System.IO.FileMode;

namespace mRemoteNG.Plugins.SshTransfer;

internal sealed class SecureTransferService : ITransferService
{
    private readonly string _host;
    private readonly string _user;
    private readonly string _password;
    private readonly int _port;
    private volatile bool _scpClosed;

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

    public SftpUploadAsyncResult? AsyncResult { get; private set; }

    public AsyncCallback? AsyncCallback { get; set; }

    public void Connect()
    {
        if (Protocol == SshTransferProtocol.Scp)
        {
            ScpClient = new ScpClient(_host, _port, _user, _password) { KeepAliveInterval = TransferLimits.KeepAliveInterval };
            ScpClient.Connect();
            return;
        }

        SftpClient = new SftpClient(_host, _port, _user, _password);
        SftpClient.Connect();
    }

    public void Disconnect()
    {
        if (Protocol == SshTransferProtocol.Scp)
        {
            // A client closed to stop its upload is being disposed by CloseScp already.
            if (!_scpClosed)
            {
                ScpClient?.Disconnect();
            }

            return;
        }

        SftpClient?.Disconnect();
    }

    /// <summary>Uploads with SCP. See <see cref="ScpUpload"/>.</summary>
    public void Upload(Action<ulong, ulong> progress, Action<string> log, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Protocol != SshTransferProtocol.Scp || ScpClient?.IsConnected != true)
        {
            throw new InvalidOperationException("SCP Not Connected!");
        }

        SshNetScpUploadClient client = new(ScpClient, CloseScp);
        ScpUpload.Run(client, SourceFile, DestinationFile, progress, log, cancellationToken);
    }

    /// <summary>Starts an SFTP upload.</summary>
    public void Upload()
    {
        if (SftpClient?.IsConnected != true)
        {
            throw new InvalidOperationException("SFTP Not Connected!");
        }

        AsyncResult = (SftpUploadAsyncResult)SftpClient.BeginUploadFile(new FileStream(SourceFile, Open), DestinationFile, AsyncCallback);
    }

    public void Dispose()
    {
        if (!_scpClosed)
        {
            ScpClient?.Dispose();
        }

        SftpClient?.Dispose();
        GC.SuppressFinalize(this);
    }

    private void CloseScp()
    {
        _scpClosed = true;
        ScpClient?.Dispose();
    }
}
