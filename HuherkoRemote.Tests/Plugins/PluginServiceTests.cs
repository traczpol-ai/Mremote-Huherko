#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Configuration;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Plugins;
using HuherkoRemote.Properties;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Plugins;

[TestFixture]
public class PluginServiceTests
{
    [SetUp]
    public void SetUp()
    {
        CompatibleToolWindowPlugin.InitializeCount = 0;
        IncompatibleToolWindowPlugin.InitializeCount = 0;
        CompatibleConnectionPlugin.InitializeCount = 0;
        CompatibleToolWindowPlugin.CreateCount = 0;
        Settings.Default.DisabledPlugins = string.Empty;
        Settings.Default.DisabledPluginFiles = string.Empty;
        Settings.Default.PluginFolderPath = string.Empty;
        Settings.Default.PluginPanelAssignments = string.Empty;
    }

    [Test]
    public void IsCompatible_ReturnsTrue_WhenHostVersionMeetsMinimum()
    {
        CompatibleToolWindowPlugin plugin = new();

        bool isCompatible = PluginCompatibility.IsCompatible(plugin, new Version(1, 0, 0));

        Assert.That(isCompatible, Is.True);
    }

    [Test]
    public void DiscoverPlugins_InitializesCompatiblePlugins()
    {
        PluginService service = new();
        IPluginContext context = Substitute.For<IPluginContext>();

        var plugins = service.DiscoverPlugins(Assembly.GetExecutingAssembly(), context, new Version(1, 0, 0));

        Assert.That(plugins.Any(plugin => plugin.Id == CompatibleToolWindowPlugin.PluginId), Is.True);
        Assert.That(CompatibleToolWindowPlugin.InitializeCount, Is.EqualTo(1));
    }

    [Test]
    public void DiscoverPlugins_SkipsIncompatiblePlugins()
    {
        PluginService service = new();
        IPluginContext context = Substitute.For<IPluginContext>();

        var plugins = service.DiscoverPlugins(Assembly.GetExecutingAssembly(), context, new Version(1, 0, 0));

        Assert.That(plugins.Any(plugin => plugin.Id == IncompatibleToolWindowPlugin.PluginId), Is.False);
        Assert.That(IncompatibleToolWindowPlugin.InitializeCount, Is.EqualTo(0));
    }

    [Test]
    public void DiscoverPlugins_ReturnsConnectionExtensionPlugins()
    {
        PluginService service = new();
        IPluginContext context = Substitute.For<IPluginContext>();

        var plugins = service.DiscoverPlugins(Assembly.GetExecutingAssembly(), context, new Version(1, 0, 0)).ToArray();

        Assert.That(plugins.OfType<IConnectionPropertyProviderPlugin>().Any(plugin => plugin.Id == CompatibleConnectionPlugin.PluginId), Is.True);
        Assert.That(plugins.OfType<IConnectionAddressResolverPlugin>().Any(plugin => plugin.Id == CompatibleConnectionPlugin.PluginId), Is.True);
        Assert.That(plugins.OfType<ITreeContextActionPlugin>().Any(plugin => plugin.Id == CompatibleConnectionPlugin.PluginId), Is.True);
        Assert.That(CompatibleConnectionPlugin.InitializeCount, Is.EqualTo(1));
    }

    private static readonly string[] ThisFile = [Assembly.GetExecutingAssembly().Location];

    [Test]
    public void AFileWithNothingButDisabledPluginsIsNotUsedAgain()
    {
        PluginService first = new();
        first.LoadPlugins(ThisFile);
        string[] all = first.Plugins.Select(plugin => plugin.Id).ToArray();
        Assert.That(all, Does.Contain(CompatibleToolWindowPlugin.PluginId));
        Settings.Default.DisabledPlugins = string.Join(";", all);
        CompatibleToolWindowPlugin.CreateCount = CompatibleToolWindowPlugin.InitializeCount = 0;

        // The options of an earlier version do not know the file yet.
        PluginService learning = new();
        learning.LoadPlugins(ThisFile);
        Assert.That(learning.Plugins, Is.Empty);
        Assert.That(CompatibleToolWindowPlugin.InitializeCount, Is.Zero);
        Assert.That(CompatibleToolWindowPlugin.CreateCount, Is.EqualTo(1));

        PluginService next = new();
        next.LoadPlugins(ThisFile);
        Assert.That(next.Plugins, Is.Empty);
        Assert.That(CompatibleToolWindowPlugin.CreateCount, Is.EqualTo(1));
        // The options still show the plugins, so that they can be enabled again.
        Assert.That(next.GetPluginCatalog().Select(entry => entry.PluginId), Is.EquivalentTo(all));
        Assert.That(next.GetPluginCatalog().Select(entry => entry.IsEnabled), Has.None.True);
        Assert.That(next.GetPluginCatalog().Single(entry => entry.PluginId == CompatibleToolWindowPlugin.PluginId).Version, Is.EqualTo("1.0.0"));

        Settings.Default.DisabledPlugins = "";
        next.LoadPlugins(ThisFile);
        Assert.That(next.Plugins.Select(plugin => plugin.Id), Is.EquivalentTo(all));
        Assert.That(Settings.Default.DisabledPluginFiles, Is.Empty);
    }

