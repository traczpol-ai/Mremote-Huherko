using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>
/// Made-up connections for the connections file format tests: no real hosts, users or passwords.
/// The files in Resources/ConnectionsFile29 hold these, saved by mRemoteNG 1.78.2-dev as it was
/// before format 3.0, so this class uses nothing that version does not have.
/// </summary>
internal static class SyntheticConnections
{
    public const string FolderName = "synthetic-folder";
    public const string FirstName = "synthetic-first";
    public const string NestedName = "synthetic-nested";

    public const string MasterPassword = "Synthetic-29-Master!";
    public const string Latin1MasterPassword = "Synthétique-Pässwörd-29";
    public const string WrongPassword = "Synthetic-Wrong-Password";

    /// <summary>The secrets of the connections, none of which may show up in a log.</summary>
    public static IEnumerable<string> Secrets =>
        new[] { FolderName, FirstName, NestedName }.SelectMany(name => SecretsOf(name));

    /// <summary>The files saved by the earlier version: file name, master password (null for the default), full file encryption.</summary>
    public static IEnumerable<(string FileName, string MasterPassword, bool FullFileEncryption)> Fixtures29 =>
    [
        ("confCons_v2_9.xml", null, false),
        ("confCons_v2_9_password.xml", MasterPassword, false),
        ("confCons_v2_9_password_fullencryption.xml", MasterPassword, true),
        ("confCons_v2_9_latin1password.xml", Latin1MasterPassword, false)
    ];

    public static string Fixtures29Directory([CallerFilePath] string sourceFilePath = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sourceFilePath)!, "..", "..", "Resources", "ConnectionsFile29"));

    public static ConnectionTreeModel BuildModel(string masterPassword = null)
    {
        RootNodeInfo root = new(RootNodeType.Connection);
        if (masterPassword != null)
            root.PasswordString = masterPassword;

        ContainerInfo folder = new();
        Fill(folder, FolderName);
        ConnectionInfo first = new();
        Fill(first, FirstName);
        ConnectionInfo nested = new();
        Fill(nested, NestedName);

        root.AddChild(first);
        root.AddChild(folder);
        folder.AddChild(nested);

        ConnectionTreeModel model = new();
        model.AddRootNode(root);
        return model;
    }

    public static void AssertSameAsBuilt(ConnectionTreeModel model)
    {
        Assert.That(model, Is.Not.Null, "The file did not load.");
        List<ConnectionInfo> nodes = model.GetRecursiveChildList().ToList();
        Assert.That(nodes.Select(node => node.Name), Is.EquivalentTo(new[] { FolderName, FirstName, NestedName }));
        foreach (ConnectionInfo node in nodes)
        {
            string name = node.Name;
            Assert.Multiple(() =>
            {
                Assert.That(node.Hostname, Is.EqualTo(name + ".example.invalid"), name);
                Assert.That(node.Username, Is.EqualTo(name + "-user"), name);
                Assert.That(node.Domain, Is.EqualTo("EXAMPLE"), name);
                Assert.That(new[] { node.Password, node.VNCProxyPassword, node.RDGatewayPassword, node.RDGatewayAccessToken },
                            Is.EqualTo(SecretsOf(name)), name);
            });
        }
    }

    private static void Fill(ConnectionInfo connection, string name)
    {
        string[] secrets = SecretsOf(name);
        // New connections copy the application-wide default inheritance, which other tests leave
        // switched on. A password marked as inherited is not written to the file.
        connection.Inheritance.TurnOffInheritanceCompletely();
        connection.Name = name;
        connection.Hostname = name + ".example.invalid";
        connection.Username = name + "-user";
        connection.Domain = "EXAMPLE";
        connection.Password = secrets[0];
        connection.VNCProxyPassword = secrets[1];
        connection.RDGatewayPassword = secrets[2];
        connection.RDGatewayAccessToken = secrets[3];
    }

    // Beyond ASCII on purpose: Latin-1, Latin Extended, CJK and a character outside the BMP.
    private static string[] SecretsOf(string name) =>
    [
        name + "-password-éłą漢字\U0001F511",
        name + "-vnc-proxy-secret",
        name + "-gateway-secret",
        name + "-gateway-token"
    ];
}
