using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using mRemoteNG.App;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol.RDP;
using mRemoteNG.Messages;
using mRemoteNG.Properties;
using mRemoteNG.Resources.Language;
using mRemoteNG.UI.Tabs;
using mRemoteNG.UI.Window;
using WeifenLuo.WinFormsUI.Docking;
using Timer = System.Windows.Forms.Timer;

namespace mRemoteNG.UI.Panels
{
    /// <summary>
    /// Recovers floating panels (and connection tabs floated out of a panel) that
    /// have ended up off screen, e.g. after a monitor was disconnected.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class FloatingPanelRecovery
    {
        /// <summary>
        /// How much of a window's draggable title bar (excluding the caption buttons) must be on a
        /// screen for it to count as reachable, in pixels at 96 DPI.
        /// </summary>
        public const int MinVisibleTitleBarWidth = 100;

        /// <summary>
        /// Windows raises several display change events in a burst and may still be
        /// rearranging windows when they arrive, so wait for things to settle.
        /// </summary>
        private const int DisplayChangeSettleMilliseconds = 1000;

        /// <summary>
        /// How often to check that a session taken out of full screen really left it, and how long to keep
        /// asking. The control ignores the request while it is still reconnecting, e.g. after sleep.
        /// </summary>
        private const int FullscreenExitCheckMilliseconds = 2000;
        private static readonly TimeSpan FullscreenExitRetryLimit = TimeSpan.FromMinutes(10);

        private static Timer _fullscreenExitTimer;
        private static readonly List<PendingFullscreenExit> PendingFullscreenExits = new();

        private static Timer _displayChangeTimer;
        private static DockPanel _watchedDockPanel;

        /// <summary>
        /// Docks every floating panel back into the main window, and every floating
        /// connection tab back into its panel. Full screen RDP sessions are taken out of
        /// full screen first, which puts them back into their panel.
        /// </summary>
        public static void DockAllFloatingPanels(DockPanel mainDockPanel)
        {
            bool leftFullscreen = false;
            var sessionsToResize = new List<RdpSessionHost>();
            foreach (RdpSessionHost host in GetRdpSessionHosts(mainDockPanel))
            {
                bool floating = GetFloatWindows(host).Any();
                bool wasFullscreen = LeaveFullscreen(mainDockPanel, host);
                leftFullscreen |= wasFullscreen;
                if (floating || wasFullscreen)
                    sessionsToResize.Add(host);
            }

            if (!leftFullscreen)
            {
                DockFloatingContentsOfAllDockPanels(mainDockPanel);
                ResizeSessionsToTheirPanels(mainDockPanel, sessionsToResize);
                return;
            }

            // Let the RDP control finish moving the session back into its panel before the panel moves
            mainDockPanel.BeginInvoke((Action)(() =>
            {
                try
                {
                    DockFloatingContentsOfAllDockPanels(mainDockPanel);
                    ResizeSessionsToTheirPanels(mainDockPanel, sessionsToResize);
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionMessage(Language.DockAllFloatingPanels, ex, logOnly: false);
                }
            }));
        }

        /// <summary>
        /// True if any panel or connection tab is floating, or any RDP session is full screen.
        /// </summary>
        public static bool HasFloatingPanels(DockPanel mainDockPanel)
        {
            return GetDockPanels(mainDockPanel).Any(dockPanel => GetFloatingContents(dockPanel).Any()) ||
                   GetRdpSessionHosts(mainDockPanel).Any(host => IsFullscreen(host.Session));
        }

        /// <summary>
        /// Recovers what a display change left out of reach:
        /// <list type="bullet">
        /// <item>An RDP session that is full screen on a screen that is gone (or whose floating panel or tab
        /// is off screen) leaves full screen, and its floating tab and panel are docked again, the same as
        /// Dock all floating panels does for them.</item>
        /// <item>Any other floating window whose title bar can't be reached is moved onto the nearest screen.
        /// For a minimized window this is the position it will be restored to.</item>
        /// </list>
        /// </summary>
        public static void MoveOffscreenWindowsIntoView(DockPanel mainDockPanel)
        {
            if (mainDockPanel == null || mainDockPanel.IsDisposed) return;

            Rectangle[] screens = Screen.AllScreens.Select(screen => screen.Bounds).ToArray();
            Log($"Checking floating panels. Screens: {string.Join(", ", screens.Select(Format))}");

            RdpSessionHost[] lostSessions = GetRdpSessionHosts(mainDockPanel)
                .Where(host => IsFullscreen(host.Session) &&
                               (IsFullscreenScreenGone(host.Session.FullscreenScreenBounds, screens) ||
                                GetFloatWindows(host).Any(IsOffscreen)))
                .ToArray();

            // Tabs before panels, so a floated tab goes back into its panel before the panel is docked
            IDockContent[] contentsToDock = lostSessions
                .SelectMany(host => new IDockContent[] {host.Tab, host.Panel})
                .Where(content => content.DockHandler.DockState == DockState.Float)
                .Distinct()
                .ToArray();

            foreach (RdpSessionHost host in lostSessions)
            {
                string screen = host.Session.FullscreenScreenBounds is { } bounds ? Format(bounds) : "an unknown screen";
                Log($"'{host.Tab.TabText}' in panel '{host.Panel.TabText}' was full screen on {screen}, " +
                    "which is gone or off screen: leaving full screen and docking it");
                LeaveFullscreen(mainDockPanel, host);
            }

            foreach (DockPanel dockPanel in GetDockPanels(mainDockPanel))
            foreach (FloatWindow floatWindow in dockPanel.FloatWindows.ToArray())
            {
                if (!GetContents(floatWindow).Any(contentsToDock.Contains))
                    MoveIntoViewIfNeeded(floatWindow);
            }

            if (contentsToDock.Length == 0)
            {
                ResizeSessionsToTheirPanels(mainDockPanel, lostSessions);
                return;
            }

            // Let the RDP control finish moving the session back into its panel before the panel moves
            mainDockPanel.BeginInvoke((Action)(() =>
            {
                try
                {
                    foreach (IDockContent content in contentsToDock)
                    {
                        if (content is Control { IsDisposed: true } || content.DockHandler.DockState != DockState.Float)
                            continue;
                        Log($"Docking '{content.DockHandler.TabText}'");
                        Dock(content.DockHandler);
                    }

                    ResizeSessionsToTheirPanels(mainDockPanel, lostSessions);
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionMessage("Docking panels after a display change failed", ex);
                }
            }));
        }

        /// <summary>
        /// True if a session went full screen on a screen that no longer exists with the same bounds
        /// (unplugged, rearranged or resized), so its full screen window no longer fits any screen.
        /// </summary>
        public static bool IsFullscreenScreenGone(Rectangle? fullscreenScreenBounds,
                                                  IReadOnlyCollection<Rectangle> screenBounds)
        {
            if (fullscreenScreenBounds == null || screenBounds == null || screenBounds.Count == 0) return false;
            return !screenBounds.Contains(fullscreenScreenBounds.Value);
        }

        /// <summary>
        /// Runs <see cref="MoveOffscreenWindowsIntoView"/> if the user opted in.
        /// </summary>
        public static void MoveOffscreenWindowsIntoViewIfEnabled(DockPanel mainDockPanel)
        {
            if (!OptionsTabsPanelsPage.Default.MoveOffscreenPanelsIntoView) return;

            try
            {
                MoveOffscreenWindowsIntoView(mainDockPanel);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Moving off-screen panels into view failed", ex);
            }
        }

        /// <summary>
        /// If the user opted in, moves the window hosting <paramref name="content"/> into view when it is
        /// floating off screen. For a connection panel this also covers the connection tabs floated out of
        /// it, whether the panel itself is floating or docked.
        /// </summary>
        public static void MoveIntoViewIfEnabled(IDockContent content)
        {
            if (!OptionsTabsPanelsPage.Default.MoveOffscreenPanelsIntoView) return;
            if (content == null) return;

            try
            {
                foreach (FloatWindow floatWindow in GetFloatWindows(content).ToArray())
                    MoveIntoViewIfNeeded(floatWindow);
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Moving off-screen panel into view failed", ex);
            }
        }

        /// <summary>
        /// Watches for display changes (monitors added/removed, resolution changes) and
        /// moves off-screen floating windows into view afterwards if the user opted in.
        /// Must be called from the UI thread.
        /// </summary>
        public static void StartWatchingDisplayChanges(DockPanel mainDockPanel)
        {
            if (_displayChangeTimer != null) return;

            _watchedDockPanel = mainDockPanel;
            _displayChangeTimer = new Timer {Interval = DisplayChangeSettleMilliseconds};
            _displayChangeTimer.Tick += DisplayChangeTimer_Tick;
            SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;
        }

        public static void StopWatchingDisplayChanges()
        {
            SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
            _displayChangeTimer?.Dispose();
            _displayChangeTimer = null;
            _watchedDockPanel = null;
            _fullscreenExitTimer?.Dispose();
            _fullscreenExitTimer = null;
            PendingFullscreenExits.Clear();
        }

        private static void SystemEvents_DisplaySettingsChanged(object sender, EventArgs e)
        {
            DockPanel dockPanel = _watchedDockPanel;
            if (dockPanel == null || dockPanel.IsDisposed) return;

            // SystemEvents.DisplaySettingsChanged can fire on a non-UI thread
            if (dockPanel.InvokeRequired)
                dockPanel.BeginInvoke((Action)RestartDisplayChangeTimer);
            else
                RestartDisplayChangeTimer();
        }

        private static void RestartDisplayChangeTimer()
        {
            if (_displayChangeTimer == null) return;
            _displayChangeTimer.Stop();
            _displayChangeTimer.Start();
        }

        private static void DisplayChangeTimer_Tick(object sender, EventArgs e)
        {
            _displayChangeTimer?.Stop();
            Log("Display settings changed");
            MoveOffscreenWindowsIntoViewIfEnabled(_watchedDockPanel);
        }

        /// <summary>
        /// Returns <paramref name="bounds"/> unchanged if enough of its draggable title bar is on one of the
        /// <paramref name="workingAreas"/>; otherwise returns bounds moved (and shrunk if needed) to fit
        /// entirely inside the nearest working area.
        /// </summary>
        /// <param name="captionButtonsWidth">
        /// Width of the minimize/maximize/close buttons at the right end of the title bar. They can't be used
        /// to drag the window, so they don't count towards the visible part of the title bar.
        /// </param>
        /// <param name="minVisibleWidth">How much of the draggable title bar must be on one screen.</param>
        public static Rectangle GetBoundsInView(Rectangle bounds, IReadOnlyCollection<Rectangle> workingAreas,
                                                int titleBarHeight, int captionButtonsWidth = 0,
                                                int minVisibleWidth = MinVisibleTitleBarWidth)
        {
            if (workingAreas == null || workingAreas.Count == 0) return bounds;
            if (IsTitleBarReachable(bounds, workingAreas, titleBarHeight, captionButtonsWidth, minVisibleWidth))
                return bounds;

            Point titleBarCenter = new(bounds.X + bounds.Width / 2, bounds.Y + titleBarHeight / 2);
            Rectangle target = workingAreas.OrderBy(area => DistanceSquared(area, titleBarCenter)).First();

            int width = Math.Min(bounds.Width, target.Width);
            int height = Math.Min(bounds.Height, target.Height);
            int x = Math.Clamp(bounds.X, target.Left, target.Right - width);
            int y = Math.Clamp(bounds.Y, target.Top, target.Bottom - height);
            return new Rectangle(x, y, width, height);
        }

        private static void MoveIntoViewIfNeeded(Form window)
        {
            if (!TryGetBoundsInView(window, out Rectangle bounds, out Rectangle newBounds, out bool minimized))
                return;

            Log($"Moving floating window '{window.Text}'{(minimized ? " (minimized: its restore position)" : "")} " +
                $"from {Format(bounds)} to {Format(newBounds)}");

            if (minimized)
                SetRestoreBounds(window, newBounds);
            else
                window.Bounds = newBounds;
        }

        private static bool IsOffscreen(Form window)
        {
            return TryGetBoundsInView(window, out _, out _, out _);
        }

        /// <summary>
        /// True if the window's title bar can't be reached, with its current bounds (for a minimized window, the
        /// bounds it will be restored to) and the bounds that would bring it into view.
        /// </summary>
        private static bool TryGetBoundsInView(Form window, out Rectangle bounds, out Rectangle newBounds,
                                               out bool minimized)
        {
            bounds = newBounds = Rectangle.Empty;
            minimized = false;
            if (window == null || window.IsDisposed || !window.IsHandleCreated || !window.Visible) return false;

            // Ask Windows rather than Form.WindowState: Windows minimizes the windows on a monitor that is
            // disconnected, and a minimized window's bounds are the small placeholder it shows instead
            if (IsZoomed(window.Handle)) return false;
            minimized = IsIconic(window.Handle);

            int titleBarHeight;
            int captionButtonsWidth;
            if (minimized)
            {
                if (!TryGetRestoreBounds(window, out bounds)) return false;
                uint dpi = (uint)window.DeviceDpi;
                titleBarHeight = GetSystemMetricsForDpi(SmCyCaption, dpi) + GetSystemMetricsForDpi(SmCyFrame, dpi) +
                                 GetSystemMetricsForDpi(SmCxPaddedBorder, dpi);
                captionButtonsWidth = GetCaptionButtonsWidthFromMetrics(window);
            }
            else
            {
                bounds = window.Bounds;
                // Measure the real frame, which depends on the border style and the DPI of the window's monitor
                titleBarHeight = window.RectangleToScreen(window.ClientRectangle).Top - bounds.Top;
                captionButtonsWidth = GetCaptionButtonsWidth(window);
            }

            Rectangle[] workingAreas = Screen.AllScreens.Select(screen => screen.WorkingArea).ToArray();
            int minVisibleWidth = MinVisibleTitleBarWidth * window.DeviceDpi / 96;
            newBounds = GetBoundsInView(bounds, workingAreas, titleBarHeight, captionButtonsWidth, minVisibleWidth);
            return newBounds != bounds;
        }

        /// <summary>
        /// Where a minimized window will be restored to, in screen coordinates.
        /// </summary>
        private static bool TryGetRestoreBounds(Form window, out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            WindowPlacement placement = new() {Length = Marshal.SizeOf<WindowPlacement>()};
            if (!GetWindowPlacement(window.Handle, ref placement)) return false;

            Point offset = GetWorkspaceOffset(window);
            Win32Rect normal = placement.NormalPosition;
            bounds = Rectangle.FromLTRB(normal.Left + offset.X, normal.Top + offset.Y,
                                        normal.Right + offset.X, normal.Bottom + offset.Y);
            return bounds.Width > 0 && bounds.Height > 0;
        }

        private static void SetRestoreBounds(Form window, Rectangle bounds)
        {
            WindowPlacement placement = new() {Length = Marshal.SizeOf<WindowPlacement>()};
            if (!GetWindowPlacement(window.Handle, ref placement)) return;

            Point offset = GetWorkspaceOffset(window);
            placement.NormalPosition = new Win32Rect
            {
                Left = bounds.Left - offset.X, Top = bounds.Top - offset.Y,
                Right = bounds.Right - offset.X, Bottom = bounds.Bottom - offset.Y
            };
            SetWindowPlacement(window.Handle, ref placement);
        }

        /// <summary>
        /// The restore position in WINDOWPLACEMENT is relative to the primary monitor's working area,
        /// unless the window is a tool window.
        /// </summary>
        private static Point GetWorkspaceOffset(Form window)
        {
            if ((GetWindowLong(window.Handle, GwlExStyle) & WsExToolWindow) != 0) return Point.Empty;
            Screen primary = Screen.PrimaryScreen;
            if (primary == null) return Point.Empty;
            return new Point(primary.WorkingArea.Left - primary.Bounds.Left, primary.WorkingArea.Top - primary.Bounds.Top);
        }

        private static void Log(string message)
        {
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, $"[FloatingPanelRecovery] {message}", true);
        }

