using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Config.Connections;
using mRemoteNG.Connection;
using mRemoteNG.Container;
using mRemoteNG.Properties;
using mRemoteNG.Themes;
using mRemoteNG.Tree;
using mRemoteNG.Tree.ClickHandlers;
using mRemoteNG.Tree.Root;
using mRemoteNG.UI.Controls;
using mRemoteNG.UI.Controls.ConnectionTree;
using mRemoteNG.UI.Panels;
using mRemoteNG.UI.TaskDialog;
using WeifenLuo.WinFormsUI.Docking;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;

// ReSharper disable ArrangeAccessorOwnerBody

namespace mRemoteNG.UI.Window
{
    [SupportedOSPlatform("windows")]
    public partial class ConnectionTreeWindow
    {
        private ThemeManager _themeManager;
        private bool _sortedAz = true;

        public ConnectionInfo SelectedNode => ConnectionTree.SelectedNode;

        public ConnectionTree ConnectionTree { get; set; }

        public ConnectionTreeWindow() : this(new DockContent())
        {
        }

        public ConnectionTreeWindow(DockContent panel)
        {
            WindowType = WindowType.Tree;
            DockPnl = panel;
            Icon = Resources.ImageConverter.GetImageAsIcon(Properties.Resources.ASPWebSite_16x);
            InitializeComponent();
            // the designer docks the search bar at the bottom; apply the saved preference at startup
            PlaceSearchBar(Settings.Default.PlaceSearchBarAboveConnectionTree);
            SetMenuEventHandlers();
            SetConnectionTreeEventHandlers();
            Settings.Default.PropertyChanged += OnAppSettingsChanged;
            ApplyLanguage();
        }

        private void OnAppSettingsChanged(object o, PropertyChangedEventArgs propertyChangedEventArgs)
        {
            if (propertyChangedEventArgs.PropertyName == nameof(Settings.UseFilterSearch))
            {
                ConnectionTree.UseFiltering = Settings.Default.UseFilterSearch;
                ApplyFiltering();
            }

            if (propertyChangedEventArgs.PropertyName == nameof(Settings.SlowClickRenameEnabled))
                ConnectionTree.SetupSlowClickRename();

            PlaceSearchBar(Settings.Default.PlaceSearchBarAboveConnectionTree);
            SetConnectionTreeClickHandlers();
        }

        private void PlaceSearchBar(bool placeSearchBarAboveConnectionTree)
        {
            // The option only applies while the search bar is in this window, not in the search window
            if (!SearchBarIsHostedHere)
                return;

            searchBoxLayoutPanel.Dock = placeSearchBarAboveConnectionTree ? DockStyle.Top : DockStyle.Bottom;
        }

        /// <summary>
        /// The search bar sits in this window unless <see cref="ConnectionSearchWindow"/> is showing it.
        /// There is only one search bar, so the search text and its handlers stay the same wherever it is.
        /// </summary>
        internal bool SearchBarIsHostedHere => searchBoxLayoutPanel.Parent == this;

        // The search box is not a tab stop in the Connections window, where the tree takes the focus first.
        // In the search window it is the only control, and DockPanelSuite gives the focus to a window's
        // tab stops only, so it has to be one there.
        private bool _searchBoxTabStopWhenEmbedded;

        internal void MoveSearchBarTo(Control host)
        {
            if (IsDisposed || host == null || searchBoxLayoutPanel.Parent == host)
                return;

            if (SearchBarIsHostedHere)
                _searchBoxTabStopWhenEmbedded = txtSearch.TabStop;
            txtSearch.TabStop = true;

            SuspendLayout();
            host.SuspendLayout();
            searchBoxLayoutPanel.Parent = host;
            searchBoxLayoutPanel.Dock = DockStyle.Top;
            host.ResumeLayout(true);
            ResumeLayout(true);
        }

