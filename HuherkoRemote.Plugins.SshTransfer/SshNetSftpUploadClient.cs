using System;
using System.IO;
using Renci.SshNet;
using Renci.SshNet.Sftp;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary><see cref="ISftpUploadClient"/> on top of SSH.NET.</summary>
internal sealed class SshNetSftpUploadClient : ISftpUploadClient
{
    private readonly SftpClient _client;
    private readonly Action _abort;

    /// <param name="client">A connected client.</param>
    /// <param name="abort">Closes the connection of <paramref name="client"/>.</param>
    public SshNetSftpUploadClient(SftpClient client, Action abort)
    {
        _client = client;
        _abort = abort;
    }

    public IAsyncResult BeginUploadFile(Stream input, string path, TimeSpan answerTimeout)
    {
        _client.OperationTimeout = answerTimeout;
        return _client.BeginUploadFile(input, path);
    }

    public ulong GetUploadedBytes(IAsyncResult upload) => ((SftpUploadAsyncResult)upload).UploadedBytes;

    public void CancelUpload(IAsyncResult upload) => ((SftpUploadAsyncResult)upload).IsUploadCanceled = true;

    public void EndUploadFile(IAsyncResult upload) => _client.EndUploadFile(upload);

    public void Abort() => _abort();
}