        private static string Format(Rectangle bounds)
        {
            return $"({bounds.X},{bounds.Y} {bounds.Width}x{bounds.Height})";
        }

        private static bool IsFullscreen(RdpProtocol session)
        {
            try
            {
                return session.Fullscreen;
            }
            catch
            {
                // the ActiveX control may already be gone
                return false;
            }
        }

        /// <summary>
        /// An RDP session with the connection tab and the connection panel it is in.
        /// </summary>
        private sealed record RdpSessionHost(ConnectionWindow Panel, ConnectionTab Tab, RdpProtocol Session);

        /// <summary>
        /// The RDP sessions in every connection panel, including tabs floated out of a panel.
        /// </summary>
        private static RdpSessionHost[] GetRdpSessionHosts(DockPanel mainDockPanel)
        {
            if (mainDockPanel == null || mainDockPanel.IsDisposed) return Array.Empty<RdpSessionHost>();

            var hosts = new List<RdpSessionHost>();
            foreach (ConnectionWindow panel in mainDockPanel.Contents.OfType<ConnectionWindow>().ToArray())
            {
                if (panel.IsDisposed) continue;
                foreach (ConnectionTab tab in panel.connDock.Contents.OfType<ConnectionTab>().ToArray())
                {
                    if (!tab.IsDisposed && InterfaceControl.FindInterfaceControl(tab)?.Protocol is RdpProtocol session)
                        hosts.Add(new RdpSessionHost(panel, tab, session));
                }
            }

            return hosts.ToArray();
        }

