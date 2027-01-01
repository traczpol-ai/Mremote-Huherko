using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ExternalConnectors.AWS;
using ExternalConnectors.CPS;
using ExternalConnectors.VO;
using HuherkoRemote.App;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Csv.RemoteDesktopManager;
using HuherkoRemote.Config.Serializers.MiscSerializers;
using HuherkoRemote.Config.Settings;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Credential;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Tests.Config.Connections;
using HuherkoRemote.Tests.Config.Serializers.MiscSerializers;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tools;
using HuherkoRemote.Tools.Cmdline;
using HuherkoRemote.Tree;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Fuzzing;

/// <summary>
/// Damaged input for everything that reads a file or an answer from outside. A parser may refuse it with an
/// exception that says why. It must not fail in another way, hang, or return a part of the list without a word.
/// How to repeat a failure or run longer: see <see cref="Fuzz"/>.
/// </summary>
[NonParallelizable]
[Category("Fuzzing")]
public class ParserFuzzTests
{
    private static int Connections(ConnectionTreeModel model) => model.GetRecursiveChildList().Count(node => node is not ContainerInfo);

    #region Imports

    [Test]
    public void ExportedCsv()
    {
        string valid = new CsvConnectionsSerializerNativeFormat(new SaveFilter(), Substitute.For<ICredentialRepositoryList>())
            .Serialize(SyntheticConnections.BuildModel());

        Fuzz.Run("exported CSV", random => Damage.Text(random, valid), csv =>
        {
            ConnectionTreeModel model = new CsvConnectionsDeserializerNativeFormat().Deserialize(csv);

            int entries = Math.Max(0, SemicolonSeparatedValues.Parse(csv).Count - 1);
            Fuzz.Expect(model.GetRecursiveChildList().Count == entries, "Not every entry of the file is in the tree.");
        });
    }

    [Test]
    public void CsvFieldsSurviveQuoting()
    {
        Fuzz.Run("CSV quoting",
            random => Enumerable.Range(0, random.Next(2, 6)).Select(_ => random.Next(3) == 0 ? Damage.Value(random) : Damage.Noise(random, random.Next(30))).ToArray(),
            fields =>
            {
                string line = string.Join(';', fields.Select(SemicolonSeparatedValues.Quote)) + "\r\n";
                Fuzz.Expect(SemicolonSeparatedValues.Parse(line + line).All(read => read.SequenceEqual(fields)), "The fields are read differently than written.");
            });
    }

    [Test]
    public void RemoteDesktopManagerCsv()
    {
        const string valid =
            "Host,ConnectionType,Port,Name,Description,Group,CredentialUserName,CredentialDomain,CredentialPassword\r\n" +
            "a.example,RDP (Microsoft Remote Desktop),3389,one,\"x, \"\"y\"\"\r\nz\",Servers,jan,CORP,secret\r\n" +
            "b.example,SSH Shell,22,two,,A\\B\\C,jan,,secret\r\n" +
            "192.0.2.1,SSH Shell,,three,,,,,\r\n";

        Fuzz.Run("Remote Desktop Manager", random => Damage.Text(random, valid), csv =>
        {
            CsvConnectionsDeserializerRdmFormat deserializer = new();
            ConnectionTreeModel model = deserializer.Deserialize(csv);

            int entries = SemicolonSeparatedValues.Parse(csv, ',', out _).Count - 1;
            Fuzz.Expect(Connections(model) + deserializer.SkippedEntries.Count == entries, "An entry is neither imported nor reported.");
        });
    }

    [TestCase("test_puttyConnectionManager_database.dat")]
    public void PuttyConnectionManager(string file)
    {
        string valid = Fuzz.Resource(file);

        Fuzz.Run(file, random => Damage.Xml(random, valid),
                 xml => ExpectContent(new PuttyConnectionManagerDeserializer().Deserialize(xml)));
    }

