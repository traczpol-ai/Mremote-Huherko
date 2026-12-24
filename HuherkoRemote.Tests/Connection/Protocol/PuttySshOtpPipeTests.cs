using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Messages;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol
{
    /// <summary>
    /// The pipe which hands the SSH one-time password to PuTTY's authentication plugin. The tests play the part of
    /// the plugin: "ping", then a request which names the user, host and port.
    /// </summary>
    [TestFixture]
    public class PuttySshOtpPipeTests
    {
        private const string Password = "synthetic-one-time-password";
        private const string Username = "user";
        private const string Hostname = "host.example.test";
        private const int Port = 22;
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);

        private string _pipeName;
        private CancellationTokenSource _connection;

        [SetUp]
        public void SetUp()
        {
            Runtime.MessageCollector.ClearMessages();
            _pipeName = PuttyBase.CreateSecretPipeName();
            _connection = new CancellationTokenSource();
        }

        [TearDown]
        public void TearDown()
        {
            _connection.Cancel();
            _connection.Dispose();
        }

        [Test]
        public async Task TheOneTimePasswordGoesToTheMatchingRequest()
        {
            Task serving = Serve(Long);

            using (Plugin plugin = new(_pipeName))
            {
                Assert.That(await plugin.Ask("ping"), Is.EqualTo("pong"));
                Assert.That(await plugin.Ask(Request(Username, Hostname, Port)), Is.EqualTo(Password));
            }

            await Ended(serving);
            Assert.That(Warnings(), Is.Empty);
        }

        // The wait used to end 10 seconds after the connection started.
        [Test]
        public async Task ARequestAfterMoreThanTenSecondsIsServed()
        {
            Task serving = Serve(PuttyBase.SshOtpPipeTimeout);

            using (Plugin plugin = new(_pipeName))
            {
                Assert.That(await plugin.Ask("ping"), Is.EqualTo("pong"));
                await Task.Delay(TimeSpan.FromSeconds(11));
                Assert.That(await plugin.Ask(Request(Username, Hostname, Port)), Is.EqualTo(Password));
            }

            await Ended(serving);
        }

        [TestCase("other", Hostname, Port)]
        [TestCase(Username, "other.example.test", Port)]
        [TestCase(Username, Hostname, 2222)]
        public async Task ARequestForAnotherUserHostOrPortGetsNothing(string username, string hostname, int port)
        {
            Task serving = Serve(Long);

            using (Plugin plugin = new(_pipeName))
            {
                Assert.That(await plugin.Ask("ping"), Is.EqualTo("pong"));
                Assert.That(await plugin.Ask(Request(username, hostname, port)), Is.Null);
            }

            await Ended(serving);
            Assert.That(Warnings(), Has.Length.EqualTo(1));
            Assert.That(Warnings()[0], Does.Not.Contain(Password));
        }

        [Test]
        public async Task NothingIsHandedOutWithoutPing()
        {
            Task serving = Serve(Long);

            using (Plugin plugin = new(_pipeName))
                Assert.That(await plugin.Ask(Request(Username, Hostname, Port)), Is.Null);

            await Ended(serving);
            Assert.That(Warnings(), Has.Length.EqualTo(1));
        }

        [Test]
        public async Task TheWaitEndsWithAWarningWhenThePluginDoesNotComeInTime()
        {
            Task serving = Serve(TimeSpan.FromMilliseconds(200));

            await Ended(serving);
            Assert.That(Warnings(), Has.Length.EqualTo(1));
            Assert.That(Warnings()[0], Does.Contain("one-time password").And.Not.Contain(Password));
        }

        [Test]
        public async Task TheEndOfTheConnectionEndsTheWaitForThePlugin()
        {
            Task serving = Serve(Long);

            _connection.Cancel();

            await Ended(serving);
            Assert.That(Warnings(), Is.Empty);
        }

        [Test]
        public async Task TheEndOfTheConnectionEndsTheWaitForTheRequest()
        {
            Task serving = Serve(Long);

            using (Plugin plugin = new(_pipeName))
            {
                Assert.That(await plugin.Ask("ping"), Is.EqualTo("pong"));
                _connection.Cancel();
                await Ended(serving);
            }

            Assert.That(Warnings(), Is.Empty);
        }

        [Test]
        public async Task APluginWhichEndsWithoutARequestIsNoWarning()
        {
            Task serving = Serve(Long);

            using (Plugin plugin = new(_pipeName))
                Assert.That(await plugin.Ask("ping"), Is.EqualTo("pong"));

            await Ended(serving);
            Assert.That(Warnings(), Is.Empty);
        }

        private Task Serve(TimeSpan timeout) =>
            PuttyBase.ServeSshOtpAsync(_pipeName, Password, Username, Hostname, Port, timeout, _connection.Token);

        private static async Task Ended(Task serving)
        {
            Assert.That(await Task.WhenAny(serving, Task.Delay(5000)), Is.SameAs(serving), "the pipe is still served");
            await serving;
        }

        private static string[] Warnings() =>
            Runtime.MessageCollector.Messages.Where(message => message.Class == MessageClass.WarningMsg &&
                                                               message.Text.StartsWith("SSH OTP", StringComparison.Ordinal))
                   .Select(message => message.Text)
                   .ToArray();

        private static string Request(string username, string hostname, int port) =>
            string.Join(":", new[] { username, hostname, port.ToString() }
                             .Select(part => Convert.ToBase64String(Utf8NoBom.GetBytes(part))));

        private sealed class Plugin : IDisposable
        {
            private readonly NamedPipeClientStream _client;
            private readonly StreamReader _reader;

            public Plugin(string pipeName)
            {
                _client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                _client.Connect(5000);
                _reader = new StreamReader(_client, Utf8NoBom, false, 1024, leaveOpen: true);
            }

            // Sends a line and returns the answer, or null when the pipe is closed instead.
            public async Task<string> Ask(string line)
            {
                byte[] bytes = Utf8NoBom.GetBytes(line + "\r\n");
                await _client.WriteAsync(bytes);
                Task<string> answer = _reader.ReadLineAsync();
                Assert.That(await Task.WhenAny(answer, Task.Delay(5000)), Is.SameAs(answer), "no answer");
                return await answer;
            }

            public void Dispose()
            {
                _reader.Dispose();
                _client.Dispose();
            }
        }
    }
}