        /// <summary>
        /// The floating windows a session is shown in: its tab's, if the tab is floated out of the panel,
        /// and its panel's, if the panel is floating.
        /// </summary>
        private static IEnumerable<FloatWindow> GetFloatWindows(RdpSessionHost host)
        {
            foreach (IDockContent content in new IDockContent[] {host.Tab, host.Panel})
            {
                DockContentHandler handler = content.DockHandler;
                if (handler.DockState == DockState.Float && handler.FloatPane?.FloatWindow is { } floatWindow)
                    yield return floatWindow;
            }
        }

        private static IEnumerable<IDockContent> GetContents(FloatWindow floatWindow)
        {
            return floatWindow.NestedPanes.SelectMany(pane => pane.Contents).ToArray();
        }

        private static int GetCaptionButtonsWidth(Form window)
        {
            if (!window.ControlBox) return 0;

            // Ask DWM where the buttons actually are (relative to the window rectangle)
            if (DwmGetWindowAttribute(window.Handle, DwmwaCaptionButtonBounds, out Win32Rect buttons,
                                      Marshal.SizeOf<Win32Rect>()) == 0 && buttons.Right > buttons.Left)
                return Math.Max(0, window.Width - buttons.Left);

            return GetCaptionButtonsWidthFromMetrics(window);
        }

