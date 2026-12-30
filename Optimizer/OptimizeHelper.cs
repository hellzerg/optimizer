using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Threading.Tasks;

namespace Optimizer {
    public static class OptimizeHelper {
        readonly static string DiagnosisAutoLoggerFolder = Path.Combine(CleanHelper.ProgramData, @"Microsoft\Diagnosis\ETLLogs\AutoLogger");

        internal static bool DisableTelemetryRunner()
        {
            bool compatTelRunner = Utilities.PreventProcessFromRunning("CompatTelRunner.exe");
            bool deviceCensus = Utilities.PreventProcessFromRunning("DeviceCensus.exe");
            return compatTelRunner && deviceCensus;
        }

        internal static bool EnablePeriodicRegistryBackup()
        {
            try
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Configuration Manager", "EnablePeriodicBackup", 1);
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.EnablePeriodicRegistryBackup", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Enable periodic registry backups", ex.Message);
                return false;
            }
        }

        internal static bool DisablePeriodicRegistryBackup()
        {
            return Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\Session Manager\Configuration Manager", "EnablePeriodicBackup");
        }

        internal static void EnablePerformanceTweaks()
        {
            // enable auto-complete in Run Dialog 
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\AutoComplete", "Append Completion", "yes", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\AutoComplete", "AutoSuggest", "yes", RegistryValueKind.String);

            // reduce dump file size
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\CrashControl", "CrashDumpEnabled", 3, RegistryValueKind.DWord);

            // disable Remote Assistance
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\System\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", "0", RegistryValueKind.DWord);

            // disable shaking to minimize
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "DisallowShaking", "1", RegistryValueKind.DWord);

            ActivityRegistry.SetValue("HKEY_CLASSES_ROOT\\AllFilesystemObjects\\shellex\\ContextMenuHandlers\\Copy To", "", "{C2FBB630-2971-11D1-A18C-00C04FD75D13}");
            ActivityRegistry.SetValue("HKEY_CLASSES_ROOT\\AllFilesystemObjects\\shellex\\ContextMenuHandlers\\Move To", "", "{C2FBB631-2971-11D1-A18C-00C04FD75D13}");

            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Control Panel\\Desktop", "AutoEndTasks", "1");
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Control Panel\\Desktop", "HungAppTimeout", "1000");
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Control Panel\\Desktop", "WaitToKillAppTimeout", "2000");
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Control Panel\\Desktop", "LowLevelHooksTimeout", "1000");
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoLowDiskSpaceChecks", "00000001", RegistryValueKind.DWord);
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "LinkResolveIgnoreLinkInfo", "00000001", RegistryValueKind.DWord);
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoResolveSearch", "00000001", RegistryValueKind.DWord);
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoResolveTrack", "00000001", RegistryValueKind.DWord);
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoInternetOpenWith", "00000001", RegistryValueKind.DWord);
            ActivityRegistry.SetValue("HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control", "WaitToKillServiceTimeout", "2000");

            Utilities.StopService("DiagTrack");
            Utilities.StopService("diagsvc");
            Utilities.StopService("diagnosticshub.standardcollector.service");
            Utilities.StopService("dmwappushservice");

            Utilities.TrySetServiceStartupType("RemoteRegistry", 4);

            Utilities.TrySetServiceStartupType("DiagTrack", 4);
            Utilities.TrySetServiceStartupType("diagsvc", 4);
            Utilities.TrySetServiceStartupType("diagnosticshub.standardcollector.service", 4);
            Utilities.TrySetServiceStartupType("dmwappushservice", 4);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Hidden", "1", RegistryValueKind.DWord);
            //ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSuperHidden", "1", RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", 1, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NoLazyMode", 1, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "AlwaysOn", 1, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "GPU Priority", 8, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Priority", 6, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "Scheduling Category", "High", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games", "SFIO Priority", "High", RegistryValueKind.String);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows Media Foundation", "EnableFrameServerMode", 0, RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Low Latency", "GPU Priority", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Low Latency", "Priority", 8, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Low Latency", "Scheduling Category", "Medium", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Low Latency", "SFIO Priority", "High", RegistryValueKind.String);
        }

        private static void DeleteClassesRootDefaultValueIfEmpty(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) return;

            try
            {
                bool deleteKey = false;
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey(relativePath, true))
                {
                    if (key == null) return;

                    ActivityRegistry.DeleteValue(key, string.Empty, false);
                    deleteKey = key.ValueCount == 0 && key.SubKeyCount == 0;
                }

                // Do not remove a key that contains registrations not created by this tweak.
                if (deleteKey)
                    ActivityRegistry.DeleteSubKey(Registry.ClassesRoot, relativePath, false);
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.DeleteClassesRootDefaultValueIfEmpty", relativePath + Environment.NewLine + ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Remove context-menu registry value", relativePath + ": " + ex.Message);
            }
        }

        internal static void DisablePerformanceTweaks()
        {
            // Remove only the overrides created by EnablePerformanceTweaks.
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoComplete", "Append Completion");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\AutoComplete", "AutoSuggest");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\CrashControl", "CrashDumpEnabled");
            Utilities.TryDeleteRegistryValue(true, @"System\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "DisallowShaking");

            DeleteClassesRootDefaultValueIfEmpty(@"AllFilesystemObjects\shellex\ContextMenuHandlers\Copy To");
            DeleteClassesRootDefaultValueIfEmpty(@"AllFilesystemObjects\shellex\ContextMenuHandlers\Move To");

            string desktopPath = @"Control Panel\Desktop";
            Utilities.TryDeleteRegistryValue(false, desktopPath, "AutoEndTasks");
            Utilities.TryDeleteRegistryValue(false, desktopPath, "HungAppTimeout");
            Utilities.TryDeleteRegistryValue(false, desktopPath, "WaitToKillAppTimeout");
            Utilities.TryDeleteRegistryValue(false, desktopPath, "LowLevelHooksTimeout");

            string explorerPoliciesPath = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
            Utilities.TryDeleteRegistryValue(false, explorerPoliciesPath, "NoLowDiskSpaceChecks");
            Utilities.TryDeleteRegistryValue(false, explorerPoliciesPath, "LinkResolveIgnoreLinkInfo");
            Utilities.TryDeleteRegistryValue(false, explorerPoliciesPath, "NoResolveSearch");
            Utilities.TryDeleteRegistryValue(false, explorerPoliciesPath, "NoResolveTrack");
            Utilities.TryDeleteRegistryValue(false, explorerPoliciesPath, "NoInternetOpenWith");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control", "WaitToKillServiceTimeout");

            // Services require a Start value; restore their usual client startup types rather than deleting it.
            Utilities.TrySetServiceStartupType("DiagTrack", 2);
            Utilities.TrySetServiceStartupType("diagsvc", 3);
            Utilities.TrySetServiceStartupType("diagnosticshub.standardcollector.service", 3);
            Utilities.TrySetServiceStartupType("dmwappushservice", 3);
            int remoteRegistryDefault = Utilities.CurrentWindowsVersion == WindowsVersion.Windows7 ? 3 : 4;
            Utilities.TrySetServiceStartupType("RemoteRegistry", remoteRegistryDefault);
            Utilities.StartService("DiagTrack");

            string explorerAdvancedPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
            Utilities.TryDeleteRegistryValue(false, explorerAdvancedPath, "HideFileExt");
            Utilities.TryDeleteRegistryValue(false, explorerAdvancedPath, "Hidden");

            string systemProfilePath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile";
            Utilities.TryDeleteRegistryValue(true, systemProfilePath, "SystemResponsiveness");
            Utilities.TryDeleteRegistryValue(true, systemProfilePath, "NoLazyMode");
            Utilities.TryDeleteRegistryValue(true, systemProfilePath, "AlwaysOn");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\WOW6432Node\Microsoft\Windows Media Foundation", "EnableFrameServerMode");

            string gamesPath = systemProfilePath + @"\Tasks\Games";
            Utilities.TryDeleteRegistryValue(true, gamesPath, "GPU Priority");
            Utilities.TryDeleteRegistryValue(true, gamesPath, "Priority");
            Utilities.TryDeleteRegistryValue(true, gamesPath, "Scheduling Category");
            Utilities.TryDeleteRegistryValue(true, gamesPath, "SFIO Priority");

            string lowLatencyPath = systemProfilePath + @"\Tasks\Low Latency";
            Utilities.TryDeleteRegistryValue(true, lowLatencyPath, "GPU Priority");
            Utilities.TryDeleteRegistryValue(true, lowLatencyPath, "Priority");
            Utilities.TryDeleteRegistryValue(true, lowLatencyPath, "Scheduling Category");
            Utilities.TryDeleteRegistryValue(true, lowLatencyPath, "SFIO Priority");
        }

        internal static void DisableTelemetryServices()
        {
            Utilities.StopService("DiagTrack");
            Utilities.StopService("diagnosticshub.standardcollector.service");
            Utilities.StopService("dmwappushservice");
            Utilities.StopService("DcpSvc");

            Utilities.TrySetServiceStartupType("DiagTrack", 4);
            Utilities.TrySetServiceStartupType("diagnosticshub.standardcollector.service", 4);
            Utilities.TrySetServiceStartupType("dmwappushservice", 4);
            Utilities.TrySetServiceStartupType("DcpSvc", 4);

            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\default\WiFi\AllowAutoConnectToWiFiSenseHotspots",
                "value", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\default\WiFi\AllowWiFiHotSpotReporting",
                "value", 0, RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableEngine", 1, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AppCompat", "SbEnable", 0, RegistryValueKind.DWord);

            if (Environment.Is64BitOperatingSystem)
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Policies\Microsoft\Windows\AppCompat", "DisableEngine", 1, RegistryValueKind.DWord);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Policies\Microsoft\Windows\AppCompat", "SbEnable", 0, RegistryValueKind.DWord);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Policies\Microsoft\Windows\AppCompat", "DisablePCA", 1, RegistryValueKind.DWord);
            }

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisablePCA", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableUAR", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Device Metadata", "PreventDeviceMetadataFromNetwork", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\WMI\AutoLogger\SQMLogger", "Start", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\current\device\System", "AllowExperimentation", 0);

            // Responsible for battery usage functionality in Windows 10/11
            //Utilities.DisableProtectedService("WdiSystemHost");
            Utilities.DisableProtectedService("WdiServiceHost");
        }

        internal static void EnableTelemetryServices()
        {
            string wifiSensePath = @"SOFTWARE\Microsoft\PolicyManager\default\WiFi\AllowAutoConnectToWiFiSenseHotspots";
            string wifiHotspotPath = @"SOFTWARE\Microsoft\PolicyManager\default\WiFi\AllowWiFiHotSpotReporting";
            Utilities.TryDeleteRegistryValue(true, wifiSensePath, "value");
            Utilities.TryDeleteRegistryValue(true, wifiHotspotPath, "value");

            string appCompatPath = @"SOFTWARE\Policies\Microsoft\Windows\AppCompat";
            Utilities.TryDeleteRegistryValue(true, appCompatPath, "DisableEngine");
            Utilities.TryDeleteRegistryValue(true, appCompatPath, "SbEnable");
            Utilities.TryDeleteRegistryValue(true, appCompatPath, "AITEnable");
            Utilities.TryDeleteRegistryValue(true, appCompatPath, "DisableInventory");
            Utilities.TryDeleteRegistryValue(true, appCompatPath, "DisablePCA");
            Utilities.TryDeleteRegistryValue(true, appCompatPath, "DisableUAR");

            if (Environment.Is64BitOperatingSystem)
            {
                string appCompat32Path = @"SOFTWARE\Wow6432Node\Policies\Microsoft\Windows\AppCompat";
                Utilities.TryDeleteRegistryValue(true, appCompat32Path, "DisableEngine");
                Utilities.TryDeleteRegistryValue(true, appCompat32Path, "SbEnable");
                Utilities.TryDeleteRegistryValue(true, appCompat32Path, "DisablePCA");
            }

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Device Metadata", "PreventDeviceMetadataFromNetwork");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\WMI\AutoLogger\SQMLogger", "Start");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\PolicyManager\current\device\System", "AllowExperimentation");

            Utilities.TrySetServiceStartupType("DiagTrack", 2);
            Utilities.TrySetServiceStartupType("diagnosticshub.standardcollector.service", 3);
            Utilities.TrySetServiceStartupType("dmwappushservice", 3);
            Utilities.TrySetServiceStartupType("DcpSvc", 3);
            Utilities.EnableProtectedService("WdiServiceHost");
            Utilities.StartService("DiagTrack");
        }

        internal static void DisableMediaPlayerSharing()
        {
            Utilities.StopService("WMPNetworkSvc");
            Utilities.TrySetServiceStartupType("WMPNetworkSvc", 4);
        }

        internal static void EnableMediaPlayerSharing()
        {
            Utilities.TrySetServiceStartupType("WMPNetworkSvc", 3);
        }

        internal static void DisableNetworkThrottling()
        {
            Int32 tempInt = Convert.ToInt32("ffffffff", 16);
            ActivityRegistry.SetValue("HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "NetworkThrottlingIndex", tempInt, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Psched", "NonBestEffortLimit", 0, RegistryValueKind.DWord);
        }

        internal static void EnableNetworkThrottling()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Psched", "NonBestEffortLimit");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex");
        }

        //internal static void DisableSkypeAds()
        //{
        //    ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings\\ZoneMap\\Domains\\skype.com\\apps", "https", "00000004", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings\\ZoneMap\\Domains\\skype.com\\apps", "http", "00000004", RegistryValueKind.DWord);
        //}

        //internal static void EnableSkypeAds()
        //{
        //    try
        //    {
        //        Registry.CurrentUser.OpenSubKey(@"Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings\\ZoneMap\\Domains\\skype.com\\apps", true).DeleteValue("http", false);
        //        Registry.CurrentUser.OpenSubKey(@"Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings\\ZoneMap\\Domains\\skype.com\\apps", true).DeleteValue("https", false);
        //    }
        //    catch (Exception ex)
        //    {
        //        ErrorLogger.LogError("Optimize.EnableSkypeAds", ex.Message, ex.StackTrace);
        //    }
        //}

        internal static void DisableHomeGroup()
        {
            Utilities.StopService("HomeGroupListener");
            Utilities.StopService("HomeGroupProvider");

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\HomeGroup", "DisableHomeGroup", "1", RegistryValueKind.DWord);
            Utilities.TrySetServiceStartupType("HomeGroupListener", 4);
            Utilities.TrySetServiceStartupType("HomeGroupProvider", 4);
        }

        internal static void EnableHomeGroup()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\HomeGroup", "DisableHomeGroup");
            Utilities.TrySetServiceStartupType("HomeGroupListener", 3);
            Utilities.TrySetServiceStartupType("HomeGroupProvider", 3);
        }

        internal static void DisablePrintService()
        {
            Utilities.StopService("Spooler");
            Utilities.TrySetServiceStartupType("Spooler", 3);
        }

        internal static void EnablePrintService()
        {
            Utilities.TrySetServiceStartupType("Spooler", 2);
            Utilities.StartService("Spooler");
        }

        internal static void DisableSuperfetch()
        {
            Utilities.StopService("SysMain");
            //Utilities.StopService("Schedule");

            Utilities.TrySetServiceStartupType("SysMain", 4);
            //ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\services\Schedule", "Start", "4", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnableSuperfetch", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnablePrefetcher", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "SfTracingState", "1", RegistryValueKind.DWord);
        }

        internal static void EnableSuperfetch()
        {
            Utilities.TrySetServiceStartupType("SysMain", 2);
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnableSuperfetch");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "EnablePrefetcher");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters", "SfTracingState");
            Utilities.StartService("SysMain");
        }

        internal static void EnableCompatibilityAssistant()
        {
            Utilities.TrySetServiceStartupType("PcaSvc", 3);
        }

        internal static void DisableCompatibilityAssistant()
        {
            Utilities.StopService("PcaSvc");
            Utilities.TrySetServiceStartupType("PcaSvc", 4);
        }

        internal static bool DisableSystemRestore()
        {
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Delete restore points", "Volume Shadow Copy",
                    "Existing restore points are deleted by this action. That destructive operation cannot be reconstructed by Optimizer.");
            Utilities.ProcessExecutionResult deletion = Utilities.RunProcess(
                Utilities.SystemToolPath("vssadmin.exe"),
                300000,
                "delete", "shadows", "/for=c:", "/all", "/quiet");
            if (!deletion.Succeeded)
            {
                Logger.LogError("Optimize.DisableSystemRestore", deletion.FailureMessage, deletion.StandardError);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Delete restore points", deletion.FailureMessage);
                return false;
            }

            Utilities.StopService("VSS");
            try
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableSR", 1, RegistryValueKind.DWord);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableConfig", "1", RegistryValueKind.DWord);
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.DisableSystemRestore", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Disable System Restore", ex.Message);
                return false;
            }
        }

        internal static bool EnableSystemRestore()
        {
            bool disableRestoreRemoved = Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableSR");
            bool disableConfigRemoved = Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore", "DisableConfig");

            // VSS is demand-start; removing the policy is sufficient. Do not force it
            // to run when Windows normally starts it only for backup/restore operations.
            return disableRestoreRemoved && disableConfigRemoved;
        }

        internal static void DisableDefenderTelemetry()
        {
            const string spynetPath = @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet";

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\" + spynetPath, "SpynetReporting", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\" + spynetPath, "SubmitSamplesConsent", 2, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\MRT", "DontReportInfectionInformation", 1, RegistryValueKind.DWord);

            if (Utilities.CurrentWindowsVersion >= WindowsVersion.Windows10)
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\" + spynetPath, "DisableBlockAtFirstSeen", 1, RegistryValueKind.DWord);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows Defender\MpEngine", "MpEnablePus", 0, RegistryValueKind.DWord);
            }
        }

        internal static void EnableDefenderTelemetry()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "SpynetReporting");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "SubmitSamplesConsent");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\MRT", "DontReportInfectionInformation");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "DisableBlockAtFirstSeen");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows Defender\MpEngine", "MpEnablePus");
        }

        internal static void DisableSearch()
        {
            Utilities.StopService("WSearch");
            Utilities.TrySetServiceStartupType("WSearch", 4);
        }

        internal static void EnableSearch()
        {
            Utilities.TrySetServiceStartupType("WSearch", 2);
            Utilities.StartService("WSearch");
        }

        internal static void DisableSMB(string v)
        {
            SetSmbServerProtocol(v, false);
            SetSmbClientProtocol(v, false);
        }

        internal static void EnableSMB(string v)
        {
            SetSmbServerProtocol(v, true);
            SetSmbClientProtocol(v, true);
        }

        internal static bool ResetSMB(string version)
        {
            ValidateSmbVersion(version);

            // The server-side SMB1/SMB2 registry values default to enabled when absent.
            // Remove the explicit value instead of writing an explicit "$true" policy.
            if (!Utilities.TryDeleteRegistryValue(
                true,
                @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters",
                "SMB" + version))
            {
                return false;
            }

            // SMB2 is part of the default client configuration. SMB1 is restored only
            // when its optional client feature is known to be enabled on this installation.
            bool? enableClientProtocol = version == "2"
                ? (bool?)true
                : ShouldEnableSmb1ClientOnReset();

            if (!enableClientProtocol.HasValue)
            {
                // Do not guess when Windows cannot report the optional-feature state.
                // The server override is already removed, but the client reset is incomplete.
                Logger.LogWarning(
                    "Optimize.ResetSMB",
                    "The SMB1 optional client feature state could not be determined. The server override was removed, but the client driver configuration was left unchanged.");
                return false;
            }

            SetSmbClientProtocol(version, enableClientProtocol.Value);
            return true;
        }

        private static bool? ShouldEnableSmb1ClientOnReset()
        {
            if (Utilities.CurrentWindowsVersion == WindowsVersion.Windows7 ||
                Utilities.CurrentWindowsVersion == WindowsVersion.Windows8)
            {
                return true;
            }

            if (Utilities.CurrentWindowsVersion == WindowsVersion.Windows10)
            {
                object buildValue = Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion",
                    "CurrentBuildNumber",
                    null);

                int buildNumber;
                if (int.TryParse(Convert.ToString(buildValue), out buildNumber) && buildNumber < 16299)
                {
                    return true;
                }
            }

            // From Windows 10 version 1709 onward, SMB1 optional-feature defaults vary
            // by edition and upgrade history. Do not treat a failed query as Disabled.
            return IsWindowsOptionalFeatureEnabled("SMB1Protocol-Client");
        }

        private static bool? IsWindowsOptionalFeatureEnabled(string featureName)
        {
            // Feature names are internal constants supplied by Optimizer, not user input.
            string script = "try { $feature = Get-WindowsOptionalFeature -Online -FeatureName '" + featureName + "' -ErrorAction Stop; " +
                "switch ($feature.State.ToString()) { " +
                "'Enabled' { 'enabled' } 'EnablePending' { 'enabled' } " +
                "'Disabled' { 'disabled' } 'DisabledWithPayloadRemoved' { 'disabled' } " +
                "default { 'unknown' } } } catch { 'unknown' }";
            string powerShellPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                @"WindowsPowerShell\v1.0\powershell.exe");

            try
            {
                using (Process process = new Process())
                {
                    process.StartInfo.FileName = File.Exists(powerShellPath) ? powerShellPath : "powershell.exe";
                    process.StartInfo.Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script + "\"";
                    process.StartInfo.CreateNoWindow = true;
                    process.StartInfo.UseShellExecute = false;
                    process.StartInfo.RedirectStandardOutput = true;
                    process.StartInfo.RedirectStandardError = true;

                    if (!process.Start())
                        return null;

                    Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
                    Task<string> standardError = process.StandardError.ReadToEndAsync();

                    const int queryTimeoutMilliseconds = 15000;
                    if (!process.WaitForExit(queryTimeoutMilliseconds))
                    {
                        try
                        {
                            process.Kill();
                            process.WaitForExit(5000);
                        }
                        catch (InvalidOperationException)
                        {
                            // The process exited between the timeout check and Kill().
                        }

                        Logger.LogWarning(
                            "Optimize.IsWindowsOptionalFeatureEnabled",
                            "The Windows optional-feature query timed out. The SMB1 client state is unknown.");
                        return null;
                    }

                    Task.WaitAll(standardOutput, standardError);
                    string result = standardOutput.Result.Trim();
                    if (process.ExitCode != 0)
                    {
                        Logger.LogWarning(
                            "Optimize.IsWindowsOptionalFeatureEnabled",
                            "The Windows optional-feature query failed: " + standardError.Result.Trim());
                        return null;
                    }

                    if (string.Equals(result, "enabled", StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (string.Equals(result, "disabled", StringComparison.OrdinalIgnoreCase))
                        return false;

                    Logger.LogWarning(
                        "Optimize.IsWindowsOptionalFeatureEnabled",
                        "Windows returned an unrecognized optional-feature state: " + result);
                    return null;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.IsWindowsOptionalFeatureEnabled", ex.Message, ex.StackTrace);
                return null;
            }
        }

        private static void SetSmbServerProtocol(string version, bool enabled)
        {
            ValidateSmbVersion(version);

            if (Utilities.CurrentWindowsVersion >= WindowsVersion.Windows8)
            {
                string protocol = version == "1" ? "EnableSMB1Protocol" : "EnableSMB2Protocol";
                string state = enabled ? "$true" : "$false";
                string featureCheck = version == "1"
                    ? "$smb1ServerFeature = $null; try { $smb1ServerFeature = Get-WindowsOptionalFeature -Online -FeatureName 'SMB1Protocol-Server' -ErrorAction Stop } catch {}; if (($null -ne $smb1ServerFeature) -and ($smb1ServerFeature.State -ne 'Enabled') -and ($smb1ServerFeature.State -ne 'EnablePending')) { exit 0 }; "
                    : string.Empty;
                string script = "try { Import-Module SmbShare -ErrorAction Stop; " + featureCheck + "Set-SmbServerConfiguration -" + protocol + " " + state + " -Force -Confirm:$false -ErrorAction Stop; exit 0 } catch { $message = $_.Exception.Message; if ($message -match '(?i)specified service does not exist') { exit 0 }; [Console]::Error.WriteLine($message); exit 1 }";

                RunSmbPowerShellCommand(script);
                return;
            }

            const string parametersPath = @"SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters";
            if (enabled)
            {
                Utilities.TryDeleteRegistryValue(true, parametersPath, "SMB" + version);
            }
            else
            {
                using (RegistryKey key = ActivityRegistry.CreateSubKey(Registry.LocalMachine, parametersPath))
                {
                    ActivityRegistry.SetValue(key, "SMB" + version, 0, RegistryValueKind.DWord);
                }
            }
        }

        private static void SetSmbClientProtocol(string version, bool enabled)
        {
            ValidateSmbVersion(version);

            string driverName = "MRxSmb" + version + "0";
            string driverPath = @"SYSTEM\CurrentControlSet\Services\" + driverName;
            const string workstationPath = @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation";

            using (RegistryKey workstation = Registry.LocalMachine.OpenSubKey(workstationPath, true))
            {
                if (workstation == null)
                    throw new InvalidOperationException("The LanmanWorkstation service registry key is unavailable.");

                string[] currentDependencies = workstation.GetValue("DependOnService") as string[];
                List<string> dependencies = currentDependencies == null || currentDependencies.Length == 0
                    ? new List<string> { "Bowser", "MRxSmb10", "MRxSmb20", "NSI" }
                    : new List<string>(currentDependencies);

                using (RegistryKey driver = Registry.LocalMachine.OpenSubKey(driverPath, true))
                {
                    if (driver != null)
                    {
                        ActivityRegistry.SetValue(driver, "Start", enabled ? 2 : 4, RegistryValueKind.DWord);
                    }

                    bool shouldBeDependency = enabled && driver != null;
                    bool dependencyExists = dependencies.Exists(x => x.Equals(driverName, StringComparison.OrdinalIgnoreCase));

                    if (!shouldBeDependency)
                    {
                        dependencies.RemoveAll(x => x.Equals(driverName, StringComparison.OrdinalIgnoreCase));
                    }
                    else if (!dependencyExists)
                    {
                        int insertAt = -1;
                        if (version == "1")
                        {
                            insertAt = dependencies.FindIndex(x => x.Equals("MRxSmb20", StringComparison.OrdinalIgnoreCase));
                        }

                        if (insertAt < 0)
                        {
                            insertAt = dependencies.FindIndex(x => x.Equals("NSI", StringComparison.OrdinalIgnoreCase));
                        }

                        if (insertAt < 0)
                        {
                            dependencies.Add(driverName);
                        }
                        else
                        {
                            dependencies.Insert(insertAt, driverName);
                        }
                    }

                    if (!SmbDependenciesEqual(currentDependencies, dependencies))
                    {
                        ActivityRegistry.SetValue(workstation, "DependOnService", dependencies.ToArray(), RegistryValueKind.MultiString);
                    }
                }
            }
        }

        private static bool SmbDependenciesEqual(string[] current, List<string> updated)
        {
            if (current == null || current.Length != updated.Count)
                return false;

            for (int i = 0; i < current.Length; i++)
            {
                if (!current[i].Equals(updated[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            return true;
        }

        private static void RunSmbPowerShellCommand(string script)
        {
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("SMB PowerShell operation", "SMB server configuration",
                    "The SMB configuration command runs through PowerShell. Its complete system side effects are not snapshotted.");
            string powerShellPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");

            string executable = File.Exists(powerShellPath) ? powerShellPath : "powershell.exe";
            Utilities.ProcessExecutionResult result = Utilities.RunProcess(
                executable,
                "-NoLogo",
                "-NoProfile",
                "-NonInteractive",
                "-ExecutionPolicy",
                "Bypass",
                "-Command",
                script);

            if (!result.Succeeded)
            {
                string error = string.IsNullOrWhiteSpace(result.StandardError)
                    ? result.StandardOutput
                    : result.StandardError;
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(error)
                    ? "The SMB server configuration command failed: " + result.FailureMessage
                    : error.Trim());
            }
        }

        private static void ValidateSmbVersion(string version)
        {
            if (version != "1" && version != "2")
                throw new ArgumentOutOfRangeException("version", version, "Only SMBv1 and SMBv2 are supported.");
        }

        internal static bool DisableNTFSTimeStamp()
        {
            const string keyPath = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\FileSystem";
            const string valueName = "NtfsDisableLastAccessUpdate";
            ActivityValueSnapshot previous = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
            if (previous == null)
                throw new InvalidOperationException("The NTFS last-access setting could not be inspected before applying the change.");

            Utilities.ProcessExecutionResult setResult = Utilities.RunProcess(
                Utilities.SystemToolPath("fsutil.exe"), "behavior", "set", "disablelastaccess", "1");
            ActivityValueSnapshot applied = null;
            try
            {
                applied = ActivityRegistry.RecordExternalValueChange(
                    keyPath, valueName, RegistryView.Default, previous);
            }
            catch (Exception ex)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Verify NTFS last-access setting", ex.Message);
                Logger.LogWarning("OptimizeHelper.DisableNTFSTimeStamp", ex.Message);
            }

            bool snapshotCaptured = applied != null && applied.Exists &&
                string.Equals(applied.Kind, RegistryValueKind.DWord.ToString(), StringComparison.OrdinalIgnoreCase);
            int rawValue = 0;
            bool registryValueReadable = snapshotCaptured &&
                int.TryParse(applied.Data, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out rawValue);
            bool lastAccessUpdatesDisabled = registryValueReadable &&
                (unchecked((uint)rawValue) & 0x00000001u) != 0;

            if (!setResult.Succeeded || !lastAccessUpdatesDisabled)
            {
                string detail = !setResult.Succeeded
                    ? setResult.FailureMessage
                    : !snapshotCaptured
                        ? "The resulting NTFS registry value could not be captured as REG_DWORD."
                        : !registryValueReadable
                            ? "The resulting NTFS registry value could not be decoded."
                            : "The NTFS registry bit that disables last-access updates was not set.";

                bool rolledBack = applied != null && ActivityRegistry.RestoreValue(
                    keyPath, valueName, previous, RegistryView.Default.ToString(), applied);
                if (!rolledBack)
                    ActivityLogService.MarkNonRestorable("NTFS last-access setting", keyPath + "\\" + valueName,
                        "The command failed verification and the original registry value could not be restored safely.");

                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Disable NTFS last-access timestamps", detail +
                        (rolledBack ? " The previous registry value was restored." : " Rollback could not be verified."));
                Logger.LogWarning("OptimizeHelper.DisableNTFSTimeStamp", detail);
                return false;
            }

            ActivityLogService.MarkRestartRequired();
            return true;
        }

        internal static bool EnableNTFSTimeStamp()
        {
            const string keyPath = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\FileSystem";
            const string valueName = "NtfsDisableLastAccessUpdate";
            ActivityValueSnapshot before = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
            if (before == null)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Reset NTFS last-access timestamps", "The current registry state could not be inspected.");
                return false;
            }

            // During an audited reset, ActivityRegistry restores the exact pre-tweak value.
            // During a recorded toggle reset, ActivityRegistry restores the exact captured
            // pre-tweak value. If that baseline is unavailable, the registry facade refuses to
            // delete an existing override rather than guessing a Windows default.
            if (!Utilities.TryDeleteRegistryValue(
                true,
                @"SYSTEM\CurrentControlSet\Control\FileSystem",
                valueName))
                return false;

            ActivityValueSnapshot after = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
            if (after == null)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Verify NTFS reset", "The resulting registry state could not be inspected.");
                return false;
            }

            if (ActivityLogService.CurrentRequestedToggleState == false)
            {
                ActivityValueSnapshot original;
                ActivityValueSnapshot applied;
                if (!ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                    ActivityResourceType.RegistryValue, keyPath, valueName, RegistryView.Default.ToString(),
                    out original, out applied))
                {
                    ActivityLogService.MarkFailure("Verify NTFS reset", "The original registry value was not captured; the reset cannot be verified safely.");
                    return false;
                }

                if (!ActivityLogService.ValueEquals(after, original))
                {
                    ActivityLogService.MarkFailure("Verify NTFS reset", "The original registry value was not restored.");
                    return false;
                }
            }
            else if (after.Exists)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Verify NTFS reset", "The explicit NTFS override remains after reset.");
                return false;
            }

            if (!ActivityLogService.ValueEquals(before, after))
                ActivityLogService.MarkRestartRequired();
            return true;
        }

        internal static void DisableErrorReporting()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\PCHealth\ErrorReporting", "DoReport", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1);

            Utilities.StopService("WerSvc");
            Utilities.StopService("wercplsupport");
            Utilities.TrySetServiceStartupType("WerSvc", 4);
            Utilities.TrySetServiceStartupType("wercplsupport", 4);
        }

        internal static void EnableErrorReporting()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\PCHealth\ErrorReporting", "DoReport");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled");
            Utilities.TrySetServiceStartupType("WerSvc", 3);
            Utilities.TrySetServiceStartupType("wercplsupport", 3);
        }

        // not used

        //internal static void DisableTransparency()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", "00000000", RegistryValueKind.DWord);
        //}

        //internal static void EnableTransparency()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", "00000001", RegistryValueKind.DWord);
        //}

        //internal static void EnableDarkTheme()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes", "AppsUseLightTheme", "0", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes", "SystemUsesLightTheme", "0", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", "0", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", "0", RegistryValueKind.DWord);
        //}

        //internal static void EnableLightTheme()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes", "AppsUseLightTheme", "1", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes", "SystemUsesLightTheme", "1", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", "1", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", "1", RegistryValueKind.DWord);
        //}

        internal static void EnableLegacyVolumeSlider()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows NT\CurrentVersion\MTCUVC", "EnableMtcUvc", "0", RegistryValueKind.DWord);
        }

        internal static void DisableLegacyVolumeSlider()
        {
            Utilities.TryDeleteRegistryValue(true, @"Software\Microsoft\Windows NT\CurrentVersion\MTCUVC", "EnableMtcUvc");
        }

        internal static void EnableTaskbarColor()
        {
            // disable transparency
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", "0", RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\DWM", "ColorPrevalence", "00000001", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize", "ColorPrevalence", "00000000", RegistryValueKind.DWord);
        }

        internal static void DisableTaskbarColor()
        {
            // Remove only the values introduced by EnableTaskbarColor so Windows can use its defaults.
            const string personalizePath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            Utilities.TryDeleteRegistryValue(false, personalizePath, "EnableTransparency");
            Utilities.TryDeleteRegistryValue(false, personalizePath, "ColorPrevalence");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\DWM", "ColorPrevalence");
        }

        internal static void UninstallOneDrive()
        {
            const string operation = "Uninstall OneDrive";
            try
            {
                bool installed;
                string inspectionError;
                if (!Utilities.TryGetOneDriveInstallationState(out installed, out inspectionError))
                {
                    string message = TweakAuditText.Get("taDetailsOneDriveDirectoryFailure",
                        "OneDrive installation paths could not be inspected reliably.");
                    if (!string.IsNullOrWhiteSpace(inspectionError)) message += " " + inspectionError;
                    Logger.LogError("Optimize.UninstallOneDrive", message, null);
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure(operation, message);
                    return;
                }

                if (!installed)
                {
                    // The requested state is already satisfied. Do not require the legacy setup
                    // executable when there is no OneDrive sync client to uninstall.
                    if (ActivityLogService.IsRecording)
                    {
                        ActivityLogService.RecordSkippedResource(operation,
                            ActivityResourceType.OneDriveInstallation,
                            TweakAuditText.Get("taDetailsOneDriveClient", "OneDrive client"),
                            TweakAuditText.Get("taDetailsOneDriveSkipReason",
                                "OneDrive is not present; uninstallation was skipped because the requested state is already satisfied."));
                    }
                    return;
                }

                // Do not terminate OneDrive.exe: the uninstaller should shut the client down itself
                // so that an active sync operation is not interrupted by Optimizer.
                string windowsFolder = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (string.IsNullOrWhiteSpace(windowsFolder))
                    throw new InvalidOperationException("The Windows installation directory could not be resolved.");

                string[] setupCandidates =
                {
                    Path.Combine(windowsFolder, "SysWOW64", "OneDriveSetup.exe"),
                    Path.Combine(windowsFolder, "System32", "OneDriveSetup.exe")
                };
                string setupPath = Array.Find(setupCandidates, File.Exists);
                if (setupPath == null)
                {
                    const string message = "OneDrive is installed, but OneDriveSetup.exe was not found in the Windows system directories. The client was not changed.";
                    Logger.LogError("Optimize.UninstallOneDrive", message, null);
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure(operation, message);
                    return;
                }

                using (Process uninstaller = new Process())
                {
                    uninstaller.StartInfo.FileName = setupPath;
                    uninstaller.StartInfo.Arguments = "/uninstall";
                    uninstaller.StartInfo.UseShellExecute = false;
                    uninstaller.StartInfo.CreateNoWindow = true;
                    uninstaller.StartInfo.WindowStyle = ProcessWindowStyle.Hidden;

                    if (!uninstaller.Start())
                        throw new InvalidOperationException("OneDriveSetup.exe could not be started.");

                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("External application uninstall", setupPath,
                            "The OneDrive sync client is uninstalled. Optimizer does not delete or move the user's OneDrive folders or file contents. Local-only and pending-sync files are left on this device.");

                    const int uninstallTimeoutMilliseconds = 120000;
                    if (!uninstaller.WaitForExit(uninstallTimeoutMilliseconds))
                    {
                        const string message = "OneDriveSetup.exe did not exit within 120 seconds. The process was not force-terminated; verify the uninstall status and sync state before retrying.";
                        Logger.LogError("Optimize.UninstallOneDrive", message, null);
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure(operation, message);
                        return;
                    }

                    bool stillInstalled;
                    string verificationError;
                    if (!Utilities.TryGetOneDriveInstallationState(out stillInstalled, out verificationError))
                    {
                        string message = "The OneDrive uninstaller exited, but the resulting installation state could not be verified.";
                        if (!string.IsNullOrWhiteSpace(verificationError)) message += " " + verificationError;
                        Logger.LogError("Optimize.UninstallOneDrive", message, null);
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure(operation, message);
                        return;
                    }

                    if (stillInstalled)
                    {
                        string message = "OneDriveSetup.exe exited with code " + uninstaller.ExitCode + ", but the OneDrive sync client is still present.";
                        Logger.LogError("Optimize.UninstallOneDrive", message, null);
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure(operation, message);
                        return;
                    }

                    if (uninstaller.ExitCode != 0)
                        Logger.LogWarning("Optimize.UninstallOneDrive", "OneDriveSetup.exe returned exit code " + uninstaller.ExitCode + ", but the client is no longer present and the requested state was verified.");
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.UninstallOneDrive", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure(operation, ex.Message);
            }
        }

        internal static void InstallOneDrive()
        {
            try
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", "0", RegistryValueKind.DWord);

                using (RegistryKey localMachine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    using (RegistryKey key = ActivityRegistry.CreateSubKey(localMachine, @"SOFTWARE\Microsoft\OneDrive"))
                    {
                        ActivityRegistry.DeleteValue(key, "PreventNetworkTrafficPreUserSignIn", false, RegistryView.Registry64);
                    }
                }

                string oneDriveInstaller;
                if (Environment.Is64BitOperatingSystem)
                {
                    oneDriveInstaller = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "Windows\\SysWOW64\\OneDriveSetup.exe");
                }
                else
                {
                    oneDriveInstaller = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory), "Windows\\System32\\OneDriveSetup.exe");
                }
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkNonRestorable("OneDrive installer", oneDriveInstaller,
                        "The OneDrive installer performs an external system installation. Its complete file and package changes are not snapshotted.");
                Process.Start(oneDriveInstaller);
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.InstallOneDrive", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Install OneDrive", ex.Message);
            }
        }

        internal static void DisableCortana()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\SearchSettings", "IsDeviceSearchHistoryEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWebOverMeteredConnections", "0", RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Search", "HistoryViewEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Search", "DeviceHistoryEnabled", "0", RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Search", "AllowSearchToUseLocation", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Search", "CortanaConsent", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCloudSearch", "0", RegistryValueKind.DWord);
        }

        internal static void EnableCortana()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\SearchSettings", @"IsDeviceSearchHistoryEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", @"AllowCortana");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", @"DisableWebSearch");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", @"ConnectedSearchUseWeb");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", @"ConnectedSearchUseWebOverMeteredConnections");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", @"HistoryViewEnabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", @"DeviceHistoryEnabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", @"AllowSearchToUseLocation");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", @"BingSearchEnabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Search", @"CortanaConsent");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", @"AllowCloudSearch");
        }

        internal static void EnableGamingMode()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar", "AllowAutoGameMode", 1, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\System\GameConfigStore", "GameDVR_FSEBehaviorMode", 2, RegistryValueKind.DWord);
        }

        internal static void DisableGamingMode()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\GameBar", "AllowAutoGameMode");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\GameBar", "AutoGameModeEnabled");
            Utilities.TryDeleteRegistryValue(false, @"System\GameConfigStore", "GameDVR_FSEBehaviorMode");
        }

        internal static void EnableHAGS()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, RegistryValueKind.DWord);
        }

        internal static void DisableHAGS()
        {
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
        }

        private const int NativeMouseWheelDirectionMinimumBuild = 26100;
        private const int HwndBroadcast = 0xffff;
        private const uint WmSettingChange = 0x001a;

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SendNotifyMessage(IntPtr hWnd, uint message, UIntPtr wParam, string lParam);

        // Registry changes are persisted immediately, but the input stack may cache wheel
        // direction until the mouse is re-enumerated or the user signs in again.
        internal static bool RequiresMouseWheelReconnect
        {
            get { return true; }
        }

        private static bool SupportsNativeMouseWheelDirectionSetting()
        {
            try
            {
                using (RegistryKey versionKey = Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    int buildNumber;
                    string buildText = Convert.ToString(versionKey?.GetValue("CurrentBuildNumber"));
                    return int.TryParse(buildText, out buildNumber) &&
                           buildNumber >= NativeMouseWheelDirectionMinimumBuild;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("OptimizeHelper.SupportsNativeMouseWheelDirectionSetting", ex.Message, ex.StackTrace);
                return false;
            }
        }

        private static bool RemoveLegacyMouseWheelOverrides()
        {
            const string query = "SELECT PNPDeviceID FROM Win32_PointingDevice WHERE PointingType = 3 OR PointingType = 9";
            HashSet<string> deviceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\CIMV2", query))
                using (ManagementObjectCollection devices = searcher.Get())
                {
                    foreach (ManagementObject device in devices)
                    {
                        using (device)
                        {
                            string deviceId = device["PNPDeviceID"] as string;
                            if (IsValidPnpDeviceId(deviceId))
                                deviceIds.Add(deviceId);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ActivityLogService.MarkFailure("Enumerate mouse devices", ex.Message);
                Logger.LogError("OptimizeHelper.RemoveLegacyMouseWheelOverrides", ex.Message, ex.StackTrace);
                return false;
            }

            bool succeeded = true;
            foreach (string deviceId in deviceIds)
            {
                string parametersPath = @"SYSTEM\CurrentControlSet\Enum\" + deviceId + @"\Device Parameters";

                try
                {
                    // Read first so standard devices do not require a writable Enum key.
                    using (RegistryKey readKey = Registry.LocalMachine.OpenSubKey(parametersPath, false))
                    {
                        if (readKey == null)
                            continue;

                        object currentValue = readKey.GetValue("FlipFlopWheel", null);
                        if (currentValue == null || Convert.ToInt32(currentValue) != 1)
                            continue;
                    }

                    using (RegistryKey writeKey = Registry.LocalMachine.OpenSubKey(parametersPath, true))
                    {
                        if (writeKey == null)
                            throw new InvalidOperationException("Could not open the mouse Device Parameters registry key for writing.");

                        object currentValue = writeKey.GetValue("FlipFlopWheel", null);
                        if (currentValue != null && Convert.ToInt32(currentValue) == 1)
                        {
                            ActivityRegistry.DeleteValue(writeKey, "FlipFlopWheel", false);
                            writeKey.Flush();
                        }
                    }
                }
                catch (Exception ex)
                {
                    succeeded = false;
                    ActivityLogService.MarkFailure("Remove legacy mouse wheel override", deviceId + ": " + ex.Message);
                    Logger.LogError(
                        "OptimizeHelper.RemoveLegacyMouseWheelOverrides | " + deviceId,
                        ex.Message,
                        ex.StackTrace);
                }
            }

            return succeeded;
        }

        internal static bool SetMouseWheelDirection(bool reverse)
        {
            // Newer Windows 11 builds expose scrolling direction as a per-user setting.
            // Prefer it over device-specific HID registry edits on those systems.
            if (SupportsNativeMouseWheelDirectionSetting())
            {
                // Older Optimizer versions used FlipFlopWheel=1 per device. Leaving those
                // overrides in place while also enabling the newer per-user setting can
                // invert the wheel twice, making the new option appear to do nothing.
                if (!RemoveLegacyMouseWheelOverrides())
                    return false;

                try
                {
                    using (RegistryKey mouseKey = ActivityRegistry.CreateSubKey(Registry.CurrentUser, @"Control Panel\Mouse"))
                    {
                        if (mouseKey == null)
                            throw new InvalidOperationException("Could not open the current-user mouse settings key.");

                        int expectedValue = reverse ? 1 : 0;
                        ActivityRegistry.SetValue(
                            mouseKey,
                            "ReverseMouseWheelDirection",
                            expectedValue,
                            RegistryValueKind.DWord);
                        mouseKey.Flush();

                        object actualValue = mouseKey.GetValue("ReverseMouseWheelDirection", null);
                        if (actualValue == null || Convert.ToInt32(actualValue) != expectedValue)
                            throw new InvalidOperationException("The mouse scrolling direction setting could not be verified.");
                    }

                    SendNotifyMessage((IntPtr)HwndBroadcast, WmSettingChange, UIntPtr.Zero, @"Control Panel\Mouse");
                    return true;
                }
                catch (Exception ex)
                {
                    ActivityLogService.MarkFailure("Set mouse wheel direction", ex.Message);
                    Logger.LogError("OptimizeHelper.SetMouseWheelDirection", ex.Message, ex.StackTrace);
                    return false;
                }
            }

            // Older Windows versions use the per-device FlipFlopWheel HID/PnP setting.
            // PointingType 3 is Mouse; touchpads and touchscreens are intentionally excluded.
            const string query = "SELECT PNPDeviceID FROM Win32_PointingDevice WHERE PointingType = 3";
            HashSet<string> deviceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\CIMV2", query))
                using (ManagementObjectCollection devices = searcher.Get())
                {
                    foreach (ManagementObject device in devices)
                    {
                        using (device)
                        {
                            string deviceId = device["PNPDeviceID"] as string;
                            if (IsValidPnpDeviceId(deviceId)) deviceIds.Add(deviceId);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ActivityLogService.MarkFailure("Enumerate mouse devices", ex.Message);
                Logger.LogError("OptimizeHelper.SetMouseWheelDirection", ex.Message, ex.StackTrace);
                return false;
            }

            if (deviceIds.Count == 0)
            {
                ActivityLogService.MarkFailure("Enumerate mouse devices", "Windows did not report any compatible mouse pointing devices.");
                Logger.LogError(
                    "OptimizeHelper.SetMouseWheelDirection",
                    "Windows did not report any compatible mouse pointing devices.",
                    string.Empty);
                return false;
            }

            int updatedDevices = 0;
            foreach (string deviceId in deviceIds)
            {
                string devicePath = @"SYSTEM\CurrentControlSet\Enum\" + deviceId;
                try
                {
                    using (RegistryKey deviceKey = Registry.LocalMachine.OpenSubKey(devicePath, true))
                    {
                        if (deviceKey == null) continue;

                        RegistryKey parametersKey = reverse
                            ? ActivityRegistry.CreateSubKey(deviceKey, "Device Parameters", true)
                            : deviceKey.OpenSubKey("Device Parameters", true);

                        if (parametersKey == null)
                        {
                            // A missing key on reset means no Optimizer override remains. It is an error on enable.
                            if (reverse)
                            {
                                ActivityLogService.MarkFailure("Configure mouse " + deviceId, "Could not open or create the device parameters registry key.");
                                Logger.LogError(
                                    "OptimizeHelper.SetMouseWheelDirection | " + deviceId,
                                    "Could not open or create the device parameters registry key.",
                                    string.Empty);
                                continue;
                            }

                            updatedDevices++;
                            continue;
                        }

                        using (parametersKey)
                        {
                            if (reverse)
                            {
                                ActivityRegistry.SetValue(parametersKey, "FlipFlopWheel", 1, RegistryValueKind.DWord);
                            }
                            else
                            {
                                // Delete the override instead of forcing zero, so the device/Windows default applies.
                                ActivityRegistry.DeleteValue(parametersKey, "FlipFlopWheel", false);
                            }

                            parametersKey.Flush();
                        }

                        updatedDevices++;
                    }
                }
                catch (Exception ex)
                {
                    ActivityLogService.MarkFailure("Configure mouse " + deviceId, ex.Message);
                    Logger.LogError(
                        "OptimizeHelper.SetMouseWheelDirection | " + deviceId,
                        ex.Message,
                        ex.StackTrace);
                }
            }

            if (updatedDevices == 0)
            {
                ActivityLogService.MarkFailure("Set mouse wheel direction", "Mouse devices were detected, but none of their registry settings could be updated.");
                Logger.LogError(
                    "OptimizeHelper.SetMouseWheelDirection",
                    "Mouse devices were detected, but none of their registry settings could be updated.",
                    string.Empty);
                return false;
            }

            return true;
        }

        private static bool IsValidPnpDeviceId(string deviceId)
        {
            if (string.IsNullOrWhiteSpace(deviceId) || deviceId.Length > 512 ||
                deviceId.StartsWith("\\", StringComparison.Ordinal) ||
                deviceId.IndexOf('/') >= 0 ||
                deviceId.IndexOf("..", StringComparison.Ordinal) >= 0)
            {
                return false;
            }

            string[] segments = deviceId.Split('\\');
            if (segments.Length < 2) return false;

            foreach (string segment in segments)
            {
                if (string.IsNullOrWhiteSpace(segment) || segment == "." || segment == "..") return false;
            }

            return true;
        }

        internal static void DisableXboxLive()
        {
            Utilities.StopService("XboxNetApiSvc");
            Utilities.StopService("XblAuthManager");
            Utilities.StopService("XblGameSave");
            Utilities.StopService("XboxGipSvc");
            Utilities.StopService("xbgm");

            Utilities.TrySetServiceStartupType("XboxNetApiSvc", 4);
            Utilities.TrySetServiceStartupType("XblAuthManager", 4);
            Utilities.TrySetServiceStartupType("XblGameSave", 4);
            Utilities.TrySetServiceStartupType("XboxGipSvc", 4);
            Utilities.TrySetServiceStartupType("xbgm", 4);

            BuiltInRegistryTweaks.DisableXboxTasks();
        }

        internal static void EnableXboxLive()
        {
            Utilities.TrySetServiceStartupType("XboxNetApiSvc", 3);
            Utilities.TrySetServiceStartupType("XblAuthManager", 3);
            Utilities.TrySetServiceStartupType("XblGameSave", 3);
            Utilities.TrySetServiceStartupType("XboxGipSvc", 3);
            Utilities.TrySetServiceStartupType("xbgm", 3);

            BuiltInRegistryTweaks.EnableXboxTasks();
        }

        internal static void DisableAutomaticUpdates()
        {
            //ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\DeliveryOptimization", "SystemSettingsDownloadMode", "3", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_USERS\S-1-5-20\Software\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Settings", "DownloadMode", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "UxOption", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "AUOptions", "2", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config", "DODownloadMode", "0", RegistryValueKind.DWord);
            //ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\DoSvc", "Start", "4", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Speech", "AllowSpeechModelUpdate", 0);

            //ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\Maintenance", "MaintenanceDisabled", "1", RegistryValueKind.DWord);

            //Utilities.StopService("DoSvc");
        }

        internal static void EnableAutomaticUpdates()
        {
            try
            {
                using (RegistryKey key = Registry.Users.OpenSubKeyWritable(
                    @"S-1-5-20\Software\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Settings",
                    RegistryRights.SetValue))
                {
                    if (key != null)
                    {
                        ActivityRegistry.DeleteValue(key, "DownloadMode", false);
                        key.Flush();
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.EnableAutomaticUpdates", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Enable automatic updates", ex.Message);
            }

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "UxOption");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "AUOptions");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DeliveryOptimization\Config", "DODownloadMode");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Speech", "AllowSpeechModelUpdate");
        }

        internal static void DisableStoreUpdates()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableSoftLanding", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "OemPreInstalledAppsEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\WindowsStore", "AutoDownload", "2", RegistryValueKind.DWord);
        }

        internal static void EnableStoreUpdates()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableSoftLanding");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "OemPreInstalledAppsEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\WindowsStore", "AutoDownload");
        }

        // no longer useful
        //internal static void RemoveWindows10Icon()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\GWX", "DisableGWX", "00000001", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "DisableOSUpgrade", "00000001", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\OSUpgrade", "AllowOSUpgrade", "00000000", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\OSUpgrade", "ReservationsAllowed", "00000000", RegistryValueKind.DWord);
        //}

        internal static void DisableOneDrive()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", "1", RegistryValueKind.DWord);
        }

        internal static void EnableOneDrive()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC");
        }

        internal static void EnableSensorServices()
        {
            Utilities.TrySetServiceStartupType("SensrSvc", 3);
            Utilities.TrySetServiceStartupType("SensorService", 3);
        }

        internal static void DisableSensorServices()
        {
            Utilities.StopService("SensrSvc");
            Utilities.StopService("SensorService");

            Utilities.TrySetServiceStartupType("SensrSvc", 4);
            Utilities.TrySetServiceStartupType("SensorService", 4);
        }

        internal static bool DisableTelemetryTasks()
        {
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Filesystem permissions", "Windows Diagnostic AutoLogger folder", "The folder access-control list is not captured for automatic restoration.");
            Utilities.ProcessExecutionResult permissions = Utilities.RunProcess(
                Utilities.SystemToolPath("icacls.exe"), DiagnosisAutoLoggerFolder, "/deny", "SYSTEM:(OI)(CI)F");
            bool runners = DisableTelemetryRunner();
            bool scheduledTasks = BuiltInRegistryTweaks.DisableTelemetryTasks();
            return permissions.Succeeded && runners && scheduledTasks;
        }

        internal static bool EnableTelemetryTasks()
        {
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Filesystem permissions", "Windows Diagnostic AutoLogger folder", "The folder access-control list is not captured for automatic restoration.");
            bool compatTelRunner = Utilities.AllowProcessToRun("CompatTelRunner.exe");
            bool deviceCensus = Utilities.AllowProcessToRun("DeviceCensus.exe");
            Utilities.ProcessExecutionResult permissions = Utilities.RunProcess(
                Utilities.SystemToolPath("icacls.exe"), DiagnosisAutoLoggerFolder, "/remove:d", "SYSTEM");
            bool scheduledTasks = BuiltInRegistryTweaks.EnableTelemetryTasks();
            return compatTelRunner && deviceCensus && permissions.Succeeded && scheduledTasks;
        }

        internal static void DisableOffice2016Telemetry()
        {
            BuiltInRegistryTweaks.DisableOffice2016Telemetry();
        }

        internal static void EnableOffice2016Telemetry()
        {
            BuiltInRegistryTweaks.EnableOffice2016Telemetry();
        }

        internal static void HideTaskbarSearch()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", "0", RegistryValueKind.DWord);
        }
        internal static void ShowTaskbarSearch()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode");
        }

        private static bool TryWriteTaskbarRegistryValue(string operation, bool localMachine, string path, string valueName, int value)
        {
            try
            {
                string root = localMachine ? @"HKEY_LOCAL_MACHINE\" : @"HKEY_CURRENT_USER\";
                ActivityRegistry.SetValue(root + path, valueName, value, RegistryValueKind.DWord);
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError(operation, ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure(operation, ex.Message);
                return false;
            }
        }

        private static bool TryRemoveTaskbarRegistryValue(string operation, bool localMachine, string path, string valueName)
        {
            try
            {
                RegistryKey root = localMachine ? Registry.LocalMachine : Registry.CurrentUser;
                using (RegistryKey key = root.OpenSubKey(path, true))
                {
                    if (key != null)
                    {
                        ActivityRegistry.DeleteValue(key, valueName, false);
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError(operation, ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure(operation, ex.Message);
                return false;
            }
        }

        internal static bool SupportsNewsInterestsPolicy()
        {
            if (Utilities.CurrentWindowsVersion != WindowsVersion.Windows10)
            {
                return false;
            }

            try
            {
                string editionId = Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion",
                    "EditionID",
                    string.Empty) as string ?? string.Empty;

                bool isProfessional = editionId.StartsWith("Professional", StringComparison.OrdinalIgnoreCase);
                bool isEnterprise = editionId.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase);
                bool isEducation = editionId.StartsWith("Education", StringComparison.OrdinalIgnoreCase);
                return isProfessional || isEnterprise || isEducation;
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.SupportsNewsInterestsPolicy", ex.Message, ex.StackTrace);
                return false;
            }
        }

        internal static bool HideTaskbarWeather()
        {
            if (Utilities.CurrentWindowsVersion != WindowsVersion.Windows10)
            {
                return false;
            }

            return TryWriteTaskbarRegistryValue(
                "Optimize.HideTaskbarWeather",
                false,
                @"Software\Microsoft\Windows\CurrentVersion\Feeds",
                "ShellFeedsTaskbarViewMode",
                2);
        }

        internal static bool ShowTaskbarWeather()
        {
            bool success = TryRemoveTaskbarRegistryValue(
                "Optimize.ShowTaskbarWeather",
                false,
                @"Software\Microsoft\Windows\CurrentVersion\Feeds",
                "ShellFeedsTaskbarViewMode");

            // Clean up the undocumented value written by older Optimizer versions.
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Feeds", "IsFeedsAvailable");
            return success;
        }

        internal static bool DisableNewsInterests()
        {
            if (!SupportsNewsInterestsPolicy())
            {
                Logger.LogError(
                    "Optimize.DisableNewsInterests",
                    "News and interests policy is supported only on applicable Windows 10 editions.",
                    "-");
                return false;
            }

            // Windows 10: Windows Components > News and interests > Enable news and interests on the taskbar.
            return TryWriteTaskbarRegistryValue(
                "Optimize.DisableNewsInterests",
                true,
                @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds",
                "EnableFeeds",
                0);
        }

        internal static bool EnableNewsInterests()
        {
            if (Utilities.CurrentWindowsVersion != WindowsVersion.Windows10)
            {
                return false;
            }

            return TryRemoveTaskbarRegistryValue(
                "Optimize.EnableNewsInterests",
                true,
                @"SOFTWARE\Policies\Microsoft\Windows\Windows Feeds",
                "EnableFeeds");
        }

        internal static void DisableBiometrics()
        {
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Biometrics",
                "Enabled",
                0,
                RegistryValueKind.DWord);
        }

        internal static void ResetBiometrics()
        {
            // Remove the policy override and let Windows apply its default behavior.
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Biometrics", "Enabled");
        }

        internal static void DisableLocationServices()
        {
            // Find My Device and location synchronization.
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\FindMyDevice",
                "AllowFindMyDevice",
                0,
                RegistryValueKind.DWord);
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Settings\FindMyDevice",
                "LocationSyncEnabled",
                0,
                RegistryValueKind.DWord);

            // Current-user app location permission.
            ActivityRegistry.SetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location",
                "Value",
                "Deny",
                RegistryValueKind.String);

            // Windows Location Services and the Windows Location Provider.
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors",
                "DisableLocation",
                1,
                RegistryValueKind.DWord);
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors",
                "DisableLocationScripting",
                1,
                RegistryValueKind.DWord);
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors",
                "DisableWindowsLocationProvider",
                1,
                RegistryValueKind.DWord);
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}",
                "SensorPermissionState",
                0,
                RegistryValueKind.DWord);
            Utilities.TrySetServiceRegistryValue("Disable location services", "lfsvc",
                @"Service\Configuration", "Status", 0, RegistryValueKind.DWord);
        }

        internal static void ResetLocationServices()
        {
            // Remove only Optimizer's overrides; let Windows apply its defaults.
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\FindMyDevice", "AllowFindMyDevice");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Settings\FindMyDevice", "LocationSyncEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location", "Value");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableLocation");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableLocationScripting");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableWindowsLocationProvider");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Sensor\Overrides\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState");
            Utilities.TryDeleteServiceRegistryValue("Reset location services", "lfsvc",
                @"Service\Configuration", "Status");
        }

        internal static void EnhancePrivacy()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "DisableTailoredExperiencesWithDiagnosticData", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\current\device\Bluetooth", "AllowAdvertising", 0);

            // Account -> Sign-in options -> Privacy
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "DisableAutomaticRestartSignOn", 1);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", 1);
            //ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\TabletPC", "PreventHandwritingDataSharing", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput", "AllowLinguisticDataCollection", 0);

            // Privacy -> Speech
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization", 0);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\SearchSettings", "SafeSearchMode", 0, RegistryValueKind.DWord);

            // Privacy -> Activity history -> Send my activity history to Microsoft
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "AllowCrossDeviceClipboard", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\Messaging", "AllowMessageSync", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\SettingSync", "DisableCredentialsSettingSync", 2);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\SettingSync", "DisableCredentialsSettingSyncUserOverride", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\SettingSync", "DisableApplicationSettingSync", 2);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\SettingSync", "DisableApplicationSettingSyncUserOverride", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsActivateWithVoice", 2);

            // Timeline
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", "0", RegistryValueKind.DWord);

            // Shared Experiences
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "EnableCdp", "0", RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_USERS\.DEFAULT\Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Diagnostics\DiagTrack", "ShowedToastAtLevel", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_USERS\.DEFAULT\SOFTWARE\Microsoft\Windows\CurrentVersion\Diagnostics\DiagTrack", "ShowedToastAtLevel", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted", "0", RegistryValueKind.DWord);
            // News feeding
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Feeds", "ShellFeedsTaskbarOpenOnHover", "0", RegistryValueKind.DWord);

            // Turn off share apps across devices
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CDP", "CdpSessionUserAuthzPolicy", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CDP", "NearShareChannelUserAuthzPolicy", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\CDP", "RomeSdkChannelUserAuthzPolicy", "0", RegistryValueKind.DWord);

            // Turn off KMS Client Online AVS Validation
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows NT\CurrentVersion\Software Protection Platform", "NoGenTicket", "1", RegistryValueKind.DWord);

            // General
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\AppHost", "EnableWebContentEvaluation", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\AppHost\EnableWebContentEvaluation", "Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\SmartGlass", "UserAuthPolicy", "0", RegistryValueKind.DWord);

            // Speech, inking & typing
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\Language", "Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Input\TIPC", "Enabled", "0", RegistryValueKind.DWord);

            // Other devices
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsSyncWithDevices", "2", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\DeviceAccess\Global\LooselyCoupled", "Value", "Deny", RegistryValueKind.String);

            // Feedback & diagnostics
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "MaxTelemetryAllowed", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Siuf\Rules", "PeriodInNanoSeconds", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\ControlSet001\Control\WMI\AutoLogger\AutoLogger-Diagtrack-Listener", "Start", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\WMI\AutoLogger\AutoLogger-Diagtrack-Listener", "Start", "0", RegistryValueKind.DWord);

            // Wi-Fi Sense
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\WcmSvc\wifinetworkmanager\config", "AutoConnectAllowedOEM", "0", RegistryValueKind.DWord);

            // Hotspot 2.0
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\WcmSvc\Tethering", "Hotspot2SignUp", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\WlanSvc\AnqpCache", "OsuRegistrationStatus", "0", RegistryValueKind.DWord);

            // Mobile Hotspot remote startup
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\WcmSvc\Tethering", "RemoteStartupDisabled", "1", RegistryValueKind.DWord);

            // Projecting to this PC
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Connect", "AllowProjectionToPC", "0", RegistryValueKind.DWord);

            // Phone Link
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\System", "EnableMmx", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\System", "RSoPLogging", 0, RegistryValueKind.DWord);

        }

        internal static void CompromisePrivacy()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenOverlayEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "RotatingLockScreenEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "DisableWindowsSpotlightFeatures");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "DisableTailoredExperiencesWithDiagnosticData");

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableCloudOptimizedContent");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications");

            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\PolicyManager\current\device\Bluetooth", "AllowAdvertising");

            // Account -> Sign-in options -> Privacy
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "DisableAutomaticRestartSignOn");

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy");
            //Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_TrackProgs");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\TabletPC", "PreventHandwritingDataSharing");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\TextInput", "AllowLinguisticDataCollection");

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\InputPersonalization", "AllowInputPersonalization");

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities");

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowCrossDeviceClipboard");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\Messaging", "AllowMessageSync");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\SettingSync", "DisableCredentialsSettingSync");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\SettingSync", "DisableCredentialsSettingSyncUserOverride");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\SettingSync", "DisableApplicationSettingSync");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\SettingSync", "DisableApplicationSettingSyncUserOverride");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsActivateWithVoice");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\SearchSettings", "SafeSearchMode");

            // Timeline
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed");

            // Shared Experiences
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableCdp");

            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled");
            Utilities.TryDeleteRegistryValueDefaultUsers(@".DEFAULT\Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Diagnostics\DiagTrack", "ShowedToastAtLevel");
            Utilities.TryDeleteRegistryValueDefaultUsers(@".DEFAULT\SOFTWARE\Microsoft\Windows\CurrentVersion\Diagnostics\DiagTrack", "ShowedToastAtLevel");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy", "HasAccepted");
            // Turn off KMS Client Online AVS Validation
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows NT\CurrentVersion\Software Protection Platform", "NoGenTicket");

            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Feeds", "ShellFeedsTaskbarOpenOnHover");

            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\CDP", "CdpSessionUserAuthzPolicy");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\CDP", "NearShareChannelUserAuthzPolicy");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\CDP", "RomeSdkChannelUserAuthzPolicy");

            // General
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\AdvertisingInfo", "Enabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppHost", "EnableWebContentEvaluation");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppHost\EnableWebContentEvaluation", "Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\SmartGlass", "UserAuthPolicy");

            // Speech, inking & typing
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Personalization\Settings", "AcceptedPrivacyPolicy");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\SettingSync\Groups\Language", "Enabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\InputPersonalization", "RestrictImplicitTextCollection");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\InputPersonalization", "RestrictImplicitInkCollection");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Input\TIPC", "Enabled");

            // Other devices
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsSyncWithDevices");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\DeviceAccess\Global\LooselyCoupled", "Value");

            // Feedback & diagnostics
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Siuf\Rules", "PeriodInNanoSeconds");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod");

            // Feedback & diagnostics
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "MaxTelemetryAllowed");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Siuf\Rules", "PeriodInNanoSeconds");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Siuf\Rules", "NumberOfSIUFInPeriod");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\ControlSet001\Control\WMI\AutoLogger\AutoLogger-Diagtrack-Listener", "Start");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\WMI\AutoLogger\AutoLogger-Diagtrack-Listener", "Start");

            // Wi-Fi Sense
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\WcmSvc\wifinetworkmanager\config", "AutoConnectAllowedOEM");

            // Hotspot 2.0
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\WcmSvc\Tethering", "Hotspot2SignUp");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\WlanSvc\AnqpCache", "OsuRegistrationStatus");

            // Mobile Hotspot remote startup
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\WcmSvc\Tethering", "RemoteStartupDisabled");

            // Projecting to this PC
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Connect", "AllowProjectionToPC");

            // Phone Link: remove the policy override and let Windows use its default behavior.
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows", "EnableMmx");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\System", "EnableMmx");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\System", "RSoPLogging");
        }

        internal static void DisableGameBar()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\GameDVR", "AudioCaptureEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\GameDVR", "CursorCaptureEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar", "UseNexusForGameBarEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\GameBar", "ShowStartupPanel", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\System\GameConfigStore", "GameDVR_Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", "0", RegistryValueKind.DWord);
        }

        internal static void EnableGameBar()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AudioCaptureEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "CursorCaptureEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\GameBar", "UseNexusForGameBarEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\GameBar", "ShowStartupPanel");
            Utilities.TryDeleteRegistryValue(false, @"System\GameConfigStore", "GameDVR_Enabled");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");
        }

        // restores classic files explorer
        internal static void DisableQuickAccessHistory(bool disableTasksIcon = true)
        {
            if (disableTasksIcon)
            {
                // Hide task view button from taskbar
                ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton", "0", RegistryValueKind.DWord);
            }

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\OperationStatusManager", "EnthusiastMode", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications", "0", RegistryValueKind.DWord);

            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer", true))
            {
                ActivityRegistry.SetValue(k, "ShowFrequent", 0, RegistryValueKind.DWord);
                ActivityRegistry.SetValue(k, "ShowRecent", 0, RegistryValueKind.DWord);
            }

            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", true))
            {
                ActivityRegistry.SetValue(k, "LaunchTo", 1, RegistryValueKind.DWord);
            }

            // Disable File History
            //ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\FileHistory", "Disabled", "1", RegistryValueKind.DWord);
            //ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\File History", "Disabled", "1", RegistryValueKind.DWord);
        }

        internal static void EnableQuickAccessHistory()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\OperationStatusManager", "EnthusiastMode");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowSyncProviderNotifications");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowFrequent");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "ShowRecent");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "LaunchTo");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowTaskViewButton");
        }

        internal static void DisableStartMenuAds()
        {
            // Disable Phone Link suggestions
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Mobility", "OptedIn", "0", RegistryValueKind.DWord);

            // Disable "Suggested" app notifications (Ads for MS services)
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\Windows.SystemToast.Suggested", "Enabled", "0", RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-88000326Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryAllowed", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEverEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-314559Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338387Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338393Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353694Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353696Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-310093Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContentEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SoftLandingEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "FeatureManagementEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "AllowOnlineTips", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, RegistryValueKind.DWord);
        }

        internal static void EnableStartMenuAds()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\Windows.SystemToast.Suggested", "Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Mobility", "OptedIn");

            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-88000326Enabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\UserProfileEngagement", "ScoobeSystemSettingEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "ContentDeliveryAllowed");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "PreInstalledAppsEverEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-314559Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338387Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SystemPaneSuggestionsEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338393Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353694Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-353696Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-310093Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContentEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SoftLandingEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "FeatureManagementEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions");
            Utilities.TryDeleteRegistryValue(true, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "AllowOnlineTips");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions");
        }

        internal static void DisableMyPeople()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced\People", "PeopleBand", "0", RegistryValueKind.DWord);
        }

        internal static void EnableMyPeople()
        {
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Advanced\People", "PeopleBand");
        }

        internal static void ExcludeDrivers()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "ExcludeWUDriversInQualityUpdate", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\default\Update\ExcludeWUDriversInQualityUpdate", "value", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\default\Update", "ExcludeWUDriversInQualityUpdate", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\current\device\Update", "ExcludeWUDriversInQualityUpdate", "1", RegistryValueKind.DWord);
        }

        internal static void IncludeDrivers()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "ExcludeWUDriversInQualityUpdate");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings", "ExcludeWUDriversInQualityUpdate");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\PolicyManager\default\Update\ExcludeWUDriversInQualityUpdate", "value");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\PolicyManager\default\Update", "ExcludeWUDriversInQualityUpdate");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\PolicyManager\current\device\Update", "ExcludeWUDriversInQualityUpdate");
        }

        internal static void DisableWindowsInk()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\WindowsInkWorkspace", "AllowWindowsInkWorkspace", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\WindowsInkWorkspace", "AllowSuggestedAppsInWindowsInkWorkspace", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\TabletTip\1.7", "EnableInkingWithTouch", "0", RegistryValueKind.DWord);
        }

        internal static void EnableWindowsInk()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\WindowsInkWorkspace", "AllowWindowsInkWorkspace");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\WindowsInkWorkspace", "AllowSuggestedAppsInWindowsInkWorkspace");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\TabletTip\1.7", "EnableInkingWithTouch");
        }

        internal static void DisableSpellingAndTypingFeatures()
        {
            // Spelling
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\TabletTip\1.7", "EnableAutocorrection", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\TabletTip\1.7", "EnableSpellchecking", "0", RegistryValueKind.DWord);

            // Typing
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Input\Settings", "InsightsEnabled", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\TabletTip\1.7", "EnableDoubleTapSpace", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\TabletTip\1.7", "EnablePredictionSpaceInsertion", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Microsoft\TabletTip\1.7", "EnableTextPrediction", "0", RegistryValueKind.DWord);
        }

        internal static void EnableSpellingAndTypingFeatures()
        {
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\TabletTip\1.7", "EnableAutocorrection");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\TabletTip\1.7", "EnableSpellchecking");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\TabletTip\1.7", "EnableDoubleTapSpace");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\TabletTip\1.7", "EnablePredictionSpaceInsertion");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\TabletTip\1.7", "EnableTextPrediction");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Input\Settings", "InsightsEnabled");
        }

        internal static void EnableFaxService()
        {
            Utilities.TrySetServiceStartupType("Fax", 3);
        }

        internal static void DisableFaxService()
        {
            Utilities.StopService("Fax");
            Utilities.TrySetServiceStartupType("Fax", 4);
        }

        internal static void EnableInsiderService()
        {
            Utilities.TrySetServiceStartupType("wisvc", 3);
        }

        internal static void DisableInsiderService()
        {
            Utilities.StopService("wisvc");
            Utilities.TrySetServiceStartupType("wisvc", 4);
        }

        //internal static void DisableForcedFeatureUpdates()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "DisableOSUpgrade", "1", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\OSUpgrade", "AllowOSUpgrade", "0", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\OSUpgrade", "ReservationsAllowed", "0", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\WindowsStore", "DisableOSUpgrade", "1", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\Setup\UpgradeNotification", "UpgradeAvailable", "0", RegistryValueKind.DWord);

        //    try
        //    {
        //        string buildNumber = (string)Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ReleaseId", string.Empty);
        //        if (!string.IsNullOrEmpty(buildNumber)) ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "TargetReleaseVersionInfo", buildNumber, RegistryValueKind.String);
        //        ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "TargetReleaseVersion", "1", RegistryValueKind.DWord);
        //    }
        //    catch (Exception ex)
        //    {
        //        ErrorLogger.LogError("Optimize.DisableForcedFeatureUpdates", ex.Message, ex.StackTrace);
        //    }
        //}

        //internal static void EnableForcedFeatureUpdates()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "DisableOSUpgrade", "0", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\OSUpgrade", "AllowOSUpgrade", "1", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\OSUpgrade", "ReservationsAllowed", "1", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\WindowsStore", "DisableOSUpgrade", "0", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\Setup\UpgradeNotification", "UpgradeAvailable", "1", RegistryValueKind.DWord);

        //    try
        //    {
        //        Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", true).DeleteValue("TargetReleaseVersionInfo", false);
        //        Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", true).DeleteValue("TargetReleaseVersion", false);
        //    }
        //    catch (Exception ex)
        //    {
        //        ErrorLogger.LogError("Optimize.EnableForcedFeatureUpdates", ex.Message, ex.StackTrace);
        //    }
        //}

        internal static void DisableSmartScreen()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Policies\Attachments", "SaveZoneInformation", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\Policies\Attachments", "ScanWithAntiVirus", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "ShellSmartScreenLevel", "Warn", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", "Off", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Internet Explorer\PhishingFilter", "EnabledV9", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\AppHost", "PreventOverride", 0, RegistryValueKind.DWord);

            using (RegistryKey key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                using (RegistryKey toastKey = ActivityRegistry.CreateSubKey(key, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Notifications\Settings\Windows.SystemToast.SecurityAndMaintenance"))
                {
                    ActivityRegistry.SetValue(toastKey, "Enabled", 0, RegistryView.Registry64);
                }
            }
        }

        internal static void EnableSmartScreen()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Policies\Attachments", "SaveZoneInformation");
            Utilities.TryDeleteRegistryValue(true, @"Software\Microsoft\Windows\CurrentVersion\Policies\Attachments", "ScanWithAntiVirus");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "ShellSmartScreenLevel");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Internet Explorer\PhishingFilter", "EnabledV9");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\AppHost", "PreventOverride");

            try
            {
                using (RegistryKey localMachine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey key = localMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Notifications\Settings\Windows.SystemToast.SecurityAndMaintenance",
                    true))
                {
                    if (key != null)
                        ActivityRegistry.DeleteValue(key, "Enabled", false, RegistryView.Registry64);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.EnableSmartScreen", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Restore SmartScreen notification setting", ex.Message);
            }
        }

        internal static void DisableCloudClipboard()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "AllowClipboardHistory", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "AllowCrossDeviceClipboard", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Clipboard", "EnableClipboardHistory", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Microsoft\Clipboard", "EnableClipboardHistory", "0", RegistryValueKind.DWord);
        }

        internal static void EnableCloudClipboard()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowClipboardHistory");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\System", "AllowCrossDeviceClipboard");
            Utilities.TryDeleteRegistryValue(true, @"Software\Microsoft\Clipboard", "EnableClipboardHistory");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Clipboard", "EnableClipboardHistory");
        }

        // Working only on Windows 10
        // Removes 260 character path limit
        internal static void EnableLongPaths()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", "1", RegistryValueKind.DWord);
        }

        internal static void DisableLongPaths()
        {
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled");
        }

        internal static void DisableStickyKeys()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Control Panel\Accessibility\StickyKeys", "Flags", "506", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Control Panel\Accessibility\Keyboard Response", "Flags", "122", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Control Panel\Accessibility\ToggleKeys", "Flags", "58", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_USERS\.DEFAULT\Control Panel\Accessibility\StickyKeys", "Flags", "506", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_USERS\.DEFAULT\Control Panel\Accessibility\Keyboard Response", "Flags", "122", RegistryValueKind.String);
            ActivityRegistry.SetValue(@"HKEY_USERS\.DEFAULT\Control Panel\Accessibility\ToggleKeys", "Flags", "58", RegistryValueKind.String);
        }

        internal static void EnableStickyKeys()
        {
            Utilities.TryDeleteRegistryValue(false, @"Control Panel\Accessibility\StickyKeys", "Flags");
            Utilities.TryDeleteRegistryValue(false, @"Control Panel\Accessibility\Keyboard Response", "Flags");
            Utilities.TryDeleteRegistryValue(false, @"Control Panel\Accessibility\ToggleKeys", "Flags");
            Utilities.TryDeleteRegistryValueDefaultUsers(@".DEFAULT\Control Panel\Accessibility\StickyKeys", "Flags");
            Utilities.TryDeleteRegistryValueDefaultUsers(@".DEFAULT\Control Panel\Accessibility\Keyboard Response", "Flags");
            Utilities.TryDeleteRegistryValueDefaultUsers(@".DEFAULT\Control Panel\Accessibility\ToggleKeys", "Flags");
        }

        internal static void RemoveCastToDevice()
        {
            try
            {
                ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked",
                "{7AD84985-87B4-4a16-BE58-8B72A5B390F7}", "Play to Menu", RegistryValueKind.String);
                //Utilities.RestartExplorer();
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.RemoveCastToDevice", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Remove Cast to Device", ex.Message);
            }
        }

        internal static void AddCastToDevice()
        {
            try
            {
                Utilities.TryDeleteRegistryValue(true,
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked",
                "{7AD84985-87B4-4a16-BE58-8B72A5B390F7}");
                //Utilities.RestartExplorer();
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.AddCastToDevice", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Restore Cast to Device", ex.Message);
            }
        }

        // ACTION CENTER = NOTIFICATION CENTER
        //internal static void DisableActionCenter()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\PushNotifications", "ToastEnabled", "0", RegistryValueKind.DWord);
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableNotificationCenter", "1", RegistryValueKind.DWord);
        //}

        //internal static void EnableActionCenter()
        //{
        //    Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Explorer", true).DeleteValue("DisableNotificationCenter", false);
        //    Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\PushNotifications", true).DeleteValue("ToastEnabled", false);
        //}

        /* Windows 11 tweaks */

        // DEPRECATED
        //internal static void EnableWindows10Start()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_ShowClassicMode", "1", RegistryValueKind.DWord);
        //}

        //internal static void DisableWindows10Start()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_ShowClassicMode", "0", RegistryValueKind.DWord);
        //}

        internal static void RestoreClassicPhotoViewer()
        {
            BuiltInRegistryTweaks.RestoreClassicPhotoViewer();
        }

        internal static void DisableClassicPhotoViewer()
        {
            BuiltInRegistryTweaks.DisableClassicPhotoViewer();
        }

        internal static void DisableVirtualizationBasedSecurity()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0, RegistryValueKind.DWord);
        }

        internal static void EnableVirtualizationBasedSecurity()
        {
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity");
        }

        internal static void AlignTaskbarToLeft()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl", "0", RegistryValueKind.DWord);
        }

        internal static void AlignTaskbarToCenter()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarAl");
        }

        internal static void DisableSnapAssist()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "EnableSnapAssistFlyout", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "DockMoving", "0", RegistryValueKind.String);
        }

        internal static void EnableSnapAssist()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "EnableSnapAssistFlyout");
            Utilities.TryDeleteRegistryValue(false, @"Control Panel\Desktop", "DockMoving");
        }

        internal static void DisableChat()
        {
            // Disable Meet
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "HideSCAMeetNow", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "HideSCAMeetNow", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn", "0", RegistryValueKind.DWord);
        }

        internal static void EnableChat()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "HideSCAMeetNow");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer", "HideSCAMeetNow");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarMn");
        }

        // DEPRECATED
        //internal static void SmallerTaskbar()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarSi", "0", RegistryValueKind.DWord);
        //}

        //internal static void DefaultTaskbarSize()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarSi", "1", RegistryValueKind.DWord);
        //}

        internal static void DisableShowMoreOptions()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", "", "");
        }

        internal static void EnableShowMoreOptions()
        {
            ActivityRegistry.DeleteSubKeyTree(Registry.CurrentUser, @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", false);
        }

        internal static void DisableTPMCheck()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\Setup\MoSetup", "AllowUpgradesWithUnsupportedTPMOrCPU", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\Setup\LabConfig", "BypassCPUCheck", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\Setup\LabConfig", "BypassStorageCheck", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\Setup\LabConfig", "BypassTPMCheck", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\Setup\LabConfig", "BypassRAMCheck", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\Setup\LabConfig", "BypassSecureBootCheck", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Control Panel\UnsupportedHardwareNotificationCache", "SV2", 0, RegistryValueKind.DWord);
        }

        internal static void EnableTPMCheck()
        {
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\Setup\MoSetup", "AllowUpgradesWithUnsupportedTPMOrCPU");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\Setup\LabConfig", "BypassTPMCheck");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\Setup\LabConfig", "BypassRAMCheck");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\Setup\LabConfig", "BypassSecureBootCheck");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\Setup\LabConfig", "BypassStorageCheck");
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\Setup\LabConfig", "BypassCPUCheck");
            Utilities.TryDeleteRegistryValue(false, @"Control Panel\UnsupportedHardwareNotificationCache", "SV2");
        }

        // DEPRECATED
        //internal static void EnableFileExplorerClassicRibbon()
        //{
        //    ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Classes\CLSID\{d93ed569-3b3e-4bff-8355-3c44f6a52bb5}\InprocServer32", "", "");
        //}

        //internal static void DisableFileExplorerClassicRibbon()
        //{
        //    Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\CLSID\{d93ed569-3b3e-4bff-8355-3c44f6a52bb5}", false);
        //    Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Shell\Update\Packages", "UndockingDisable");
        //}

        internal static void EnableFilesCompactMode()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "UseCompactMode", 1, RegistryValueKind.DWord);
        }

        internal static void DisableFilesCompactMode()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "UseCompactMode");
        }

        internal static void DisableStickers()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\PolicyManager\current\device\Stickers", "EnableStickers");
        }

        internal static void EnableStickers()
        {
            // The UI option is "Disable Stickers". Unchecking it must explicitly enable
            // stickers; the policy CSP default (0) is disabled, so deleting the value
            // would leave the feature disabled rather than undoing the selected tweak.
            ActivityRegistry.SetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\PolicyManager\current\device\Stickers",
                "EnableStickers",
                1,
                RegistryValueKind.DWord);
        }

        /* Microsoft Edge-related tweaks */
        internal static void DisableEdgeDiscoverBar()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "WebWidgetAllowed", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "DefaultBrowserSettingsCampaignEnabled", 0, RegistryValueKind.DWord);
        }

        internal static void EnableEdgeDiscoverBar()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Policies\Microsoft\Edge", "HubsSidebarEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "WebWidgetAllowed");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "DefaultBrowserSettingsCampaignEnabled");
        }

        internal static void DisableEdgeTelemetry()
        {
            // Microsoft Edge settings -> Privacy, search and services -> Personalize your web experience
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "PersonalizationReportingEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Edge", "PersonalizationReportingEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Edge", "UserFeedbackAllowed", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "UserFeedbackAllowed", 0);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "MetricsReportingEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Edge", "MetricsReportingEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\MicrosoftEdge\BooksLibrary", "EnableExtendedBooksTelemetry", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\MicrosoftEdge\BooksLibrary", "EnableExtendedBooksTelemetry", 0, RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Edge\SmartScreenEnabled", "", 0);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Edge\SmartScreenPuaEnabled", "", 0);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "ExtensionManifestV2Availability", 2);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "Edge3PSerpTelemetryEnabled", 0);

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "SpotlightExperiencesAndRecommendationsEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Edge", "SpotlightExperiencesAndRecommendationsEnabled", 0);
        }

        internal static void EnableEdgeTelemetry()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "ExtensionManifestV2Availability");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "Edge3PSerpTelemetryEnabled");

            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Edge\SmartScreenEnabled", "");
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Edge\SmartScreenPuaEnabled", "");

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "MetricsReportingEnabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Policies\Microsoft\Edge", "MetricsReportingEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\MicrosoftEdge\BooksLibrary", "EnableExtendedBooksTelemetry");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Policies\Microsoft\MicrosoftEdge\BooksLibrary", "EnableExtendedBooksTelemetry");

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "PersonalizationReportingEnabled");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Edge", "UserFeedbackAllowed");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Policies\Microsoft\Edge", "PersonalizationReportingEnabled");
            Utilities.TryDeleteRegistryValue(false, @"Software\Policies\Microsoft\Edge", "UserFeedbackAllowed");

            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "SpotlightExperiencesAndRecommendationsEnabled");
            Utilities.TryDeleteRegistryValue(false, @"SOFTWARE\Policies\Microsoft\Edge", "SpotlightExperiencesAndRecommendationsEnabled");
        }

        internal static void DisableCoPilotAI()
        {
            // Disable Copilot+ Recall
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", "1", RegistryValueKind.DWord);

            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton", "0", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "ComposeInlineEnabled", 0, RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", "1", RegistryValueKind.DWord);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", "1", RegistryValueKind.DWord);
        }

        internal static void EnableCoPilotAI()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "ShowCopilotButton");
            Utilities.TryDeleteRegistryValue(false, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis");
            Utilities.TryDeleteRegistryValue(false, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
            Utilities.TryDeleteRegistryValue(true, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\Edge", "ComposeInlineEnabled");
        }

        /* Apps-specific tweaks */

        // VISUAL STUDIO TELEMETRY
        internal static void DisableVisualStudioTelemetry()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\VisualStudio\Telemetry", "TurnOffSwitch", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableFeedbackDialog", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableEmailInput", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableScreenshotCapture", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\Software\Policies\Microsoft\VisualStudio\SQM", "OptIn", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\VisualStudio\Setup", "ConcurrentDownloads", 2, RegistryValueKind.DWord);

            if (Environment.Is64BitOperatingSystem)
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\VSCommon\14.0\SQM", "OptIn", 0);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\VSCommon\15.0\SQM", "OptIn", 0);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\VSCommon\16.0\SQM", "OptIn", 0);
            }
            else
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Microsoft\VSCommon\14.0\SQM", "OptIn", 0);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Microsoft\VSCommon\15.0\SQM", "OptIn", 0);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Microsoft\VSCommon\16.0\SQM", "OptIn", 0);
            }

            try
            {
                Utilities.DisableProtectedService("VSStandardCollectorService150");
            }
            catch (Exception ex)
            {
                Logger.LogError("Optimize.DisableVisualStudioTelemetry", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Disable Visual Studio telemetry service", ex.Message);
            }
        }

        internal static void EnableVisualStudioTelemetry()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\VisualStudio\Telemetry", "TurnOffSwitch");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableFeedbackDialog");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableEmailInput");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\VisualStudio\Feedback", "DisableScreenshotCapture");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\VisualStudio\SQM", "OptIn");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Microsoft\VisualStudio\Setup", "ConcurrentDownloads");

            if (Environment.Is64BitOperatingSystem)
            {
                Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\VSCommon\14.0\SQM", "OptIn");
                Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\VSCommon\15.0\SQM", "OptIn");
                Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\VSCommon\16.0\SQM", "OptIn");
            }
            else
            {
                Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Wow6432Node\Microsoft\VSCommon\14.0\SQM", "OptIn");
                Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Wow6432Node\Microsoft\VSCommon\15.0\SQM", "OptIn");
                Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Wow6432Node\Microsoft\VSCommon\16.0\SQM", "OptIn");
            }

            Utilities.EnableProtectedService("VSStandardCollectorService150");
        }

        // NVIDIA TELEMETRY
        internal static void DisableNvidiaTelemetry()
        {
            Utilities.TrySetServiceStartupType("NvTelemetryContainer", 4);

            Utilities.SetScheduledTasksEnabled("Disable NVIDIA telemetry tasks", new[]
            {
                @"\NvTmRepOnLogon_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}",
                @"\NvTmRep_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}",
                @"\NvTmMon_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}"
            }, false, false);
            Utilities.StopService("NvTelemetryContainer");
        }

        internal static void EnableNvidiaTelemetry()
        {
            // Restore the NVIDIA service to its normal automatic startup configuration.
            Utilities.TrySetServiceStartupType("NvTelemetryContainer", 2);

            Utilities.SetScheduledTasksEnabled("Enable NVIDIA telemetry tasks", new[]
            {
                @"\NvTmRepOnLogon_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}",
                @"\NvTmRep_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}",
                @"\NvTmMon_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}"
            }, true, false);
            Utilities.StartService("NvTelemetryContainer");
        }

        // CHROME TELEMETRY + SOFTWARE REPORTER TOOL
        internal static void DisableChromeTelemetry()
        {
            Utilities.PreventProcessFromRunning("software_reporter_tool.exe");

            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Google\Chrome", "MetricsReportingEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Google\Chrome", "ChromeCleanupReportingEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Google\Chrome", "ChromeCleanupEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Google\Chrome", "UserFeedbackAllowed", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Google\Chrome", "DeviceMetricsReportingEnabled", 0);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Google\Chrome", "ExtensionManifestV2Availability", 2);
        }

        internal static void EnableChromeTelemetry()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Google\Chrome", "MetricsReportingEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Google\Chrome", "ChromeCleanupReportingEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Google\Chrome", "ChromeCleanupEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Google\Chrome", "UserFeedbackAllowed");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Google\Chrome", "DeviceMetricsReportingEnabled");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Google\Chrome", "ExtensionManifestV2Availability");
            Utilities.AllowProcessToRun("software_reporter_tool.exe");
        }

        // FIREFOX TELEMETRY
        internal static void DisableFirefoxTelemetry()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Mozilla\Firefox", "DisableTelemetry", 1);
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Mozilla\Firefox", "DisableDefaultBrowserAgent", 1);

            Utilities.SetScheduledTasksEnabled("Disable Firefox telemetry tasks", new[]
            {
                @"\Mozilla\Firefox Default Browser Agent 308046B0AF4A39CB",
                @"\Mozilla\Firefox Default Browser Agent D2CEEC440E2074BD"
            }, false, false);
        }

        internal static void EnableFirefoxTelemetry()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Mozilla\Firefox", "DisableTelemetry");
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Policies\Mozilla\Firefox", "DisableDefaultBrowserAgent");

            Utilities.SetScheduledTasksEnabled("Enable Firefox telemetry tasks", new[]
            {
                @"\Mozilla\Firefox Default Browser Agent 308046B0AF4A39CB",
                @"\Mozilla\Firefox Default Browser Agent D2CEEC440E2074BD"
            }, true, false);
        }

        // Actually useful for dual-booting machines
        internal static void EnableUTCTime()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\TimeZoneInformation", "RealTimeIsUniversal", "1", RegistryValueKind.DWord);
        }

        internal static void DisableUTCTime()
        {
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\TimeZoneInformation", "RealTimeIsUniversal");
        }

        // Applicable only on Windows 10 and 11
        internal static void DisableModernStandby()
        {
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "PlatformAoAcOverride", "0", RegistryValueKind.DWord);
        }

        internal static void EnableModernStandby()
        {
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\Power", "PlatformAoAcOverride");
        }

        internal static void ShowAllTrayIcons()
        {
            ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer", "EnableAutoTray", "0", RegistryValueKind.DWord);
        }
        internal static void HideTrayIcons()
        {
            Utilities.TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Explorer", "EnableAutoTray");
        }

        internal static void RemoveMenusDelay()
        {
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Control Panel\\Desktop", "MenuShowDelay", "0");
            ActivityRegistry.SetValue("HKEY_CURRENT_USER\\Control Panel\\Mouse", "MouseHoverTime", "0");
        }
        internal static void RestoreMenusDelay()
        {
            Utilities.TryDeleteRegistryValue(false, @"Control Panel\Desktop", "MenuShowDelay");
            Utilities.TryDeleteRegistryValue(false, @"Control Panel\Mouse", "MouseHoverTime");
        }
    }
}
