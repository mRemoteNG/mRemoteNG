using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Forms;
using Microsoft.Win32;
using mRemoteNG.App;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol.RDP;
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
            foreach (RdpProtocol session in GetRdpSessions(mainDockPanel).ToArray())
                leftFullscreen |= session.ExitFullscreen();

            if (!leftFullscreen)
            {
                DockFloatingContentsOfAllDockPanels(mainDockPanel);
                return;
            }

            // Let the RDP control finish moving the session back into its panel before the panel moves
            mainDockPanel.BeginInvoke((Action)(() =>
            {
                try
                {
                    DockFloatingContentsOfAllDockPanels(mainDockPanel);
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
                   GetRdpSessions(mainDockPanel).Any(IsFullscreen);
        }

        /// <summary>
        /// Moves every floating window whose title bar is not reachable back onto the nearest screen, and
        /// takes RDP sessions out of full screen when the screen they were full screen on is gone or their
        /// panel had to be moved.
        /// </summary>
        public static void MoveOffscreenWindowsIntoView(DockPanel mainDockPanel)
        {
            foreach (DockPanel dockPanel in GetDockPanels(mainDockPanel))
            foreach (FloatWindow floatWindow in dockPanel.FloatWindows.ToArray())
            {
                if (MoveIntoViewIfNeeded(floatWindow))
                    ExitFullscreen(GetRdpSessions(floatWindow));
            }

            Rectangle[] screens = Screen.AllScreens.Select(screen => screen.Bounds).ToArray();
            ExitFullscreen(GetRdpSessions(mainDockPanel)
                               .Where(session => IsFullscreenScreenGone(session.FullscreenScreenBounds, screens)));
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
                {
                    if (MoveIntoViewIfNeeded(floatWindow))
                        ExitFullscreen(GetRdpSessions(floatWindow));
                }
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

        /// <summary>
        /// Returns true if the window was moved.
        /// </summary>
        private static bool MoveIntoViewIfNeeded(Form window)
        {
            if (window == null || window.IsDisposed || !window.Visible) return false;
            if (window.WindowState != FormWindowState.Normal) return false;

            Rectangle bounds = window.Bounds;
            Rectangle[] workingAreas = Screen.AllScreens.Select(screen => screen.WorkingArea).ToArray();

            // Measure the real frame, which depends on the border style and the DPI of the window's monitor
            int titleBarHeight = window.RectangleToScreen(window.ClientRectangle).Top - bounds.Top;
            int minVisibleWidth = MinVisibleTitleBarWidth * window.DeviceDpi / 96;

            Rectangle newBounds = GetBoundsInView(bounds, workingAreas, titleBarHeight,
                                                  GetCaptionButtonsWidth(window), minVisibleWidth);
            if (newBounds == bounds) return false;

            window.Bounds = newBounds;
            return true;
        }

        private static void ExitFullscreen(IEnumerable<RdpProtocol> sessions)
        {
            foreach (RdpProtocol session in sessions.ToArray())
                session.ExitFullscreen();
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
        /// The RDP sessions in every connection panel, including tabs floated out of a panel.
        /// </summary>
        private static IEnumerable<RdpProtocol> GetRdpSessions(DockPanel mainDockPanel)
        {
            return GetDockPanels(mainDockPanel).Skip(1).SelectMany(GetRdpSessionsOfDockPanel);
        }

        /// <summary>
        /// The RDP sessions shown in a floating window: a floating connection panel or connection tab.
        /// </summary>
        private static IEnumerable<RdpProtocol> GetRdpSessions(FloatWindow floatWindow)
        {
            foreach (IDockContent content in floatWindow.NestedPanes.SelectMany(pane => pane.Contents).ToArray())
            {
                switch (content)
                {
                    case ConnectionWindow { IsDisposed: false } connectionWindow:
                        foreach (RdpProtocol session in GetRdpSessionsOfDockPanel(connectionWindow.connDock))
                            yield return session;
                        break;
                    case ConnectionTab { IsDisposed: false } tab
                        when InterfaceControl.FindInterfaceControl(tab)?.Protocol is RdpProtocol session:
                        yield return session;
                        break;
                }
            }
        }

        private static IEnumerable<RdpProtocol> GetRdpSessionsOfDockPanel(DockPanel connectionDockPanel)
        {
            return connectionDockPanel.Contents.OfType<ConnectionTab>()
                                      .Where(tab => !tab.IsDisposed)
                                      .Select(tab => InterfaceControl.FindInterfaceControl(tab)?.Protocol)
                                      .OfType<RdpProtocol>();
        }

        private static int GetCaptionButtonsWidth(Form window)
        {
            if (!window.ControlBox) return 0;

            // Ask DWM where the buttons actually are (relative to the window rectangle)
            if (DwmGetWindowAttribute(window.Handle, DwmwaCaptionButtonBounds, out Win32Rect buttons,
                                      Marshal.SizeOf<Win32Rect>()) == 0 && buttons.Right > buttons.Left)
                return Math.Max(0, window.Width - buttons.Left);

            // Fall back to the system metrics: close, plus minimize and maximize unless both are hidden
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
        private const int SmCxSize = 30;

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
    }
}
