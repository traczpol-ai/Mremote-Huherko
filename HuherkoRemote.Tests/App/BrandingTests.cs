using System.Drawing;
using System.IO;
using System.Reflection;
using HuherkoRemote.App.Info;
using HuherkoRemote.Resources.Language;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App;

public class BrandingTests
{
    private static readonly Assembly Application = typeof(GeneralAppInfo).Assembly;

    [Test]
    public void TheAssemblyHasTheNameThatIsShownToTheUser()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Application.GetCustomAttribute<AssemblyProductAttribute>()!.Product, Is.EqualTo(GeneralAppInfo.DisplayName));
            Assert.That(Application.GetCustomAttribute<AssemblyTitleAttribute>()!.Title, Is.EqualTo(GeneralAppInfo.DisplayName));
        });
    }

    [Test]
    public void TheOriginalAuthorsAreStillNamed()
    {
        Assert.Multiple(() =>
        {
            Assert.That(GeneralAppInfo.Copyright, Does.Contain("mRemoteNG Dev Team").And.Contain("Riley McArdle").And.Contain("Felix Deimel"));
            Assert.That(Language.AboutOrigin, Does.Contain("mRemoteNG"));
        });
    }

    [Test]
    public void TheProgramLeadsToItsOwnSourceCode()
    {
        Assert.That(GeneralAppInfo.SourceCommit, Does.Match("^[0-9a-f]{40}$"));
        Assert.That(GeneralAppInfo.UrlSource, Does.EndWith("/tree/" + GeneralAppInfo.SourceCommit));
    }

    // Plugins, scripts, satellite assemblies and user.config depend on it.
    [Test]
    public void TheAssemblyKeepsItsName() => Assert.That(Application.GetName().Name, Is.EqualTo("mRemoteNG"));

    [TestCase(GeneralAppInfo.DisplayName)]
    [TestCase("")]
    [TestCase(null)]
    public void TheDataStaysInTheFolderOfMRemoteNG(string productName) =>
        Assert.That(SettingsFileInfo.GetDataFolderName(productName), Is.EqualTo("mRemoteNG Connection Manager"));

    [Test]
    public void AnotherProgramGetsAFolderOfItsOwn() =>
        Assert.That(SettingsFileInfo.GetDataFolderName("Microsoft.TestHost"), Is.EqualTo("Microsoft.TestHost"));

    [Test]
    public void AdministratorPoliciesStayWhereTheyAre() =>
        Assert.That(WindowsRegistryInfo.RootKey, Is.EqualTo(@"SOFTWARE\mRemoteNG"));

    // Connections files name them. "mRemoteNG" is the default.
    private static readonly string[] ConnectionIcons =
    [
        "Admin", "Anti Virus", "Apple", "Backup", "Build Server", "Console", "Database", "Domain Controller", "ESX", "Fax",
        "File Server", "Finance", "Firewall", "Infrastructure", "Linux", "Log", "Mail Server", "mRemote", "mRemoteNG",
        "PowerShell", "Production", "PuTTY", "RaspberryPi", "Remote Desktop", "Router", "SharePoint", "SSH", "Staging",
        "Switch", "Tel", "Telnet", "Terminal Server", "Test Server", "Virtual Machine", "Web Server", "WiFi", "Windows",
        "Workstation", "WSL"
    ];

    [TestCaseSource(nameof(ConnectionIcons))]
    public void AnIconThatConnectionsFilesNameIsStillThere(string name)
    {
        string file = Path.Combine(Path.GetDirectoryName(Application.Location)!, "Icons", name + ".ico");

        using Icon icon = new(file, new Size(16, 16));

        Assert.That(icon.Size, Is.EqualTo(new Size(16, 16)));
    }
}