    [TestCase("test_rdcman_v2_2_schema1.rdg")]
    [TestCase("test_rdcman_v2_7_schema3.rdg")]
    public void RemoteDesktopConnectionManager(string file)
    {
        string valid = Fuzz.Resource(file);

        Fuzz.Run(file, random => Damage.Xml(random, valid),
                 xml => ExpectContent(new RemoteDesktopConnectionManagerDeserializer().Deserialize(xml)), share: 0.3);
    }

    [Test]
    public void SecureCrt()
    {
        const string valid =
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <VanDyke version="3.0"><key name="Global"><string name="x">1</string></key><key name="Sessions">
              <key name="Default"><string name="Hostname"/></key>
              <key name="Folder"><key name="ssh"><string name="Hostname">a.example</string><string name="Protocol Name">SSH2</string>
                <dword name="[SSH2] Port">22</dword><string name="Username">jan</string><array name="Description"><string>one</string></array></key></key>
              <key name="raw"><string name="Hostname">b.example</string><string name="Protocol Name">RAW</string><dword name="Port">23</dword></key>
            </key></VanDyke>
            """;

        Fuzz.Run("SecureCRT", random => Damage.Xml(random, valid),
                 xml => ExpectContent(new SecureCRTFileDeserializer().Deserialize(xml)));
    }

    // The tree would be empty when the file is not what it should be.
    private static void ExpectContent(ConnectionTreeModel model) =>
        Fuzz.Expect(model.RootNodes.Single().Children.Count > 0, "The import is empty and does not say why.");

    [Test]
    public void RemoteDesktopFile()
    {
        string valid = Fuzz.Resource("test_remotedesktopconnection.rdp");

        Fuzz.Run("RDP file", random => Damage.Text(random, valid), rdp =>
            Fuzz.Expect(Connections(new RemoteDesktopConnectionDeserializer().Deserialize(rdp)) == 1, "An .rdp file is one connection."));
    }

    [Test]
    public void RoyalTs()
    {
        Fuzz.Run("Royal TS", random => Damage.Xml(random, RoyalTsDocumentDeserializerTests.Document),
                 xml => new RoyalTsDocumentDeserializer().Deserialize(xml));
    }

    [Test]
    public void RemoteDesktopManagerXml()
    {
        Fuzz.Run("Remote Desktop Manager XML", random => Damage.Xml(random, RemoteDesktopManagerDeserializerTests.Document),
                 xml => new RemoteDesktopManagerDeserializer().Deserialize(SecureXmlHelper.LoadXmlFromString(xml)));
    }

    [Test]
    public void RoyalTsWithAnyParents()
    {
        Fuzz.Run("Royal TS parents", random =>
        {
            int count = random.Next(1, 15);
            StringBuilder xml = new("<RTSZDocument>");
            for (int i = 0; i < count; i++)
            {
                string type = random.Next(2) == 0 ? "RoyalFolder" : "RoyalSSHConnection";
                string id = random.Next(6) switch { 0 => "", 1 => "<ID>0</ID>", _ => $"<ID>{i}</ID>" };
                xml.Append($"<{type}>{id}<ParentID>{random.Next(-1, count + 1)}</ParentID><Name>n{i}</Name><PositionNr>{random.Next(3)}</PositionNr></{type}>");
            }

            return xml.Append("</RTSZDocument>").ToString();
        }, xml =>
        {
            ConnectionTreeModel model = new RoyalTsDocumentDeserializer().Deserialize(xml);
            string[] expected = Regex.Matches(xml, "<Name>(n[0-9]+)</Name>").Select(match => match.Groups[1].Value).ToArray();
            Fuzz.Expect(model.GetRecursiveChildList().Select(node => node.Name).Order().SequenceEqual(expected.Order()), "Not every object is in the tree.");
        });
    }

    [Test]
    public void RoyalTsArchive()
    {
        using MemoryStream stream = new();
        using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (StreamWriter writer = new(archive.CreateEntry("Document.rtsz").Open()))
            writer.Write(RoyalTsDocumentDeserializerTests.Document);

        WithFile("rtsz", path => Fuzz.Run("Royal TS archive", random => Damage.Bytes(random, stream.ToArray()), bytes =>
        {
            File.WriteAllBytes(path, bytes);
            new RoyalTsDocumentDeserializer().Deserialize(RoyalTsImporter.ReadDocument(path));
            // Not supported: an archive that is encrypted or packed in another way.
        }, ex => Fuzz.IsRefusal(ex) || ex is NotSupportedException));
    }

    #endregion

    #region Typed by the user

    [Test]
    public void QuickConnect()
    {
        string[] parts = ["jan", "@", ":", "[", "]", "22", "srv.example", "2001:db8::1", "::", "%5", "65536", "-1", " ", "\\", "/", "FIRMA"];

        Fuzz.Run("quick connect",
            random => random.Next(5) == 0
                ? Damage.Text(random, "jan@firma.example@[2001:db8::1]:2222")
                : string.Concat(Enumerable.Range(0, random.Next(1, 9)).Select(_ => parts[random.Next(parts.Length)])),
            text =>
            {
                QuickConnectAddress address = QuickConnectAddress.Parse(text);
                Fuzz.Expect(!address.Host.Contains('@'), "A part of the user name became the host.");
                Fuzz.Expect(address.Username.Length == 0 || text.StartsWith(address.Username + "@", StringComparison.Ordinal), "The user name is changed.");
                Fuzz.Expect(address.Port is null or > 0 and <= 65535, "The port is not one.");
                Fuzz.Expect(QuickConnectAddress.Parse(QuickConnectAddress.Format(address.Host, address.Port)) == address with { Username = "" },
                            "The history entry leads to another address.");
            });
    }

    [Test]
    public void CommandLine()
    {
        string[] switches = ["/cons:", "/cons", "-c", "--cons=", "/norc", "/reset", "-", "--", "/", "/:", "=", ":", "C:\\x.xml", "\"", ""];

        Fuzz.Run("command line",
            random => Enumerable.Range(0, random.Next(0, 6))
                                .Select(_ => random.Next(3) == 0 ? Damage.Noise(random, random.Next(20)) : switches[random.Next(switches.Length)])
                                .Append("/path:").Append("P" + Damage.Noise(random, random.Next(40)).Replace("\"", "").Replace("'", "")).ToArray(),
            arguments =>
            {
                CmdArgumentsInterpreter read = new(["HuherkoRemote.exe", .. arguments]);
                Fuzz.Expect(!Runtime.MessageCollector.Messages.Any(), "The arguments could not be read.");
                Fuzz.Expect(read["path"] == arguments[^1] || arguments[..^2].Any(argument => argument.Contains("path")), "The path is changed.");
            });
    }

    #endregion

    #region Answers of servers

    [Test]
    public void VaultAnswers()
    {
        const string valid =
            """{ "initialized": true, "data": { "type": "kv", "username": "jan", "password": "x", "key": "1-2", "data": { "root": "p\u00e4ss" } } }""";

        Fuzz.Run("Vault", random => Answer(random, Damage.Text(random, valid)), answer =>
        {
            foreach (Func<VaultOpenbaoClient, Task> call in new Func<VaultOpenbaoClient, Task>[]
                     {
                         client => client.IsInitializedAsync(),
                         client => client.GetMountTypeAsync("secret"),
                         client => client.ReadKeyValueAsync("secret", "web", "root"),
                         client => client.GetLdapDynamicCredentialsAsync("ldap", "role"),
                         client => client.GetSshOtpAsync("ssh", "role", "192.0.2.1", "root")
                     })
            {
                using VaultOpenbaoClient client = new("https://vault.example.local", "made-up-token", new SameAnswer(answer));
                try
                {
                    call(client).GetAwaiter().GetResult();
                }
                catch (Exception ex) when (ex is VaultOpenbaoApiException or KeyNotFoundException or InvalidOperationException)
                {
                    // Names the missing or wrong field.
                }
            }
        });
    }

    [Test]
    public void Ec2Answers()
    {
        const string valid =
            """
            <DescribeInstancesResponse xmlns="http://ec2.amazonaws.com/doc/2016-11-15/"><requestId>r</requestId><reservationSet><item>
            <instancesSet><item><instanceId>i-1</instanceId><instanceState><code>16</code></instanceState><ipAddress>203.0.113.7</ipAddress>
            <tagSet><item><key>Name</key><value>web</value></item></tagSet></item></instancesSet></item></reservationSet>
            <nextToken>again</nextToken></DescribeInstancesResponse>
            """;

        Fuzz.Run("EC2", random => Answer(random, Damage.Xml(random, random.Next(2) == 0 ? valid : valid.Replace("<nextToken>again</nextToken>", ""))), answer =>
        {
            using Ec2Client client = new("AKIDEXAMPLE", "made-up-key", "eu-central-1", new SameAnswer(answer), delay: _ => Task.CompletedTask);
            client.DescribeInstancesAsync().GetAwaiter().GetResult();
        }, ex => ex is Ec2Exception);
    }

    [Test]
    public void PasswordstateAnswers()
    {
        const string valid = """[{ "UserName": "jan", "Password": "p\u00e4ss", "Domain": "CORP", "GenericField1": "", "GenericField3": null }]""";

        Fuzz.Run("Passwordstate", random => Damage.Text(random, valid), json =>
        {
            JsonObject secret = PasswordstateInterface.ReadFirstSecret(json);
            foreach (string field in new[] { "Domain", "UserName", "Password", "GenericField1", "GenericField3" })
                _ = secret?[field]?.ToString();
        }, ex => Fuzz.IsRefusal(ex) || ex is InvalidOperationException);
    }

    private static (string Body, HttpStatusCode Status) Answer(Random random, string body)
    {
        HttpStatusCode[] errors = [HttpStatusCode.BadRequest, HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.ServiceUnavailable];
        return (body, random.Next(4) == 0 ? errors[random.Next(errors.Length)] : HttpStatusCode.OK);
    }

    private sealed class SameAnswer((string Body, HttpStatusCode Status) answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(answer.Status) { Content = new StringContent(answer.Body, Encoding.UTF8) });
    }

    #endregion

    #region Files of the program

    [Test]
    public void ExternalTools()
    {
        const string valid =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <Apps><App DisplayName="ping" Category="Net" FileName="ping.exe" Arguments="-t %HOSTNAME%" WorkingDir="" WaitForExit="False"
                TryToIntegrate="True" RunElevated="False" ShowOnToolbar="True" /><App DisplayName="x" FileName="x.exe" Arguments="" /></Apps>
            """;

        WithFile("xml", path => Fuzz.Run("extApps.xml",
            random => random.Next(3) == 0 ? Damage.Bytes(random, Encoding.UTF8.GetBytes(valid)) : Encoding.UTF8.GetBytes(Damage.Xml(random, valid)),
            bytes =>
            {
                File.WriteAllBytes(path, bytes);
                ExternalToolsService service = new();
                MessageCollector messages = new();
                ExternalAppsLoader.Load(path, service, messages);

                if (service.UnreadableFile != null)
                {
                    Fuzz.Expect(service.ExternalTools.Count == 0, "A part of the tools is loaded from a file that cannot be read.");
                    Fuzz.Expect(messages.Messages.Any(message => message.Class == MessageClass.ErrorMsg && !message.OnlyLog), "The user is not told.");
                }
                else
                {
                    int tools = SecureXmlHelper.LoadXmlFromFile(path).DocumentElement!.ChildNodes.OfType<System.Xml.XmlElement>().Count();
                    Fuzz.Expect(service.ExternalTools.Count == tools, "Not every tool is loaded.");
                }
            }, _ => false));
    }

    private static void WithFile(string extension, Action<string> action)
    {
        string path = FileTestHelpers.NewTempFilePath("." + extension);
        try
        {
            action(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    #endregion
}