        internal void ReturnSearchBar()
        {
            if (IsDisposed || searchBoxLayoutPanel.IsDisposed || SearchBarIsHostedHere)
                return;

            txtSearch.TabStop = _searchBoxTabStopWhenEmbedded;

            SuspendLayout();
            Controls.Add(searchBoxLayoutPanel);
            // Docked controls are laid out from the highest z-order index down. Keep the search bar
            // between the menu strip (docked first) and the tree (which fills the space left over).
            Controls.SetChildIndex(searchBoxLayoutPanel, Controls.GetChildIndex(ConnectionTree) + 1);
            PlaceSearchBar(Settings.Default.PlaceSearchBarAboveConnectionTree);
            ResumeLayout(true);
        }

        internal void FocusSearchBox()
        {
            // The search bar may be in the search window, which can be floating, auto-hidden or hidden
            if (!SearchBarIsHostedHere && searchBoxLayoutPanel.Parent is DockContent searchWindow)
                DockContentReveal.Reveal(searchWindow);

            txtSearch.Focus();
        }

        /// <summary>
        /// Gives the focus back to the tree. Pressing Escape in the search box does that, and the search box
        /// may be in the search window while this window is hidden or auto-hidden.
        /// </summary>
        internal void FocusConnectionTree()
        {
            DockContentReveal.Reveal(this);
            ConnectionTree.Focus();
            CollapseSearchWindow();
        }

        /// <summary>
        /// Slides the search window back in when it is auto-hidden and slid out. It is drawn over the windows
        /// docked on its edge, which includes the Connections window, so it would hide the results until the
        /// mouse leaves it.
        /// </summary>
        private void CollapseSearchWindow()
        {
            if (!SearchBarIsHostedHere && searchBoxLayoutPanel.Parent is DockContent searchWindow)
                DockContentReveal.Collapse(searchWindow);
        }


        #region Form Stuff

        private void Tree_Load(object sender, EventArgs e)
        {
            //work on the theme change
            _themeManager = ThemeManager.getInstance();
            _themeManager.ThemeChanged += ApplyTheme;
            ApplyTheme();

            txtSearch.Multiline = true;
            txtSearch.MinimumSize = new Size(0, 14);
            txtSearch.Size = new Size(txtSearch.Size.Width, 14);
            txtSearch.Multiline = false;
        }

        private void ApplyLanguage()
        {
            Text = Language.Connections;
            TabText = Language.Connections;

            mMenAddConnection.ToolTipText = Language.NewConnection;
            mMenAddFolder.ToolTipText = Language.NewFolder;
            mMenAddRoot.ToolTipText = Language.AddRoot;
            mMenViewExpandAllFolders.ToolTipText = Language.ExpandAllFolders;
            mMenViewCollapseAllFolders.ToolTipText = Language.CollapseAllFolders;
            mMenSort.ToolTipText = Language.Sort;
            mMenFavorites.ToolTipText = Language.Favorites;

            txtSearch.Text = Language.SearchPrompt;
        }

        internal void RefreshUiLanguage()
        {
            if (IsDisposed)
                return;

            ApplyLanguage();
            if (ConnectionTree.ContextMenuStrip is ConnectionContextMenu connectionContextMenu)
            {
                connectionContextMenu.RefreshUiLanguage();
            }
        }

        private new void ApplyTheme()
        {
            if (!_themeManager.ThemingActive)
                return;

            ThemeInfo activeTheme = _themeManager.ActiveTheme;
            vsToolStripExtender.SetStyle(msMain, activeTheme.Version, activeTheme.Theme);
            vsToolStripExtender.SetStyle(ConnectionTree.ContextMenuStrip, activeTheme.Version,
                activeTheme.Theme);

            if (!_themeManager.ActiveAndExtended)
                return;

            // connection search area
            searchBoxLayoutPanel.BackColor = activeTheme.ExtendedPalette.getColor("Dialog_Background");
            searchBoxLayoutPanel.ForeColor = activeTheme.ExtendedPalette.getColor("Dialog_Foreground");
            txtSearch.BackColor = activeTheme.ExtendedPalette.getColor("TextBox_Background");
            txtSearch.ForeColor = activeTheme.ExtendedPalette.getColor("TextBox_Foreground");
            //Picturebox needs to be manually themed
            pbSearch.BackColor = activeTheme.ExtendedPalette.getColor("TreeView_Background");
        }