        private static int GetCaptionButtonsWidthFromMetrics(Form window)
        {
            if (!window.ControlBox) return 0;

            // Close, plus minimize and maximize unless both are hidden
            int buttonCount = window.MinimizeBox || window.MaximizeBox ? 3 : 1;
            return buttonCount * GetSystemMetricsForDpi(SmCxSize, (uint)window.DeviceDpi);
        }

        private static bool IsTitleBarReachable(Rectangle bounds, IEnumerable<Rectangle> workingAreas,
                                                int titleBarHeight, int captionButtonsWidth, int minVisibleWidth)
        {
            // Only the part of the title bar left of the caption buttons can be used to drag the window
            int draggableWidth = Math.Max(1, bounds.Width - Math.Max(0, captionButtonsWidth));
            Rectangle titleBar = new(bounds.X, bounds.Y, draggableWidth, Math.Max(1, titleBarHeight));
            minVisibleWidth = Math.Max(1, Math.Min(minVisibleWidth, titleBar.Width));
            int minVisibleHeight = Math.Max(1, titleBar.Height / 2);

            return workingAreas.Any(area =>
            {
                Rectangle visible = Rectangle.Intersect(area, titleBar);
                return visible.Width >= minVisibleWidth && visible.Height >= minVisibleHeight;
            });
        }

