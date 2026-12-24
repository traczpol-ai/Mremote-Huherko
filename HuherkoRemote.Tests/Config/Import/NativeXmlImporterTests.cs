using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.Tests.Properties;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Import;

[SupportedOSPlatform("windows")]
[NonParallelizable]
public class NativeXmlImporterTests
{
    private const string CorrectPassword = "Password";
    private const string WrongPassword = "notThePassword";

    private ContainerInfo _destination;
    private ContainerInfo _existing;
    private bool _wasLoaded;
    private int _messagesBefore;
    private int _prompts;

    [SetUp]
    public void Setup()
    {
        _destination = new ContainerInfo();
        _existing = new ContainerInfo();
        _destination.AddChild(_existing);
        _wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        Runtime.ConnectionsService.IsConnectionsFileLoaded = true;
        _messagesBefore = Runtime.MessageCollector.Messages.Count();
        _prompts = 0;
    }

    [TearDown]
    public void Teardown()
    {
        Runtime.ConnectionsService.IsConnectionsFileLoaded = _wasLoaded;
    }

    [Test]
    public void TheCorrectPasswordImportsAProtectedFile()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".xml"))
        {
            File.WriteAllText(file, Properties.Resources.confCons_v2_6_passwordis_Password);

            new NativeXmlImporter(Answers(CorrectPassword)).Import(file, _destination);

            Assert.That(_prompts, Is.EqualTo(1));
            Assert.That(_destination.Children, Has.Count.EqualTo(2));
            var imported = (ContainerInfo)_destination.Children[1];
            Assert.That(imported.Name, Is.EqualTo(Path.GetFileNameWithoutExtension(file)));
            Assert.That(imported.Children, Has.Count.EqualTo(3));
            Assert.That(imported.Children.Any(node => node.Name == "Folder1"), Is.True);
        }
    }

    [Test]
    public void AWrongPasswordImportsNothingAndSaysWhy()
    {
        AssertImportsNothing(Answers(WrongPassword, WrongPassword, WrongPassword));

        Assert.That(_prompts, Is.EqualTo(3));
        IMessage message = NewMessages().Single();
        Assert.That(message.Class, Is.EqualTo(MessageClass.ErrorMsg));
        Assert.That(message.Text, Does.Contain("password is not correct"));
        Assert.That(message.Text, Does.Not.Contain(WrongPassword));
    }

    // Whoever cancels knows why nothing was imported, so it is no error.
    [TestCase(new string[0], 1)]
    [TestCase(new[] { "" }, 1)]
    [TestCase(new[] { WrongPassword }, 2)]
    public void ACancelledPromptImportsNothingWithoutAnError(string[] answers, int expectedPrompts)
    {
        AssertImportsNothing(Answers(answers));

        Assert.That(_prompts, Is.EqualTo(expectedPrompts));
        IMessage message = NewMessages().Single();
        Assert.That(message.Class, Is.EqualTo(MessageClass.InformationMsg));
        Assert.That(message.Text, Does.Contain("cancelled"));
    }

    [Test]
    public void AMissingFileIsReportedAndNotCreated()
    {
        string file = FileTestHelpers.NewTempFilePath(".xml");
        try
        {
            new NativeXmlImporter().Import(file, _destination);

            Assert.That(File.Exists(file), Is.False);
            AssertDestinationUnchanged();
            Assert.That(NewMessages().Single().Text, Does.Contain("does not exist").And.Contain(file));
        }
        finally
        {
            FileTestHelpers.DeleteDirectory(Path.GetDirectoryName(file));
        }
    }

    [Test]
    public void AnEmptyFileIsReported()
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".xml"))
        {
            new NativeXmlImporter().Import(file, _destination);

            AssertDestinationUnchanged();
            Assert.That(NewMessages().Single().Text, Does.Contain("empty").And.Contain(file));
        }
    }

    private void AssertImportsNothing(Func<Optional<SecureString>> passwordPrompt)
    {
        using (FileTestHelpers.DisposableTempFile(out var file, ".xml"))
        {
            File.WriteAllText(file, Properties.Resources.confCons_v2_6_passwordis_Password);
            byte[] before = File.ReadAllBytes(file);

            new NativeXmlImporter(passwordPrompt).Import(file, _destination);

            AssertDestinationUnchanged();
            Assert.That(File.ReadAllBytes(file), Is.EqualTo(before));
        }
    }

    private void AssertDestinationUnchanged()
    {
        Assert.That(_destination.Children.Single(), Is.SameAs(_existing));
        Assert.That(Runtime.ConnectionsService.IsConnectionsFileLoaded, Is.True);
    }

    private IEnumerable<IMessage> NewMessages() => Runtime.MessageCollector.Messages.Skip(_messagesBefore);

    // Answers the prompts in turn; once out of answers, the prompt is cancelled.
    private Func<Optional<SecureString>> Answers(params string[] answers)
    {
        Queue<string> remaining = new(answers);
        return () =>
        {
            _prompts++;
            return remaining.Count > 0
                ? new Optional<SecureString>(remaining.Dequeue().ConvertToSecureString())
                : Optional<SecureString>.Empty;
        };
    }
}