        #endregion

        #region ConnectionTree

        private void SetConnectionTreeEventHandlers()
        {
            ConnectionTree.NodeDeletionConfirmer =
                new SelectedConnectionDeletionConfirmer(prompt => CTaskDialog.MessageBox(
                    Application.ProductName, prompt, "", ETaskDialogButtons.YesNo, ESysIcons.Question));
            ConnectionTree.KeyDown += TvConnections_KeyDown;
            ConnectionTree.KeyPress += TvConnections_KeyPress;
            SetTreePostSetupActions();
            SetConnectionTreeClickHandlers();
            Runtime.ConnectionsService.ConnectionsLoaded += ConnectionsServiceOnConnectionsLoaded;
        }

        private void SetTreePostSetupActions()
        {
            List<IConnectionTreeDelegate> actions = new()
            {
                new PreviouslyOpenedFolderExpander(),
                new RootNodeExpander()
            };

            // OptionsAdvancedPage.NoReconnect is the "reconnect automatically when disconnected" option,
            // not a reason to skip the previous sessions (#3178)
            if (Properties.OptionsStartupExitPage.Default.OpenConsFromLastSession && !Runtime.NoReconnectToPreviousSessions)
                actions.Add(new PreviousSessionOpener(Runtime.ConnectionInitiator,
                                                      () => SessionPanelStore.ForSettingsFolder().Load()));

            ConnectionTree.PostSetupActions = actions;
        }

        private void SetConnectionTreeClickHandlers()
        {
            List<ITreeNodeClickHandler<ConnectionInfo>> singleClickHandlers = new();
            List<ITreeNodeClickHandler<ConnectionInfo>> doubleClickHandlers = new()
            {
                new ExpandNodeClickHandler(ConnectionTree)
            };

            if (Settings.Default.SingleClickOnConnectionOpensIt)
                singleClickHandlers.Add(new OpenConnectionClickHandler(Runtime.ConnectionInitiator));
            else
                doubleClickHandlers.Add(new OpenConnectionClickHandler(Runtime.ConnectionInitiator));

            if (Settings.Default.SingleClickSwitchesToOpenConnection)
                singleClickHandlers.Add(new SwitchToConnectionClickHandler(Runtime.ConnectionInitiator));

            ConnectionTree.SingleClickHandler = new TreeNodeCompositeClickHandler { ClickHandlers = singleClickHandlers };
            ConnectionTree.DoubleClickHandler = new TreeNodeCompositeClickHandler { ClickHandlers = doubleClickHandlers };
        }

        private void ConnectionsServiceOnConnectionsLoaded(object o, ConnectionsLoadedEventArgs connectionsLoadedEventArgs)
        {
            if (ConnectionTree.InvokeRequired)
            {
                ConnectionTree.Invoke(() => ConnectionsServiceOnConnectionsLoaded(o, connectionsLoadedEventArgs));
                return;
            }

            ConnectionTree.ConnectionTreeModel = connectionsLoadedEventArgs.NewConnectionTreeModel;
            ConnectionTree.SelectedObject = connectionsLoadedEventArgs.NewConnectionTreeModel.RootNodes.FirstOrDefault();
        }

        #endregion

        #region Top Menu

