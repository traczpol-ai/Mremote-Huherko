using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using HuherkoRemote.Connection.Protocol;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

/// <summary>PuTTY gets the private key of a vault through a pipe that it opens like a file.</summary>
public class PuttyKeyPipeTests
{
    private static readonly byte[] Key = Encoding.ASCII.GetBytes("made-up key file\r\n" + new string('x', 5000));

    [Test]
    public async Task TheKeyCanBeReadAgainAndAgain()
    {
        using PuttyKeyPipe pipe = new(Key.ToArray());
        pipe.AllowReader(Environment.ProcessId);

        for (int i = 0; i < 20; i++)
        {
            // PuTTY reads only the beginning first, and opens the file again at once.
            await using (FileStream start = File.OpenRead(pipe.Path))
                Assert.That(start.ReadByte(), Is.EqualTo((int)Key[0]));
            Assert.That(await ReadAsync(pipe.Path), Is.EqualTo(Key));
        }
    }

    [Test]
    public async Task AReaderWaitsUntilItIsKnownWhoMayRead()
    {
        using PuttyKeyPipe pipe = new(Key.ToArray());
        Task<byte[]> reader = Task.Run(() => ReadAsync(pipe.Path));

        Assert.That(await Task.WhenAny(reader, Task.Delay(500)), Is.Not.SameAs(reader));
        pipe.AllowReader(Environment.ProcessId);

        Assert.That(await reader.WaitAsync(TimeSpan.FromSeconds(30)), Is.EqualTo(Key));
    }

    [Test]
    public async Task AnotherProcessGetsNothing()
    {
        using PuttyKeyPipe pipe = new(Key.ToArray());
        pipe.AllowReader(Environment.ProcessId);

        ProcessStartInfo start = new("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in new[] { "/c", "type", pipe.Path }) start.ArgumentList.Add(argument);
        using Process other = Process.Start(start) ?? throw new Win32Exception();
        Task<string> error = other.StandardError.ReadToEndAsync();
        string output = await other.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
        await error;

        Assert.That(output, Does.Not.Contain("made-up"));
        Assert.That(await ReadAsync(pipe.Path), Is.EqualTo(Key), "the right process still gets the key");
    }

    [Test]
    public async Task TheEndOfTheSessionClosesThePipeAndClearsTheKey([Values] bool whileSomeoneReads)
    {
        byte[] key = Key.ToArray();
        PuttyKeyPipe pipe = new(key);
        using FileStream reader = whileSomeoneReads ? File.OpenRead(pipe.Path) : null;

        pipe.Dispose();
        await pipe.Ended.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.That(key, Is.All.Zero);
        Assert.That(() => File.OpenRead(pipe.Path), Throws.InstanceOf<IOException>());
    }

    private static async Task<byte[]> ReadAsync(string path)
    {
        await using FileStream file = File.OpenRead(path);
        using MemoryStream content = new();
        await file.CopyToAsync(content);
        return content.ToArray();
    }
}
