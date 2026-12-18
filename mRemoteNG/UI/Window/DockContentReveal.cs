using System.Runtime.Versioning;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI.Window
{
    /// <summary>Brings a tool window into view so that something in it can take the keyboard focus.</summary>
    [SupportedOSPlatform("windows")]
    internal static class DockContentReveal
    {
        /// <summary>
        /// Shows the window if it is hidden, slides it out if it is auto-hidden, and activates it.
        /// </summary>
        /// <remarks>
        /// <see cref="DockContent.Activate"/> alone does neither: it does nothing for a hidden window, and
        /// for an auto-hidden one it returns unless the window is already the one that is slid out.
        /// A control in a window that is not showing cannot take the focus.
        /// </remarks>
        internal static void Reveal(DockContent content)
        {
            if (content == null || content.IsDisposed)
                return;

            DockPanel dockPanel = content.DockPanel;
            if (dockPanel == null)
                return;

            if (content.IsHidden)
                content.Show(dockPanel);

            if (IsAutoHide(content.DockState))
                dockPanel.ActiveAutoHideContent = content;

            content.Activate();
        }

        internal static bool IsAutoHide(DockState dockState)
        {
            return dockState is DockState.DockLeftAutoHide or DockState.DockRightAutoHide or
                                DockState.DockTopAutoHide or DockState.DockBottomAutoHide;
        }
    }
}