        private void SetMenuEventHandlers()
        {
            mMenViewExpandAllFolders.Click += (sender, args) => ConnectionTree.ExpandAll();
            mMenViewCollapseAllFolders.Click += (sender, args) =>
            {
                ConnectionTree.CollapseAll();
                ConnectionTree.Expand(ConnectionTree.GetRootConnectionNode());
            };
            mMenSort.Click += (sender, args) =>
            {
                if (_sortedAz)
                {
                    ConnectionTree.SortRecursive(ConnectionTree.GetRootConnectionNode(), ListSortDirection.Ascending);
                    mMenSort.Image = Properties.Resources.SortDescending_16x;
                    _sortedAz = false;
                }
                else
                {
                    ConnectionTree.SortRecursive(ConnectionTree.GetRootConnectionNode(), ListSortDirection.Descending);
                    mMenSort.Image = Properties.Resources.SortAscending_16x;
                    _sortedAz = true;
                }
            };
            mMenFavorites.Click += (sender, args) =>
            {
                mMenFavorites.DropDownItems.Clear();
                List<ContainerInfo> rootNodes = Runtime.ConnectionsService.ConnectionTreeModel.RootNodes;
                List<ToolStripMenuItem> favoritesList = new();

                foreach (ContainerInfo node in rootNodes)
                {
                    foreach (ConnectionInfo containerInfo in Runtime.ConnectionsService.ConnectionTreeModel.GetRecursiveFavoriteChildList(node))
                    {
                        ToolStripMenuItem favoriteMenuItem = new()
                        {
                            Text = containerInfo.Name,
                            Tag = containerInfo,
                            Image = containerInfo.OpenConnections.Count > 0 ? Properties.Resources.Run_16x : Properties.Resources.Stop_16x
                        };
                        favoriteMenuItem.MouseUp += FavoriteMenuItem_MouseUp;
                        favoritesList.Add(favoriteMenuItem);
                    }
                }

                mMenFavorites.DropDownItems.AddRange(favoritesList.ToArray());
                mMenFavorites.ShowDropDown();
            };
        }

        private void FavoriteMenuItem_MouseUp(object sender, MouseEventArgs e)
        {
            if (((ToolStripMenuItem)sender).Tag is ContainerInfo) return;
            Runtime.ConnectionInitiator.OpenConnection((ConnectionInfo)((ToolStripMenuItem)sender).Tag);
        }

        #endregion

        #region Tree Context Menu

        private void CMenTreeAddConnection_Click(object sender, EventArgs e)
        {
            ConnectionTree.AddConnection();
        }

        private void CMenTreeAddFolder_Click(object sender, EventArgs e)
        {
            ConnectionTree.AddFolder();
        }

        private void CMenTreeAddRoot_Click(object sender, EventArgs e)
        {
            ConnectionTree.AddRoot();
        }

        #endregion

        #region Search

