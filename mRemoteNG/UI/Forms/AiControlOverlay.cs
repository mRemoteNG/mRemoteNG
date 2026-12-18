using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;

namespace mRemoteNG.UI.Forms
{
    /// <summary>
    /// An orange frame with an "AI agent in control" banner around a session while an AI agent drives it
    /// through the MCP server (Tools.RdpMcpServer). It stays up until <see cref="ShowFor"/> after the last action.
    /// </summary>
    /// <remarks>
    /// A see-through, click-through window of its own, drawn just outside the session: changing the session's
    /// own layout would resize the remote desktop, and drawing over it would show up in the agent's screenshots.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    internal sealed class AiControlOverlay : Form
    {
        private const int Thickness = 4;
        private const int BannerHeight = 20;
        private static readonly TimeSpan ShowFor = TimeSpan.FromSeconds(30);
        private static readonly Color FrameColor = Color.FromArgb(255, 140, 0);
        private static readonly Dictionary<Control, AiControlOverlay> Overlays = new();

        private readonly Control _session;
        private readonly Timer _timer = new() { Interval = 200 };
        private readonly Stopwatch _sinceLastAction = new();

        /// <summary>Shows or keeps up the frame around <paramref name="session"/>. UI thread only.</summary>
        internal static void Touch(Control session)
        {
            if (!Overlays.TryGetValue(session, out AiControlOverlay overlay) || overlay.IsDisposed)
                Overlays[session] = overlay = new AiControlOverlay(session);
            overlay._sinceLastAction.Restart();
            overlay.Follow();
        }

        private AiControlOverlay(Control session)
        {
            _session = session;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta; // everything but the frame is see-through
            Font = new Font("Segoe UI", 8.25F, FontStyle.Bold);
            ResizeRedraw = true;

            _timer.Tick += (_, _) => Follow();
            _timer.Start();
            session.Disposed += (_, _) =>
            {
                Overlays.Remove(session);
                Close();
            };
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x8000000;
                CreateParams createParams = base.CreateParams;
                // Clicks go through to whatever is underneath; never takes focus; not in Alt+Tab.
                createParams.ExStyle |= WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return createParams;
            }
        }

        /// <summary>Keeps the frame on the session as it moves, and hides it with the session's tab or the timeout.</summary>
        private void Follow()
        {
            Form window = _session.TopLevelControl as Form;
            bool show = _sinceLastAction.Elapsed < ShowFor && _session.Visible &&
                        window is { WindowState: not FormWindowState.Minimized };
            if (!show)
            {
                if (Visible) Hide();
                return;
            }

            Rectangle session = _session.RectangleToScreen(_session.ClientRectangle);
            Rectangle bounds = Rectangle.FromLTRB(session.Left - Thickness, session.Top - BannerHeight,
                                                  session.Right + Thickness, session.Bottom + Thickness);
            if (Bounds != bounds) Bounds = bounds;
            if (Visible) return;
            Owner = window; // stays just above mRemoteNG, not above every application
            Show();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using SolidBrush frame = new(FrameColor);
            Graphics graphics = e.Graphics;
            // Sides and bottom around the session, and the top band that holds the banner.
            graphics.FillRectangle(frame, 0, BannerHeight - Thickness, Thickness, Height);
            graphics.FillRectangle(frame, Width - Thickness, BannerHeight - Thickness, Thickness, Height);
            graphics.FillRectangle(frame, 0, Height - Thickness, Width, Thickness);
            graphics.FillRectangle(frame, 0, BannerHeight - Thickness, Width, Thickness);

            const string caption = "AI agent in control";
            Size text = TextRenderer.MeasureText(caption, Font);
            Rectangle banner = new((Width - text.Width) / 2 - 8, 0, text.Width + 16, BannerHeight);
            graphics.FillRectangle(frame, banner);
            TextRenderer.DrawText(graphics, caption, Font, banner, Color.White, FrameColor,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Dispose();
            base.OnFormClosed(e);
        }
    }
}
