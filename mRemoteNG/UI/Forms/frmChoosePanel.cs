using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Themes;
using mRemoteNG.UI.Panels;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;

namespace mRemoteNG.UI.Forms
{
    [SupportedOSPlatform("windows")]
    public partial class FrmChoosePanel
    {
        private readonly PanelAdder _panelAdder;
        private readonly string _preferredPanel;
        private readonly bool _canSaveToConnection;

        /// <param name="preferredPanel">Panel to preselect, normally the connection's configured panel.</param>
        /// <param name="canSaveToConnection">
        /// Shows the "save as this connection's panel" checkbox. Only pass true for connections that are
        /// stored in the connection tree (not quick connects, PuTTY sessions or external tools).
        /// </param>
        public FrmChoosePanel(string preferredPanel = null, bool canSaveToConnection = false)
        {
            _preferredPanel = preferredPanel;
            _canSaveToConnection = canSaveToConnection;
            InitializeComponent();
            Icon = Resources.ImageConverter.GetImageAsIcon(Properties.Resources.Panel_16x);
            _panelAdder = new PanelAdder();
        }

        public string Panel
        {
            get => cbPanels.SelectedItem.ToString();
            set => cbPanels.SelectedItem = value;
        }

        /// <summary>True when the user asked to store the chosen panel in the connection's config.</summary>
        public bool SaveAsConnectionPanel => _canSaveToConnection && chkSaveAsConnectionPanel.Checked;

        /// <summary>Initial state of the "save as this connection's panel" checkbox.</summary>
        public bool SaveAsConnectionPanelByDefault { get; set; }

        private void frmChoosePanel_Load(object sender, System.EventArgs e)
        {
            ApplyLanguage();
            ApplyTheme();
            AddAvailablePanels();
            SetUpSaveAsConnectionPanel();
        }

        private void SetUpSaveAsConnectionPanel()
        {
            chkSaveAsConnectionPanel.Checked = SaveAsConnectionPanelByDefault;
            if (_canSaveToConnection) return;

            // Nothing to save to: hide the checkbox and close the gap it leaves
            chkSaveAsConnectionPanel.Visible = false;
            int gap = chkSaveAsConnectionPanel.Bottom - cbPanels.Bottom;
            btnOK.Top -= gap;
            btnNew.Top -= gap;
            ClientSize = new System.Drawing.Size(ClientSize.Width, ClientSize.Height - gap);
        }

        private void ApplyLanguage()
        {
            btnOK.Text = Language._Ok;
            lblDescription.Text = Language.SelectPanel;
            chkSaveAsConnectionPanel.Text = Language.SaveAsConnectionPanel;
            btnNew.Text = Language._New;
            Text = Language.TitleSelectPanel;
        }

        // Apply the dark/light title bar before the window is shown to avoid a white flash.
        protected override void OnHandleCreated(System.EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeManager.getInstance().ApplyThemeToTitleBar(this);
        }

        private void ApplyTheme()
        {
            ThemeManager.getInstance().ApplyThemeToTitleBar(this);
            if (!ThemeManager.getInstance().ActiveAndExtended) return;
            BackColor = ThemeManager.getInstance().ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
            ForeColor = ThemeManager.getInstance().ActiveTheme.ExtendedPalette.getColor("Dialog_Foreground");
            lblDescription.BackColor =
                ThemeManager.getInstance().ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
            lblDescription.ForeColor =
                ThemeManager.getInstance().ActiveTheme.ExtendedPalette.getColor("Dialog_Foreground");
        }

        private void AddAvailablePanels()
        {
            cbPanels.Items.Clear();

            foreach (string panelName in GetPanelNames())
                cbPanels.Items.Add(panelName);

            if (cbPanels.Items.Count > 0)
            {
                cbPanels.SelectedItem = !string.IsNullOrEmpty(_preferredPanel) && cbPanels.Items.Contains(_preferredPanel)
                    ? _preferredPanel
                    : cbPanels.Items[0];
                cbPanels.Enabled = true;
                btnOK.Enabled = true;
            }
            else
            {
                cbPanels.Enabled = false;
                btnOK.Enabled = false;
            }
        }

        /// <summary>
        /// Open panels first, then panels referenced by connections in the tree (which
        /// will be created on OK), so the list isn't empty when no panel is open yet.
        /// </summary>
        private List<string> GetPanelNames()
        {
            List<string> names = [];

            void AddName(string name)
            {
                if (string.IsNullOrWhiteSpace(name)) return;
                if (names.Contains(name, StringComparer.Ordinal)) return;
                names.Add(name);
            }

            for (int i = 0; i <= Runtime.WindowList.Count - 1; i++)
                AddName(Runtime.WindowList[i].Text.Replace("&&", "&"));

            AddName(_preferredPanel);

            IEnumerable<string> knownPanels = Runtime.ConnectionsService?.ConnectionTreeModel?.GetRecursiveChildList()
                                                     .Select(c => c.Panel)
                                                     .Where(p => !string.IsNullOrWhiteSpace(p))
                                                     .Distinct(StringComparer.Ordinal)
                                                     .OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase)
                                              ?? Enumerable.Empty<string>();
            foreach (string panel in knownPanels)
                AddName(panel);

            AddName(PanelAdder.DefaultPanelName);

            return names;
        }

        private void btnNew_Click(object sender, System.EventArgs e)
        {
            using (FrmInputBox frmInputBox =
                new(Language.NewPanel, Language.PanelName + ":", Language.NewPanel))
            {
                DialogResult dr = frmInputBox.ShowDialog();
                if (dr != DialogResult.OK || string.IsNullOrEmpty(frmInputBox.returnValue)) return;
                _panelAdder.AddPanel(frmInputBox.returnValue);
                AddAvailablePanels();
                cbPanels.SelectedItem = frmInputBox.returnValue;
                cbPanels.Focus();
            }
        }

        private void btnOK_Click(object sender, System.EventArgs e)
        {
            DialogResult = DialogResult.OK;
        }
    }
}