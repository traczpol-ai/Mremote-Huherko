using System;
using System.IO;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace HuherkoRemote.Plugins.SshTransfer;

/// <summary><see cref="IScpUploadClient"/> on top of SSH.NET.</summary>
internal sealed class SshNetScpUploadClient : IScpUploadClient
{
    private readonly ScpClient _client;
    private readonly Action _close;
    private volatile Exception? _connectionError;

    /// <param name="client">A connected client.</param>
    /// <param name="close">Closes the connection of <paramref name="client"/>.</param>
    public SshNetScpUploadClient(ScpClient client, Action close)
    {
        _client = client;
        _close = close;
    }

    public bool IsConnected => _client.IsConnected;

    public Exception? ConnectionError => _connectionError;

    // The stream overload is used so that the caller owns the local file and can close it even when
    // this call never returns. Unlike the FileInfo overload it does not send the times of the file.
    public void Upload(Stream source, string path, Action<ulong, ulong> progress)
    {
        void OnUploading(object? sender, ScpUploadEventArgs e) =>
            progress((ulong)Math.Max(0, e.Uploaded), (ulong)Math.Max(0, e.Size));

        void OnError(object? sender, ExceptionEventArgs e) => _connectionError = e.Exception;

        _client.Uploading += OnUploading;
        _client.ErrorOccurred += OnError;
        try
        {
            _client.Upload(source, path);
        }
        finally
        {
            _client.Uploading -= OnUploading;
            _client.ErrorOccurred -= OnError;
        }
    }

    public void Close() => _close();
}
