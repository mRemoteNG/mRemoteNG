using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Xml;
using mRemoteNG.Properties;
using mRemoteNG.Security;
using mRemoteNG.Security.Factories;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;
using mRemoteNG.Config.Settings.Registry;
using mRemoteNG.Security.SymmetricEncryption;

namespace mRemoteNG.UI.Forms.OptionsPages
{
    [SupportedOSPlatform("windows")]
    public sealed partial class SecurityPage : OptionsPage
    {
        #region Private Fields
        private OptRegistrySecurityPage pageRegSettingsInstance;

        private readonly Timer clipboardClearTimer = new() { Interval = 1000 };
        private const int clipboardClearSeconds = 30;
        private int countdownSeconds = clipboardClearSeconds;
        #endregion

        public SecurityPage()
        {
            InitializeComponent();
            if (LicenseManager.UsageMode == LicenseUsageMode.Designtime) return;
            PopulateEncryptionEngineDropDown();
            PopulateBlockCipherDropDown();
            ApplyTheme();
            PageIcon = Resources.ImageConverter.GetImageAsIcon(Properties.Resources.Lock_16x);
        }

        [Browsable(false)]
        public override string PageName
        {
            get => Language.TabSecurity;
            set { }
        }

        public override void ApplyLanguage()
        {
            base.ApplyLanguage();
            chkEncryptCompleteFile.Text = Language.EncryptCompleteConnectionFile;
            labelBlockCipher.Text = Language.EncryptionBlockCipherMode;
            labelEncryptionEngine.Text = Language.EncryptionEngine;
            labelKdfIterations.Text = Language.EncryptionKeyDerivationIterations;
            groupAdvancedSecurityOptions.Text = Language.AdvancedSecurityOptions;
            btnTestSettings.Text = Language.TestSettings;
            groupPasswordGenerator.Text = Language.SecureKeyGenerator;
            btnPasswdGenerator.Text = Language.CopyToClipboard;
            lblPasswdGenDescription.Text = Language.PasswdGenDescription;
            lblRegistrySettingsUsedInfo.Text = Language.OptionsCompanyPolicyMessage;
        }

        public override void LoadSettings()
        {
            chkEncryptCompleteFile.Checked = Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile;
            chkUseDpapiProtection.Checked = Properties.OptionsSecurityPage.Default.UseDpapiProtection;
            comboBoxEncryptionEngine.Text = Enum.GetName(typeof(BlockCipherEngines), Properties.OptionsSecurityPage.Default.EncryptionEngine);
            comboBoxBlockCipher.Text =
                Enum.GetName(typeof(BlockCipherModes), Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode);
            numberBoxKdfIterations.Value = Properties.OptionsSecurityPage.Default.EncryptionKeyDerivationIterations;
            UpdateCipherControlsEnabledState();
        }

        public override void SaveSettings()
        {
            Properties.OptionsSecurityPage.Default.EncryptCompleteConnectionsFile = chkEncryptCompleteFile.Checked;
            Properties.OptionsSecurityPage.Default.UseDpapiProtection = chkUseDpapiProtection.Checked;
            Properties.OptionsSecurityPage.Default.EncryptionEngine = (BlockCipherEngines)comboBoxEncryptionEngine.SelectedItem;
            Properties.OptionsSecurityPage.Default.EncryptionBlockCipherMode = (BlockCipherModes)comboBoxBlockCipher.SelectedItem;
            Properties.OptionsSecurityPage.Default.EncryptionKeyDerivationIterations = (int)numberBoxKdfIterations.Value;
        }

        /// <summary>
        /// The AES/Twofish/Serpent engine, cipher mode and KDF iteration controls configure a
        /// password-derived key, which DPAPI protection doesn't use — disable them while DPAPI
        /// protection is checked so the UI doesn't suggest they still apply.
        /// </summary>
        private void ChkUseDpapiProtection_CheckedChanged(object sender, EventArgs e)
        {
            UpdateCipherControlsEnabledState();
        }

