using System;
using System.IO;
using HuherkoRemote.Config.Connections;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Security;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

public class FormatCopyNoticeTests
{
    private const string File26 =
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
        "<mrng:Connections xmlns:mrng=\"http://mremoteng.org\" Name=\"Connections\" Export=\"false\" ConfVersion=\"2.6\">\r\n" +
        "  <Node Name=\"server\" Type=\"Connection\" Hostname=\"server.example\" />\r\n" +
        "</mrng:Connections>";

    private string _directory;
    private string _filePath;
    private string _copyPath;
    private string _pendingBefore;

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "huherko-format-notice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _filePath = Path.Combine(_directory, "confCons.xml");
        _copyPath = _filePath + ".v2.6.bak";
        _pendingBefore = OptionsBackupPage.Default.PendingFormatCopyNotice;
        OptionsBackupPage.Default.PendingFormatCopyNotice = "";
    }

    [TearDown]
    public void Teardown()
    {
        OptionsBackupPage.Default.PendingFormatCopyNotice = _pendingBefore;
        Directory.Delete(_directory, true);
    }

    [Test]
    public void TheCopyIsReportedOnceHoweverOftenTheFileIsSaved()
    {
        File.WriteAllText(_filePath, File26);

        Save(_filePath);
        Save(_filePath);
        string notice = FormatCopyNotice.Take();
        Save(_filePath);

        Assert.That(notice, Does.Contain(_copyPath));
        Assert.That(notice.IndexOf(_copyPath, StringComparison.Ordinal), Is.EqualTo(notice.LastIndexOf(_copyPath, StringComparison.Ordinal)));
        Assert.That(FormatCopyNotice.Take(), Is.Null);
    }

    [Test]
    public void ASaveWithoutACopyReportsNothing()
    {
        Save(_filePath);
        Save(_filePath);

        Assert.That(FormatCopyNotice.Take(), Is.Null);
    }

    [Test]
    public void FailedSavesReportNothingUntilOneSucceeds()
    {
        File.WriteAllText(_filePath, File26);

        // Others may read the file but not replace it.
        using (new FileStream(_filePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Catch(() => Save(_filePath));
            Assert.Catch(() => Save(_filePath));
        }

        Assert.That(File.Exists(_copyPath), Is.True);
        Assert.That(FormatCopyNotice.Take(), Is.Null);

        Save(_filePath);

        Assert.That(FormatCopyNotice.Take(), Does.Contain(_copyPath));
    }

    [Test]
    public void CopiesOfDifferentFilesAreReportedTogether()
    {
        string otherPath = Path.Combine(_directory, "other.xml");
        File.WriteAllText(_filePath, File26);
        File.WriteAllText(otherPath, File26);

        Save(_filePath);
        Save(otherPath);
        string notice = FormatCopyNotice.Take();

        Assert.That(notice, Does.Contain(_copyPath));
        Assert.That(notice, Does.Contain(otherPath + ".v2.6.bak"));
        Assert.That(FormatCopyNotice.Take(), Is.Null);
    }

    private static void Save(string filePath)
    {
        ConnectionTreeModel model = new();
        RootNodeInfo root = new(RootNodeType.Connection);
        root.AddChild(new ConnectionInfo { Name = "server", Hostname = "server.example" });
        model.AddRootNode(root);
        new XmlConnectionsSaver(filePath, new SaveFilter()).Save(model);
    }
}
