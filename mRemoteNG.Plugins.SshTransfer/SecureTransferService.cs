using System;
using System.IO;
using System.Threading;
using mRemoteNG.Plugins.SshTransfer.HostKeys;
using Renci.SshNet;
using Renci.SshNet.Sftp;
using static System.IO.FileMode;

namespace mRemoteNG.Plugins.SshTransfer;

internal sealed class SecureTransferService : IDisposable
{
    private readonly HostEndpoint _endpoint;
    private readonly string _user;
    private readonly string _password;
    private readonly HostKeyConnector _connector;

    public SecureTransferService(HostEndpoint endpoint, string user, string password, SshTransferProtocol protocol, string sourceFile, string destinationFile, HostKeyConnector connector)
    {
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _user = user;
        _password = password;
        _connector = connector ?? throw new ArgumentNullException(nameof(connector));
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

    /// <summary>Connects only to a server whose host key is trusted. Do not call on the UI thread.</summary>
    public void Connect(CancellationToken cancellationToken = default)
    {
        if (Protocol == SshTransferProtocol.Scp)
        {
            ScpClient = _connector.Connect(_endpoint, () => new ScpClient(_endpoint.ConnectHost, _endpoint.Port, _user, _password), cancellationToken);
            return;
        }

        SftpClient = _connector.Connect(_endpoint, () => new SftpClient(_endpoint.ConnectHost, _endpoint.Port, _user, _password), cancellationToken);
    }

    public void Disconnect()
    {
        if (Protocol == SshTransferProtocol.Scp)
        {
            ScpClient?.Disconnect();
            return;
        }

        SftpClient?.Disconnect();
    }

    public void Upload()
    {
        if (Protocol == SshTransferProtocol.Scp)
        {
            if (ScpClient?.IsConnected != true)
            {
                throw new InvalidOperationException("SCP Not Connected!");
            }

            ScpClient.Upload(new FileInfo(SourceFile), DestinationFile);
            return;
        }

        if (SftpClient?.IsConnected != true)
        {
            throw new InvalidOperationException("SFTP Not Connected!");
        }

        AsyncResult = (SftpUploadAsyncResult)SftpClient.BeginUploadFile(new FileStream(SourceFile, Open), DestinationFile, AsyncCallback);
    }

    public void Dispose()
    {
        ScpClient?.Dispose();
        SftpClient?.Dispose();
        GC.SuppressFinalize(this);
    }
}
