using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tests.Config.Serializers.MiscSerializers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Import;

[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class RemoteDesktopManagerImporterTests
{
    private string _folder;
    private ContainerInfo _destination;

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory("huherko-rdm-").FullName;
        _destination = new ContainerInfo();
        Runtime.MessageCollector.ClearMessages();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    [TestCase("entries.rdm", false)]
    [TestCase("entries.xml", true)]
    public void AnExportIsImportedThroughTheMenuForFiles(string name, bool isUtf16)
    {
        string text = RemoteDesktopManagerDeserializerTests.Document;
        if (isUtf16) text = text.Replace("version=\"1.0\"", "version=\"1.0\" encoding=\"utf-16\"");
        string file = Write(name, text, isUtf16 ? Encoding.Unicode : Encoding.UTF8);

        HuherkoRemote.App.Import.HeadlessFileImport([file], _destination, Runtime.ConnectionsService);

        ContainerInfo imported = (ContainerInfo)_destination.Children.Single();
        Assert.That(imported.Name, Is.EqualTo("entries"));
        Assert.That(imported.GetRecursiveChildList().Count(), Is.EqualTo(7));
        string[] warnings = Warnings();
        Assert.That(warnings, Has.Some.Contains("shared login").And.Some.EqualTo(string.Format(Language.RdmImportPasswordsSkipped, 2)));
        Assert.That(warnings, Has.None.Contains("secret-user"));
    }

    [Test]
    public void TheOwnItemInTheMenuStillReadsCsv()
    {
        string file = Write("entries.csv", "Host,ConnectionType,Name,Group\r\na.example,SSH Shell,server,Folder", Encoding.UTF8);

        new RemoteDesktopManagerImporter().Import(file, _destination);

        Assert.That(_destination.GetRecursiveChildList().Select(node => node.Name), Is.EqualTo(new[] { "entries", "Folder", "server" }));
    }

    // A DTD could make the program read other files or fill the memory.
    [TestCase("<!DOCTYPE a [<!ENTITY b \"c\">]><ArrayOfConnection><Connection><Name>&b;</Name></Connection></ArrayOfConnection>")]
    [TestCase("not xml, but encrypted")]
    [TestCase("<ArrayOfConnection><Connection>")]
    public void AnythingElseIsRefusedAndNothingIsAdded(string content)
    {
        string file = Write("entries.rdm", content, Encoding.UTF8);

        Assert.That(() => new RemoteDesktopManagerImporter().Import(file, _destination), Throws.TypeOf<FileFormatException>());
        Assert.That(_destination.Children, Is.Empty);
    }

    [Test]
    public void AFileThatIsTooLargeIsRefused()
    {
        string file = Path.Combine(_folder, "entries.rdm");
        using (FileStream stream = File.Create(file)) stream.SetLength(RemoteDesktopManagerImporter.MaxFileBytes + 1);

        Assert.That(() => new RemoteDesktopManagerImporter().Import(file, _destination),
                    Throws.TypeOf<FileFormatException>().With.Message.EqualTo(string.Format(Language.RdmImportTooLarge, "entries.rdm", 100)));
    }

    private string Write(string name, string content, Encoding encoding)
    {
        string file = Path.Combine(_folder, name);
        File.WriteAllText(file, content, encoding);
        return file;
    }

    private static string[] Warnings() => Runtime.MessageCollector.Messages.Where(message => message.Class == MessageClass.WarningMsg).Select(message => message.Text).ToArray();
}
