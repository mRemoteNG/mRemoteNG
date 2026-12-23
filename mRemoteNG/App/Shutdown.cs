using mRemoteNG.Tools;
using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Windows.Forms;
using mRemoteNG.Config.Connections;
using mRemoteNG.Config.Putty;
using mRemoteNG.Properties;
using mRemoteNG.UI.Controls;
using mRemoteNG.UI.Forms;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;

// ReSharper disable ArrangeAccessorOwnerBody

namespace mRemoteNG.App
{
    [SupportedOSPlatform("windows")]
    public static class Shutdown
    {
        private static string? _updateFilePath;
        private static string? _expectedSha512;
        // Held open with read-only sharing from Quit until process exit, so no other process can replace or
        // delete the verified update package before it is launched (TOCTOU fix for the elevated update).
        private static FileStream? _updateFileLock;

        private static bool UpdatePending
        {
            get { return !string.IsNullOrEmpty(_updateFilePath); }
        }

        public static void Quit(string? updateFilePath = null, string? expectedSha512 = null)
        {
            _updateFilePath = updateFilePath;
            _expectedSha512 = expectedSha512;

            // Lock the package first; whatever happened to it before this point is caught by the re-hash at launch.
            if (!string.IsNullOrEmpty(updateFilePath))
            {
                try
                {
                    _updateFileLock = new FileStream(updateFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                }
                catch (Exception ex)
                {
                    // Without the lock the update is not run at all.
                    _updateFilePath = null;
                    Runtime.MessageCollector.AddExceptionStackTrace("The update package could not be locked.", ex);
                }
            }

            FrmMain.Default.Close();
            ProgramRoot.CloseSingletonInstanceMutex();
        }

        public static void Cleanup(Control quickConnectToolStrip,
                                   ExternalToolsToolStrip externalToolsToolStrip,
                                   MultiSshToolStrip multiSshToolStrip,
                                   FrmMain frmMain)
        {
            try
            {
                StopPuttySessionWatcher();
                DisposeNotificationAreaIcon();
                SaveConnections();
                (Runtime.ConnectionsService.ProfileDataProvider as IDisposable)?.Dispose();
                Runtime.UserProfileStore?.Dispose();
                SaveSettings(quickConnectToolStrip, externalToolsToolStrip, multiSshToolStrip, frmMain);
                UnregisterBrowsers();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.SettingsCouldNotBeSavedOrTrayDispose, ex);
            }
        }

        private static void StopPuttySessionWatcher()
        {
            PuttySessionsManager.Instance.StopWatcher();
        }

        private static void DisposeNotificationAreaIcon()
        {
            if (Runtime.NotificationAreaIcon != null && Runtime.NotificationAreaIcon.Disposed == false)
                Runtime.NotificationAreaIcon.Dispose();
        }

        private static void SaveConnections()
        {
            DateTime lastUpdate;
            DateTime updateDate;
            DateTime currentDate = DateTime.Now;

            if ((Properties.OptionsBackupPage.Default.SaveConnectionsFrequency == (int)ConnectionsBackupFrequencyEnum.OnExit))
            {
                Runtime.ConnectionsService.SaveConnections();
				return;
            }	
			lastUpdate = Runtime.ConnectionsService.UsingDatabase ? Runtime.ConnectionsService.LastSqlUpdate : Runtime.ConnectionsService.LastFileUpdate;

            switch (Properties.OptionsBackupPage.Default.SaveConnectionsFrequency)
            {
                case (int)ConnectionsBackupFrequencyEnum.Daily:
                    updateDate = lastUpdate.AddDays(1);
                    break;
                case (int)ConnectionsBackupFrequencyEnum.Weekly:
                    updateDate = lastUpdate.AddDays(7);
                    break;
                default:
                    return;
            }

            if (currentDate >= updateDate)
            {
                Runtime.ConnectionsService.SaveConnections();
            }
        }

        private static void SaveSettings(Control quickConnectToolStrip,
                                         ExternalToolsToolStrip externalToolsToolStrip,
                                         MultiSshToolStrip multiSshToolStrip,
                                         FrmMain frmMain)
        {
            Config.Settings.SettingsSaver.SaveSettings(quickConnectToolStrip, externalToolsToolStrip, multiSshToolStrip,
                                                       frmMain);
        }

        private static void UnregisterBrowsers()
        {
            IeBrowserEmulation.Unregister();
        }

        public static void StartUpdate()
        {
            try
            {
                RunUpdateFile();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace("The update could not be started.", ex);
            }
        }

        private static void RunUpdateFile()
        {
            if (UpdatePending && !string.IsNullOrEmpty(_updateFilePath))
            {
                // Validate the update file path to prevent command injection
                Tools.PathValidator.ValidateExecutablePathOrThrow(_updateFilePath, nameof(_updateFilePath));
                VerifyLockedUpdateFile();
                Process.Start(new ProcessStartInfo(_updateFilePath) { UseShellExecute = true });
                // The lock is deliberately not released: Windows closes it at process exit, after msiexec opened it.
            }
        }

        /// <summary>
        /// Re-hashes the locked package and refuses to launch it unless it still matches the SHA512 that was
        /// verified (together with the Authenticode signature) right after download.
        /// </summary>
        internal static void VerifyLockedUpdateFile()
        {
            // No lock or no expected hash means the bytes cannot be trusted any more.
            if (_updateFileLock == null || string.IsNullOrEmpty(_expectedSha512))
                throw new SecurityException("The update package was not locked and verified; it will not be run.");

            _updateFileLock.Position = 0;
            using SHA512 sha512 = SHA512.Create();
            string actual = Convert.ToHexString(sha512.ComputeHash(_updateFileLock));

            // A mismatch means the file changed after verification.
            if (!actual.Equals(_expectedSha512, StringComparison.OrdinalIgnoreCase))
                throw new SecurityException("The update package changed after it was verified; it will not be run.");
        }
    }
}