using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Xml;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Messages;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tests.Config.Connections;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Fuzzing;

/// <summary>Damaged connections files of every format. See <see cref="ParserFuzzTests"/>.</summary>
[NonParallelizable]
[Category("Fuzzing")]
public class ConnectionsFileFuzzTests
{
    // Every version at which the loader starts to read something in another way.
    private static readonly string[] Versions =
    [
        "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1.0", "1.1", "1.2", "1.3", "1.4", "1.5", "1.6", "1.7", "1.8", "1.9",
        "2.0", "2.1", "2.2", "2.3", "2.4", "2.5", "2.6", "2.7", "2.8", "2.9"
    ];

    // A damaged file can ask for so many iterations that reading it takes minutes. The loader has a limit of its own for that.
    private const int MostIterations = 20_000;

    [TestCaseSource(nameof(Versions))]
    public void AnUndamagedFileOfEachVersionIsLoadedWhole(string version)
    {
        Runtime.MessageCollector.ClearMessages();

        Assert.That(Load(File(version), MostIterations), Is.Not.Null);
    }

    [Test]
    public void EarlierFormats()
    {
        Fuzz.Run("connections file", random => Damage.Xml(random, File(Versions[random.Next(Versions.Length)])),
                 xml => Load(xml, MostIterations));
    }

    [TestCase("confCons_v2_5_fullencryption.xml")]
    [TestCase("confCons_v2_6_fullencryption.xml")]
    public void FullyEncryptedFiles(string file)
    {
        string valid = Resource(file);

        Fuzz.Run(file, random => Damage.Text(random, valid), xml => Load(xml, MostIterations), share: 0.3);
    }

    [Test]
    public void Format30()
    {
        // The salt and the nonces are new in each run, so only the damage is the same, not every character.
        ConnectionTreeModel model = SyntheticConnections.BuildModel();
        using DerivedKeyCryptographyProvider provider = new(DerivedKeyCryptographyProvider.NewSalt());
        string valid = new XmlConnectionSerializerFactory().Build(provider, model, useFullEncryption: false)
                                                           .Serialize(model.RootNodes.OfType<RootNodeInfo>().First());

        // Deriving its key takes long on purpose.
        Fuzz.Run("connections file 3.0", random => Damage.Xml(random, valid), xml => Load(xml, DerivedKeyCryptographyProvider.MinimumIterations), share: 0.1);
    }

    private static ConnectionTreeModel Load(string xml, int mostIterations)
    {
        XmlElement root = RootOf(xml);
        if (root != null && AsksTheUserOrTakesLong(root, mostIterations)) return null;

        int questions = 0;
        ConnectionTreeModel model = new XmlConnectionsDeserializer(() =>
        {
            Optional<SecureString> answer = new();
            if (questions++ == 0) answer = "wrong".ConvertToSecureString();
            return answer;
        }).Deserialize(xml, true);
        if (model == null || root == null || root.GetAttribute("FullFileEncryption").Equals("true", StringComparison.OrdinalIgnoreCase)) return model;

        // An entry that is left out has to be reported: the next save writes the file without it.
        bool reported = Runtime.MessageCollector.Messages.Any(message => message.Class == MessageClass.WarningMsg && !message.OnlyLog);
        Fuzz.Expect(reported || model.GetRecursiveChildList().Count == CountEntries(root), "Not every entry of the file is in the tree.");
        return model;
    }

    // An unknown version opens a dialog, which nobody would close here.
    private static bool AsksTheUserOrTakesLong(XmlElement root, int mostIterations)
    {
        bool isNumber = double.TryParse(root.GetAttribute("ConfVersion").Replace(",", "."), NumberStyles.Float | NumberStyles.AllowThousands,
                                        CultureInfo.InvariantCulture, out double version);
        if (isNumber && !XmlConnectionsFileFormat30.IsSupportedVersion(version)) return true;
        return int.TryParse(root.GetAttribute("KdfIterations"), out int iterations) && iterations > mostIterations;
    }

    private static XmlElement RootOf(string xml)
    {
        try
        {
            return SecureXmlHelper.LoadXmlFromString(xml).DocumentElement;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static int CountEntries(XmlElement parent) =>
        parent.ChildNodes.OfType<XmlElement>().Where(element => element.Name != "PluginData").Sum(element => 1 + CountEntries(element));

    // The first entries of a real file, with another version number.
    private static string File(string version)
    {
        bool isLegacy = double.Parse(version, CultureInfo.InvariantCulture) < 2.6;
        XmlDocument document = SecureXmlHelper.LoadXmlFromString(Resource(isLegacy ? "confCons_v2_5.xml" : "confCons_v2_6.xml"));
        XmlElement root = document.DocumentElement!;
        root.SetAttribute("ConfVersion", version);
        while (root.ChildNodes.Count > 3) root.RemoveChild(root.LastChild!);
        return document.OuterXml;
    }

    private static string Resource(string name) =>
        System.IO.File.ReadAllText(Path.Combine(SyntheticConnections.Fixtures29Directory(), "..", name));
}
