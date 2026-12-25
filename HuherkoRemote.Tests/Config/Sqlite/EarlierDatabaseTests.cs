using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text;
using System.Threading.Tasks;
using HuherkoRemote.Config.Settings;
using HuherkoRemote.Config.Settings.Store;
using HuherkoRemote.Config.Sqlite;
using HuherkoRemote.Config.UserProfiles;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tools;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Sqlite;

/// <summary>Databases as earlier versions left them (Resources\Sqlite\create.py), and damaged ones.</summary>
[SupportedOSPlatform("windows")]
public class EarlierDatabaseTests
{
    private const int CorruptError = 11;
    private const int NotADatabaseError = 26;

    private string _folder;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), $"huherko_earlier_{Guid.NewGuid()}");
        Directory.CreateDirectory(_folder);
    }

    // Also proves that every connection released its file.
    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    [Test]
    public async Task SettingsOpenWithTheChangesInTheWriteAheadLog()
    {
        string file = Extract("earlier.settings.db", "HuherkoRemote.settings.db");
        Extract("earlier.settings.db-wal", "HuherkoRemote.settings.db-wal");

        using (SqliteSettingsStore store = new(file))
        {
            store.Initialize();

            Assert.That(store.SchemaVersion, Is.EqualTo(1));
            Assert.That(store.GetAll("General"), Has.Count.EqualTo(4));
            Assert.That(store.Get<string>("General", "Language"), Is.EqualTo("Zażółć gęślą jaźń 🔑"));
            Assert.That(store.Get("General", "Empty", "default"), Is.Empty);
            Assert.That(store.Get("General", "Missing", "default"), Is.EqualTo("default"));
            Assert.That(store.Get<int>("General", "LastChange"), Is.EqualTo(42));
            Assert.That((await store.GetAllOptionsAsync()).Select(option => option.Key), Is.EquivalentTo(new[] { "Theme", "Timeout" }));

            store.Set("General", "LastChange", 43);
        }

        using OptionsStore options = new(file);
        options.Initialize();
        OptionInfo timeout = await options.GetOptionByKeyAsync("Timeout");
        Assert.That(timeout.Value, Is.EqualTo("20"));
        Assert.That(timeout.Description, Is.EqualTo("seconds"));
        Assert.That(timeout.Category, Is.Null);

        using SqliteSettingsStore reopened = new(file);
        reopened.Initialize();
        Assert.That(reopened.Get<int>("General", "LastChange"), Is.EqualTo(43));
        Assert.That(reopened.GetAll("General"), Has.Count.EqualTo(4));
    }

    [Test]
    public void ProfilesOpenWithTheirPasswords()
    {
        Extract("earlier.profiles.db", SqliteUserProfileStore.DatabaseFileName);

        using SqliteUserProfileStore store = new(_folder);

        Assert.That(store.GetUsers(), Has.Count.EqualTo(2));
        Assert.That(store.Authenticate("Admin", "synthetic admin".ConvertToSecureString()), Is.Not.Null);
        Assert.That(store.Authenticate("Admin", "synthetic user".ConvertToSecureString()), Is.Null);
        UserProfileSession user = store.Authenticate("Łukasz", "synthetic user".ConvertToSecureString());
        ConnectionProfile profile = store.GetProfiles(user).Single();
        Assert.That(profile.Name, Is.EqualTo("Serwery"));
        Assert.That(profile.DatabasePath, Is.EqualTo(@"C:\Synthetic\connections.profile.db"));
        Assert.That(profile.AccessLevel, Is.EqualTo(ProfileAccessLevel.Owner));
        Assert.That(profile.LoadOnStartup, Is.True);
    }

    [Test]
    public void ConnectionsOfAProfileAreDecrypted()
    {
        string file = Extract("earlier.connections.db", "connections.profile.db");

        using EncryptedSqliteConnectionProfileProvider provider = CreateProvider(file);

        Assert.That(provider.Load(), Is.EqualTo("ThisIsNotProtected"));
    }

    [Test]
    public void AFileThatIsNoDatabaseIsReportedAndStaysAsItIs()
    {
        byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("This is not a database. ", 500)));
        string settings = Path.Combine(_folder, "HuherkoRemote.settings.db");
        string profiles = Path.Combine(_folder, SqliteUserProfileStore.DatabaseFileName);
        string connections = Path.Combine(_folder, "connections.profile.db");
        foreach (string file in new[] { settings, profiles, connections }) File.WriteAllBytes(file, content);

        using (SqliteSettingsStore store = new(settings)) AssertError(NotADatabaseError, store.Initialize);
        using (OptionsStore store = new(settings)) AssertError(NotADatabaseError, store.Initialize);
        AssertError(NotADatabaseError, () => new SqliteUserProfileStore(_folder, "password".ConvertToSecureString()));
        AssertError(NotADatabaseError, () => CreateProvider(connections));

        foreach (string file in new[] { settings, profiles, connections }) Assert.That(File.ReadAllBytes(file), Is.EqualTo(content));
    }

    [Test]
    public void DamagedPagesAreReported()
    {
        string file = Extract("earlier.settings.db", "HuherkoRemote.settings.db");
        // The first page has the list of the tables, the others have their rows.
        using (FileStream stream = new(file, FileMode.Open))
        {
            stream.Position = 4096;
            stream.Write(Enumerable.Repeat((byte)0xFF, (int)stream.Length - 4096).ToArray());
        }

        using SqliteSettingsStore store = new(file);
        store.Initialize();

        AssertError(CorruptError, () => store.GetAll("General"));
        AssertError(CorruptError, () => store.Set("General", "LastChange", 1));
    }

    private static void AssertError(int code, Action action)
    {
        SqliteException error = Assert.Throws<SqliteException>(() => action());
        Assert.That(error.SqliteErrorCode, Is.EqualTo(code), error.Message);
    }

    private static EncryptedSqliteConnectionProfileProvider CreateProvider(string file) =>
        new(file, new AeadCryptographyProvider(), "mR3m".ConvertToSecureString(), ProfileAccessLevel.ReadOnly);

    private string Extract(string resource, string name)
    {
        string file = Path.Combine(_folder, name);
        using Stream source = typeof(EarlierDatabaseTests).Assembly.GetManifestResourceStream("Sqlite." + resource);
        using FileStream target = File.Create(file);
        source.CopyTo(target);
        return file;
    }
}
