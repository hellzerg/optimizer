using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Optimizer {
    public sealed partial class StartupRestoreForm : Form {
        string[] _backups;

        public StartupRestoreForm()
        {
            InitializeComponent();

            CheckForIllegalCrossThreadCalls = false;
            OptionsHelper.ApplyTheme(this);

            // translate UI elements
            if (OptionsHelper.CurrentOptions.LanguageCode != LanguageCode.EN) Translate();

            RefreshBackups();
        }

        private void RefreshBackups()
        {
            _backups = Directory.GetFiles(CoreHelper.StartupItemsBackupFolder, "*.json");
            Array.Reverse(_backups);
            listRestoreItems.Items.Clear();

            txtNoBackups.Visible = _backups.Length == 0;

            foreach (string x in _backups)
            {
                listRestoreItems.Items.Add(Path.GetFileNameWithoutExtension(x));
            }

            if (_backups.Any()) listRestoreItems.SelectedIndex = 0;
        }

        private void Translate()
        {
            this.Text = OptionsHelper.TranslationList["StartupRestoreForm"];

            Dictionary<string, string> translationList = OptionsHelper.TranslationList.ToObject<Dictionary<string, string>>();

            Control element;

            foreach (var x in translationList)
            {
                if (x.Key == null || x.Key == string.Empty) continue;
                element = this.Controls.Find(x.Key, true).FirstOrDefault();

                if (element == null) continue;

                element.Text = x.Value;
            }
        }

        private void StartupRestoreForm_Load(object sender, EventArgs e)
        {

        }

        // DeleteStartupBackup
        private void button2_Click(object sender, EventArgs e)
        {
            if (listRestoreItems.SelectedIndex > -1)
            {
                if (FluentMessageBox.Show("Do you really want to delete this backup?", "Delete Backup?", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    try
                    {
                        File.Delete(_backups[listRestoreItems.SelectedIndex]);
                    }
                    catch (Exception ex)
                    {
                        Logger.LogError("StartupRestoreForm.DeleteStartupBackup", ex.Message, ex.StackTrace);
                    }

                    RefreshBackups();
                }
            }
        }

        private void ShowPreview()
        {
            if (listRestoreItems.SelectedIndex > -1)
            {
                List<BackupStartupItem> backup = JsonConvert.DeserializeObject<List<BackupStartupItem>>(File.ReadAllText(_backups[listRestoreItems.SelectedIndex]));
                StartupPreviewForm f = new StartupPreviewForm(backup);
                f.ShowDialog(this);
            }
        }

        private void button39_Click(object sender, EventArgs e)
        {
            ShowPreview();
        }

        private void listRestoreItems_MouseDoubleClick(object sender, MouseEventArgs e)
        {
            ShowPreview();
        }

        // RestoreStartupBackup
        private void button1_Click(object sender, EventArgs e)
        {
            if (listRestoreItems.SelectedIndex <= -1) return;

            List<BackupStartupItem> backup = JsonConvert.DeserializeObject<List<BackupStartupItem>>(File.ReadAllText(_backups[listRestoreItems.SelectedIndex]));
            if (backup == null || backup.Count == 0) return;

            ActivityLogScope activity = ActivityLogService.BeginGroup("startup.restore-backup", "Restore startup backup",
                "Restored " + backup.Count + " startup item(s) from a saved backup.", "Startup", "Manual");
            Exception failure = null;
            try
            {
                foreach (BackupStartupItem item in backup)
                {
                    string keyPath = string.Empty;
                    RegistryKey hive = null;

                    if (item.RegistryLocation == StartupItemLocation.HKLM.ToString())
                    {
                        hive = Registry.LocalMachine;
                        if (item.StartupType == StartupItemType.Run.ToString()) keyPath = StartupHelper.LocalMachineRun;
                        else if (item.StartupType == StartupItemType.RunOnce.ToString()) keyPath = StartupHelper.LocalMachineRunOnce;
                    }
                    else if (item.RegistryLocation == StartupItemLocation.HKLMWoW.ToString())
                    {
                        hive = Registry.LocalMachine;
                        if (item.StartupType == StartupItemType.Run.ToString()) keyPath = StartupHelper.LocalMachineRunWoW;
                        else if (item.StartupType == StartupItemType.RunOnce.ToString()) keyPath = StartupHelper.LocalMachineRunOnceWow;
                    }
                    else if (item.RegistryLocation == StartupItemLocation.HKCU.ToString())
                    {
                        hive = Registry.CurrentUser;
                        if (item.StartupType == StartupItemType.Run.ToString()) keyPath = StartupHelper.CurrentUserRun;
                        else if (item.StartupType == StartupItemType.RunOnce.ToString()) keyPath = StartupHelper.CurrentUserRunOnce;
                    }

                    if (hive == null || string.IsNullOrWhiteSpace(keyPath))
                    {
                        ActivityLogService.MarkFailure("Restore startup item", "Unsupported startup location or type: " + item.Name);
                        continue;
                    }

                    try
                    {
                        using (RegistryKey key = ActivityRegistry.CreateSubKey(hive, keyPath, true))
                        {
                            if (key == null) throw new InvalidOperationException("The startup registry key could not be opened: " + keyPath);
                            ActivityRegistry.SetValue(key, item.Name, item.FileLocation, RegistryValueKind.String);
                        }
                    }
                    catch (Exception ex)
                    {
                        ActivityLogService.MarkFailure("Restore startup item " + item.Name, ex.Message);
                        Logger.LogError("StartupRestoreForm.RestoreStartupBackup", ex.Message, ex.StackTrace);
                    }
                }
            }
            catch (Exception ex)
            {
                failure = ex;
                ActivityLogService.MarkFailure("Restore startup backup", ex.Message);
                Logger.LogError("StartupRestoreForm.RestoreStartupBackup", ex.Message, ex.StackTrace);
            }
            finally
            {
                if (activity != null) activity.Complete(failure);
            }

            this.Close();
        }
    }
}
