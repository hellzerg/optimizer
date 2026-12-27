using System;
using System.IO;

namespace Optimizer {
    internal static class CoreHelper {
        internal readonly static string CoreFolder = CleanHelper.ProgramData + "\\Optimizer\\";
        internal readonly static string ExtractedIconsFolder = CleanHelper.ProgramData + "\\Optimizer\\ExtractedIcons\\";
        internal readonly static string FavIconsFolder = CleanHelper.ProgramData + "\\Optimizer\\FavIcons\\";
        internal readonly static string StartupItemsBackupFolder = CleanHelper.ProgramData + "\\Optimizer\\StartupBackup\\";

        // These files were extracted by older Optimizer versions into these two
        // application-owned directories. Delete only these exact legacy names.
        // Do not recursively remove either directory because users may have added files.
        static readonly string[] LegacyRequiredFiles =
        {
            "DisableOfficeTelemetryTasks.bat",
            "DisableOfficeTelemetryTasks.reg",
            "EnableOfficeTelemetryTasks.bat",
            "EnableOfficeTelemetryTasks.reg",
            "DisableTelemetryTasks.bat",
            "EnableTelemetryTasks.bat",
            "DisableXboxTasks.bat",
            "EnableXboxTasks.bat",
            "OneDrive_Uninstaller.cmd",
            "OneDrive_Uninstaller.bin",
            "GPEditEnablerInHome.bat",
            "AddOpenWithCMD.reg",
            "RestoreClassicPhotoViewer.reg",
            "DisableClassicPhotoViewer.reg",
            "EnableDefenderSafeMode1903Plus.bat"
        };

        static readonly string[] LegacyReadyMadeMenuFiles =
        {
            "DesktopShortcuts.reg",
            "SystemShortcuts.reg",
            "PowerMenu.reg",
            "SystemTools.reg",
            "WindowsApps.reg",
            "InstallTakeOwnership.reg",
            "RemoveTakeOwnership.reg"
        };

        internal static void Deploy()
        {
            Directory.CreateDirectory(CoreFolder);
            CleanupLegacyResourceFiles();
            Directory.CreateDirectory(ExtractedIconsFolder);
            Directory.CreateDirectory(FavIconsFolder);
            Directory.CreateDirectory(StartupItemsBackupFolder);
        }

        static void CleanupLegacyResourceFiles()
        {
            DeleteLegacyFiles(Path.Combine(CoreFolder, "Required"), LegacyRequiredFiles);
            DeleteLegacyFiles(Path.Combine(CoreFolder, "ReadyMadeMenus"), LegacyReadyMadeMenuFiles);
        }

        static void DeleteLegacyFiles(string folder, string[] fileNames)
        {
            if (!Directory.Exists(folder)) return;

            try
            {
                // Avoid following a junction/symlink that may have replaced an old folder.
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                {
                    Logger.LogWarning("CoreHelper.CleanupLegacyResources", "Skipped legacy resource cleanup because the target directory is a reparse point: " + folder);
                    return;
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("CoreHelper.CleanupLegacyResources", "Could not inspect legacy resource directory '" + folder + "': " + ex.Message);
                return;
            }

            foreach (string fileName in fileNames)
            {
                string path = Path.Combine(folder, fileName);
                try
                {
                    if (!File.Exists(path)) continue;
                    File.Delete(path);
                }
                catch (Exception ex)
                {
                    Logger.LogWarning("CoreHelper.CleanupLegacyResources", "Could not remove legacy file '" + path + "': " + ex.Message);
                }
            }

            try
            {
                // Remove the obsolete directory only when it is completely empty.
                if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0)
                    Directory.Delete(folder, false);
            }
            catch (Exception ex)
            {
                Logger.LogWarning("CoreHelper.CleanupLegacyResources", "Could not remove empty legacy directory '" + folder + "': " + ex.Message);
            }
        }
    }
}
