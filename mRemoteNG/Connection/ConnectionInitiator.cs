using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Container;
using mRemoteNG.Messages;
using mRemoteNG.Properties;
using mRemoteNG.UI.Forms;
using mRemoteNG.UI.Panels;
using mRemoteNG.UI.Tabs;
using mRemoteNG.UI.Window;
using WeifenLuo.WinFormsUI.Docking;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;

namespace mRemoteNG.Connection
{
    [SupportedOSPlatform("windows")]
    public class ConnectionInitiator : IConnectionInitiator
    {
        private readonly PanelAdder _panelAdder = new();
        private readonly List<string> _activeConnections = [];

        // The tabs of connections that are still being opened, before their protocol is attached, with the
        // connection from the tree that each one opens
        private readonly Dictionary<ConnectionTab, ConnectionInfo> _openingTabs = new();

        public IEnumerable<string> ActiveConnections => _activeConnections;

        public bool SwitchToOpenConnection(ConnectionInfo connectionInfo)
        {
            InterfaceControl interfaceControl = FindConnectionContainer(connectionInfo);
            ConnectionTab connT;
            if (interfaceControl != null)
            {
                connT = (ConnectionTab)interfaceControl.FindForm();
            }
            else
            {
                // A connection that is still being opened, for instance while its credentials are read from
                // 1Password, has a tab but no InterfaceControl yet
                connT = _openingTabs.FirstOrDefault(opening => ReferenceEquals(opening.Value, connectionInfo) && !opening.Key.IsDisposed).Key;
                if (connT == null) return false;
            }

            connT?.Focus();
            connT?.Show(connT.DockPanel);
            return true;
        }

        public void OpenConnection(
            ContainerInfo containerInfo,
            ConnectionInfo.Force force = ConnectionInfo.Force.None,
            ConnectionWindow conForm = null,
            DockPane targetPane = null,
            int? targetContentIndex = null)
        {
            if (containerInfo == null || containerInfo.Children.Count == 0)
                return;

            foreach (ConnectionInfo child in containerInfo.Children)
            {
                if (child is ContainerInfo childAsContainer)
                    OpenConnection(childAsContainer, force, conForm, targetPane, targetContentIndex);
                else
                    OpenConnection(child, force, conForm, targetPane, targetContentIndex);
            }
        }

        // async is necessary so UI can update while OpenConnection waits for tunnel connection to get ready in case of connection through SSH tunnel
        public async void OpenConnection(
            ConnectionInfo connectionInfo,
            ConnectionInfo.Force force = ConnectionInfo.Force.None,
            ConnectionWindow conForm = null,
            DockPane targetPane = null,
            int? targetContentIndex = null,
            DockContent? targetPanePlaceholder = null)
        {
            await OpenConnectionCoreAsync(connectionInfo, force, conForm, targetPane, targetContentIndex,
                                          targetPanePlaceholder, null);
        }

        /// <summary>
        /// Opens a connection and completes once it has connected, failed or been closed, or after a time
        /// limit for protocols that do not report back. Used to reopen the connections of the previous
        /// session one at a time.
        /// </summary>
        /// <param name="panelName">
        /// The panel to open the connection in, created when there is none by that name; null to choose the
        /// panel as usual.
        /// </param>
        /// <param name="floatingPlacement">
        /// Where the panel's window was when it was floating at the end of the previous session; null when
        /// it was docked. Applied the first time the panel is used here.
        /// </param>
        /// <returns>True when the connection connected.</returns>
        public async System.Threading.Tasks.Task<bool> OpenConnectionAndWaitAsync(
            ConnectionInfo connectionInfo,
            string panelName = null,
            FloatingPanelPlacement floatingPlacement = null)
        {
            if (connectionInfo == null || FrmMain.Default.IsClosing)
                return false;

            ConnectionWindow panel = GetOrCreateSessionPanel(panelName, floatingPlacement);
            ConnectionOutcome outcome = new();
            _ = OpenConnectionCoreAsync(connectionInfo, ConnectionInfo.Force.None, panel, null, null, null, outcome);

            System.Threading.Tasks.Task finished = await System.Threading.Tasks.Task.WhenAny(
                outcome.Task, System.Threading.Tasks.Task.Delay(OutcomeWaitLimit));
            if (finished != outcome.Task)
            {
                // The next connection is about to start. An attempt that is still preparing, for instance
                // reading credentials, must not carry on later and show its prompt on top of that one.
                outcome.Abandon();
                return false;
            }

            return outcome.Task.Result;
        }

