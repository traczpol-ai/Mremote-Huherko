using System;
using System.IO;
using System.Threading;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace mRemoteNG.Plugins.SshTransfer;

internal sealed class SecureTransferService : ITransferService
{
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

        SftpClient = new SftpClient(_host, _port, _user, _password);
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

        SftpUpload.Run(new SshNetSftpUploadClient(SftpClient, AbortSftp), SourceFile, DestinationFile, progress, log, cancellationToken);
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

    private void AbortSftp()
    {
        _sftpAborted = true;
        SftpClient?.Dispose();
    }
}
