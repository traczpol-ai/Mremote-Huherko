using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Load;

/// <summary>
/// Works with the program for HUHERKO_LONG_RUN_HOURS hours: 25 sessions are open all the time, every ten seconds some of them are
/// closed and opened again, and every minute a list is saved and loaded. What only grows slowly shows in the numbers of every
/// minute, which are written to long-run.csv at once.
/// </summary>
public partial class SessionLoadTests
{
    private const int StillVncSessions = 18;
    private const int ChangingVncSessions = 2;
    private const int PuttySessions = 5;
    private static readonly string LongRunHours = Environment.GetEnvironmentVariable("HUHERKO_LONG_RUN_HOURS") ?? "";

    [Test]
    [Category("LongRun")]
    public void SessionsForHours()
    {
        if (LongRunHours == "")
            Assert.Ignore("HUHERKO_LONG_RUN_HOURS does not say for how many hours.");
        TimeSpan length = TimeSpan.FromHours(double.Parse(LongRunHours, CultureInfo.InvariantCulture));
        // The program loads code and fills its caches in the beginning.
        TimeSpan warmUp = TimeSpan.FromMinutes(Math.Clamp(length.TotalMinutes / 10, 1, 15));
        string scenario = $"{LongRunHours} h with {StillVncSessions + ChangingVncSessions + PuttySessions} sessions";

        using LoopbackServer still = LoopbackServer.Vnc();
        using LoopbackServer changing = LoopbackServer.Vnc(isChanging: true);
        using LoopbackServer raw = LoopbackServer.Raw();
        ConnectionInfo[] vnc = Connections(ProtocolType.VNC, still.Port, "still", StillVncSessions);
        ConnectionInfo[] lively = Connections(ProtocolType.VNC, changing.Port, "changing", ChangingVncSessions);
        ConnectionInfo[] putty = Connections(ProtocolType.RAW, raw.Port, "PuTTY", PuttySessions);
        ConnectionInfo[] all = [.. vnc, .. lively, .. putty];
        string listFile = Path.Combine(ResultFolder, "list.xml");
        string samplesFile = Path.Combine(ResultFolder, "long-run.csv");
        Directory.CreateDirectory(ResultFolder);
        File.WriteAllText(samplesFile, "minute,GDI,USER,handles,threads,managed MB,private MB,CPU %,reopened,slowest reopening s\n");

        foreach (ConnectionInfo connection in all)
            Runtime.ConnectionInitiator.OpenConnection(connection);
        PumpUntil(AllOpen, "every session is open", 120);

        List<(TimeSpan Time, ProcessUsage Usage)> samples = [];
        Stopwatch elapsed = Stopwatch.StartNew();
        TimeSpan nextSample = TimeSpan.Zero, lastSample = TimeSpan.Zero, lastCpu = Cpu();
        int round = 0, reopened = 0;
        double slowest = 0, slowestOfAll = 0;
        while (elapsed.Elapsed < length)
        {
            // Two still sessions, now and then one of PuTTY. Closing one with a changing screen has a test of its own.
            List<ConnectionInfo> chosen = [vnc[round * 2 % vnc.Length], vnc[(round * 2 + 1) % vnc.Length]];
            if (round % 3 == 0) chosen.Add(putty[round / 3 % putty.Length]);
            Stopwatch reopening = Stopwatch.StartNew();
            foreach (ConnectionInfo connection in chosen)
                Close(OpenTabs().Single(tab => ((InterfaceControl)tab.Tag).OriginalInfo == connection));
            PumpUntil(() => chosen.All(connection => connection.OpenConnections.Count == 0), "the sessions are closed");
            foreach (ConnectionInfo connection in chosen)
                Runtime.ConnectionInitiator.OpenConnection(connection);
            PumpUntil(AllOpen, "the sessions are open again");
            reopened += chosen.Count;
            slowest = Math.Max(slowest, reopening.Elapsed.TotalSeconds);
            round++;

            if (elapsed.Elapsed >= nextSample)
            {
                SaveAndLoad(listFile);
                ProcessUsage usage = ProcessUsage.Now();
                TimeSpan now = elapsed.Elapsed, cpu = Cpu();
                samples.Add((now, usage));
                double percent = now > lastSample ? 100 * (cpu - lastCpu) / (now - lastSample) / Environment.ProcessorCount : 0;
                File.AppendAllText(samplesFile, string.Create(CultureInfo.InvariantCulture,
                    $"{now.TotalMinutes:0.0},{usage.Gdi},{usage.User},{usage.Handles},{usage.Threads},{usage.ManagedMb:0.0},{usage.PrivateMb:0.0},{percent:0.0},{reopened},{slowest:0.0}\n"));
                (lastSample, lastCpu, slowestOfAll, slowest) = (now, cpu, Math.Max(slowestOfAll, slowest), 0);
                nextSample = now + TimeSpan.FromMinutes(1);
            }

            TimeSpan pause = elapsed.Elapsed + TimeSpan.FromSeconds(10);
            PumpUntil(() => elapsed.Elapsed >= pause, "the next round");
        }

        // Also in the log: the artifact is deleted after some time.
        TestContext.Out.WriteLine(File.ReadAllText(samplesFile));
        ProcessUsage first = samples.First(sample => sample.Time >= warmUp).Usage;
        ProcessUsage last = samples[^1].Usage;
        double hours = (samples[^1].Time - samples.First(sample => sample.Time >= warmUp).Time).TotalHours;
        Report(scenario, "sessions closed and opened again", reopened, "");
        Report(scenario, "slowest round of closing and opening", slowestOfAll, "s");
        Report(scenario, "processor time of the program", Cpu() / elapsed.Elapsed / Environment.ProcessorCount * 100, "%");
        Report(scenario, "managed memory after the warm-up", first.ManagedMb, "MB");
        Report(scenario, "managed memory at the end", last.ManagedMb, "MB");
        Report(scenario, "private memory after the warm-up", first.PrivateMb, "MB");
        Report(scenario, "private memory at the end", last.PrivateMb, "MB");
        Report(scenario, "more private memory per hour", (last.PrivateMb - first.PrivateMb) / hours, "MB");
        Assert.Multiple(() =>
        {
            Report(scenario, "more managed memory per hour", (last.ManagedMb - first.ManagedMb) / hours, "MB", 20);
            Report(scenario, "more GDI objects", last.Gdi - first.Gdi, "", 100);
            Report(scenario, "more USER objects", last.User - first.User, "", 100);
            Report(scenario, "more handles", last.Handles - first.Handles, "", 200);
            Report(scenario, "more threads", last.Threads - first.Threads, "", 20);
            Assert.That(OpenTabs(), Has.Length.EqualTo(all.Length));
            AssertNoErrorMessages();
        });

        bool AllOpen() => still.Sessions == vnc.Length && changing.Sessions == lively.Length && raw.Sessions == putty.Length
                          && all.All(connection => connection.OpenConnections.Count == 1);
    }

    private static ConnectionInfo[] Connections(ProtocolType protocol, int port, string name, int count) =>
        Enumerable.Range(0, count).Select(i => CreateConnection(protocol, port, $"{name} {i}")).ToArray();

    private static void SaveAndLoad(string file)
    {
        ConnectionTreeModel list = ConnectionTrees.Create(500);
        new XmlConnectionsSaver(file, new SaveFilter()).Save(list);
        Assert.That(ConnectionTrees.ConnectionsOf(new XmlConnectionsLoader(file).Load()), Has.Length.EqualTo(ConnectionTrees.ConnectionsOf(list).Length));
        File.Delete(file);
    }

    private static TimeSpan Cpu()
    {
        using Process process = Process.GetCurrentProcess();
        return process.TotalProcessorTime;
    }
}