    [Test]
    public void ADisabledFileIsNotEvenOpened()
    {
        string file = Path.Combine(Path.GetTempPath(), $"huherko-{Guid.NewGuid():N}.dll");
        Settings.Default.DisabledPlugins = "Tests.Broken";
        Settings.Default.DisabledPluginFiles = $$"""{"{{Path.GetFileName(file)}}":[{"PluginId":"Tests.Broken","DisplayName":"Tests.Broken","Version":"2.0","IsEnabled":false}]}""";
        int before = Runtime.MessageCollector.Messages.Count();

        // The file does not exist, so opening it would be an error.
        PluginService service = new();
        service.LoadPlugins([file]);

        Assert.That(Runtime.MessageCollector.Messages.Skip(before).Select(message => message.Class), Is.All.EqualTo(MessageClass.InformationMsg));
        Assert.That(service.GetPluginCatalog(), Is.EqualTo(new[] { new PluginCatalogEntry("Tests.Broken", "Tests.Broken", "2.0", false) }));
    }

    [Test]
    public void ADisabledPluginBesideAnEnabledOneIsNotInitialized()
    {
        Settings.Default.DisabledPlugins = CompatibleToolWindowPlugin.PluginId;
        PluginService service = new();

        service.LoadPlugins(ThisFile);

        Assert.That(service.Plugins.Select(plugin => plugin.Id), Does.Contain(CompatibleConnectionPlugin.PluginId).And.Not.Contain(CompatibleToolWindowPlugin.PluginId));
        Assert.That(CompatibleToolWindowPlugin.InitializeCount, Is.Zero);
        Assert.That(service.GetPluginCatalog().Single(entry => entry.PluginId == CompatibleToolWindowPlugin.PluginId).IsEnabled, Is.False);
        Assert.That(Settings.Default.DisabledPluginFiles, Is.Empty);
    }

    [Test]
    public void AnUnreadableListOfDisabledFilesIsIgnored()
    {
        Settings.Default.DisabledPluginFiles = "not json";
        PluginService service = new();

        service.LoadPlugins(ThisFile);

        Assert.That(service.Plugins, Is.Not.Empty);
    }

    [Test]
    public void DisabledPlugins_SettingRoundTripsThroughGeneratedSettings()
    {
        string disabledPlugins = $" {CompatibleToolWindowPlugin.PluginId} ; {CompatibleConnectionPlugin.PluginId} ";

        Settings.Default.DisabledPlugins = disabledPlugins;

        Assert.That(Settings.Default.DisabledPlugins, Is.EqualTo(disabledPlugins));
    }

    [Test]
    public void DisabledPlugins_SettingCanBeParsedIntoIndividualPluginIds()
    {
        Settings.Default.DisabledPlugins = $" {CompatibleToolWindowPlugin.PluginId} ; ; {CompatibleConnectionPlugin.PluginId} ";

        string[] disabledPluginIds = Settings.Default.DisabledPlugins
            .Split([';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        Assert.That(disabledPluginIds, Is.EqualTo(new[]
        {
            CompatibleToolWindowPlugin.PluginId,
            CompatibleConnectionPlugin.PluginId,
        }));
    }

    [Test]
    public void PluginFolderPath_SettingRoundTripsThroughGeneratedSettings()
    {
        const string pluginFolderPath = @"\\server\shared\HuherkoRemote\Plugins";

        Settings.Default.PluginFolderPath = pluginFolderPath;

        Assert.That(Settings.Default.PluginFolderPath, Is.EqualTo(pluginFolderPath));
    }

    [Test]
    public void GetPluginDirectory_ReturnsConfiguredFolderWhenSet()
    {
        PluginService service = new();
        const string pluginFolderPath = @"\\server\shared\HuherkoRemote\Plugins";
        Settings.Default.PluginFolderPath = pluginFolderPath;

        string pluginDirectory = service.GetPluginDirectory();

        Assert.That(pluginDirectory, Is.EqualTo(pluginFolderPath));
    }

