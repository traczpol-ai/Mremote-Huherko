using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using mRemoteNG.Plugins.SshTransfer.HostKeys;

namespace mRemoteNG.Plugins.SshTransfer.Tests.Support;

/// <summary>Values which exist only in these tests. The validation script searches logs for them.</summary>
internal static class Synthetic
{
    public const string User = "pr04-synthetic-user";
    public const string Password = "PR04-Synthetic-Password-7d1f3a";
}

internal sealed class RecordingPrompt : IHostKeyPrompt
{
    private readonly object _sync = new();
    private readonly List<HostKeyPromptRequest> _requests = [];

    public RecordingPrompt(HostKeyDecision decision)
    {
        Answer = _ => decision;
    }

    public Func<HostKeyPromptRequest, HostKeyDecision> Answer { get; set; }

    public IReadOnlyList<HostKeyPromptRequest> Requests
    {
        get
        {
            lock (_sync)
            {
                return new List<HostKeyPromptRequest>(_requests);
            }
        }
    }

    public HostKeyDecision Confirm(HostKeyPromptRequest request, CancellationToken cancellationToken)
    {
        lock (_sync)
        {
            _requests.Add(request);
        }

        return Answer(request);
    }
}

internal sealed class MemoryHostKeyStore : IHostKeyStore
{
    private readonly Dictionary<HostEndpoint, HostPublicKey> _keys = [];

    public bool FailReads { get; set; }

    public bool FailWrites { get; set; }

    public int Writes { get; private set; }

    public HostPublicKey Find(HostEndpoint endpoint)
    {
        if (FailReads)
        {
            throw new HostKeyStoreException(HostKeyStoreError.Unavailable, "Synthetic read failure.");
        }

        lock (_keys)
        {
            return _keys.TryGetValue(endpoint, out HostPublicKey key) ? key : null;
        }
    }

    public void Add(HostEndpoint endpoint, HostPublicKey key) => Save(endpoint, key);

    public void Replace(HostEndpoint endpoint, HostPublicKey expected, HostPublicKey replacement) => Save(endpoint, replacement);

    private void Save(HostEndpoint endpoint, HostPublicKey key)
    {
        if (FailWrites)
        {
            throw new HostKeyStoreException(HostKeyStoreError.WriteFailed, "Synthetic write failure.");
        }

        lock (_keys)
        {
            _keys[endpoint] = key;
            Writes++;
        }
    }
}

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mRng-ssh-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        foreach (string file in Directory.GetFiles(Path, "*", SearchOption.AllDirectories))
        {
            System.IO.File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Path, recursive: true);
    }
}

internal static class TestData
{
    public static HostEndpoint Endpoint(string host, int port = 22)
    {
        if (!HostEndpoint.TryCreate(host, port, out HostEndpoint endpoint, out string error))
        {
            throw new ArgumentException(error);
        }

        return endpoint;
    }

    public static HostPublicKey Key(byte[] blob)
    {
        if (!HostPublicKey.TryParse(blob, out HostPublicKey key))
        {
            throw new ArgumentException("Not a supported host key.");
        }

        return key;
    }

    /// <summary>A well formed ssh-ed25519 key blob whose 32 key bytes all have the given value.</summary>
    public static byte[] Ed25519Blob(byte value)
    {
        byte[] point = new byte[32];
        Array.Fill(point, value);
        return Wire.Concat(Wire.Field("ssh-ed25519"), Wire.Field(point));
    }
}
