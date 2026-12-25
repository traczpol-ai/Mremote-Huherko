using System;
using System.IO;
using System.Linq;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Properties;
using HuherkoRemote.Tools.Cmdline;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Tools.Cmdline
{
    public class StartupArgumentsInterpreterTests
    {
        private string _originalConnectionFilePath;
        private string _originalBackupLocation;
        private bool _originalLoadConsFromCustomLocation;
        private bool _originalNoReconnect;
        private bool _originalNoReconnectToPreviousSessions;
        private string _testDirectory;

        [SetUp]
        public void SetUp()
        {
            _originalConnectionFilePath = OptionsConnectionsPage.Default.ConnectionFilePath;
            _originalBackupLocation = OptionsBackupPage.Default.BackupLocation;
            _originalLoadConsFromCustomLocation = OptionsBackupPage.Default.LoadConsFromCustomLocation;
            _originalNoReconnect = OptionsAdvancedPage.Default.NoReconnect;
            _originalNoReconnectToPreviousSessions = Runtime.NoReconnectToPreviousSessions;
            _testDirectory = Path.Combine(Path.GetTempPath(), $"Huherko Remote command line {Guid.NewGuid()}");
            Directory.CreateDirectory(_testDirectory);
        }

        [TearDown]
        public void TearDown()
        {
            OptionsConnectionsPage.Default.ConnectionFilePath = _originalConnectionFilePath;
            OptionsBackupPage.Default.BackupLocation = _originalBackupLocation;
            OptionsBackupPage.Default.LoadConsFromCustomLocation = _originalLoadConsFromCustomLocation;
            OptionsAdvancedPage.Default.NoReconnect = _originalNoReconnect;
            Runtime.NoReconnectToPreviousSessions = _originalNoReconnectToPreviousSessions;
            Directory.Delete(_testDirectory, true);
        }

        [Test]
        public void ParseArguments_CustomConnectionFile_OverridesPreviouslyConfiguredConnectionFile()
        {
            string customConnectionFile = Path.Combine(_testDirectory, "connections.xml");
            File.WriteAllText(customConnectionFile, string.Empty);
            OptionsConnectionsPage.Default.ConnectionFilePath = "previous-connections.xml";
            OptionsBackupPage.Default.BackupLocation = _testDirectory;

            StartupArgumentsInterpreter interpreter = new(new MessageCollector());
            interpreter.ParseArguments(new[] { "HuherkoRemote.exe", $"/c:\"{customConnectionFile}\"" });

            Assert.That(OptionsConnectionsPage.Default.ConnectionFilePath, Is.EqualTo(customConnectionFile));
            Assert.That(OptionsBackupPage.Default.BackupLocation, Is.EqualTo(_testDirectory), "The backup folder is another option.");
        }

        [TestCase("/cons:")]
        [TestCase("/cons")]
        [TestCase("/c:")]
        [TestCase("-c")]
        [TestCase("--cons=")]
        public void ParseArguments_SpaceBeforeThePath_OpensThatFile(string argument)
        {
            string customConnectionFile = Path.Combine(_testDirectory, "a=b connections.xml");
            File.WriteAllText(customConnectionFile, string.Empty);
            OptionsConnectionsPage.Default.ConnectionFilePath = "previous-connections.xml";

            StartupArgumentsInterpreter interpreter = new(new MessageCollector());
            interpreter.ParseArguments(new[] { @"C:\Program Files\HuherkoRemote.exe", argument, customConnectionFile, "/noreconnect" });

            Assert.That(OptionsConnectionsPage.Default.ConnectionFilePath, Is.EqualTo(customConnectionFile));
            Assert.That(Runtime.NoReconnectToPreviousSessions, Is.True);
        }

        [Test]
        public void ParseArguments_MissingConnectionFile_IsReported()
        {
            string missing = Path.Combine(_testDirectory, "missing.xml");
            OptionsConnectionsPage.Default.ConnectionFilePath = "previous-connections.xml";

            MessageCollector messages = new();
            new StartupArgumentsInterpreter(messages).ParseArguments(new[] { "HuherkoRemote.exe", "/cons:", missing });

            Assert.That(OptionsConnectionsPage.Default.ConnectionFilePath, Is.EqualTo("previous-connections.xml"));
            IMessage message = messages.Messages.Single(m => m.Class == MessageClass.WarningMsg);
            Assert.That(message.Text, Does.Contain(missing));
            Assert.That(message.OnlyLog, Is.False);
        }

        [Test]
        public void CmdArgumentsInterpreter_SwitchesWithoutValues_AreSet()
        {
            CmdArgumentsInterpreter arguments = new(new[] { "HuherkoRemote.exe", "/reset", "--rp", "-c:x:y", "/norc" });

            Assert.That(arguments["reset"], Is.EqualTo("true"));
            Assert.That(arguments["rp"], Is.EqualTo("true"));
            Assert.That(arguments["c"], Is.EqualTo("x:y"));
            Assert.That(arguments["norc"], Is.EqualTo("true"));
            Assert.That(arguments["resetpanels"], Is.Null);
        }

        [TestCase("/noreconnect")]
        [TestCase("/norc")]
        public void ParseArguments_NoReconnect_SkipsPreviousSessionsWithoutChangingTheSavedOption(string argument)
        {
            OptionsAdvancedPage.Default.NoReconnect = false;
            Runtime.NoReconnectToPreviousSessions = false;

            StartupArgumentsInterpreter interpreter = new(new MessageCollector());
            interpreter.ParseArguments(new[] { "HuherkoRemote.exe", argument });

            Assert.That(Runtime.NoReconnectToPreviousSessions, Is.True);
            // The saved option is the "reconnect automatically when disconnected" checkbox (#3178)
            Assert.That(OptionsAdvancedPage.Default.NoReconnect, Is.False);
        }

        [Test]
        public void CmdArgumentsInterpreter_QuotedUncPathWithSpaces_IsPreserved()
        {
            const string uncPath = @"\\fileserver\Shared Folder\confCons.xml";

            CmdArgumentsInterpreter arguments = new(new[] { "HuherkoRemote.exe", $"/c:\"{uncPath}\"" });

            Assert.That(arguments["c"], Is.EqualTo(uncPath));
        }
    }
}