    [Test]
    public void GetPluginDirectory_FallsBackToApplicationPluginsFolderWhenUnset()
    {
        PluginService service = new();
        Settings.Default.PluginFolderPath = "   ";

        string pluginDirectory = service.GetPluginDirectory();

        Assert.That(pluginDirectory, Is.EqualTo(service.GetDefaultPluginDirectory()));
        Assert.That(Settings.Default.PluginFolderPath, Is.EqualTo(service.GetDefaultPluginDirectory()));
    }

    [Test]
    public void GetPluginDirectories_PopulatesDefaultFolderIntoSettingsWhenUnset()
    {
        PluginService service = new();
        Settings.Default.PluginFolderPath = string.Empty;

        string[] pluginDirectories = service.GetPluginDirectories().ToArray();

        Assert.That(pluginDirectories, Does.Contain(service.GetDefaultPluginDirectory()));
        Assert.That(Settings.Default.PluginFolderPath, Is.EqualTo(service.GetDefaultPluginDirectory()));
    }

    [Test]
    public void GetDefaultPluginDirectory_ReturnsApplicationPluginsFolder()
    {
        PluginService service = new();

        string pluginDirectory = service.GetDefaultPluginDirectory();

        Assert.That(pluginDirectory, Is.EqualTo(System.IO.Path.Combine(AppContext.BaseDirectory, "Plugins")));
    }

    [Test]
    public void GetPluginDirectories_SupportsMultipleConfiguredFolders()
    {
        PluginService service = new();
        string[] expected = ["C:\\FolderA", "D:\\FolderB"];
        Settings.Default.PluginFolderPath = string.Join(";", expected);

        string[] actual = service.GetPluginDirectories().ToArray();

        Assert.That(actual, Is.EqualTo(expected.Select(path => System.IO.Path.GetFullPath(path)).ToArray()));
    }

    [Test]
    public void GetPluginFiles_PrefersTheApplicationFolderAndStillUsesTheConfiguredOne()
    {
        PluginService service = new();
        string bundledDirectory = service.GetDefaultPluginDirectory();
        string ownDirectory = Directory.CreateTempSubdirectory("huherko-plugins-").FullName;
        string bundled = Path.Combine(bundledDirectory, "tests.Bundled.dll");
        string ownCopy = Path.Combine(ownDirectory, "Tests.bundled.dll");
        string own = Path.Combine(ownDirectory, "tests.Own.dll");
        bool existed = Directory.Exists(bundledDirectory);
        try
        {
            Directory.CreateDirectory(bundledDirectory);
            foreach (string file in new[] { bundled, ownCopy, own })
                File.WriteAllText(file, string.Empty);
            Settings.Default.PluginFolderPath = ownDirectory;

            string[] files = service.GetPluginFiles().ToArray();

            Assert.That(files, Does.Contain(bundled));
            Assert.That(files, Does.Contain(own));
            Assert.That(files, Does.Not.Contain(ownCopy));
        }
        finally
        {
            File.Delete(bundled);
            if (!existed) Directory.Delete(bundledDirectory);
            Directory.Delete(ownDirectory, true);
        }
    }

    [Test]
    public void GetPluginTargetPanel_UsesConfiguredOverrideWhenPresent()
    {
        PluginService service = new();
        Settings.Default.PluginPanelAssignments = $"{CompatibleToolWindowPlugin.PluginId}=CustomPanel";

        string panelName = service.GetPluginTargetPanel(CompatibleToolWindowPlugin.PluginId, "General");

        Assert.That(panelName, Is.EqualTo("CustomPanel"));
    }

    [Test]
    public void GetPluginTargetPanel_FallsBackToGeneralWhenNoOverrideExists()
    {
        PluginService service = new();

        string panelName = service.GetPluginTargetPanel(CompatibleToolWindowPlugin.PluginId, "General");

        Assert.That(panelName, Is.EqualTo("General"));
    }

    [Test]
    public void ToolWindowRegistration_DefaultPanelNameFallsBackToGeneral()
    {
        ToolWindowRegistration registration = new() { MenuText = "Example", WindowTitle = "Example" };

        Assert.That(registration.PanelName, Is.Null);
        Assert.That(string.IsNullOrWhiteSpace(registration.PanelName), Is.True);
    }

    [Test]
    public void ToolWindowRegistration_CanOverrideTargetPanelName()
    {
        ToolWindowRegistration registration = new() { MenuText = "Example", WindowTitle = "Example", PanelName = "CustomPanel" };

        Assert.That(registration.PanelName, Is.EqualTo("CustomPanel"));
    }

