using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Load;

/// <summary>
/// Tests that take minutes and measure the program under load. They only run when HUHERKO_LOAD_RESULTS names a folder,
/// which gets the numbers as load-results.json and load-results.md. Run them in a process of their own
/// (--filter TestCategory=Load), because they count the handles and threads of the whole process.
/// </summary>
/// <remarks>
/// The limits are far above what a hosted runner needs. They catch work that grows with the square of the input and
/// objects that stay behind, not a few percent more time. For those compare the reports of two runs.
/// </remarks>
[Category("Load")]
[NonParallelizable]
[SupportedOSPlatform("windows")]
public abstract class LoadTest
{
    protected static readonly string ResultFolder = Environment.GetEnvironmentVariable("HUHERKO_LOAD_RESULTS") ?? "";
    private static readonly List<Measurement> Measurements = [];

    [OneTimeSetUp]
    public void RunOnlyOnRequest()
    {
        if (ResultFolder == "")
            Assert.Ignore("HUHERKO_LOAD_RESULTS does not name a folder for the results.");
    }

    [SetUp]
    public void ForgetEarlierMessages() => Runtime.MessageCollector.ClearMessages();

    protected static void AssertNoErrorMessages()
    {
        string[] errors = Runtime.MessageCollector.Messages.Where(message => message.Class == MessageClass.ErrorMsg)
                                 .Select(message => message.Text).ToArray();
        Assert.That(errors, Is.Empty);
    }

    /// <summary>Runs the action once, reports how long it took and fails above the limit.</summary>
    protected static void Time(string scenario, string what, int limitInSeconds, Action action)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        action();
        Report(scenario, what, elapsed.Elapsed.TotalSeconds, "s", limitInSeconds);
    }

    /// <summary>Writes the number to the results and fails when it is above the limit.</summary>
    protected static void Report(string scenario, string what, double value, string unit, double? limit = null)
    {
        Measurements.Add(new Measurement(scenario, what, Math.Round(value, 3), unit, limit));
        Directory.CreateDirectory(ResultFolder);
        File.WriteAllText(Path.Combine(ResultFolder, "load-results.json"), JsonSerializer.Serialize(new
        {
            Computer = $"{RuntimeInformation.OSDescription}, {Environment.ProcessorCount} processors",
            Runtime = RuntimeInformation.FrameworkDescription,
            Measurements
        }, new JsonSerializerOptions { WriteIndented = true }));

        StringBuilder table = new("| Scenario | Measured | Value | Limit |\n|-|-|-:|-:|\n");
        foreach (Measurement m in Measurements)
            table.Append(CultureInfo.InvariantCulture, $"| {m.Scenario} | {m.What} | {m.Value} {m.Unit} | {m.Limit} |\n");
        File.WriteAllText(Path.Combine(ResultFolder, "load-results.md"), table.ToString());

        if (limit != null)
            Assert.That(value, Is.LessThanOrEqualTo(limit.Value), $"{scenario}, {what} ({unit})");
    }

    /// <summary>Handles the messages of the windows of this thread until the condition is met.</summary>
    protected static void PumpUntil(Func<bool> condition, string expected, int seconds = 60)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.That(elapsed.Elapsed.TotalSeconds, Is.LessThan(seconds), $"After {seconds} s still waiting until {expected}");
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }

    private sealed record Measurement(string Scenario, string What, double Value, string Unit, double? Limit);
}

/// <summary>What the process holds after a garbage collection.</summary>
[SupportedOSPlatform("windows")]
internal sealed record ProcessUsage(int Gdi, int User, int Handles, int Threads, double ManagedMb, double PrivateMb)
{
    public static ProcessUsage Now()
    {
        // Some windows are disposed by a message, and objects with a finalizer need a second collection.
        for (int i = 0; i < 3; i++)
        {
            Application.DoEvents();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        GC.Collect();
        using Process process = Process.GetCurrentProcess();
        return new ProcessUsage(GetGuiResources(process.Handle, 0), GetGuiResources(process.Handle, 1), process.HandleCount,
                                process.Threads.Count, GC.GetTotalMemory(false) / 1048576.0, process.PrivateMemorySize64 / 1048576.0);
    }

    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr process, int flags);
}
