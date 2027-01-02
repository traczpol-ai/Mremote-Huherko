using System;
using System.IO;
using System.Text.Json;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>
/// An op.exe that answers every command with the same item, in front of the PATH of this process until it is disposed.
/// The answer has the form that the command line program of 1Password gives for "op item get --format json".
/// </summary>
internal sealed class FakeOnePassword : IDisposable
{
    private const string Source = @"
using System;
using System.IO;
static class Op
{
    static void Main(string[] args)
    {
        string folder = AppDomain.CurrentDomain.BaseDirectory;
        File.WriteAllLines(Path.Combine(folder, ""arguments.txt""), args);
        byte[] answer = File.ReadAllBytes(Path.Combine(folder, ""answer.json""));
        using (Stream output = Console.OpenStandardOutput()) output.Write(answer, 0, answer.Length);
    }
}";

    private readonly string _path = Environment.GetEnvironmentVariable("PATH");
    private readonly ArgvProbe _program = ArgvProbe.Create(Source);

    public FakeOnePassword(object item)
    {
        File.Copy(_program.Path, Path.Combine(_program.Folder, "op.exe"));
        File.WriteAllText(Path.Combine(_program.Folder, "answer.json"), JsonSerializer.Serialize(item));
        Environment.SetEnvironmentVariable("PATH", _program.Folder + Path.PathSeparator + _path);
    }

    public string[] Arguments => File.ReadAllLines(Path.Combine(_program.Folder, "arguments.txt"));

    public static object SshKeyItem(string privateKey, string openSsh = null, params object[] moreFields) => new
    {
        id = "abcdefghijklmnopqrstuvwxyz",
        title = "Server key",
        category = "SSH_KEY",
        fields = (object[])
        [
            new { id = "notesPlain", type = "STRING", purpose = "NOTES", label = "notesPlain" },
            new { id = "public_key", type = "STRING", label = "public key", value = "ssh-ed25519 made-up" },
            new { id = "fingerprint", type = "STRING", label = "fingerprint", value = "SHA256:made-up" },
            new { id = "private_key", type = "SSHKEY", label = "private key", value = privateKey, ssh_formats = new { openssh = new { value = openSsh } } },
            .. moreFields
        ]
    };

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("PATH", _path);
        _program.Dispose();
    }
}
