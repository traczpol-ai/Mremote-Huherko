using HuherkoRemote.Connection.Protocol.Http;
using HuherkoRemote.Connection.Protocol.RAW;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Connection.Protocol.Rlogin;
using HuherkoRemote.Connection.Protocol.SSH;
using HuherkoRemote.Connection.Protocol.Telnet;
using HuherkoRemote.Connection.Protocol.VNC;
using System;
using HuherkoRemote.App;
using HuherkoRemote.Plugins;
using HuherkoRemote.Connection.Protocol.PowerShell;
using HuherkoRemote.Connection.Protocol.WSL;
using HuherkoRemote.Connection.Protocol.Terminal;
using HuherkoRemote.Connection.Protocol.AnyDesk;
using HuherkoRemote.Connection.Protocol.WinBox;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;

namespace HuherkoRemote.Connection.Protocol
{
    [SupportedOSPlatform("windows")]
    public class ProtocolFactory
    {
        private readonly RdpProtocolFactory _rdpProtocolFactory = new();
        private readonly PluginService _pluginService;

        public ProtocolFactory() : this(Runtime.PluginService)
        {
        }

        public ProtocolFactory(PluginService pluginService)
        {
            _pluginService = pluginService ?? throw new ArgumentNullException(nameof(pluginService));
        }

        public ProtocolBase CreateProtocol(ConnectionInfo connectionInfo)
        {
            // ReSharper disable once SwitchStatementMissingSomeCases
            switch (connectionInfo.Protocol)
            {
                case ProtocolType.RDP:
                    RdpProtocol rdp = _rdpProtocolFactory.Build(connectionInfo.RdpVersion);
                    rdp.LoadBalanceInfoUseUtf8 = Properties.OptionsAdvancedPage.Default.RdpLoadBalanceInfoUseUtf8;
                    return rdp;
                case ProtocolType.VNC:
                    return new ProtocolVNC();
                case ProtocolType.ARD:
                    return _pluginService.CreateProtocol(ProtocolType.ARD)
                           ?? throw new InvalidOperationException("The ARD protocol plugin is not installed or enabled.");
                case ProtocolType.SSH1:
                    if (connectionInfo.TerminalBackend == TerminalBackend.WindowsTerminal)
                        return new ProtocolTerminal(connectionInfo, forceSsh: true);
                    return new ProtocolSSH1();
                case ProtocolType.SSH2:
                    if (connectionInfo.TerminalBackend == TerminalBackend.WindowsTerminal)
                        return new ProtocolTerminal(connectionInfo, forceSsh: true);
                    return new ProtocolSSH2();
                case ProtocolType.Telnet:
                    return new ProtocolTelnet();
                case ProtocolType.Rlogin:
                    return new ProtocolRlogin();
                case ProtocolType.RAW:
                    return new RawProtocol();
                case ProtocolType.HTTP:
                    return new ProtocolHTTP(connectionInfo.RenderingEngine);
                case ProtocolType.HTTPS:
                    return new ProtocolHTTPS(connectionInfo.RenderingEngine);
                case ProtocolType.PowerShell:
                    return new ProtocolPowerShell(connectionInfo);
                case ProtocolType.WSL:
                    return new ProtocolWSL(connectionInfo);
                case ProtocolType.Terminal:
                    return new ProtocolTerminal(connectionInfo);
                case ProtocolType.AnyDesk:
                    return new ProtocolAnyDesk(connectionInfo);
                case ProtocolType.WinBox:
                    return new ProtocolWinBox();
                case ProtocolType.IntApp:
                    if (connectionInfo.ExtApp == "")
                    {
                        throw (new Exception(Language.NoExtAppDefined));
                    }
                    return new IntegratedProgram();
            }

            return default(ProtocolBase);
        }
    }
}