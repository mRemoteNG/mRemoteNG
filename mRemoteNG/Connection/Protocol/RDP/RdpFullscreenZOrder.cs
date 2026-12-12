using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace mRemoteNG.Connection.Protocol.RDP
{
    /// <summary>
    /// Keeps full screen RDP windows in front when another mRemoteNG window is activated.
    /// </summary>
    /// <remarks>
    /// In full screen mode the RDP ActiveX control shows the session in its own top-level window.
    /// That window is not part of the main form's owner group. When the main form is activated,
    /// Windows brings the main form and every window it owns (e.g. floating connection panels)
    /// to the top of the z-order, which can cover a full screen session on another monitor with
    /// the now empty connection panel that hosted it. After such an activation we raise the
    /// full screen windows again, without activating them, on every monitor other than the one
    /// the user is working with.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    internal static class RdpFullscreenZOrder
    {
        private static readonly IntPtr HWND_TOP = IntPtr.Zero;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_NOOWNERZORDER = 0x0200;

        public static void RaiseFullscreenWindowsOnOtherScreens(Form activatedForm)
        {
            if (activatedForm == null || activatedForm.IsDisposed || !RdpProtocol.AnySessionInFullscreen())
                return;

            var screensToLeaveAlone = new List<Screen> { Screen.FromHandle(activatedForm.Handle) };
            var cursorScreen = Screen.FromPoint(Cursor.Position);
            if (!screensToLeaveAlone.Contains(cursorScreen))
                screensToLeaveAlone.Add(cursorScreen);

            var fullscreenWindows = GetFullscreenNativeWindowsOfCurrentThread();
            // EnumWindows returns top-to-bottom, so raise from the bottom to preserve relative order.
            for (var index = fullscreenWindows.Count - 1; index >= 0; index--)
            {
                var hWnd = fullscreenWindows[index];
                if (screensToLeaveAlone.Contains(Screen.FromHandle(hWnd)))
                    continue;

                SetWindowPos(hWnd, HWND_TOP, 0, 0, 0, 0,
                             SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
            }
        }

        /// <summary>
        /// Top-level windows of the UI thread that aren't WinForms windows (so were created by an
        /// ActiveX control) and exactly cover the monitor they are on, in top-to-bottom z-order.
        /// </summary>
        private static List<IntPtr> GetFullscreenNativeWindowsOfCurrentThread()
        {
            var result = new List<IntPtr>();
            var currentThreadId = GetCurrentThreadId();
            EnumWindows((hWnd, lParam) =>
            {
                if (GetWindowThreadProcessId(hWnd, IntPtr.Zero) == currentThreadId &&
                    IsWindowVisible(hWnd) && !IsIconic(hWnd) && Control.FromHandle(hWnd) == null &&
                    GetWindowRect(hWnd, out var rect))
                {
                    var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                    if (bounds == Screen.FromHandle(hWnd).Bounds)
                        result.Add(hWnd);
                }

                return true;
            }, IntPtr.Zero);
            return result;
        }

        #region Native

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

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
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy,
                                                uint uFlags);

        #endregion
    }
}
