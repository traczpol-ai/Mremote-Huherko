using System;
using System.Threading;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using HuherkoRemote.Plugins.SshTransfer.Login;
using Renci.SshNet;

namespace HuherkoRemote.Plugins.SshTransfer;

internal sealed class SecureTransferService : ITransferService
{
    /// <summary>
    /// How long SSH.NET waits for an answer of the server while an SFTP connection is being opened.
    /// The default of the library is no limit. An upload sets its own limit, see
    /// <see cref="TransferLimits.Confirmation"/>.
    /// </summary>
    internal static readonly TimeSpan SftpAnswerTimeout = TimeSpan.FromSeconds(60);

    private readonly HostEndpoint _endpoint;
    private readonly SshLogin _login;
    private readonly LoginPreparer _preparer;
    private readonly HostKeyConnector _connector;
    private volatile bool _sftpAborted;
    private volatile bool _scpClosed;

    public SecureTransferService(HostEndpoint endpoint, SshLogin login, LoginPreparer preparer, SshTransferProtocol protocol, string sourceFile, string destinationFile, HostKeyConnector connector)
    {
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        _login = login ?? throw new ArgumentNullException(nameof(login));
        _preparer = preparer ?? throw new ArgumentNullException(nameof(preparer));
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

    /// <summary>Connects only to a server whose host key is trusted. Do not call on the UI thread.</summary>
    public void Connect(CancellationToken cancellationToken = default)
    {
        using PreparedLogin login = _preparer.Prepare(_login, cancellationToken);
        if (Protocol == SshTransferProtocol.Scp)
        {
            ScpClient = _connector.Connect(
                _endpoint,
                () => CreateScpClient(login.CreateConnectionInfo(_endpoint)),
                cancellationToken);
            return;
        }

        SftpClient = _connector.Connect(
            _endpoint,
            () => CreateSftpClient(login.CreateConnectionInfo(_endpoint)),
            cancellationToken);
    }

    internal static SftpClient CreateSftpClient(ConnectionInfo connection) =>
        new(connection)
        {
            OperationTimeout = SftpAnswerTimeout,
            KeepAliveInterval = TransferLimits.KeepAliveInterval,
        };

    // SCP hands the remote path to a shell on the server. The default of SSH.NET puts it in double
    // quotes, in which $(command) and `command` still run.
    internal static ScpClient CreateScpClient(ConnectionInfo connection) =>
        new(connection, RemotePathTransformation.ShellQuote) { KeepAliveInterval = TransferLimits.KeepAliveInterval };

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

            ScpUpload.Run(new SshNetScpUploadClient(ScpClient, CloseScp), SourceFile, DestinationFile, progress, log, cancellationToken);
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
        if (!_scpClosed)
        {
            ScpClient?.Dispose();
        }

        if (!_sftpAborted)
        {
            SftpClient?.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    private void CloseScp()
    {
        _scpClosed = true;
        ScpClient?.Dispose();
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
