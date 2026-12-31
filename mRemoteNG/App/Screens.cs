using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Messages;
using mRemoteNG.UI.Forms;
using mRemoteNG.UI.Window;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.App
{
    [SupportedOSPlatform("windows")]
    public static class Screens
    {
        [SupportedOSPlatform("windows")]
        public static void SendFormToScreen(Screen screen)
        {
            FrmMain frmMain = FrmMain.Default;
            bool wasMax = false;

            if (frmMain.WindowState == FormWindowState.Maximized)
            {
                wasMax = true;
                frmMain.WindowState = FormWindowState.Normal;
            }

            frmMain.Location = screen.Bounds.Location;

            if (wasMax)
            {
                frmMain.WindowState = FormWindowState.Maximized;
            }
        }

        public static void SendPanelToScreen(DockContent panel, Screen screen, bool rdpFullscreen = false)
        {
            panel.DockState = DockState.Float;
            Form floatWindow = panel.ParentForm;
            if (floatWindow == null) return;

            // The floating window is reused from the last time the panel floated, so it may still be minimized
            // (Windows minimizes windows whose monitor is disconnected) or maximized
            RestoreWindow(floatWindow);

            // move first so any per-monitor DPI rescale happens before we size the window
            floatWindow.Location = screen.WorkingArea.Location;
            floatWindow.Bounds = screen.WorkingArea;

            Screen windowScreen = Screen.FromControl(floatWindow);
            Log($"Sent '{panel.TabText}' to {screen.DeviceName} {screen.WorkingArea}: window at {floatWindow.Bounds} " +
                $"on {windowScreen.DeviceName}, minimized: {IsMinimized(floatWindow)}, state: {floatWindow.WindowState}");

            // RDP fullscreen uses whichever monitor the control is on, so this must come after the move
            if (rdpFullscreen)
                (panel as ConnectionWindow)?.EnterRdpFullscreen();
        }

        /// <summary>
        /// Brings a minimized or maximized window back to its normal state, so moving it moves the window
        /// itself rather than the position it would be restored to.
        /// </summary>
        private static void RestoreWindow(Form window)
        {
            bool minimized = IsMinimized(window);
            if (!minimized && window.WindowState == FormWindowState.Normal) return;

            Log($"Restoring the floating window of '{window.Text}' (minimized: {minimized}, state: {window.WindowState})");
            if (minimized)
                NativeMethods.ShowWindow(window.Handle, (int)NativeMethods.SW_RESTORE);
            if (window.WindowState != FormWindowState.Normal)
                window.WindowState = FormWindowState.Normal;
        }

        // Form.WindowState can miss that Windows minimized the window
        private static bool IsMinimized(Form window) =>
            window.IsHandleCreated && NativeMethods.IsIconic(window.Handle) != 0;

        private static void Log(string message) =>
            Runtime.MessageCollector?.AddMessage(MessageClass.InformationMsg, "[Send To] " + message, true);
    }
}