        private static long DistanceSquared(Rectangle area, Point point)
        {
            long dx = Math.Max(0, Math.Max(area.Left - point.X, point.X - (area.Right - 1)));
            long dy = Math.Max(0, Math.Max(area.Top - point.Y, point.Y - (area.Bottom - 1)));
            return dx * dx + dy * dy;
        }

        /// <summary>
        /// Docking changes the size of a panel without resizing a window its sessions follow, and a session
        /// leaving full screen while its panel was still floating sized itself to that floating panel. Tell
        /// each session it was resized once the docked layout is in place, so it fits its panel again.
        /// </summary>
        private static void ResizeSessionsToTheirPanels(DockPanel mainDockPanel, IReadOnlyCollection<RdpSessionHost> hosts)
        {
            if (hosts.Count == 0 || mainDockPanel.FindForm() is not { } mainForm) return;

            mainDockPanel.BeginInvoke((Action)(() =>
            {
                foreach (RdpSessionHost host in hosts)
                {
                    if (host.Tab.IsDisposed || host.Panel.IsDisposed) continue;
                    try
                    {
                        InterfaceControl interfaceControl = InterfaceControl.FindInterfaceControl(host.Tab);
                        Log($"Resizing '{host.Tab.TabText}' to fit panel '{host.Panel.TabText}' ({interfaceControl?.Size.Width}x{interfaceControl?.Size.Height}, " +
                            $"resolution {interfaceControl?.Info?.Resolution}, automatic resize {interfaceControl?.Info?.AutomaticResize})");
                        host.Session.HostResizeEnd(mainForm, EventArgs.Empty);
                    }
                    catch (Exception ex)
                    {
                        Runtime.MessageCollector.AddExceptionMessage($"Resizing '{host.Tab.TabText}' after docking failed", ex);
                    }
                }
            }));
        }

