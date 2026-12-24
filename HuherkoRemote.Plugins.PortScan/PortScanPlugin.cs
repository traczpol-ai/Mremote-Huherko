using System.Drawing;
using System.Windows.Forms;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Plugins.PortScan;

public sealed class PortScanPlugin : IToolWindowPlugin
{
    private IPluginContext? _context;

    public string Id => "mRp.PortScan";

    public string DisplayName => Resources.GetString("PortScan", "Port Scan");

    public Version Version { get; } = new(1, 0, 0);

    public Version MinimumHostVersion { get; } = new(1, 0, 0);

    private IPluginResources Resources => _context?.Resources ?? throw new InvalidOperationException("Plugin has not been initialized.");

    public ToolWindowRegistration ToolWindow => CreateToolWindow();

    private ToolWindowRegistration CreateToolWindow() => new()
    {
        ContextMenuGroup = PluginContextMenuGroup.Import,
        ContextMenuText = Resources.GetString("ImportPortScan", "Import from Port Scan..."),
        Icon = Resources.GetImage("SearchAndApps_16x") as Image,
        MenuText = Resources.GetString("PortScan", "Port Scan"),
        PanelName = "General",
        ShowAsDocument = true,
        SortOrder = 100,
        WindowTitle = Resources.GetString("PortScan", "Port Scan"),
    };

    public void Initialize(IPluginContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public Control CreateControl()
    {
        return new PortScanControl(_context ?? throw new InvalidOperationException("Plugin has not been initialized."));
    }

    public void OnBeforeShow(IPluginConnection? connection)
    {
    }
}
