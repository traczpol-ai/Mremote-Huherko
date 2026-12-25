using System.IO;
using System.Linq;
using HuherkoRemote.Config.Settings;
using HuherkoRemote.Messages;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tools;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Settings;

// The list of external tools exists only in extApps.xml, so a file that cannot be read must
// neither be replaced by an empty list nor come from a save that was interrupted.
public class ExternalAppsFileTests
{
    private const string Tool = "<App DisplayName=\"ping\" FileName=\"ping.exe\" Arguments=\"-t\" ";

    private string _directory;
    private string _path;

    [SetUp]
    public void Setup()
    {
        _directory = FileTestHelpers.GetTestSpecificTempDirectory();
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "extApps.xml");
    }

    [TearDown]
    public void Teardown() => Directory.Delete(_directory, true);

    [Test]
    public void ToolsAreReadAsTheyWereSaved()
    {
        ExternalTool tool = new("Zażółć & <gęślą>", @"C:\Tools\a b.exe", "-x \"%HOSTNAME%\"\r\n-y", @"D:\jaźń", true)
        {
            Category = "Sieć",
            WaitForExit = true,
            ShowOnToolbar = false
        };
        Saver(new ExternalToolsService()).Save([tool]);

        ExternalTool read = Load(out _).ExternalTools.Single();

        Assert.Multiple(() =>
        {
            Assert.That(read.DisplayName, Is.EqualTo(tool.DisplayName));
            Assert.That(read.Category, Is.EqualTo(tool.Category));
            Assert.That(read.FileName, Is.EqualTo(tool.FileName));
            Assert.That(read.Arguments, Is.EqualTo(tool.Arguments));
            Assert.That(read.WorkingDir, Is.EqualTo(tool.WorkingDir));
            Assert.That(read.RunElevated, Is.True);
            Assert.That(read.WaitForExit, Is.True);
            Assert.That(read.TryIntegrate, Is.False);
            Assert.That(read.ShowOnToolbar, Is.False);
            Assert.That(File.ReadAllText(_path), Does.StartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>"));
            Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(1));
        });
    }

    [TestCase("")]
    [TestCase("<Apps>" + Tool)]
    [TestCase("<Apps>" + Tool + "/><App DisplayName=\"no file\" /></Apps>")]
    [TestCase("<Apps>" + Tool + "/>" + Tool + "WaitForExit=\"maybe\" /></Apps>")]
    public void AFileThatCannotBeReadIsNotReplacedByAnEmptyList(string damaged)
    {
        File.WriteAllText(_path, damaged);

        ExternalToolsService service = Load(out MessageCollector messages);
        Saver(service).Save(service.ExternalTools);

        Assert.That(service.ExternalTools, Is.Empty);
        Assert.That(messages.Messages.Any(message => message.Class == MessageClass.ErrorMsg && !message.OnlyLog), Is.True);
        Assert.That(File.ReadAllText(_path), Is.EqualTo(damaged));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(1));
    }

    [Test]
    public void AFileThatCannotBeReadIsKeptWhenNewToolsAreSaved()
    {
        const string damaged = "<Apps>" + Tool;
        File.WriteAllText(_path, damaged);
        ExternalToolsService service = Load(out _);
        service.ExternalTools.Add(new ExternalTool("new", "new.exe"));

        Saver(service).Save(service.ExternalTools);
        Saver(service).Save(service.ExternalTools);

        Assert.That(Load(out _).ExternalTools.Single().DisplayName, Is.EqualTo("new"));
        string kept = Directory.GetFiles(_directory).Single(file => file != _path);
        Assert.That(File.ReadAllText(kept), Is.EqualTo(damaged));
    }

    [Test]
    public void DeletingTheLastToolIsSaved()
    {
        File.WriteAllText(_path, "<Apps>" + Tool + "/></Apps>");
        ExternalToolsService service = Load(out _);
        service.ExternalTools.Clear();

        Saver(service).Save(service.ExternalTools);

        Assert.That(File.ReadAllText(_path), Does.Not.Contain("ping"));
    }

    // Text that XML cannot hold makes writing fail in the middle of the list.
    [Test]
    public void ASaveThatFailsHalfwayLeavesTheFileAsItWas()
    {
        const string content = "<Apps>" + Tool + "/></Apps>";
        File.WriteAllText(_path, content);
        ExternalToolsService service = Load(out _);

        Saver(service).Save([service.ExternalTools.Single(), new ExternalTool("bad\u0001name", "x.exe")]);

        Assert.That(File.ReadAllText(_path), Is.EqualTo(content));
        Assert.That(Directory.GetFiles(_directory), Has.Length.EqualTo(1));
    }

    private ExternalAppsSaver Saver(ExternalToolsService service) => new(_path, service);

    private ExternalToolsService Load(out MessageCollector messages)
    {
        ExternalToolsService service = new();
        messages = new MessageCollector();
        ExternalAppsLoader.Load(_path, service, messages);
        return service;
    }
}