        /// <summary>
        /// Takes a session out of full screen, and keeps checking that it really left until it has.
        /// </summary>
        /// <returns>True if the session was full screen.</returns>
        private static bool LeaveFullscreen(DockPanel mainDockPanel, RdpSessionHost host)
        {
            Rectangle? fullscreenScreen = host.Session.FullscreenScreenBounds;
            if (!host.Session.ExitFullscreen()) return false;

            PendingFullscreenExits.RemoveAll(pending => pending.Host.Session == host.Session);
            PendingFullscreenExits.Add(new PendingFullscreenExit(mainDockPanel, host, fullscreenScreen));
            if (_fullscreenExitTimer == null)
            {
                _fullscreenExitTimer = new Timer {Interval = FullscreenExitCheckMilliseconds};
                _fullscreenExitTimer.Tick += FullscreenExitTimer_Tick;
            }

            _fullscreenExitTimer.Start();
            return true;
        }

        private static void FullscreenExitTimer_Tick(object sender, EventArgs e)
        {
            foreach (PendingFullscreenExit pending in PendingFullscreenExits.ToArray())
            {
                try
                {
                    if (CheckFullscreenExit(pending))
                        PendingFullscreenExits.Remove(pending);
                }
                catch (Exception ex)
                {
                    PendingFullscreenExits.Remove(pending);
                    Runtime.MessageCollector.AddExceptionMessage(
                        $"Taking '{pending.Host.Tab.TabText}' out of full screen failed", ex);
                }
            }

            if (PendingFullscreenExits.Count == 0)
                _fullscreenExitTimer?.Stop();
        }

        /// <summary>
        /// Asks a session that is still full screen to leave it again.
        /// </summary>
        /// <returns>True when there is nothing more to do for this session.</returns>
        private static bool CheckFullscreenExit(PendingFullscreenExit pending)
        {
            RdpSessionHost host = pending.Host;
            if (host.Tab.IsDisposed || host.Panel.IsDisposed || pending.MainDockPanel.IsDisposed) return true;

            if (!IsFullscreen(host.Session))
            {
                if (pending.Attempts > 0)
                {
                    Log($"'{host.Tab.TabText}' left full screen after {pending.Attempts} more attempt(s)");
                    ResizeSessionsToTheirPanels(pending.MainDockPanel, new[] {host});
                }

                LogLeftoverFullscreenWindows(host, pending.FullscreenScreen);
                return true;
            }

            if (DateTime.Now - pending.Since > FullscreenExitRetryLimit)
            {
                Log($"'{host.Tab.TabText}' is still full screen after {FullscreenExitRetryLimit.TotalMinutes:0} minutes " +
                    $"(connected: {host.Session.IsConnected}), giving up");
                return true;
            }

            pending.Attempts++;
            if (pending.Attempts == 1 || pending.Attempts % 15 == 0)
                Log($"'{host.Tab.TabText}' is still full screen (connected: {host.Session.IsConnected}), asking it to leave again");
            host.Session.ExitFullscreen();
            return false;
        }

        /// <summary>
        /// Logs any window the RDP control left behind the size of the full screen it was in, to diagnose a
        /// session that reports it left full screen but is still shown outside its panel.
        /// </summary>
        private static void LogLeftoverFullscreenWindows(RdpSessionHost host, Rectangle? fullscreenScreen)
        {
            uint threadId = GetCurrentThreadId();
            EnumWindows((hWnd, lParam) =>
            {
                if (GetWindowThreadProcessId(hWnd, IntPtr.Zero) != threadId || !IsWindowVisible(hWnd) ||
                    Control.FromHandle(hWnd) != null || !GetWindowRect(hWnd, out Win32Rect rect))
                    return true;

                Rectangle bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                if (bounds.Size == fullscreenScreen?.Size || bounds == Screen.FromHandle(hWnd).Bounds)
                {
                    var className = new StringBuilder(256);
                    GetClassName(hWnd, className, className.Capacity);
                    Log($"'{host.Tab.TabText}' left full screen, but window '{className}' {Format(bounds)} " +
                        $"(full screen was {(fullscreenScreen is { } screen ? Format(screen) : "unknown")}) is still shown");
                }

                return true;
            }, IntPtr.Zero);
        }

