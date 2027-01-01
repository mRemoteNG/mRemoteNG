using System;
using System.Diagnostics;
using System.Threading;
using System.ComponentModel;
using System.Net.Sockets;
using System.Reflection;
using mRemoteNG.App;
using mRemoteNG.Tools;
using mRemoteNG.UI.Forms;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;
using mRemoteNG.Security;
using System.Runtime.ExceptionServices;

// ReSharper disable ArrangeAccessorOwnerBody


namespace mRemoteNG.Connection.Protocol.VNC
{
    [SupportedOSPlatform("windows")]
    public class ProtocolVNC : ProtocolBase
    {
        #region Private Declarations

        private VncSharpCore.RemoteDesktop _vnc;
        private ConnectionInfo _info;
        private static volatile bool _isConnectionSuccessful;
        private static ExceptionDispatchInfo _socketexception;
        private static readonly ManualResetEvent TimeoutObject = new(false);
        private static readonly object _testConnectLock = new();

        // Stall recovery: see VncStallWatchdog for why a frozen session needs a reconnect.
        private static readonly TimeSpan StallCheckInterval = TimeSpan.FromSeconds(5);
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly VncStallWatchdog _watchdog;
        private readonly System.Windows.Forms.Timer _stallTimer;
        private bool _reconnecting;
        private bool _closingByUser;
        private bool _reconnectAfterLossPending;
        private int _desyncPending;
        // Bumped on every (re)connection in ConnectVnc. A desync or disconnect callback
        // captures the generation it belongs to and is discarded once a later connection
        // has replaced it, so a late report from an old worker cannot act on the live
        // session. Written on the UI thread (Interlocked.Increment), captured on a VncSharp
        // worker thread (Volatile.Read).
        private int _generation;

        // VncSharp exposes neither its client nor its worker thread. Reading the worker's id
        // lets a desync report be matched to the session that raised it when several VNC tabs
        // are open. If VncSharp's private layout ever changes, the id reads as 0, the fast path
        // stays off, and the stall timeout still recovers the session.
        private static readonly FieldInfo VncClientField =
            typeof(VncSharpCore.RemoteDesktop).GetField("vnc", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo WorkerThreadField =
            VncClientField?.FieldType.GetField("worker", BindingFlags.NonPublic | BindingFlags.Instance);

        #endregion

        #region Public Methods

        public ProtocolVNC()
        {
            Control = new VncSharpCore.RemoteDesktop();
            _watchdog = new VncStallWatchdog(() => _clock.Elapsed, VncStallWatchdog.DefaultStallTimeout,
                                             VncStallWatchdog.DefaultMaxReconnects);
            _stallTimer = new System.Windows.Forms.Timer { Interval = (int)StallCheckInterval.TotalMilliseconds };
            _stallTimer.Tick += StallTimer_Tick;
            VncDesyncMonitor.Install();
            VncDesyncMonitor.Desynced += VncDesyncMonitor_Desynced;
        }

        public override bool Initialize()
        {
            base.Initialize();

            try
            {
                _vnc = Control as VncSharpCore.RemoteDesktop;
                _info = InterfaceControl.Info;
                _vnc.VncPort = _info.Port;
                // RemoteDesktop invalidates the region it has just drawn for every update
                // rectangle, so Invalidated is the per-frame heartbeat. It exposes no
                // dedicated update event.
                _vnc.Invalidated += VNCEvent_FrameDrawn;

                return true;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncSetPropsFailed + Environment.NewLine + ex.Message,
                                                    true);
                return false;
            }
        }
 
        public override bool Connect()
        {
            SetEventHandlers();
            try
            {
                if (TestConnect(_info.Hostname, _info.Port, 500))
                    ConnectVnc();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.ConnectionOpenFailed + Environment.NewLine +
                                                    ex.Message);
                return false;
            }

            return true;
        }