        private void UpdateCipherControlsEnabledState()
        {
            if (pageRegSettingsInstance?.EncryptionEngine.IsSet != true)
                comboBoxEncryptionEngine.Enabled = !chkUseDpapiProtection.Checked;
            if (pageRegSettingsInstance?.EncryptionBlockCipherMode.IsSet != true)
                comboBoxBlockCipher.Enabled = !chkUseDpapiProtection.Checked;
            if (pageRegSettingsInstance?.EncryptionKeyDerivationIterations.IsSet != true)
                numberBoxKdfIterations.Enabled = !chkUseDpapiProtection.Checked;
        }

        public override void LoadRegistrySettings()
        {
            Type settingsType = typeof(OptRegistrySecurityPage);
            RegistryLoader.RegistrySettings.TryGetValue(settingsType, out var settings);
            pageRegSettingsInstance = settings as OptRegistrySecurityPage;

            // If registry settings don't exist, create a default instance to prevent null reference exceptions
            if (pageRegSettingsInstance == null)
            {
                pageRegSettingsInstance = new OptRegistrySecurityPage();
                Logger.Instance.Log?.Debug("[SecurityPage.LoadRegistrySettings] pageRegSettingsInstance was null, created default instance");
            }

            RegistryLoader.Cleanup(settingsType);

            // ***
            // Disable controls based on the registry settings.
            //
            if (pageRegSettingsInstance.EncryptCompleteConnectionsFile.IsSet)
                DisableControl(chkEncryptCompleteFile);

            if (pageRegSettingsInstance.UseDpapiProtection.IsSet)
                DisableControl(chkUseDpapiProtection);

            if (pageRegSettingsInstance.EncryptionEngine.IsSet)
                DisableControl(comboBoxEncryptionEngine);

            if (pageRegSettingsInstance.EncryptionBlockCipherMode.IsSet)
                DisableControl(comboBoxBlockCipher);

            if (pageRegSettingsInstance.EncryptionKeyDerivationIterations.IsSet)
                DisableControl(numberBoxKdfIterations);

            // Updates the visibility of the information label indicating whether registry settings are used.
            lblRegistrySettingsUsedInfo.Visible = ShowRegistrySettingsUsedInfo();
        }

        private bool ShowRegistrySettingsUsedInfo()
        {
            return pageRegSettingsInstance.EncryptCompleteConnectionsFile.IsSet
                || pageRegSettingsInstance.UseDpapiProtection.IsSet
                || pageRegSettingsInstance.EncryptionEngine.IsSet
                || pageRegSettingsInstance.EncryptionBlockCipherMode.IsSet
                || pageRegSettingsInstance.EncryptionKeyDerivationIterations.IsSet;
        }

        public override void RevertSettings()
        {
        }

        private void PopulateEncryptionEngineDropDown()
        {
            comboBoxEncryptionEngine.DataSource = Enum.GetValues(typeof(BlockCipherEngines));
        }

        private void PopulateBlockCipherDropDown()
        {
            comboBoxBlockCipher.DataSource = Enum.GetValues(typeof(BlockCipherModes));
        }

        private void BtnTestSettings_Click(object sender, EventArgs e)
        {
            Tree.ConnectionTreeModel connectionTree = Runtime.ConnectionsService.ConnectionTreeModel;
            if (!connectionTree.RootNodes.Any())
                return;

            BlockCipherEngines engine = (BlockCipherEngines)comboBoxEncryptionEngine.SelectedItem;
            BlockCipherModes mode = (BlockCipherModes)comboBoxBlockCipher.SelectedItem;
            // Measured the way the connections file is saved: the key is derived once for the file,
            // at the default iteration count rather than the per-value one set here.
            ICryptographyProvider cryptographyProvider = new CryptoProviderFactory(engine, mode)
                .BuildWithKeyDerivedOnce(DerivedKeyCryptographyProvider.NewSalt(), DerivedKeyCryptographyProvider.DefaultIterations);

            XmlConnectionSerializerFactory serializerFactory = new();
            Config.Serializers.ISerializer<Connection.ConnectionInfo, string> serializer = serializerFactory.Build(cryptographyProvider, connectionTree, useFullEncryption: chkEncryptCompleteFile.Checked);
            int nodeCount = connectionTree.GetRecursiveChildList().Count;

            Stopwatch timer = Stopwatch.StartNew();
            Container.ContainerInfo rootNode = connectionTree.RootNodes.First();
            serializer.Serialize(rootNode);
            timer.Stop();

            MessageBox.Show(this,
                string.Format(Language.EncryptionTestResultMessage,
                nodeCount, engine, mode, cryptographyProvider.KeyDerivationIterations, timer.Elapsed.TotalSeconds),
                Language.EncryptionTest,
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }


        /// <summary>
        /// Encrypts the entered password, copies it to the clipboard, and starts a 30-second timer to clear the clipboard.
        /// Also updates a countdown display in the UI.
        /// </summary>
        /// <param name="sender">Event source.</param>
        /// <param name="e">Event data.</param>
        private void btnPasswdGenerator_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(txtPasswdGenerator.Text)) return;