        private void TxtSearch_KeyDown(object sender, KeyEventArgs e)
        {
            try
            {
                switch (e.KeyCode)
                {
                    case Keys.Escape:
                        e.Handled = true;
                        FocusConnectionTree();
                        break;
                    case Keys.Enter:
                        // Opens the selected connection. The search is over, so do not leave the search window
                        // covering the Connections window.
                        if (Settings.Default.UseFilterSearch)
                        {
                            // The tree filters and selects nothing by itself: open the connection that is
                            // selected, or the only one showing
                            e.Handled = true;
                            ConnectionInfo? target = FindEnterTarget();
                            if (target != null)
                            {
                                SelectConnection(target);
                                TvConnections_KeyDown(sender, e);
                            }
                        }
                        else
                        {
                            TvConnections_KeyDown(sender, e);
                        }

                        CollapseSearchWindow();
                        break;
                    case Keys.Up:
                        {
                            if (Settings.Default.UseFilterSearch)
                            {
                                SelectVisibleConnection(forward: false);
                            }
                            else
                            {
                                ConnectionInfo? match = ConnectionTree.NodeSearcher.PreviousMatch();
                                JumpToNode(match);
                            }

                            e.Handled = true;
                            break;
                        }
                    case Keys.Down:
                        {
                            if (Settings.Default.UseFilterSearch)
                            {
                                SelectVisibleConnection(forward: true);
                            }
                            else
                            {
                                ConnectionInfo? match = ConnectionTree.NodeSearcher.NextMatch();
                                JumpToNode(match);
                            }

                            e.Handled = true;
                            break;
                        }
                    default:
                        TvConnections_KeyDown(sender, e);
                        break;
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("txtSearch_KeyDown (UI.Window.ConnectionTreeWindow) failed", ex);
            }
        }

        /// <summary>
        /// Up and Down while the tree filters: select the next or the previous connection that is showing.
        /// Does nothing, and keeps the selection, when none is showing.
        /// </summary>
        internal void SelectVisibleConnection(bool forward)
        {
            ConnectionInfo? target = VisibleMatchNavigator.Step(ConnectionTree.GetVisibleConnections(), AsConnection(SelectedNode), forward);
            if (target != null)
                SelectConnection(target);
        }

        /// <summary>The connection Enter opens while the tree filters: the selected one if it is showing, else the only one.</summary>
        internal ConnectionInfo? FindEnterTarget()
        {
            return VisibleMatchNavigator.ForEnter(ConnectionTree.GetVisibleConnections(), AsConnection(SelectedNode));
        }

        private void SelectConnection(ConnectionInfo connection)
        {
            ConnectionTree.SelectObject(connection);
            ConnectionTree.EnsureModelVisible(connection);
        }

        // A folder is not one of the connections that are stepped through
        private static ConnectionInfo? AsConnection(ConnectionInfo? node) => node is ContainerInfo ? null : node;

        private void TxtSearch_TextChanged(object sender, EventArgs e)
        {
            ApplyFiltering();
        }

        private void ApplyFiltering()
        {
            if (Settings.Default.UseFilterSearch)
            {
                if (txtSearch.Text == "" || txtSearch.Text == Language.SearchPrompt)
                {
                    ConnectionTree.RemoveFilter();
                    return;
                }

                ConnectionTree.ApplyFilter(txtSearch.Text);
            }
            else
            {
                if (txtSearch.Text == "") return;
                ConnectionTree.NodeSearcher?.SearchByName(txtSearch.Text);
                JumpToNode(ConnectionTree.NodeSearcher?.CurrentMatch);
            }
        }

        public void JumpToNode(ConnectionInfo? connectionInfo)
        {
            if (connectionInfo == null)
            {
                ConnectionTree.SelectedObject = null;
                return;
            }

            ExpandParentsRecursive(connectionInfo);
            ConnectionTree.SelectObject(connectionInfo);
            ConnectionTree.EnsureModelVisible(connectionInfo);
        }

        private void ExpandParentsRecursive(ConnectionInfo connectionInfo)
        {
            while (true)
            {
                if (connectionInfo?.Parent == null) return;
                ConnectionTree.Expand(connectionInfo.Parent);
                connectionInfo = connectionInfo.Parent;
            }
        }

        private void TvConnections_KeyPress(object sender, KeyPressEventArgs e)
        {
            try
            {
                if (!char.IsLetterOrDigit(e.KeyChar)) return;
                FocusSearchBox();
                txtSearch.Text = e.KeyChar.ToString();
                txtSearch.SelectionStart = txtSearch.TextLength;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("tvConnections_KeyPress (UI.Window.ConnectionTreeWindow) failed", ex);
            }
        }

        private void TvConnections_KeyDown(object sender, KeyEventArgs e)
        {
            try
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    if (SelectedNode == null)
                        return;
                    Runtime.ConnectionInitiator.OpenConnection(SelectedNode);
                }
                else if (e.Control && e.KeyCode == Keys.F)
                {
                    FocusSearchBox();
                    txtSearch.SelectAll();
                    e.Handled = true;
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("tvConnections_KeyDown (UI.Window.ConnectionTreeWindow) failed", ex);
            }
        }

        #endregion
    }
}