        public override void Disconnect()
        {
            _closingByUser = true;
            StopStallWatch();
            try
            {
                _vnc.Disconnect();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncConnectionDisconnectFailed + Environment.NewLine +
                                                    ex.Message, true);
            }
        }

        public void SendSpecialKeys(SpecialKeys Keys)
        {
            try
            {
                // ReSharper disable once SwitchStatementMissingSomeCases
                switch (Keys)
                {
                    case SpecialKeys.CtrlAltDel:
                        _vnc.SendSpecialKeys(VncSharpCore.SpecialKeys.CtrlAltDel);
                        break;
                    case SpecialKeys.CtrlEsc:
                        _vnc.SendSpecialKeys(VncSharpCore.SpecialKeys.CtrlEsc);
                        break;
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncSendSpecialKeysFailed + Environment.NewLine +
                                                    ex.Message, true);
            }
        }

        public void StartChat()
        {
            throw new NotImplementedException();
        }

        public void StartFileTransfer()
        {
            throw new NotImplementedException();
        }

        public void RefreshScreen()
        {
            try
            {
                _vnc.FullScreenUpdate();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncRefreshFailed + Environment.NewLine + ex.Message,
                                                    true);
            }
        }

        public override void Close()
        {
            VncDesyncMonitor.Desynced -= VncDesyncMonitor_Desynced;
            _closingByUser = true;
            StopStallWatch();
            base.Close();
        }

        #endregion

        #region Protected Methods

        /// <summary>
        /// The user name sent to the VNC server. When it is set and the server offers one of the macOS Screen
        /// Sharing logins (RFB security types 36, 33 or 30), the macOS account is used instead of a VNC password.
        /// Plain VNC connections keep using the VNC password only.
        /// </summary>
        protected virtual string GetAuthenticationUserName(ConnectionInfo info) => null;

        #endregion

        #region Private Methods

        // The single place the control is connected, so the first connection and a stall
        // reconnect take the same path.
        private void ConnectVnc()
        {
            // A new connection supersedes any callback still queued from the previous one.
            Interlocked.Increment(ref _generation);
            _vnc.UserName = Force.HasFlag(ConnectionInfo.Force.NoCredentials) ? null : GetAuthenticationUserName(_info);
            _vnc.Connect(_info.Hostname, _info.VNCViewOnly, _info.VNCSmartSizeMode != SmartSizeMode.SmartSNo);
        }

        private void StopStallWatch()
        {
            _stallTimer.Stop();
            _watchdog.Stop();
            _reconnectAfterLossPending = false;
        }

        private void StallTimer_Tick(object sender, EventArgs e)
        {
            if (_reconnectAfterLossPending)
            {
                _reconnectAfterLossPending = false;
                Reconnect($"VNC connection to {_info.Hostname} was lost; reconnecting.");
                return;
            }

            switch (_watchdog.Check())
            {
                case VncStallAction.Reconnect:
                    Reconnect($"VNC session to {_info.Hostname} stopped updating for {_watchdog.StallTimeout.TotalSeconds:0} seconds; reconnecting.");
                    break;
                case VncStallAction.GiveUp:
                    _stallTimer.Stop();
                    Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                        $"VNC session to {_info.Hostname} stopped updating and did not recover after {_watchdog.MaxReconnects} reconnects.");
                    break;
            }
        }

        // Runs on the UI thread (timer tick). Disconnect() joins VncSharp's worker for up to
        // three seconds, so the tab can pause briefly before the new connection draws.
        private void Reconnect(string reason)
        {
            _stallTimer.Stop();
            // Not log-only: whether a warning reaches the Notifications panel or a popup is the
            // user's notification setting, as for any other warning.
            Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg, reason);

            // RemoteDesktop.Disconnect raises ConnectionLost, whose handler closes the tab.
            // This is a reconnect, so keep the tab.
            _reconnecting = true;
            try
            {
                if (_vnc.IsConnected)
                    _vnc.Disconnect();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.WarningMsg,
                                                    Language.VncConnectionDisconnectFailed + Environment.NewLine +
                                                    ex.Message, true);
            }
            finally
            {
                _reconnecting = false;
            }

            try
            {
                // Probe first, as the initial Connect() does. VncSharp's Connect runs a
                // synchronous TCP connect on the UI thread, so a dropped session whose host
                // has stopped answering would otherwise freeze the whole application until the
                // OS connection timeout, well past the bounded worker join. The 500 ms probe
                // keeps the reconnect UI-safe; an unreachable host is reported as a loss and
                // retried on the same budget on the next timer tick.
                if (!TestConnect(_info.Hostname, _info.Port, 500))
                    throw new TimeoutException(
                        $"Host {_info.Hostname} did not answer on port {_info.Port}.");

                // Not through Connect(): that also re-registers the event handlers, which
                // are still attached.
                ConnectVnc();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.ConnectionOpenFailed + Environment.NewLine +
                                                    ex.Message);
                _watchdog.Start();
                VNCEvent_Disconnected(this, EventArgs.Empty);
            }
        }

        private void SetEventHandlers()
        {
            try
            {
                _vnc.ConnectComplete += VNCEvent_Connected;
                _vnc.ConnectionLost += VNCEvent_Disconnected;
                FrmMain.ClipboardChanged += VNCEvent_ClipboardChanged;
                if (!Force.HasFlag(ConnectionInfo.Force.NoCredentials) && _info?.Password?.Length > 0)
                {
                    _vnc.GetPassword = VNCEvent_Authenticate;
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                    Language.VncSetEventHandlersFailed + Environment.NewLine +
                                                    ex.Message, true);
            }
        }

        private static bool TestConnect(string hostName, int port, int timeoutMSec)
        {
            lock (_testConnectLock)
            {
                _socketexception = null;
                TcpClient tcpclient = new();

                TimeoutObject.Reset();
                tcpclient.BeginConnect(hostName, port, CallBackMethod, tcpclient);

                if (TimeoutObject.WaitOne(timeoutMSec, false))
                {
                    if (_isConnectionSuccessful) return true;
                    // Connection completed but failed - tcpclient will be closed in CallBackMethod's finally block
                    if (_socketexception != null)
                    {
                        _socketexception.Throw();
                    }
                }
                else
                {
                    tcpclient.Close();
                    throw new TimeoutException($"Connection timed out to host " + hostName + " on port " + port);
                }

                return false;
            }
        }

        private static void CallBackMethod(IAsyncResult asyncresult)
        {
            TcpClient tcpclient = null;
            try
            {
                _isConnectionSuccessful = false;
                tcpclient = asyncresult.AsyncState as TcpClient;

                if (tcpclient?.Client == null) return;

                tcpclient.EndConnect(asyncresult);
                _isConnectionSuccessful = true;
            }
            catch (Exception ex)
            {
                _isConnectionSuccessful = false;
                _socketexception = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                tcpclient?.Close();
                TimeoutObject.Set();
            }
        }

        #endregion

        #region Private Events & Handlers

        private void VNCEvent_Connected(object sender, EventArgs e)
        {
            Event_Connected(this);
            _vnc.AutoScroll = _info.VNCSmartSizeMode == SmartSizeMode.SmartSNo;
            _watchdog.Start();
            _stallTimer.Start();
        }

        // Runs on the VncSharp worker thread that hit the error.
        private void VncDesyncMonitor_Desynced(int threadId)
        {
            if (_closingByUser || _vnc == null) return;
            int worker = WorkerThreadId();
            if (worker == 0 || worker != threadId) return;
            // One corrupt rectangle throws a burst of exceptions; handle the first only.
            if (Interlocked.Exchange(ref _desyncPending, 1) == 1) return;
            int gen = Volatile.Read(ref _generation);
            try
            {
                _vnc.BeginInvoke(new Action(() => HandleDesync(threadId, gen)));
            }
            catch (InvalidOperationException)
            {
                // No window handle (the control is being torn down).
                _desyncPending = 0;
            }
        }

        private void HandleDesync(int workerId, int gen)
        {
            // The latch stays set until handling finishes, so the reconnect's own teardown
            // (which makes the old worker throw more of the same burst) cannot queue a second
            // HandleDesync that would then reconnect the healthy replacement.
            try
            {
                if (_closingByUser || _reconnecting) return;
                // Reject a report from a connection or worker we have already replaced.
                if (gen != _generation || WorkerThreadId() != workerId) return;
                switch (_watchdog.StreamDesynced())
                {
                    case VncStallAction.Reconnect:
                        Reconnect($"VNC session to {_info.Hostname} lost sync with the server; reconnecting.");
                        break;
                    case VncStallAction.GiveUp:
                        _stallTimer.Stop();
                        Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                            $"VNC session to {_info.Hostname} kept losing sync and did not recover after {_watchdog.MaxReconnects} reconnects.");
                        break;
                }
            }
            finally
            {
                _desyncPending = 0;
            }
        }

        private int WorkerThreadId()
        {
            try
            {
                object client = VncClientField?.GetValue(_vnc);
                return client == null ? 0 : (WorkerThreadField?.GetValue(client) as Thread)?.ManagedThreadId ?? 0;
            }
            catch
            {
                return 0;
            }
        }

        private void VNCEvent_FrameDrawn(object sender, System.Windows.Forms.InvalidateEventArgs e)
        {
            // Invalidated is not frame-only: RemoteDesktop.Disconnect() calls Invalidate()
            // during teardown, and local repaints raise it without a server update. Counting
            // those as frames would reset the reconnect budget while nothing is arriving from
            // the server, defeating the reconnect limit. Only a repaint on a live, non-tearing-
            // down session is treated as the per-frame heartbeat.
            if (_reconnecting || _closingByUser) return;
            if (_vnc == null || !_vnc.IsConnected) return;
            _watchdog.FrameReceived();
        }

        private void VNCEvent_Disconnected(object sender, EventArgs e)
        {
            // Checked before any marshalling: our own reconnect raises this while _reconnecting is set.
            if (_reconnecting) return;

            // Capture the connection this loss belongs to, so a late ConnectionLost from an old
            // worker that fires after a reconnect does not retire or reconnect the replacement.
            int gen = Volatile.Read(ref _generation);

            // The timer and the tab belong to the UI thread; VncSharp's worker can raise this.
            if (_vnc.InvokeRequired && _vnc.IsHandleCreated)
            {
                try
                {
                    _vnc.BeginInvoke(new Action(() => HandleDisconnected(gen)));
                }
                catch (InvalidOperationException)
                {
                    // No window handle (the control is being torn down).
                }
                return;
            }

            HandleDisconnected(gen);
        }

        private void HandleDisconnected(int gen)
        {
            // Discard a loss from a connection we have already replaced, and re-check
            // _reconnecting on the UI thread in case a reconnect started after marshalling.
            if (gen != _generation || _reconnecting) return;

            // A drop the user did not ask for is retried like a stall, on the same budget.
            // The reconnect runs on the next timer tick rather than inside this handler,
            // which VncSharp may raise while its own teardown is still running.
            if (!_closingByUser)
            {
                switch (_watchdog.ConnectionLost())
                {
                    case VncStallAction.Reconnect:
                        _reconnectAfterLossPending = true;
                        _stallTimer.Start();
                        return;
                    case VncStallAction.GiveUp:
                        Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg,
                                                            $"VNC connection to {_info.Hostname} kept dropping and did not recover after {_watchdog.MaxReconnects} reconnects.");
                        break;
                }
            }

            StopStallWatch();
            FrmMain.ClipboardChanged -= VNCEvent_ClipboardChanged;
            Event_Disconnected(this, @"VncSharp Disconnected.", null);
            Close();
        }

        private void VNCEvent_ClipboardChanged()
        {
            _vnc.FillServerClipboard();
        }

        private string VNCEvent_Authenticate()
        {
            //return _info.Password.ConvertToUnsecureString();
            return _info.Password;
        }

        #endregion

        #region Enums

        public enum Defaults
        {
            Port = 5900
        }

        public enum SpecialKeys
        {
            CtrlAltDel,
            CtrlEsc
        }

        public enum Compression
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.NoCompression))]
            CompNone = 99,
            [Description("0")] Comp0 = 0,
            [Description("1")] Comp1 = 1,
            [Description("2")] Comp2 = 2,
            [Description("3")] Comp3 = 3,
            [Description("4")] Comp4 = 4,
            [Description("5")] Comp5 = 5,
            [Description("6")] Comp6 = 6,
            [Description("7")] Comp7 = 7,
            [Description("8")] Comp8 = 8,
            [Description("9")] Comp9 = 9
        }

        public enum Encoding
        {
            [Description("Raw")] EncRaw,
            [Description("RRE")] EncRRE,
            [Description("CoRRE")] EncCorre,
            [Description("Hextile")] EncHextile,
            [Description("Zlib")] EncZlib,
            [Description("Tight")] EncTight,
            [Description("ZlibHex")] EncZLibHex,
            [Description("ZRLE")] EncZRLE
        }

        public enum AuthMode
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.Vnc))]
            AuthVNC,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Windows))]
            AuthWin
        }

        public enum ProxyType
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.None))]
            ProxyNone,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Http))]
            ProxyHTTP,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Socks5))]
            ProxySocks5,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.UltraVncRepeater))]
            ProxyUltra
        }

        public enum Colors
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.Normal))]
            ColNormal,
            [Description("8-bit")] Col8Bit
        }

        public enum SmartSizeMode
        {
            [LocalizedAttributes.LocalizedDescription(nameof(Language.NoSmartSize))]
            SmartSNo,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Free))]
            SmartSFree,

            [LocalizedAttributes.LocalizedDescription(nameof(Language.Aspect))]
            SmartSAspect
        }

        #endregion
    }
}