        /// <summary>
        /// How long to wait for a connection to report back. RDP gives up after its connection timeout,
        /// which includes the time its login prompt is open; the rest covers the up to 60 seconds an SSH
        /// tunnel may take before the connection starts.
        /// </summary>
        private static System.TimeSpan OutcomeWaitLimit =>
            System.TimeSpan.FromSeconds(System.Math.Max(Settings.Default.ConRDPOverallConnectionTimeout, 20) + 90);

        private async System.Threading.Tasks.Task OpenConnectionCoreAsync(
            ConnectionInfo connectionInfo,
            ConnectionInfo.Force force,
            ConnectionWindow conForm,
            DockPane targetPane,
            int? targetContentIndex,
            DockContent? targetPanePlaceholder,
            ConnectionOutcome outcome)
        {
            if (connectionInfo == null)
            {
                outcome?.AttemptEnded();
                return;
            }

            ConnectionTab openingTab = null;
            try
            {
                await Runtime.PluginService.ResolveConnectionAddressAsync(connectionInfo);
                if (outcome?.IsAbandoned == true) return;

                if (string.IsNullOrEmpty(connectionInfo.Hostname))
                {
                    if (!ProtocolFeature.SupportBlankHostname(connectionInfo.Protocol))
                    {
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.ConnectionOpenFailedNoHostname);
                        return;
                    }

                    if (string.IsNullOrEmpty(connectionInfo.Name))
                    {
                        connectionInfo.Name = "localhost";
                    }
                }

                StartPreConnectionExternalApp(connectionInfo);

                if (!force.HasFlag(ConnectionInfo.Force.DoNotJump))
                {
                    if (SwitchToOpenConnection(connectionInfo))
                        return;
                }

                ProtocolFactory protocolFactory = new();
                string connectionPanel = SetConnectionPanel(connectionInfo, force, out ConnectionWindow selectedPanel);
                if (string.IsNullOrEmpty(connectionPanel)) return;
                ConnectionWindow connectionForm = SetConnectionForm(conForm ?? selectedPanel, connectionPanel);
                Control connectionContainer = null;

                // Handle connection through SSH tunnel:
                // in case of connection through SSH tunnel, connectionInfo gets cloned, so that modification of its name, hostname and port do not modify the original connection info
                // connectionInfoOriginal points to the original connection info in either case, for where its needed later on.
                ConnectionInfo connectionInfoOriginal = connectionInfo;
                ConnectionInfo connectionInfoSshTunnel = null; // SSH tunnel connection info will be set if SSH tunnel connection is configured, can be found and connected.
                if (!string.IsNullOrEmpty(connectionInfoOriginal.SSHTunnelConnectionName))
                {
                    // Find the connection info specified as SSH tunnel in the connections tree
                    connectionInfoSshTunnel = getSSHConnectionInfoByName(Runtime.ConnectionsService.ConnectionTreeModel.RootNodes, connectionInfoOriginal.SSHTunnelConnectionName);
                    if (connectionInfoSshTunnel == null)
                    {
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.SshTunnelConfigProblem, connectionInfoOriginal.Name, connectionInfoOriginal.SSHTunnelConnectionName));
                        return;
                    }
                    Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                        $"SSH Tunnel connection '{connectionInfoOriginal.SSHTunnelConnectionName}' configured for '{connectionInfoOriginal.Name}' found. Finding free local port for use as local tunnel port ...");
                    // determine a free local port to use as local tunnel port
                    System.Net.Sockets.TcpListener l = new(System.Net.IPAddress.Loopback, 0);
                    l.Start();
                    int localSshTunnelPort = ((System.Net.IPEndPoint)l.LocalEndpoint).Port;
                    l.Stop();
                    Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                        $"{localSshTunnelPort} will be used as local tunnel port. Establishing SSH connection to '{connectionInfoSshTunnel.Hostname}' with additional tunnel options for target connection ...");

                    // clone SSH tunnel connection as tunnel options will be added to it, and those changes shall not be saved to the configuration
                    connectionInfoSshTunnel = connectionInfoSshTunnel.Clone();
                    connectionInfoSshTunnel.SSHOptions += " -L " + localSshTunnelPort + ":" + connectionInfoOriginal.Hostname + ":" + connectionInfoOriginal.Port;

                    // clone target connection info as its hostname will be changed to localhost and port to local tunnel port to establish connection through tunnel, and those changes shall not be saved to the configuration
                    connectionInfo = connectionInfoOriginal.Clone();
                    connectionInfo.Name += " via " + connectionInfoSshTunnel.Name;
                    connectionInfo.Hostname = "localhost";
                    connectionInfo.Port = localSshTunnelPort;

                    // connect the SSH connection to setup the tunnel
                    ProtocolBase protocolSshTunnel = protocolFactory.CreateProtocol(connectionInfoSshTunnel);
                    if (!(protocolSshTunnel is PuttyBase puttyBaseSshTunnel))
                    {
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                            string.Format(Language.SshTunnelIsNotPutty, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                        return;
                    }

                    SetConnectionFormEventHandlers(protocolSshTunnel, connectionForm);
                    SetConnectionEventHandlers(protocolSshTunnel);
                    connectionContainer = SetConnectionContainer(connectionInfo, connectionForm, targetPane, targetContentIndex);
                    openingTab = AddOpeningTab(connectionContainer, connectionInfoOriginal);

                    // The UI thread stays free while credentials are read from 1Password (#3628), so the tab can be closed meanwhile.
                    // The protocol is attached to the tab only afterwards, so that nothing in the UI reaches it before Initialize.
                    await protocolSshTunnel.ReadExternalCredentialsAsync(connectionInfoSshTunnel);
                    if (connectionContainer.IsDisposed) return;
                    if (outcome?.IsAbandoned == true)
                    {
                        AbandonOpeningTab(connectionContainer);
                        return;
                    }

                    BuildConnectionInterfaceController(connectionInfoSshTunnel, protocolSshTunnel, connectionContainer);
                    protocolSshTunnel.InterfaceControl.OriginalInfo = connectionInfoSshTunnel;

                    if (protocolSshTunnel.Initialize() == false)
                    {
                        protocolSshTunnel.Close();
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                            string.Format(Language.SshTunnelNotInitialized, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                        return;
                    }

                    if (protocolSshTunnel.Connect() == false)
                    {
                        protocolSshTunnel.Close();
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                            string.Format(Language.SshTunnelNotConnected, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                        return;
                    }

                    Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                        "Putty started for SSH connection for tunnel. Waiting for local tunnel port to become available ...");

                    // wait until SSH tunnel connection is ready, by checking if local port can be connected to, but max 60 sec.
                    System.Net.Sockets.Socket testsock = new(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
                    System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
                    while (stopwatch.ElapsedMilliseconds < 60000)
                    {
                        if (outcome?.IsAbandoned == true)
                        {
                            protocolSshTunnel.Close();
                            return;
                        }

                        // confirm that SSH connection is still active
                        // works only if putty is connfigured to always close window on exit
                        // else, if connection attempt fails, window remains open and putty process remains running, and we cannot know that connection is already doomed
                        // in this case the timeout will expire and the log message below will be created
                        // awkward for user as he has already acknowledged the putty popup some seconds again when the below notification comes....
                        if (!puttyBaseSshTunnel.isRunning())
                        {
                            protocolSshTunnel.Close();
                            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                                string.Format(Language.SshTunnelFailed, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                            return;
                        }

                        try
                        {
                            testsock.Connect(System.Net.IPAddress.Loopback, localSshTunnelPort);
                            testsock.Close();
                            break;
                        }
                        catch
                        {
                            await System.Threading.Tasks.Task.Delay(1000);
                        }
                    }

                    if (stopwatch.ElapsedMilliseconds >= 60000)
                    {
                        protocolSshTunnel.Close();
                        Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                            string.Format(Language.SshTunnelPortNotReadyInTime, connectionInfoOriginal.Name, connectionInfoSshTunnel.Name));
                        return;
                    }

                    Runtime.MessageCollector.AddMessage(MessageClass.DebugMsg,
                        "Local tunnel port is now available. Hiding putty display and setting up target connection via local tunnel port ...");

                    // hide the display of the SSH tunnel connection which has been shown until this time, such that password can be entered if required or errors be seen
                    // it stays invisible in the container however which will be reused for the actual connection and such that if the container is closed the SSH tunnel connection is closed as well
                    protocolSshTunnel.InterfaceControl.Hide();
                }

                ProtocolBase newProtocol = protocolFactory.CreateProtocol(connectionInfo);
                // Before Connect: most protocols report Connected from inside it
                outcome?.Watch(newProtocol);
                SetConnectionFormEventHandlers(newProtocol, connectionForm);
                SetConnectionEventHandlers(newProtocol);
                // in case of connection through SSH tunnel the container is already defined and must be use, else it needs to be created here
                if (connectionContainer == null) connectionContainer = SetConnectionContainer(connectionInfo, connectionForm, targetPane, targetContentIndex);
                openingTab ??= AddOpeningTab(connectionContainer, connectionInfoOriginal);

                newProtocol.Force = force;

                // The UI thread stays free while credentials are read from 1Password (#3628), so the tab can be closed meanwhile.
                // The protocol is attached to the tab only afterwards, so that nothing in the UI reaches it before Initialize.
                await newProtocol.ReadExternalCredentialsAsync(connectionInfo);
                if (connectionContainer.IsDisposed) return;
                if (outcome?.IsAbandoned == true)
                {
                    AbandonOpeningTab(connectionContainer);
                    return;
                }

                BuildConnectionInterfaceController(connectionInfo, newProtocol, connectionContainer);
                // in case of connection through SSH tunnel the connectionInfo was modified but connectionInfoOriginal in all cases retains the original info
                // and is stored in interface control for further use
                newProtocol.InterfaceControl.OriginalInfo = connectionInfoOriginal;
                // SSH tunnel connection is stored in Interface Control to be used in log messages etc
                newProtocol.InterfaceControl.SSHTunnelInfo = connectionInfoSshTunnel;

                if (newProtocol.Initialize() == false)
                {
                    newProtocol.Close();
                    return;
                }

                if (newProtocol.Connect() == false)
                {
                    newProtocol.Close();
                    return;
                }

                connectionInfoOriginal.OpenConnections.Add(newProtocol);
                _activeConnections.Add(connectionInfo.ConstantID);
                FrmMain.Default.SelectedConnection = connectionInfo;
                outcome?.ConnectStarted();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ConnectionOpenFailed, ex);
            }
            finally
            {
                outcome?.AttemptEnded();
                if (openingTab != null)
                    _openingTabs.Remove(openingTab);
                if (targetPanePlaceholder is { IsDisposed: false })
                    targetPanePlaceholder.Close();
            }
        }

        // recursively traverse the tree to find ConnectionInfo of a specific name
        private ConnectionInfo getSSHConnectionInfoByName(IEnumerable<ConnectionInfo> rootnodes, string SSHTunnelConnectionName)
        {
            ConnectionInfo result = null;
            foreach (ConnectionInfo node in rootnodes)
            {
                if (node is ContainerInfo container)
                {
                    result = getSSHConnectionInfoByName(container.Children, SSHTunnelConnectionName);
                }
                else
                {
                    if (node.Name == SSHTunnelConnectionName && (node.Protocol == ProtocolType.SSH1 || node.Protocol == ProtocolType.SSH2)) result = node;
                }
                if (result != null) break;
            }
            return result;
        }

        #region Private
        private static void StartPreConnectionExternalApp(ConnectionInfo connectionInfo)
        {
            if (connectionInfo.PreExtApp == "") return;
            Tools.ExternalTool extA = Runtime.ExternalToolsService.GetExtAppByName(connectionInfo.PreExtApp);
            extA?.Start(connectionInfo);
        }

        private static InterfaceControl FindConnectionContainer(ConnectionInfo connectionInfo)
        {
            if (connectionInfo.OpenConnections.Count <= 0) return null;
            for (int i = 0; i <= Runtime.WindowList.Count - 1; i++)
            {
                // the new structure is ConnectionWindow.Controls[0].ActiveDocument.Controls[0]
                //                                       DockPanel                  InterfaceControl
                if (!(Runtime.WindowList[i] is ConnectionWindow connectionWindow)) continue;
                if (connectionWindow.Controls.Count < 1) continue;
                if (!(connectionWindow.Controls[0] is DockPanel cwDp)) continue;
                foreach (IDockContent dockContent in cwDp.Documents)
                {
                    // A connection panel can also hold the Options window and plugin windows.
                    if (dockContent is not ConnectionTab tab) continue;
                    InterfaceControl ic = InterfaceControl.FindInterfaceControl(tab);
                    if (ic == null) continue;
                    if (ic.Info == connectionInfo || ic.OriginalInfo == connectionInfo)
                        return ic;
                }
            }

            return null;
        }

        // Panels already given their placement from the previous session, so it is applied once per panel
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ConnectionWindow, object> _placedPanels = new();

        /// <summary>
        /// The named panel, created when there is none by that name, and shown floating at the placement
        /// from the previous session the first time it is used. Null when no panel is named.
        /// </summary>
        private ConnectionWindow GetOrCreateSessionPanel(string panelName, FloatingPanelPlacement floatingPlacement)
        {
            // Passing a panel would override the choice made in the dialog, and create a panel that stays empty
            if (string.IsNullOrEmpty(panelName) || !ReopensInSavedPanel)
                return null;

            ConnectionWindow panel = Runtime.WindowList.FromString(panelName) as ConnectionWindow
                                     ?? _panelAdder.AddPanel(panelName, showImmediately: floatingPlacement == null);

            if (panel != null && floatingPlacement != null && !_placedPanels.TryGetValue(panel, out _))
            {
                _placedPanels.Add(panel, null);
                panel.ShowFloating(FrmMain.Default.pnlDock, floatingPlacement);
            }

            return panel;
        }

        /// <summary>
        /// The outcome of one attempt to open a connection: true once it connected, false once it failed,
        /// was closed, or ended before it started connecting.
        /// </summary>
        internal sealed class ConnectionOutcome
        {
            private readonly System.Threading.Tasks.TaskCompletionSource<bool> _completion =
                new(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
            private bool _connectStarted;
            private volatile bool _abandoned;

            public System.Threading.Tasks.Task<bool> Task => _completion.Task;

            /// <summary>The waiting for this attempt was given up on, so it must not start connecting.</summary>
            public bool IsAbandoned => _abandoned;

            public void Abandon() => _abandoned = true;

            public void Watch(ProtocolBase protocol)
            {
                protocol.Connected += _ => _completion.TrySetResult(true);
                protocol.Disconnected += (_, _, _) => _completion.TrySetResult(false);
                // Protocols also report problems they carry on after, such as a credential provider that
                // could not be read before the login prompt is shown, with error code 0. Only an error
                // with a code, such as a fatal RDP error, ends the attempt.
                protocol.ErrorOccured += (_, _, errorCode) =>
                {
                    if (errorCode is > 0)
                        _completion.TrySetResult(false);
                };
                protocol.Closed += _ => _completion.TrySetResult(false);
            }

            /// <summary>Connect returned true; the protocol reports how it ends.</summary>
            public void ConnectStarted() => _connectStarted = true;

            /// <summary>OpenConnection is done with the attempt. Unless it started connecting, it failed.</summary>
            public void AttemptEnded()
            {
                if (!_connectStarted)
                    _completion.TrySetResult(false);
            }
        }

        /// <summary>
        /// Chooses the panel a connection opens in, in this order: the panel selection dialog, when it is
        /// always shown or "Choose panel before connecting" was used; the connection's own Panel, when it
        /// names a panel other than the default one; the connection panel selected last; the default panel.
        /// </summary>
        /// <param name="selectedPanel">
        /// The selected panel when that is the choice. It is passed on as the window itself, as two panels
        /// can share a name.
        /// </param>
        /// <returns>The panel name, or null when the panel selection dialog was cancelled.</returns>
        private static string SetConnectionPanel(ConnectionInfo connectionInfo, ConnectionInfo.Force force, out ConnectionWindow selectedPanel)
        {
            selectedPanel = null;

            if (Properties.OptionsTabsPanelsPage.Default.AlwaysShowPanelSelectionDlg ||
                force.HasFlag(ConnectionInfo.Force.OverridePanel))
            {
                FrmChoosePanel frmPnl = new();
                return frmPnl.ShowDialog() == DialogResult.OK
                    ? frmPnl.Panel
                    : null;
            }

            if (HasOwnPanel(connectionInfo))
                return connectionInfo.Panel;

            selectedPanel = GetSelectedPanel();
            return selectedPanel?.PanelName ?? PanelAdder.DefaultPanelName;
        }

        /// <summary>
        /// New connections get the default panel's name as their Panel, so only another name is a panel
        /// chosen for the connection. Connections with the default name open in the selected panel.
        /// </summary>
        /// <remarks>
        /// The default is the name of the General panel, and also the translated name of it, which is what
        /// new connections are given in a language other than English (for example "Allgemein").
        /// </remarks>
        internal static bool HasOwnPanel(ConnectionInfo connectionInfo)
        {
            return HasOwnPanel(connectionInfo, Language.General);
        }

        internal static bool HasOwnPanel(ConnectionInfo connectionInfo, string translatedDefaultPanelName)
        {
            string panel = connectionInfo.Panel;
            return !string.IsNullOrEmpty(panel) &&
                   !string.Equals(panel, PanelAdder.DefaultPanelName, System.StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(panel, translatedDefaultPanelName, System.StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// A connection of the previous session reopens in the panel it was in, unless the panel selection
        /// dialog is always shown: then the user chooses the panel, as for any connection that is opened.
        /// </summary>
        internal static bool ReopensInSavedPanel => !Properties.OptionsTabsPanelsPage.Default.AlwaysShowPanelSelectionDlg;

        private static ConnectionWindow GetSelectedPanel()
        {
            ConnectionWindow panel = TabHelper.Instance.CurrentPanel;
            return panel is { IsDisposed: false, IsHidden: false, DockPanel: not null } ? panel : null;
        }

        private ConnectionWindow SetConnectionForm(ConnectionWindow conForm, string connectionPanel)
        {
            ConnectionWindow connectionForm = conForm ?? Runtime.WindowList.FromString(connectionPanel) as ConnectionWindow;

            if (connectionForm == null)
            {
                connectionForm = _panelAdder.AddPanel(connectionPanel, showImmediately: true);
            }
            else
            {
                connectionForm.Show(FrmMain.Default.pnlDock);
            }

            connectionForm.Focus();
            return connectionForm;
        }

        private static Control SetConnectionContainer(ConnectionInfo connectionInfo, ConnectionWindow connectionForm, DockPane targetPane = null, int? targetContentIndex = null)
        {
            Control connectionContainer = connectionForm.AddConnectionTab(connectionInfo, targetPane, targetContentIndex);

            if (connectionInfo.Protocol != ProtocolType.IntApp) return connectionContainer;

            Tools.ExternalTool extT = Runtime.ExternalToolsService.GetExtAppByName(connectionInfo.ExtApp);

            if (extT == null) return connectionContainer;

            if (extT.Icon != null)
                ((ConnectionTab)connectionContainer).Icon = extT.Icon;

            return connectionContainer;
        }

        // Closes the tab of an attempt that was given up on before it started connecting, without asking
        private static void AbandonOpeningTab(Control connectionContainer)
        {
            if (connectionContainer is not ConnectionTab { IsDisposed: false } tab) return;
            tab.silentClose = true;
            tab.Close();
        }

        // Until OpenConnection is done with it, opening the connection again switches to this tab (SwitchToOpenConnection)
        private ConnectionTab AddOpeningTab(Control connectionContainer, ConnectionInfo connectionInfo)
        {
            if (connectionContainer is not ConnectionTab tab) return null;
            _openingTabs[tab] = connectionInfo;
            return tab;
        }

        private static void SetConnectionFormEventHandlers(ProtocolBase newProtocol, Form connectionForm)
        {
            newProtocol.Closed += ((ConnectionWindow)connectionForm).Prot_Event_Closed;
        }

        private void SetConnectionEventHandlers(ProtocolBase newProtocol)
        {
            newProtocol.Disconnected += Prot_Event_Disconnected;
            newProtocol.Connected += Prot_Event_Connected;
            newProtocol.Closed += Prot_Event_Closed;
            newProtocol.ErrorOccured += Prot_Event_ErrorOccured;
        }

        private static void BuildConnectionInterfaceController(ConnectionInfo connectionInfo,
                                                               ProtocolBase newProtocol,
                                                               Control connectionContainer)
        {
            newProtocol.InterfaceControl = new InterfaceControl(connectionContainer, newProtocol, connectionInfo);
        }

        #endregion

        #region Event handlers

        private static void Prot_Event_Disconnected(object sender, string disconnectedMessage, int? reasonCode)
        {
            try
            {
                ProtocolBase prot = (ProtocolBase)sender;
                MessageClass msgClass = MessageClass.InformationMsg;

                if (prot.InterfaceControl.Info.Protocol == ProtocolType.RDP)
                {
                    if (reasonCode > 3)
                    {
                        msgClass = MessageClass.WarningMsg;
                    }
                }

                string strHostname = prot.InterfaceControl.OriginalInfo.Hostname;
                if (prot.InterfaceControl.SSHTunnelInfo != null)
                {
                    strHostname += " via SSH Tunnel " + prot.InterfaceControl.SSHTunnelInfo.Name;
                }
                Runtime.MessageCollector.AddMessage(msgClass,
                                                    string.Format(
                                                                  Language.ProtocolEventDisconnected,
                                                                  disconnectedMessage,
                                                                  strHostname,
                                                                  prot.InterfaceControl.Info.Protocol.ToString()));
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ProtocolEventDisconnectFailed, ex);
            }
        }

        private void Prot_Event_Closed(object sender)
        {
            try
            {
                ProtocolBase prot = (ProtocolBase)sender;
                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, Language.ConnenctionCloseEvent, true);
                string connDetail;
                if (prot.InterfaceControl.OriginalInfo.Hostname == "" && prot.InterfaceControl.Info.Protocol == ProtocolType.IntApp)
                    connDetail = prot.InterfaceControl.Info.ExtApp;
                else if (prot.InterfaceControl.OriginalInfo.Hostname != "")
                    connDetail = prot.InterfaceControl.OriginalInfo.Hostname;
                else
                    connDetail = "UNKNOWN";

                Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, string.Format(Language.ConnenctionClosedByUser, connDetail, prot.InterfaceControl.Info.Protocol, Environment.UserName));
                // Only a protocol that connected is in both lists. One closed before that, because it could not
                // initialize or connect, shares the ID of any other attempt at the same connection that did
                // connect, and must not remove it.
                ProtocolList openConnections = prot.InterfaceControl.OriginalInfo.OpenConnections;
                if (openConnections.Contains(prot))
                {
                    openConnections.Remove(prot);
                    _activeConnections.Remove(prot.InterfaceControl.Info.ConstantID);
                }

                if (prot.InterfaceControl.Info.PostExtApp == "") return;
                Tools.ExternalTool extA = Runtime.ExternalToolsService.GetExtAppByName(prot.InterfaceControl.Info.PostExtApp);
                extA?.Start(prot.InterfaceControl.OriginalInfo);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ConnenctionCloseEventFailed, ex);
            }
        }

        private static void Prot_Event_Connected(object sender)
        {
            ProtocolBase prot = (ProtocolBase)sender;
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, Language.ConnectionEventConnected,
                                                true);
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg,
                                                string.Format(Language.ConnectionEventConnectedDetail,
                                                              prot.InterfaceControl.OriginalInfo.Hostname,
                                                              prot.InterfaceControl.Info.Protocol, Environment.UserName,
                                                              prot.InterfaceControl.Info.Description,
                                                              prot.InterfaceControl.Info.UserField));
        }

        private static void Prot_Event_ErrorOccured(object sender, string errorMessage, int? errorCode)
        {
            try
            {
                ProtocolBase prot = (ProtocolBase)sender;

                string msg = string.Format(
                                        Language.ConnectionEventErrorOccured,
                                        errorMessage,
                                        prot.InterfaceControl.OriginalInfo.Hostname,
                                        errorCode?.ToString() ?? "-");
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, msg);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.ConnectionFailed, ex);
            }
        }

        #endregion
    }
}
