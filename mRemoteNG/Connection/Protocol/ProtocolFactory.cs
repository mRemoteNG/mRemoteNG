using mRemoteNG.Connection.Protocol.Http;
using mRemoteNG.Connection.Protocol.RAW;
using mRemoteNG.Connection.Protocol.RDP;
using mRemoteNG.Connection.Protocol.Rlogin;
using mRemoteNG.Connection.Protocol.SSH;
using mRemoteNG.Connection.Protocol.Telnet;
using mRemoteNG.Connection.Protocol.VNC;
using System;
using mRemoteNG.App;
using mRemoteNG.Plugins;
using mRemoteNG.Connection.Protocol.PowerShell;
using mRemoteNG.Connection.Protocol.WSL;
using mRemoteNG.Connection.Protocol.Terminal;
using mRemoteNG.Connection.Protocol.AnyDesk;
using mRemoteNG.Messages;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;

namespace mRemoteNG.Connection.Protocol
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

                    if (connectionInfo.TerminalBackend == TerminalBackend.CsSsh)
                    {
                        string message = string.Format(Language.CsSshBackendNotSupported, connectionInfo.Protocol);
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, message, false);
                        throw new NotSupportedException(message);
                    }

                    return new ProtocolSSH1();
                case ProtocolType.SSH2:
                {
                    if (connectionInfo.TerminalBackend == TerminalBackend.WindowsTerminal)
                        return new ProtocolTerminal(connectionInfo, forceSsh: true);

                    // Opt-in: use CsSsh plugin only when explicitly selected.
                    if (connectionInfo.TerminalBackend == TerminalBackend.CsSsh)
                    {
                        ProtocolBase? plugin = _pluginService.CreateProtocol(ProtocolType.SSH2, "mRp.CsSsh");
                        if (plugin != null)
                            return plugin;

                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.CsSshPluginMissing, false);
                        throw new InvalidOperationException(Language.CsSshPluginMissing);
                    }

                    return new ProtocolSSH2();
                }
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