    [Test]
    public void GetPluginDirectory_TreatsConfiguredDefaultFolderAsCustomPathValueButReturnsSameDirectory()
    {
        PluginService service = new();
        string defaultPluginDirectory = service.GetDefaultPluginDirectory();
        Settings.Default.PluginFolderPath = defaultPluginDirectory;

        string pluginDirectory = service.GetPluginDirectory();

        Assert.That(pluginDirectory, Is.EqualTo(defaultPluginDirectory));
    }

    [TestCase(CompatibleToolWindowPlugin.PluginId, true)]
    [TestCase("tests.COMPATIBLE", true)]
    [TestCase("Tests.Missing", false)]
    // Loaded, but it has no window to show.
    [TestCase(CompatibleConnectionPlugin.PluginId, false)]
    public void IsToolWindowAvailable_IsTrueOnlyForALoadedPluginWithAToolWindow(string pluginId, bool expected)
    {
        PluginService service = new([new CompatibleToolWindowPlugin(), new CompatibleConnectionPlugin()]);

        Assert.That(service.IsToolWindowAvailable(pluginId), Is.EqualTo(expected));
    }

    [Test]
    public void ShowToolWindow_TellsTheUserThatThePluginIsNotAvailable()
    {
        PluginService service = new();
        int before = Runtime.MessageCollector.Messages.Count();

        service.ShowToolWindow("Tests.Missing");

        IMessage message = Runtime.MessageCollector.Messages.Skip(before).Single();
        Assert.That(message.Class, Is.EqualTo(MessageClass.WarningMsg));
        Assert.That(message.Text, Does.Contain("Tests.Missing"));
        Assert.That(message.OnlyLog, Is.False);
    }

    public sealed class CompatibleToolWindowPlugin : IToolWindowPlugin
    {
        public const string PluginId = "Tests.Compatible";
        public static int InitializeCount { get; set; }
        public static int CreateCount { get; set; }

        public CompatibleToolWindowPlugin() => CreateCount++;

        public string Id => PluginId;
        public string DisplayName => "Compatible";
        public Version Version { get; } = new(1, 0, 0);
        public Version MinimumHostVersion { get; } = new(1, 0, 0);
        public ToolWindowRegistration ToolWindow { get; } = new() { MenuText = "Compatible", WindowTitle = "Compatible" };

        public void Initialize(IPluginContext context)
        {
            InitializeCount++;
        }

        public Control CreateControl()
        {
            return new Control();
        }

        public void OnBeforeShow(IPluginConnection? connection)
        {
        }
    }

    public sealed class IncompatibleToolWindowPlugin : IToolWindowPlugin
    {
        public const string PluginId = "Tests.Incompatible";
        public static int InitializeCount { get; set; }

        public string Id => PluginId;
        public string DisplayName => "Incompatible";
        public Version Version { get; } = new(1, 0, 0);
        public Version MinimumHostVersion { get; } = new(99, 0, 0);
        public ToolWindowRegistration ToolWindow { get; } = new() { MenuText = "Incompatible", WindowTitle = "Incompatible" };

        public void Initialize(IPluginContext context)
        {
            InitializeCount++;
        }

        public Control CreateControl()
        {
            return new Control();
        }

        public void OnBeforeShow(IPluginConnection? connection)
        {
        }
    }

    public sealed class CompatibleConnectionPlugin : IConnectionPropertyProviderPlugin, IConnectionAddressResolverPlugin, ITreeContextActionPlugin
    {
        public const string PluginId = "Tests.Connection";
        public static int InitializeCount { get; set; }

        public string Id => PluginId;
        public string DisplayName => "Connection";
        public Version Version { get; } = new(1, 0, 0);
        public Version MinimumHostVersion { get; } = new(1, 0, 0);
        public IReadOnlyCollection<ConnectionPropertyDefinition> ConnectionProperties => [new ConnectionPropertyDefinition
        {
            Key = "Tests.Connection.Enabled",
            Category = "Tests",
            DisplayName = "Enabled",
            PropertyType = PluginPropertyType.Boolean,
        }];

        public TreeContextMenuAction TreeContextMenuAction { get; } = new()
        {
            MenuText = "Run test action",
            SortOrder = 100,
        };

        public void Initialize(IPluginContext context)
        {
            InitializeCount++;
        }

        public bool CanResolve(IPluginConnection connection)
        {
            return true;
        }

        public Task ResolveAsync(IPluginConnection connection, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public bool CanExecute(IPluginConnection connection)
        {
            return true;
        }

        public void Execute(IPluginConnection connection)
        {
        }
    }
}
