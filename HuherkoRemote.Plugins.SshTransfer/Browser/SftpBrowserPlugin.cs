using System;
using System.Windows.Forms;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>The window with the files of an SSH server.</summary>
public sealed class SftpBrowserPlugin : IToolWindowPlugin
{
    private IPluginContext? _context;
    private SftpBrowserControl? _control;

    public string Id => "Huherko.SftpBrowser";

    public string DisplayName => Title;

    public Version Version { get; } = new(1, 0, 0);

    public Version MinimumHostVersion { get; } = new(1, 0, 0);

    public ToolWindowRegistration ToolWindow => CreateToolWindow();

    private IPluginContext Context => _context ?? throw new InvalidOperationException("Plugin has not been initialized.");

    private string Title => new BrowserTexts(Context.Resources.GetString).Title;

    private ToolWindowRegistration CreateToolWindow() => new()
    {
        Icon = Context.Resources.GetImage("FolderClosed_16x"),
        MenuText = Title,
        PanelName = "General",
        ShowAsDocument = true,
        SortOrder = 151,
        WindowTitle = Title,
    };

    public void Initialize(IPluginContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public Control CreateControl()
    {
        if (_control is null || _control.IsDisposed)
        {
            _control = new SftpBrowserControl(Context);
        }

        return _control;
    }

    public void OnBeforeShow(IPluginConnection? connection)
    {
        (_control ?? throw new InvalidOperationException("Plugin control has not been created.")).Open(connection);
    }
}
