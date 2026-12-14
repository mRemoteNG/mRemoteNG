using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.Versioning;
using System.Windows.Forms;
using WeifenLuo.WinFormsUI.Docking;

namespace mRemoteNG.UI.Tabs
{
    /// <summary>
    /// Moves the main menu into the row of the top-left document (panel) tab strip, so the menu
    /// and the panel tabs share one row and the separate menu row is no longer needed.
    /// When no document tab strip is showing (for example when only one panel is open and
    /// "Always show panel tabs" is off), or when that strip is too narrow to fit the menu beside
    /// its tabs, the menu goes back to the toolbar row it came from.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class MainMenuTabStripHost
    {
        private readonly DockPanel _dockPanel;
        private readonly MenuStrip _menu;
        private readonly ToolStripPanel _homePanel;
        private readonly Func<bool> _lockToolbars;
        private readonly Dictionary<ToolStripItem, Padding> _savedItemMargins = new();
        private readonly HashSet<DockPaneStripNG> _watchedStrips = new();

        // Where the menu was in the toolbars before it moved into a tab strip.
        private ToolStripPanel _restorePanel;
        private Point _restoreLocation;

        private DockPaneStripNG _hostStrip;
        private bool _enabled;
        private bool _updatePending;
        private bool _moving;

        public MainMenuTabStripHost(DockPanel dockPanel, MenuStrip menu, ToolStripPanel homePanel, Func<bool> lockToolbars)
        {
            _dockPanel = dockPanel;
            _menu = menu;
            _homePanel = homePanel;
            _lockToolbars = lockToolbars;

            _dockPanel.Layout += (_, _) => ScheduleUpdate();
            _dockPanel.ContentAdded += (_, _) => ScheduleUpdate();
            _dockPanel.ContentRemoved += (_, _) => ScheduleUpdate();
            _dockPanel.ActiveDocumentChanged += (_, _) => ScheduleUpdate();
            _menu.ParentChanged += (_, _) => { if (!_moving) ScheduleUpdate(); };
            _menu.VisibleChanged += (_, _) => ScheduleUpdate();
        }

        /// <summary>True while the menu is shown in a tab strip rather than in the toolbar row.</summary>
        public bool IsHosted => _hostStrip != null;

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (_enabled == value)
                    return;
                _enabled = value;
                Update();
            }
        }

        private void ScheduleUpdate()
        {
            if (_updatePending || _moving || !_dockPanel.IsHandleCreated || _dockPanel.IsDisposed)
                return;

            _updatePending = true;
            _dockPanel.BeginInvoke(new MethodInvoker(() =>
            {
                _updatePending = false;
                Update();
            }));
        }

        /// <summary>Places the menu where it currently belongs.</summary>
        public void Update()
        {
            if (_moving || _dockPanel.IsDisposed || _menu.IsDisposed)
                return;

            // A hidden menu ("View > File Menu" unchecked) stays in its toolbar row, as before.
            DockPaneStripNG target = _enabled && _menu.Visible ? FindTargetStrip() : null;

            if (target != null && target == _hostStrip && _menu.Parent == target)
            {
                FitMenuWidth(); // menu text can change, e.g. with the UI language
                ApplyGripStyle();
                return;
            }

            // Not hosted and staying that way: the menu is wherever the user put it in the
            // toolbars (it can be dragged to any toolbar panel), so leave it there.
            if (target == null && _hostStrip == null && _menu.Parent is ToolStripPanel)
                return;

            _moving = true;
            try
            {
                if (_menu.Parent is ToolStripPanel currentPanel)
                {
                    _restorePanel = currentPanel;
                    _restoreLocation = _menu.Location;
                }

                if (_hostStrip != null && !_hostStrip.IsDisposed)
                    _hostStrip.HostedControl = null;
                _hostStrip = null;

                if (target != null)
                {
                    SetCompactLayout(true);
                    target.HostedControl = _menu;
                    _hostStrip = target;
                }
                else
                {
                    SetCompactLayout(false);
                    if (_menu.Parent is not ToolStripPanel)
                        RestoreToToolbars();
                }

                ApplyGripStyle();
            }
            finally
            {
                _moving = false;
            }
        }

        private void RestoreToToolbars()
        {
            if (_restorePanel != null && !_restorePanel.IsDisposed)
                _restorePanel.Join(_menu, _restoreLocation);
            else
                _homePanel.Join(_menu, 0);
        }

        /// <summary>
        /// The document tab strip nearest the top-left of the dock panel, or null when no
        /// document tab strip is visible or that strip is too narrow for the menu.
        /// </summary>
        private DockPaneStripNG FindTargetStrip()
        {
            if (!_dockPanel.IsHandleCreated)
                return null;

            DockPaneStripNG best = null;
            Point bestLocation = Point.Empty;

            foreach (DockPane pane in _dockPanel.Panes)
            {
                if (pane.IsDisposed || pane.IsHidden || !pane.Visible || pane.DockState != DockState.Document)
                    continue;

                DockPaneStripNG strip = pane.Controls.OfType<DockPaneStripNG>().FirstOrDefault();
                if (strip == null || strip.IsDisposed)
                    continue;

                WatchSize(strip);
                if (!strip.Visible || strip.Height <= 0 || strip.Width <= 0 || !strip.IsHandleCreated)
                    continue;

                Point location = _dockPanel.PointToClient(strip.PointToScreen(Point.Empty));
                if (best == null || location.Y < bestLocation.Y || (location.Y == bestLocation.Y && location.X < bestLocation.X))
                {
                    best = strip;
                    bestLocation = location;
                }
            }

            if (best != null && best.MaxHostedControlWidth < _menu.GetPreferredSize(Size.Empty).Width)
                return null;

            return best;
        }

        /// <summary>
        /// Panes can be resized without a layout of the dock panel (e.g. by dragging the splitter
        /// between two of them), and a strip's width decides whether the menu fits in it.
        /// </summary>
        private void WatchSize(DockPaneStripNG strip)
        {
            if (!_watchedStrips.Add(strip))
                return;

            strip.SizeChanged += Strip_SizeChanged;
            strip.Disposed += (_, _) =>
            {
                strip.SizeChanged -= Strip_SizeChanged;
                _watchedStrips.Remove(strip);
            };
        }

        private void Strip_SizeChanged(object sender, EventArgs e) => ScheduleUpdate();

        /// <summary>
        /// The menu's items have 3px top/bottom margins for the toolbar row. Drop them while the
        /// menu sits in a tab strip, so the strip does not grow taller than it needs to.
        /// </summary>
        private void SetCompactLayout(bool compact)
        {
            if (compact)
            {
                foreach (ToolStripItem item in _menu.Items)
                {
                    if (_savedItemMargins.ContainsKey(item))
                        continue;
                    _savedItemMargins[item] = item.Margin;
                    item.Margin = new Padding(item.Margin.Left, 0, item.Margin.Right, 0);
                }

                // The tab strip sets the menu's height to fit its row; AutoSize would undo that.
                _menu.AutoSize = false;
                FitMenuWidth();
            }
            else
            {
                foreach (KeyValuePair<ToolStripItem, Padding> saved in _savedItemMargins)
                    saved.Key.Margin = saved.Value;
                _savedItemMargins.Clear();
                _menu.AutoSize = true;
            }
        }

        private void FitMenuWidth()
        {
            int width = _menu.GetPreferredSize(Size.Empty).Width;
            if (_menu.Width != width)
                _menu.Width = width;
        }

        /// <summary>The grip only makes sense in the toolbar row, where the menu can be dragged.</summary>
        public void ApplyGripStyle()
        {
            _menu.GripStyle = IsHosted || _lockToolbars() ? ToolStripGripStyle.Hidden : ToolStripGripStyle.Visible;
        }
    }
}
