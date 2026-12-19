using Microsoft.Win32;
using System;
using System.IO;

namespace Optimizer {
    /// <summary>
    /// Represents a base Windows startup item
    /// </summary>
    internal class StartupItem {
        internal string Name { get; set; }
        internal string FileLocation { get; set; }
        internal StartupItemLocation RegistryLocation { get; set; }
        internal StartupItemType StartupType { get; set; }

        /// <summary>True when Windows tracks an Enabled/Disabled state for this item (Windows 8+, non-RunOnce).</summary>
        internal bool CanToggle { get; set; }
        internal bool Enabled { get; set; } = true;

        internal virtual void Remove() { }
        internal virtual void LocateFile() { }
        internal virtual void LocateKey() { }

        public override string ToString()
        {
            if (RegistryLocation == StartupItemLocation.LMStartupFolder) return RegistryLocation.ToString();
            return string.Format("{0}:{1}", RegistryLocation, StartupType);
        }
    }

    internal sealed class FolderStartupItem : StartupItem {
        internal string Shortcut { get; set; }

        internal override void Remove()
        {
            try
            {
                if (File.Exists(Shortcut))
                {
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("Startup shortcut deletion", Shortcut,
                            "The startup shortcut was deleted. Its file contents are not snapshotted, so automatic restoration is disabled.");
                    File.Delete(Shortcut);
                }
            }
            catch (Exception ex)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Remove startup shortcut", ex.Message);
                Logger.LogError("FolderStartupItem.Remove", ex.Message, ex.StackTrace);
            }
        }

        internal override void LocateFile()
        {
            try
            {
                Utilities.FindFile(FileLocation);
            }
            catch (Exception ex)
            {
                Logger.LogError("FolderStartupItem.LocateFile", ex.Message, ex.StackTrace);
            }
        }
    }

    internal sealed class RegistryStartupItem : StartupItem {
        internal RegistryHive Hive { get; set; }
        internal string RegistrySubKey { get; set; }

        RegistryKey OpenKey(bool writable)
        {
            RegistryKey root;
            if (Hive == RegistryHive.LocalMachine) root = Registry.LocalMachine;
            else if (Hive == RegistryHive.CurrentUser) root = Registry.CurrentUser;
            else return null;

            return string.IsNullOrEmpty(RegistrySubKey) ? null : root.OpenSubKey(RegistrySubKey, writable);
        }

        internal override void LocateKey()
        {
            try
            {
                if (Hive != RegistryHive.LocalMachine && Hive != RegistryHive.CurrentUser) return;

                string root = Hive == RegistryHive.LocalMachine
                    ? Registry.LocalMachine.Name
                    : Registry.CurrentUser.Name;
                if (!string.IsNullOrEmpty(RegistrySubKey))
                {
                    Utilities.FindKeyInRegistry(root + "\\" + RegistrySubKey);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("RegistryStartupItem.LocateKey", ex.Message, ex.StackTrace);
            }
        }

        internal override void Remove()
        {
            try
            {
                using (RegistryKey key = OpenKey(true))
                {
                    if (key != null) ActivityRegistry.DeleteValue(key, Name, false);
                }
            }
            catch (Exception ex)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Remove startup registry value", ex.Message);
                Logger.LogError("RegistryStartupItem.Remove", ex.Message, ex.StackTrace);
            }
        }

        internal override void LocateFile()
        {
            try
            {
                Utilities.FindFile(SanitizePath(FileLocation));
            }
            catch (Exception ex)
            {
                Logger.LogError("RegistryStartupItem.LocateFile", ex.Message, ex.StackTrace);
            }
        }

        internal string SanitizePath(string s)
        {
            s = s.Replace("\"", string.Empty);
            int i;

            while (s.Contains("/"))
            {
                i = s.LastIndexOf("/");
                s = s.Substring(0, i);
            }

            i = s.IndexOf(".exe");
            s = s.Substring(0, i + 4);

            return s.Trim();
        }
    }
}