        private sealed class PendingFullscreenExit
        {
            public PendingFullscreenExit(DockPanel mainDockPanel, RdpSessionHost host, Rectangle? fullscreenScreen)
            {
                MainDockPanel = mainDockPanel;
                Host = host;
                FullscreenScreen = fullscreenScreen;
            }

            public DockPanel MainDockPanel { get; }
            public RdpSessionHost Host { get; }
            public Rectangle? FullscreenScreen { get; }
            public DateTime Since { get; } = DateTime.Now;
            public int Attempts { get; set; }
        }

        private static void DockFloatingContentsOfAllDockPanels(DockPanel mainDockPanel)
        {
            if (mainDockPanel == null || mainDockPanel.IsDisposed) return;

            foreach (DockPanel dockPanel in GetDockPanels(mainDockPanel).ToArray())
                DockFloatingContents(dockPanel);
        }

        private static void DockFloatingContents(DockPanel dockPanel)
        {
            IDockContent[] floatingContents = GetFloatingContents(dockPanel).ToArray();
            if (floatingContents.Length == 0) return;

            dockPanel.SuspendLayout(true);
            try
            {
                foreach (IDockContent content in floatingContents)
                    Dock(content.DockHandler);
            }
            finally
            {
                dockPanel.ResumeLayout(true, true);
            }
        }

        private static void Dock(DockContentHandler handler)
        {
            // Same as double clicking the floating window's title bar: return to the pane it was floated from
            if (handler.CheckDockState(false) != DockState.Unknown)
            {
                handler.IsFloat = false;
                return;
            }

            // It has no pane to return to (e.g. a panel that was created floating)
            foreach (DockState dockState in new[] {DockState.Document, DockState.DockLeft})
            {
                if (!handler.IsDockStateValid(dockState)) continue;
                handler.DockState = dockState;
                return;
            }
        }

        private static IEnumerable<FloatWindow> GetFloatWindows(IDockContent content)
        {
            DockContentHandler handler = content.DockHandler;
            if (handler.DockState == DockState.Float && handler.FloatPane?.FloatWindow is { } floatWindow)
                yield return floatWindow;

            // Tabs floated out of a connection panel float in the panel's own dock panel
            if (content is ConnectionWindow { IsDisposed: false } connectionWindow)
            {
                foreach (FloatWindow tabFloatWindow in connectionWindow.connDock.FloatWindows)
                    yield return tabFloatWindow;
            }
        }

        private static IEnumerable<IDockContent> GetFloatingContents(DockPanel dockPanel)
        {
            return dockPanel.Contents.Where(content => content.DockHandler.DockState == DockState.Float);
        }

        /// <summary>
        /// The main window's dock panel plus the dock panel inside each connection panel,
        /// which hosts the connection tabs and any tabs floated out of it.
        /// </summary>
        private static IEnumerable<DockPanel> GetDockPanels(DockPanel mainDockPanel)
        {
            if (mainDockPanel == null || mainDockPanel.IsDisposed) yield break;

            yield return mainDockPanel;

            foreach (ConnectionWindow connectionWindow in mainDockPanel.Contents.OfType<ConnectionWindow>().ToArray())
            {
                if (!connectionWindow.IsDisposed)
                    yield return connectionWindow.connDock;
            }
        }

        private const int DwmwaCaptionButtonBounds = 5;
        private const int SmCyCaption = 4;
        private const int SmCyFrame = 33;
        private const int SmCxSize = 30;
        private const int SmCxPaddedBorder = 92;
        private const int GwlExStyle = -20;
        private const int WsExToolWindow = 0x80;

        [StructLayout(LayoutKind.Sequential)]
        private struct Win32Point
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowPlacement
        {
            public int Length;
            public int Flags;
            public int ShowCmd;
            public Win32Point MinPosition;
            public Win32Point MaxPosition;
            public Win32Rect NormalPosition;
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowPlacement(IntPtr hWnd, ref WindowPlacement lpwndpl);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPlacement(IntPtr hWnd, ref WindowPlacement lpwndpl);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        // NativeMethods.RECT declares its fields as long, which doesn't match the Win32 RECT layout
        [StructLayout(LayoutKind.Sequential)]
        private struct Win32Rect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out Win32Rect pvAttribute,
                                                        int cbAttribute);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out Win32Rect lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    }
}