            try
            {
                // Only this computer can decrypt the value; see OptionPasswords.ProtectForThisComputer.
                string encryptedText = OptionPasswords.ProtectForThisComputer(txtPasswdGenerator.Text);
                System.Windows.Clipboard.SetText(encryptedText);
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg, "Failed to set clipboard content. Please try again.");
                return;
            }
            catch (System.Security.Cryptography.CryptographicException ex)
            {
                // DPAPI is not available in every logon session.
                Runtime.MessageCollector.AddExceptionMessage("Failed to encrypt the password for this computer.", ex, Messages.MessageClass.ErrorMsg, false);
                return;
            }

            // Reset the countdown and start the timer
            ResetAndStartTimer();
        }

        /// <summary>
        /// Resets the countdown timer and starts it.
        /// </summary>
        private void ResetAndStartTimer()
        {
            // Stop the timer if it's running
            if (clipboardClearTimer.Enabled)
            {
                clipboardClearTimer.Stop();
            }

            countdownSeconds = clipboardClearSeconds; // Reset countdown
            clipboardClearTimer.Tick -= ClipboardClearTimer_Tick; // Detach in case it was previously attached
            clipboardClearTimer.Tick += ClipboardClearTimer_Tick; // Re-attach event handler
            clipboardClearTimer.Start();
        }

        /// <summary>
        /// Handles the timer tick event for clearing the clipboard.
        /// Decrements the countdown, updates the UI label, and clears the clipboard when the countdown reaches zero.
        /// Stops the timer and handles any errors that occur during clipboard clearing.
        /// </summary>
        /// <param name="sender">Event source.</param>
        /// <param name="e">Event data.</param>
        private void ClipboardClearTimer_Tick(object sender, EventArgs e)
        {
            if (countdownSeconds > 0)
            {
                countdownSeconds--;
            }
            else
            {
                StopClipboardClearTimer();
                ClearClipboard();
            }
        }

        /// <summary>
        /// Stops the clipboard clear timer and detaches the event handler.
        /// </summary>
        private void StopClipboardClearTimer()
        {
            clipboardClearTimer.Stop();
            clipboardClearTimer.Tick -= ClipboardClearTimer_Tick;
        }

        /// <summary>
        /// Clears the clipboard and handles any exceptions that occur.
        /// </summary>
        private void ClearClipboard()
        {
            try
            {
                System.Windows.Clipboard.Clear();
                txtPasswdGenerator.Clear();
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Runtime.MessageCollector.AddMessage(Messages.MessageClass.ErrorMsg, "Failed to clear clipboard.");
            }
        }

        /// <summary>
        /// Handles the TextChanged event for the password generator TextBox.
        /// Enables or disables the button depending on whether the TextBox has content.
        /// </summary>
        /// <param name="sender">Event source.</param>
        /// <param name="e">Event data.</param>
        private void txtPasswdGenerator_TextChanged(object sender, EventArgs e)
        {
            // Enable the button if there's text in the TextBox, disable it otherwise.
            btnPasswdGenerator.Enabled = !string.IsNullOrWhiteSpace(txtPasswdGenerator.Text);
        }
    }
}