#region Usings
using System;
using System.Runtime.Versioning;
using mRemoteNG.Resources.Language;
using mRemoteNG.UI;
using mRemoteNG.UI.Forms;
using mRemoteNG.UI.Window;
using WeifenLuo.WinFormsUI.Docking;
#endregion




















































































































































































































































































































































































































































namespace mRemoteNG.App
{
    [SupportedOSPlatform("windows")]
    public static class AppWindows
    {
        private static ActiveDirectoryImportWindow? _adimportForm;
        private static ExternalToolsWindow? _externalappsForm;
        private static UltraVNCWindow? _ultravncscForm;
        private static ConnectionTreeWindow? _treeForm;

        internal static ConnectionTreeWindow TreeForm
        {
            get => _treeForm ?? (_treeForm = new ConnectionTreeWindow());
            set => _treeForm = value;
        }

        internal static ConnectionTreeWindow? ExistingTreeForm => _treeForm;

        private static ConnectionSearchWindow? _searchForm;

        internal static ConnectionSearchWindow SearchForm
        {
            get
            {
                if (_searchForm is not { IsDisposed: false })
                    _searchForm = new ConnectionSearchWindow(TreeForm);
                return _searchForm;
            }
        }

        internal static ConnectionSearchWindow? ExistingSearchForm => _searchForm;

        internal static ConfigWindow ConfigForm { get; set; } = new ConfigWindow();
        internal static ErrorAndInfoWindow ErrorsForm { get; set; } = new ErrorAndInfoWindow();
        internal static UpdateWindow UpdateForm { get; set; } = new UpdateWindow();
        internal static OptionsWindow? OptionsFormWindow { get; private set; }


        public static void Show(WindowType windowType)
        {
            try
            {
                WeifenLuo.WinFormsUI.Docking.DockPanel dockPanel = FrmMain.Default.pnlDock;
                // ReSharper disable once SwitchStatementMissingSomeCases
                switch (windowType)
                {
                    case WindowType.ActiveDirectoryImport:
                        if (_adimportForm == null || _adimportForm.IsDisposed)
                            _adimportForm = new ActiveDirectoryImportWindow();
                        _adimportForm.Show(dockPanel);
                        break;
                    case WindowType.Options:
                        if (OptionsFormWindow == null || OptionsFormWindow.IsDisposed)
                            OptionsFormWindow = new OptionsWindow();
                        OptionsFormWindow.SetActivatedPage(Language.General);
                        // Reload controls from stored settings before every show so that any
                        // edits left over from a previous hide (Tab-X without Apply/OK) are
                        // discarded.  Safe on first call — no-op until FrmOptions is embedded.
                        OptionsFormWindow.RefreshSettings();

                        ConnectionWindow generalPanel = FrmMain.Default.GetOrCreateGeneralPanel();
                        if (OptionsFormWindow.DockPanel != generalPanel.connDock ||
                            OptionsFormWindow.DockState == DockState.Unknown ||
                            OptionsFormWindow.DockState == DockState.Hidden ||
                            !OptionsFormWindow.Visible)
                        {
                            OptionsFormWindow.Show(generalPanel.connDock, DockState.Document);
                        }

                        generalPanel.Activate();
                        OptionsFormWindow.Activate();
                        break;
                    case WindowType.Update:
                        if (UpdateForm == null || UpdateForm.IsDisposed)
                            UpdateForm = new UpdateWindow();
                        UpdateForm.Show(dockPanel);
                        break;
                    case WindowType.ExternalApps:
                        if (_externalappsForm == null || _externalappsForm.IsDisposed)
                            _externalappsForm = new ExternalToolsWindow();
                        _externalappsForm.Show(dockPanel);
                        break;
                    case WindowType.UltraVNCSC:
                        if (_ultravncscForm == null || _ultravncscForm.IsDisposed)
                            _ultravncscForm = new UltraVNCWindow();
                        _ultravncscForm.Show(dockPanel);
                        break;
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("App.Runtime.Windows.Show() failed.", ex);
            }
        }
    }
}