using System;
using System.IO;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Connection;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

public class ExportTests
{
    private string _directory;

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "huherko-export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void Teardown() => Directory.Delete(_directory, true);

    [TestCase(SaveFormat.mRXML)]
    [TestCase(SaveFormat.mRCSV)]
    public void AnExportThatCannotBeWrittenIsReportedAndKeepsTheEarlierFile(SaveFormat format)
    {
        string file = Path.Combine(_directory, "export");
        File.WriteAllText(file, "earlier export");
        IMessage[] before = Runtime.MessageCollector.Messages.ToArray();

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            Export.SaveExportFile(file, format, new SaveFilter(), Tree());

        IMessage[] shown = Runtime.MessageCollector.Messages.Except(before).Where(message => !message.OnlyLog).ToArray();
        Assert.That(shown, Has.Length.EqualTo(1));
        Assert.That(shown[0].Class, Is.EqualTo(MessageClass.ErrorMsg));
        Assert.That(shown[0].Text, Does.Contain(file));
        Assert.That(File.ReadAllText(file), Is.EqualTo("earlier export"));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(1), "The temporary file has to be removed.");
    }

    [TestCase(SaveFormat.mRXML)]
    [TestCase(SaveFormat.mRCSV)]
    public void AnExportReplacesTheEarlierFile(SaveFormat format)
    {
        string file = Path.Combine(_directory, "export");
        File.WriteAllText(file, "earlier export");

        Export.SaveExportFile(file, format, new SaveFilter(), Tree());

        Assert.That(File.ReadAllText(file), Does.Contain("synthetic-connection"));
    }

    private static RootNodeInfo Tree()
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = "synthetic-connection" });
        return root;
    }
}
