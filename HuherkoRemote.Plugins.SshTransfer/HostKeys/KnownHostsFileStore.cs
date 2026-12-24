using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Threading;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

/// <summary>
/// The known-hosts file of the plugin. After a format header every entry is one line,
/// "host key-type base64-public-key", with "[host]:port" for ports other than 22.
/// The file holds public data only. Anything unexpected makes the whole file unusable.
/// </summary>
internal sealed class KnownHostsFileStore : IHostKeyStore
{
    public const string DefaultFileName = "ssh-transfer-known-hosts";
    public const string Header = "# mRemoteNG SshTransfer known hosts, format 1";

    private const int MaxFileLength = 1024 * 1024;
    private const int FileAttempts = 10;
    private const int LockAttempts = 100;

    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(50);
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly ConcurrentDictionary<string, object> WriteLocks = new(StringComparer.OrdinalIgnoreCase);

    public KnownHostsFileStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = Path.GetFullPath(filePath);
    }

    public string FilePath { get; }

    public HostPublicKey? Find(HostEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        return Find(Load(), endpoint);
    }

    public void Add(HostEndpoint endpoint, HostPublicKey key) => Write(endpoint, null, key);

    public void Replace(HostEndpoint endpoint, HostPublicKey expected, HostPublicKey replacement)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Write(endpoint, expected, replacement);
    }

    private static HostPublicKey? Find(List<Line> lines, HostEndpoint endpoint) =>
        lines.FirstOrDefault(line => endpoint.Equals(line.Endpoint))?.Key;

    private static string Compose(List<Line> lines, HostEndpoint endpoint, HostPublicKey key)
    {
        string entry = $"{endpoint.StoreToken} {key.KeyType} {key.ToBase64()}";
        List<string> output = [];
        if (lines.Count == 0)
        {
            output.Add(Header);
        }

        bool written = false;
        foreach (Line line in lines)
        {
            if (!endpoint.Equals(line.Endpoint))
            {
                output.Add(line.Text);
            }
            else if (!written)
            {
                output.Add(entry);
                written = true;
            }
        }

        if (!written)
        {
            while (output.Count > 0 && output[^1].Length == 0)
            {
                output.RemoveAt(output.Count - 1);
            }

            output.Add(entry);
        }

        return string.Join('\n', output).TrimEnd('\n') + "\n";
    }

    private static bool TryParseKey(string keyType, string base64, [NotNullWhen(true)] out HostPublicKey? key)
    {
        key = null;
        byte[] blob;
        try
        {
            blob = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return false;
        }

        if (!HostPublicKey.TryParse(blob, out HostPublicKey? parsed) || parsed.KeyType != keyType)
        {
            return false;
        }

        key = parsed;
        return true;
    }

    private List<Line> Load()
    {
        byte[]? content = ReadContent();
        return content is null ? [] : Parse(content);
    }

    // Returns null only if there is no file. Every other failure is an error.
    private byte[]? ReadContent()
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                using FileStream stream = new(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (stream.Length > MaxFileLength)
                {
                    throw Corrupted("the file is too large");
                }

                byte[] content = new byte[stream.Length];
                stream.ReadExactly(content);
                return content;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < FileAttempts)
            {
                // The file may be in the middle of being replaced.
                Thread.Sleep(RetryDelay);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
            {
                throw new HostKeyStoreException(HostKeyStoreError.Unavailable, $"The known-hosts file '{FilePath}' cannot be read: {ex.Message}", ex);
            }
        }
    }

    private List<Line> Parse(byte[] content)
    {
        string text;
        try
        {
            text = Utf8.GetString(content);
        }
        catch (ArgumentException ex)
        {
            throw Corrupted("it is not valid UTF-8", ex);
        }

        string[] rawLines = text.TrimStart('\uFEFF').Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
        int headerIndex = Array.FindIndex(rawLines, line => !string.IsNullOrWhiteSpace(line));
        if (headerIndex < 0 || !string.Equals(rawLines[headerIndex].Trim(), Header, StringComparison.Ordinal))
        {
            throw Corrupted("the format header is missing or unknown");
        }

        List<Line> lines = [];
        Dictionary<HostEndpoint, HostPublicKey> keys = [];
        for (int index = 0; index < rawLines.Length; index++)
        {
            string trimmed = rawLines[index].Trim();
            if (trimmed.Length == 0 || trimmed[0] == '#')
            {
                lines.Add(new Line(rawLines[index], null, null));
                continue;
            }

            string[] fields = trimmed.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 3 ||
                !HostEndpoint.TryParseStoreToken(fields[0], out HostEndpoint? endpoint) ||
                !TryParseKey(fields[1], fields[2], out HostPublicKey? key))
            {
                throw Corrupted(string.Create(CultureInfo.InvariantCulture, $"line {index + 1} is not a valid entry"));
            }

            if (keys.TryGetValue(endpoint, out HostPublicKey? existing) && !existing.Equals(key))
            {
                throw Corrupted(string.Create(CultureInfo.InvariantCulture, $"line {index + 1} contradicts an earlier entry for the same host and port"));
            }

            keys[endpoint] = key;
            lines.Add(new Line(rawLines[index], endpoint, key));
        }

        return lines;
    }

    private HostKeyStoreException Corrupted(string reason, Exception? innerException = null) =>
        new(HostKeyStoreError.Corrupted, $"The known-hosts file '{FilePath}' is damaged: {reason}.", innerException);

    private void Write(HostEndpoint endpoint, HostPublicKey? expected, HostPublicKey key)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(key);

        lock (WriteLocks.GetOrAdd(FilePath, _ => new object()))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                using FileStream processLock = AcquireProcessLock();

                // Read again under the lock: another instance may have changed the file.
                List<Line> lines = Load();
                HostPublicKey? current = Find(lines, endpoint);
                if (key.Equals(current))
                {
                    return;
                }

                bool asExpected = expected is null ? current is null : expected.Equals(current);
                if (!asExpected)
                {
                    throw new HostKeyStoreException(HostKeyStoreError.Conflict, $"The saved key of {endpoint} was changed in the meantime. Nothing was overwritten.");
                }

                WriteAtomically(Compose(lines, endpoint, key));

                if (!key.Equals(Find(Load(), endpoint)))
                {
                    throw new HostKeyStoreException(HostKeyStoreError.WriteFailed, $"The key of {endpoint} could not be verified after writing '{FilePath}'.");
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
            {
                throw new HostKeyStoreException(HostKeyStoreError.WriteFailed, $"The known-hosts file '{FilePath}' cannot be written: {ex.Message}", ex);
            }
        }
    }

    private FileStream AcquireProcessLock()
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return new FileStream(FilePath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < LockAttempts)
            {
                Thread.Sleep(RetryDelay);
            }
        }
    }

    // The content reaches the disk in a temporary file, which then replaces the file in one step.
    private void WriteAtomically(string content)
    {
        string temporaryPath = $"{FilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (FileStream stream = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(Utf8.GetBytes(content));
                stream.Flush(flushToDisk: true);
            }

            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(temporaryPath, FilePath, overwrite: true);
                    return;
                }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < FileAttempts)
                {
                    Thread.Sleep(RetryDelay);
                }
            }
        }
        finally
        {
            DeleteLeftover(temporaryPath);
        }
    }

    private static void DeleteLeftover(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover temporary file holds public data only and is never read.
        }
    }

    private sealed record Line(string Text, HostEndpoint? Endpoint, HostPublicKey? Key);
}
