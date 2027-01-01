using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.Loader;
using HuherkoRemote.App;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.PluginContracts;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Panels;
using HuherkoRemote.UI.Window;
using WeifenLuo.WinFormsUI.Docking;

namespace HuherkoRemote.Plugins;

public sealed class PluginService
{
    private readonly Dictionary<string, PluginToolWindow> _openWindows = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<IPlugin> _plugins = [];
    private List<PluginCatalogEntry>? _catalog;

    public PluginService()
    {
    }

    /// <summary>Starts with these plugins loaded, for tests.</summary>
    internal PluginService(IEnumerable<IPlugin> plugins)
    {
        _plugins.AddRange(plugins);
    }

    public IReadOnlyCollection<IPlugin> Plugins => _plugins.AsReadOnly();

    public string GetPluginDirectory()
    {
        return GetPluginDirectories().FirstOrDefault() ?? GetDefaultPluginDirectory();
    }

    public IReadOnlyCollection<string> GetPluginDirectories()
    {
        string configuredDirectories = Properties.Settings.Default.PluginFolderPath ?? string.Empty;
        List<string> directories = [];

        if (string.IsNullOrWhiteSpace(configuredDirectories))
        {
            string defaultPluginDirectory = GetDefaultPluginDirectory();
            Properties.Settings.Default.PluginFolderPath = defaultPluginDirectory;
            try
            {
                Properties.Settings.Default.Save();
            }
            catch
            {
                // Some environments disallow writing user settings; the in-memory default is still valid.
            }

            configuredDirectories = defaultPluginDirectory;
        }

        if (!string.IsNullOrWhiteSpace(configuredDirectories))
        {
            directories.AddRange(configuredDirectories
                .Split([';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(directory => directory.Trim())
                .Where(directory => !string.IsNullOrWhiteSpace(directory))
                .Select(directory => Path.GetFullPath(directory))
                .Distinct(StringComparer.OrdinalIgnoreCase));
        }

        if (directories.Count == 0)
        {
            directories.Add(GetDefaultPluginDirectory());
        }

        return directories.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public string GetDefaultPluginDirectory()
    {
        return Path.Combine(AppContext.BaseDirectory, "Plugins");
    }

    public void ReloadPlugins()
    {
        LoadPlugins();
    }

    /// <summary>
    /// The plugins found when the plugins were loaded last, including the disabled ones.
    /// </summary>
    public IReadOnlyCollection<PluginCatalogEntry> GetPluginCatalog()
    {
        IEnumerable<PluginCatalogEntry> entries = _catalog ?? Scan(GetPluginFiles(), CreatePluginContext()).Catalog;
        return entries
            .GroupBy(entry => entry.PluginId, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public void LoadPlugins() => LoadPlugins(GetPluginFiles());

    internal void LoadPlugins(IEnumerable<string> pluginFiles)
    {
        (List<IPlugin> plugins, _catalog) = Scan(pluginFiles, CreatePluginContext());
        _plugins.Clear();
        _plugins.AddRange(plugins);
        _plugins.Sort(ComparePlugins);
    }

    private static PluginContext CreatePluginContext() =>
        new(new PluginConnectionImportService(), new PluginMessageWriter(), new PluginResources());

    /// <summary>
    /// Loads the plugins that are not disabled. Loading a file and creating a plugin already runs its code, so a file whose
    /// plugins are all disabled is only loaded once, to learn what is in it, and left alone from then on.
    /// </summary>
    private (List<IPlugin> Plugins, List<PluginCatalogEntry> Catalog) Scan(IEnumerable<string> pluginFiles, IPluginContext pluginContext)
    {
        List<IPlugin> plugins = [];
        List<PluginCatalogEntry> catalog = [];
        HashSet<string> disabledPluginIds = GetDisabledPluginIds();
        Dictionary<string, List<PluginCatalogEntry>> disabledFiles = DisabledPluginFiles.Read();
        foreach (string file in disabledFiles.Keys.Where(file => disabledFiles[file].Any(entry => !disabledPluginIds.Contains(entry.PluginId))).ToArray())
            disabledFiles.Remove(file);
        Version hostVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);

        foreach (string pluginPath in pluginFiles)
        {
            string fileName = Path.GetFileName(pluginPath);
            if (disabledFiles.TryGetValue(fileName, out List<PluginCatalogEntry>? disabledEntries))
            {
                catalog.AddRange(disabledEntries);
                App.Runtime.MessageCollector.AddMessage(Messages.MessageClass.InformationMsg, $"Not loading '{pluginPath}', because its plugins are disabled.", true);
                continue;
            }

            try
            {
                Assembly assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(pluginPath);
                List<PluginCatalogEntry> disabledHere = [];
                IReadOnlyCollection<IPlugin> found = DiscoverPlugins(assembly, pluginContext, hostVersion, disabledPluginIds, disabledHere);
                catalog.AddRange(disabledHere);
                if (found.Count == 0 && disabledHere.Count > 0)
                    disabledFiles[fileName] = disabledHere;

                foreach (IPlugin plugin in found)
                {
                    if (plugins.Any(existingPlugin => string.Equals(existingPlugin.Id, plugin.Id, StringComparison.OrdinalIgnoreCase)))
                    {
                        App.Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg, $"Skipping duplicate plugin '{plugin.Id}'.", true);
                        continue;
                    }

                    plugins.Add(plugin);
                    catalog.Add(CreateEntry(plugin, isEnabled: true));
                    App.Runtime.MessageCollector.AddMessage(Messages.MessageClass.InformationMsg, $"Loaded plugin '{plugin.Id}' {plugin.Version} from '{pluginPath}'.", true);
                }
            }
            catch (Exception ex)
            {
                App.Runtime.MessageCollector.AddExceptionMessage($"Failed to load plugin assembly '{pluginPath}'.", ex);
            }
        }

        DisabledPluginFiles.Write(disabledFiles);
        return (plugins, catalog);
    }

    private static PluginCatalogEntry CreateEntry(IPlugin plugin, bool isEnabled) =>
        new(plugin.Id, plugin.Id, plugin.Version?.ToString() ?? string.Empty, isEnabled);

    public IReadOnlyCollection<IPlugin> DiscoverPlugins(Assembly assembly, IPluginContext pluginContext, Version hostVersion) =>
        DiscoverPlugins(assembly, pluginContext, hostVersion, [], []);

    /// <param name="disabledFound">Gets the disabled plugins, which are not initialized.</param>
    private static IReadOnlyCollection<IPlugin> DiscoverPlugins(Assembly assembly, IPluginContext pluginContext, Version hostVersion,
                                                                HashSet<string> disabledPluginIds, List<PluginCatalogEntry> disabledFound)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(pluginContext);
        ArgumentNullException.ThrowIfNull(hostVersion);

        List<IPlugin> plugins = [];
        IEnumerable<Type> candidateTypes = GetLoadableTypes(assembly);
        foreach (Type type in candidateTypes)
        {
            if (type.IsAbstract || !typeof(IPlugin).IsAssignableFrom(type))
            {
                continue;
            }

            try
            {
                if (Activator.CreateInstance(type) is not IPlugin plugin)
                {
                    continue;
                }

                if (!PluginCompatibility.IsCompatible(plugin, hostVersion))
                {
                    App.Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg, $"Skipping plugin '{plugin.Id}' because it requires host version {plugin.MinimumHostVersion} or newer.", true);
                    continue;
                }

                if (disabledPluginIds.Contains(plugin.Id))
                {
                    disabledFound.Add(CreateEntry(plugin, isEnabled: false));
                    continue;
                }

                plugin.Initialize(pluginContext);
                plugins.Add(plugin);
            }
            catch (Exception ex)
            {
                App.Runtime.MessageCollector.AddExceptionMessage($"Failed to initialize plugin type '{type.FullName}'.", ex);
            }
        }

        return plugins;
    }

    /// <summary>
    /// The DLLs to look for plugins in. The Plugins folder of the application comes first and is always
    /// used, because it holds the plugins that belong to this version. A file with the same name in another
    /// folder is an older or a second copy of the same plugin, which cannot be loaded beside it.
    /// </summary>
    internal IReadOnlyCollection<string> GetPluginFiles()
    {
        Dictionary<string, string> files = new(StringComparer.OrdinalIgnoreCase);
        List<string> directories = [GetDefaultPluginDirectory(), .. GetPluginDirectories(), AppContext.BaseDirectory];

        foreach (string directory in directories.Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(directory))
            {
                App.Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg, $"Plugin scan directory not found: '{directory}'.", true);
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly))
            {
                if (!files.TryAdd(Path.GetFileName(file), file))
                {
                    App.Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg, $"Skipping '{file}', because '{files[Path.GetFileName(file)]}' is used.", true);
                }
            }
        }

        return files.Values;
    }

    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(type => type is not null).Cast<Type>();
        }
    }

    public IEnumerable<IToolWindowPlugin> GetToolsMenuPlugins()
    {
        return _plugins.OfType<IToolWindowPlugin>().Where(plugin => plugin.ToolWindow.ShowInToolsMenu);
    }

    public IEnumerable<IToolWindowPlugin> GetContextMenuPlugins(PluginContextMenuGroup group)
    {
        return _plugins.OfType<IToolWindowPlugin>().Where(plugin =>
            plugin.ToolWindow.ContextMenuGroup == group &&
            !string.IsNullOrWhiteSpace(plugin.ToolWindow.ContextMenuText));
    }

    public IEnumerable<ConnectionPropertyDefinition> GetConnectionPropertyDefinitions(Connection.ConnectionInfo connectionInfo)
    {
        PluginConnectionAdapter connection = new(connectionInfo);
        return _plugins
            .OfType<IConnectionPropertyProviderPlugin>()
            .SelectMany(plugin => plugin.ConnectionProperties)
            .Where(definition => PluginProtocolMapper.SupportsProtocol(definition, connectionInfo.Protocol))
            .GroupBy(definition => definition.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First());
    }

    public ProtocolBase? CreateProtocol(ProtocolType protocolType)
    {
        IProtocolProviderPlugin? plugin = _plugins
            .OfType<IProtocolProviderPlugin>()
            .FirstOrDefault(candidate => candidate.SupportedProtocol == protocolType);

        return plugin?.CreateProtocol();
    }

    public IEnumerable<ITreeContextActionPlugin> GetTreeContextActionPlugins(Connection.ConnectionInfo connectionInfo)
    {
        PluginConnectionAdapter connection = new(connectionInfo);
        return _plugins
            .OfType<ITreeContextActionPlugin>()
            .Where(plugin => plugin.CanExecute(connection))
            .OrderBy(plugin => plugin.TreeContextMenuAction.SortOrder);
    }

    public void ExecuteTreeContextAction(string pluginId, Connection.ConnectionInfo connectionInfo)
    {
        ITreeContextActionPlugin? plugin = _plugins
            .OfType<ITreeContextActionPlugin>()
            .FirstOrDefault(candidate => string.Equals(candidate.Id, pluginId, StringComparison.OrdinalIgnoreCase));

        if (plugin == null)
        {
            App.Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg, $"Could not find plugin '{pluginId}'.", true);
            return;
        }

        PluginConnectionAdapter connection = new(connectionInfo);
        if (plugin.CanExecute(connection))
        {
            plugin.Execute(connection);
        }
    }

    /// <summary>The IDs of the plugins that replace the address of the connection when it is opened.</summary>
    internal IReadOnlyList<string> AddressResolversOf(Connection.ConnectionInfo connectionInfo)
    {
        PluginConnectionAdapter connection = new(connectionInfo, withLogin: false);
        return _plugins.OfType<IConnectionAddressResolverPlugin>().Where(plugin => plugin.CanResolve(connection)).Select(plugin => plugin.Id).ToList();
    }

    public async Task ResolveConnectionAddressAsync(Connection.ConnectionInfo connectionInfo, CancellationToken cancellationToken = default)
    {
        PluginConnectionAdapter connection = new(connectionInfo);
        foreach (IConnectionAddressResolverPlugin plugin in _plugins.OfType<IConnectionAddressResolverPlugin>())
        {
            if (!plugin.CanResolve(connection))
            {
                continue;
            }

            await plugin.ResolveAsync(connection, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Whether <see cref="ShowToolWindow"/> can open the plugin: it is installed, enabled and was loaded.
    /// </summary>
    public bool IsToolWindowAvailable(string pluginId)
    {
        return FindToolWindowPlugin(pluginId) is not null;
    }

    private IToolWindowPlugin? FindToolWindowPlugin(string pluginId)
    {
        return _plugins.OfType<IToolWindowPlugin>().FirstOrDefault(candidate =>
            string.Equals(candidate.Id, pluginId, StringComparison.OrdinalIgnoreCase));
    }

    public void ShowToolWindow(string pluginId, Connection.ConnectionInfo? connectionInfo = null)
    {
        // The window gets the login of the connection.
        if (!Connection.ConnectionListTrust.Allow(connectionInfo)) return;

        IToolWindowPlugin? plugin = FindToolWindowPlugin(pluginId);

        if (plugin == null)
        {
            // Every caller is a menu item, which may be older than the last reload of the plugins.
            App.Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg, string.Format(Language.PluginNotAvailable, pluginId));
            return;
        }

        if (!_openWindows.TryGetValue(pluginId, out PluginToolWindow? window) || window.IsDisposed)
        {
            window = new PluginToolWindow(plugin);
            window.FormClosed += (_, _) => _openWindows.Remove(pluginId);
            _openWindows[pluginId] = window;
        }

        ToolWindowRegistration registration = plugin.ToolWindow;
        plugin.OnBeforeShow(connectionInfo is null ? null : new PluginConnectionAdapter(connectionInfo));

        if (registration.ShowAsDocument)
        {
            string targetPanelName = GetPluginTargetPanel(pluginId, registration.PanelName);

            ConnectionWindow targetPanel = Runtime.WindowList
                .OfType<ConnectionWindow>()
                .FirstOrDefault(candidate => string.Equals(candidate.TabText, targetPanelName, StringComparison.OrdinalIgnoreCase))
                ?? new PanelAdder().AddPanel(targetPanelName);

            if (targetPanel.DockState == DockState.Unknown || targetPanel.DockState == DockState.Hidden || !targetPanel.Visible)
            {
                targetPanel.Show(FrmMain.Default.pnlDock, DockState.Document);
            }

            targetPanel.Activate();
            if (window.DockPanel != targetPanel.connDock || window.DockState == DockState.Unknown || window.DockState == DockState.Hidden || !window.Visible)
            {
                window.Show(targetPanel.connDock, DockState.Document);
            }
        }
        else
        {
            window.Show(FrmMain.Default.pnlDock);
        }

        window.Activate();
    }

    private static int ComparePlugins(IPlugin left, IPlugin right)
    {
        int leftSortOrder = left is IToolWindowPlugin leftToolWindow ? leftToolWindow.ToolWindow.SortOrder :
            left is ITreeContextActionPlugin leftTreeAction ? leftTreeAction.TreeContextMenuAction.SortOrder : 0;
        int rightSortOrder = right is IToolWindowPlugin rightToolWindow ? rightToolWindow.ToolWindow.SortOrder :
            right is ITreeContextActionPlugin rightTreeAction ? rightTreeAction.TreeContextMenuAction.SortOrder : 0;

        return leftSortOrder.CompareTo(rightSortOrder);
    }

    public string? GetPluginTargetPanel(string pluginId, string? fallbackPanelName = null)
    {
        string resolvedFallback = string.IsNullOrWhiteSpace(fallbackPanelName)
            ? PanelAdder.DefaultPanelName
            : fallbackPanelName.Trim();

        string settingsValue = Properties.Settings.Default.PluginPanelAssignments ?? string.Empty;
        foreach (string assignment in settingsValue.Split([';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int separatorIndex = assignment.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            string configuredPluginId = assignment.Substring(0, separatorIndex).Trim();
            if (!string.Equals(configuredPluginId, pluginId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string configuredPanelName = assignment.Substring(separatorIndex + 1).Trim();
            return string.IsNullOrWhiteSpace(configuredPanelName) ? resolvedFallback : configuredPanelName;
        }

        return resolvedFallback;
    }

    public void SetPluginTargetPanel(string pluginId, string? panelName)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return;
        }

        Dictionary<string, string> assignments = ReadPluginPanelAssignments();
        if (string.IsNullOrWhiteSpace(panelName))
        {
            assignments.Remove(pluginId);
        }
        else
        {
            assignments[pluginId] = panelName.Trim();
        }

        Properties.Settings.Default.PluginPanelAssignments = WritePluginPanelAssignments(assignments);
    }

    private static Dictionary<string, string> ReadPluginPanelAssignments()
    {
        Dictionary<string, string> assignments = new(StringComparer.OrdinalIgnoreCase);
        string value = Properties.Settings.Default.PluginPanelAssignments ?? string.Empty;

        foreach (string assignment in value.Split([';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int separatorIndex = assignment.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            string pluginId = assignment.Substring(0, separatorIndex).Trim();
            string panelName = assignment.Substring(separatorIndex + 1).Trim();
            if (!string.IsNullOrWhiteSpace(pluginId) && !string.IsNullOrWhiteSpace(panelName))
            {
                assignments[pluginId] = panelName;
            }
        }

        return assignments;
    }

    private static string WritePluginPanelAssignments(Dictionary<string, string> assignments)
    {
        return string.Join(";", assignments
            .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => $"{pair.Key}={pair.Value.Trim()}"));
    }

    private static HashSet<string> GetDisabledPluginIds()
    {
        string disabledPlugins = ReadDisabledPluginsSetting();
        return disabledPlugins
            .Split([';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string ReadDisabledPluginsSetting()
    {
        return Properties.Settings.Default["DisabledPlugins"] as string ?? string.Empty;
    }
}
