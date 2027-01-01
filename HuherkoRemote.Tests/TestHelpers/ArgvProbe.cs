using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>
/// A small program, compiled for the test with the C# compiler of the .NET Framework, that records
/// the arguments and the standard input it really received. It is placed in a folder with a space.
/// </summary>
internal sealed class ArgvProbe : IDisposable
{
    private const string Source = @"
using System;
using System.IO;
using System.Text;
static class Probe
{
    static void Main(string[] args)
    {
        var report = new StringBuilder();
        foreach (var argument in args)
            report.AppendLine(""A:"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(argument)));
        if (Array.IndexOf(args, ""--with-password"") >= 0)
            report.AppendLine(""S:"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Console.In.ReadToEnd())));
        var target = System.Reflection.Assembly.GetExecutingAssembly().Location + "".report"";
        File.WriteAllText(target + "".tmp"", report.ToString());
        File.Move(target + "".tmp"", target);
    }
}";

    private ArgvProbe(string folder)
    {
        Folder = folder;
        Path = System.IO.Path.Combine(folder, "argv probe.exe");
    }

    public string Folder { get; }
    public string Path { get; }
    private string ReportPath => Path + ".report";

    public static ArgvProbe Create() => Create(Source);

    /// <param name="source">Another program in place of the one that records its arguments.</param>
    public static ArgvProbe Create(string source)
    {
        ArgvProbe probe = new(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"huherko probe {Guid.NewGuid():N}"));
        Directory.CreateDirectory(probe.Folder);
        string sourceFile = System.IO.Path.Combine(probe.Folder, "probe.cs");
        File.WriteAllText(sourceFile, source);

        string compiler = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                                                 @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        ProcessStartInfo startInfo = new(compiler) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        foreach (string argument in new[] { "/nologo", "/target:winexe", $"/out:{probe.Path}", sourceFile })
            startInfo.ArgumentList.Add(argument);

        using Process process = Process.Start(startInfo)!;
        string output = process.StandardOutput.ReadToEnd();
        Assert.That(process.WaitForExit(60_000), Is.True, "csc did not finish");
        Assert.That(process.ExitCode, Is.Zero, output);
        return probe;
    }

    public void Reset() => File.Delete(ReportPath);

    public bool WasStarted(int waitMilliseconds)
    {
        return SpinWait.SpinUntil(() => File.Exists(ReportPath), waitMilliseconds);
    }

    public string[] ReadArguments() => Read("A:").ToArray();

    public string ReadInput() => Read("S:").SingleOrDefault();

    private IEnumerable<string> Read(string prefix)
    {
        Assert.That(WasStarted(15_000), Is.True, "the probe did not run");
        return File.ReadAllLines(ReportPath)
                   .Where(line => line.StartsWith(prefix, StringComparison.Ordinal))
                   .Select(line => Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(prefix.Length))));
    }

    public void Dispose()
    {
        // The probe may still hold its file for a moment after writing the report.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                Directory.Delete(Folder, true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }
    }
}
