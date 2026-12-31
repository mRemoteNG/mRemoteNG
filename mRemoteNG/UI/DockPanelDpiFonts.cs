using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI
{
    /// <summary>
    /// Keeps the text DockPanelSuite draws itself (panel captions, panel and document tabs,
    /// auto-hide tabs) at the size of the monitor the dock panel is on.
    /// </summary>
    /// <remarks>
    /// DockPanelSuite takes that font from <see cref="SystemFonts.MenuFont"/> once and draws it
    /// straight onto its controls. A font in points is always turned into pixels with the system
    /// DPI (the DPI of the primary monitor at sign-in), so on a monitor with another scale the
    /// text keeps the primary monitor's size. Windows Forms avoids this for control fonts by
    /// resizing them when the DPI of the window changes; this class does the same for the
    /// DockPanelSuite fonts.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    public static class DockPanelDpiFonts
    {
        /// <summary>
        /// Returns the point size that is drawn at <paramref name="targetDpi"/> as large as
        /// <paramref name="sizeInPoints"/> is at <paramref name="systemDpi"/>.
        /// </summary>
        public static float ScaleFontSize(float sizeInPoints, int targetDpi, int systemDpi)
        {
            if (targetDpi <= 0 || systemDpi <= 0 || targetDpi == systemDpi)
                return sizeInPoints;

            return sizeInPoints * targetDpi / systemDpi;
        }

        /// <summary>
        /// The DPI that fonts in points are converted to pixels with.
        /// </summary>
        public static int GetSystemDpi()
        {
            using Graphics graphics = Graphics.FromHwnd(IntPtr.Zero);
            return (int)Math.Round(graphics.DpiX);
        }

        /// <summary>
        /// Sets the caption and tab fonts of <paramref name="theme"/> for a dock panel on a
        /// monitor with <paramref name="targetDpi"/>.
        /// </summary>
        /// <returns><c>true</c> when a font was changed, so the dock panel needs a new layout.</returns>
        public static bool ApplyTo(ThemeBase theme, int targetDpi)
        {
            return ApplyTo(theme, targetDpi, GetSystemDpi());
        }

        internal static bool ApplyTo(ThemeBase theme, int targetDpi, int systemDpi)
        {
            DockPanelSkin skin = theme?.Skin;
            if (skin == null)
                return false;

            using Font baseFont = SystemFonts.MenuFont;
            if (baseFont == null)
                return false;

            float size = ScaleFontSize(baseFont.SizeInPoints, targetDpi, systemDpi);
            bool changed = false;

            if (skin.DockPaneStripSkin != null && !Matches(skin.DockPaneStripSkin.TextFont, baseFont, size))
            {
                skin.DockPaneStripSkin.TextFont = CreateFont(baseFont, size);
                changed = true;
            }

            if (skin.AutoHideStripSkin != null && !Matches(skin.AutoHideStripSkin.TextFont, baseFont, size))
            {
                skin.AutoHideStripSkin.TextFont = CreateFont(baseFont, size);
                changed = true;
            }

            return changed;
        }

        /// <summary>
        /// Lays out and repaints <paramref name="dockPanel"/> after its fonts changed: the heights
        /// of the captions and tab strips depend on the font.
        /// </summary>
        public static void Relayout(DockPanel dockPanel)
        {
            if (dockPanel == null || dockPanel.IsDisposed)
                return;

            foreach (Control control in dockPanel.Controls)
            {
                if (control is AutoHideStripBase autoHideStrip)
                {
                    autoHideStrip.PerformLayout();
                    autoHideStrip.Invalidate(true);
                }
            }

            foreach (DockPane pane in dockPanel.Panes)
            {
                if (pane.IsDisposed) continue;
                pane.PerformLayout();
                pane.Invalidate(true);
            }

            dockPanel.PerformLayout();
            dockPanel.Invalidate(true);
        }

        // The replaced fonts are not disposed: the tab strips may still hold them while they paint.
        private static Font CreateFont(Font baseFont, float sizeInPoints)
        {
            return new Font(baseFont.FontFamily, sizeInPoints, baseFont.Style, GraphicsUnit.Point);
        }

        private static bool Matches(Font font, Font baseFont, float sizeInPoints)
        {
            return font != null
                   && font.Name == baseFont.Name
                   && font.Style == baseFont.Style
                   && Math.Abs(font.SizeInPoints - sizeInPoints) < 0.01f;
        }
    }
}
