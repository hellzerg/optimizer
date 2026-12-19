using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Optimizer {
    internal static class Utilities {
        // DEPRECATED
        //internal readonly static string DefaultEdgeDownloadFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        internal static WindowsVersion CurrentWindowsVersion = WindowsVersion.Unsupported;


        internal delegate void SetControlPropertyThreadSafeDelegate(Control control, string propertyName, object propertyValue);

        internal static void SetControlPropertyThreadSafe(Control control, string propertyName, object propertyValue)
        {
            if (control.InvokeRequired)
            {
                control.Invoke(new SetControlPropertyThreadSafeDelegate(SetControlPropertyThreadSafe), new object[] { control, propertyName, propertyValue });
            }
            else
            {
                control.GetType().InvokeMember(propertyName, BindingFlags.SetProperty, null, control, new object[] { propertyValue });
            }
        }

        internal static IEnumerable<Control> GetSelfAndChildrenRecursive(Control parent)
        {
            List<Control> controls = new List<Control>();

            foreach (Control child in parent.Controls)
            {
                controls.AddRange(GetSelfAndChildrenRecursive(child));
            }

            controls.Add(parent);
            return controls;
        }

        internal static Color ToGrayScale(this Color originalColor)
        {
            if (originalColor.Equals(Color.Transparent))
                return originalColor;

            int grayScale = (int)((originalColor.R * .299) + (originalColor.G * .587) + (originalColor.B * .114));
            return Color.FromArgb(grayScale, grayScale, grayScale);
        }

        internal static string GetWindowsDetails()
        {
            string bitness = Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit";
            if (CurrentWindowsVersion == WindowsVersion.Windows10 || CurrentWindowsVersion == WindowsVersion.Windows11)
            {
                return string.Format("{0} - {1} ({2})", GetOS(), GetWindows10Build(), bitness);
            }
            else
            {
                return string.Format("{0} - ({1})", GetOS(), bitness);
            }
        }

        internal static string GetWindows10Build()
        {
            return SystemProfileDetector.ReadWindowsIdentity().DisplayVersion;
        }

        internal static string GetOS()
        {
            WindowsIdentityInfo identity = SystemProfileDetector.ReadWindowsIdentity();
            CurrentWindowsVersion = SystemCompatibility.GetEffectiveWindowsVersion(identity);
            return string.IsNullOrWhiteSpace(identity.ProductName) ? "Unknown Windows" : identity.ProductName;
        }

        internal static string GetBitness()
        {
            string bitness;

            if (Environment.Is64BitOperatingSystem)
            {
                bitness = "You are working with 64-bit";
            }
            else
            {
                bitness = "You are working with 32-bit";
            }

            return bitness;
        }

        internal static bool IsAdmin()
        {
            return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        }

        internal static bool IsCompatible()
        {
            // This startup check runs before command-line switches are parsed. Keep it independent
            // of /unsafe so supported Server editions can reach the /unsafe command-line path.
            WindowsIdentityInfo identity = SystemProfileDetector.ReadWindowsIdentity();
            CurrentWindowsVersion = SystemCompatibility.GetEffectiveWindowsVersion(identity);
            return identity != null && identity.IsKnown && identity.OptimizerVersion != WindowsVersion.Unsupported;
        }

        // DEPRECATED
        //internal static string GetEdgeDownloadFolder()
        //{
        //    string current = string.Empty;

        //    try
        //    {
        //        current = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "DownloadDirectory", DefaultEdgeDownloadFolder).ToString();
        //    }
        //    catch (Exception ex)
        //    {
        //        current = DefaultEdgeDownloadFolder;
        //        ErrorLogger.LogError("Utilities.GetEdgeDownloadFolder", ex.Message, ex.StackTrace);
        //    }

        //    return current;
        //}

        // DEPRECATED
        //internal static void SetEdgeDownloadFolder(string path)
        //{
        //    ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Edge", "DownloadDirectory", path, RegistryValueKind.String);
        //}

        internal static void RunBatchFile(string batchFile)
        {
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("External batch operation", batchFile,
                    "This action runs an external batch file. Its complete side effects are not snapshotted, so automatic restoration is disabled.");
            try
            {
                if (string.IsNullOrWhiteSpace(batchFile) || !File.Exists(batchFile))
                    throw new FileNotFoundException("Batch file was not found.", batchFile);

                string fullPath = Path.GetFullPath(batchFile);
                string commandProcessor = Environment.GetEnvironmentVariable("ComSpec");
                if (string.IsNullOrWhiteSpace(commandProcessor)) commandProcessor = "cmd.exe";

                using (Process p = new Process())
                {
                    p.StartInfo.CreateNoWindow = true;
                    p.StartInfo.UseShellExecute = false;
                    p.StartInfo.FileName = commandProcessor;
                    p.StartInfo.WorkingDirectory = Path.GetDirectoryName(fullPath);
                    p.StartInfo.Arguments = "/d /s /c \"\"" + fullPath + "\"\"";

                    if (!p.Start()) throw new InvalidOperationException("The command processor could not be started.");
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                    {
                        string failure = "Batch file exited with code " + p.ExitCode + ": " + fullPath;
                        Logger.LogError("Utilities.RunBatchFile", failure, null);
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure("External batch operation", failure);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.RunBatchFile", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("External batch operation", ex.Message);
            }
        }

        internal static void ImportRegistryScript(string scriptFile)
        {
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Registry script import", scriptFile,
                    "A .reg file can change an unknown set of registry resources. Its complete diff is not captured, so automatic restoration is disabled.");

            try
            {
                using (Process process = Process.Start("regedit.exe", "/s \"" + scriptFile + "\""))
                {
                    if (process == null) throw new InvalidOperationException("Registry Editor could not be started.");
                    process.WaitForExit();
                    if (process.ExitCode != 0)
                    {
                        string failure = "Registry Editor exited with code " + process.ExitCode + ": " + scriptFile;
                        Logger.LogError("Utilities.ImportRegistryScript", failure, null);
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure("Registry script import", failure);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.ImportRegistryScript", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Registry script import", ex.Message);
            }
        }

        internal static void Reboot()
        {
            OptionsHelper.SaveSettings();
            Process.Start("shutdown.exe", "/r /t 0");
        }

        internal static void DisableHibernation()
        {
            Utilities.RunCommand("powercfg -h off");
            ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", "0", RegistryValueKind.DWord);
        }

        internal static void EnableHibernation()
        {
            Utilities.TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled");
            Utilities.RunCommand("powercfg -h on");
        }

        internal static void ActivateMainForm()
        {
            Program._MainForm.Activate();
        }

        internal static bool ServiceExists(string serviceName)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return false;
            ServiceController[] services = ServiceController.GetServices();
            try
            {
                return Array.Exists(services, controller =>
                    string.Equals(controller.ServiceName, serviceName, StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                foreach (ServiceController controller in services)
                    controller.Dispose();
            }
        }

        internal static bool TrySetServiceStartupType(string serviceName, int startupType)
        {
            if (string.IsNullOrWhiteSpace(serviceName) || startupType < 0 || startupType > 4)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Service startup type", "The service name or requested startup type is invalid.");
                return false;
            }

            try
            {
                using (RegistryKey serviceKey = Registry.LocalMachine.OpenSubKeyWritable(
                    @"SYSTEM\CurrentControlSet\Services\" + serviceName,
                    RegistryRights.SetValue))
                {
                    if (serviceKey == null)
                    {
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure("Service startup type", "The service registry key could not be opened: " + serviceName);
                        return false;
                    }
                    ActivityRegistry.SetValue(serviceKey, "Start", startupType, RegistryValueKind.DWord);
                    serviceKey.Flush();
                    return true;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.TrySetServiceStartupType | " + serviceName, ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Service startup type", serviceName + ": " + ex.Message);
                return false;
            }
        }

        internal static void StopService(string serviceName)
        {
            string previousState = ActivityLogService.CaptureServiceState(serviceName);
            try
            {
                using (ServiceController sc = new ServiceController(serviceName))
                {
                    sc.Refresh();
                    ServiceControllerStatus status;
                    try { status = sc.Status; }
                    catch (InvalidOperationException)
                    {
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure("Stop service", "The service was not found: " + serviceName);
                        return;
                    }
                    if (status == ServiceControllerStatus.Stopped) return;
                    if (previousState == null && ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("Service state capture", serviceName,
                            "The service existed, but its original runtime state could not be captured. Restoration is disabled.");
                    if (!sc.CanStop)
                    {
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure("Stop service", "Windows does not allow this service to be stopped: " + serviceName);
                        return;
                    }
                    sc.Stop();
                }
            }
            finally
            {
                string appliedState = ActivityLogService.CaptureServiceState(serviceName);
                ActivityLogService.RecordServiceChange(serviceName, previousState, appliedState);
            }
        }

        internal static void StartService(string serviceName)
        {
            string previousState = ActivityLogService.CaptureServiceState(serviceName);
            try
            {
                using (ServiceController sc = new ServiceController(serviceName))
                {
                    sc.Refresh();
                    ServiceControllerStatus status;
                    try { status = sc.Status; }
                    catch (InvalidOperationException)
                    {
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure("Start service", "The service was not found: " + serviceName);
                        return;
                    }
                    if (status == ServiceControllerStatus.Running) return;
                    if (previousState == null && ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("Service state capture", serviceName,
                            "The service existed, but its original runtime state could not be captured. Restoration is disabled.");
                    if (status == ServiceControllerStatus.Paused)
                    {
                        if (!sc.CanPauseAndContinue)
                        {
                            if (ActivityLogService.IsRecording)
                                ActivityLogService.MarkFailure("Start service", "Windows does not allow this service to resume: " + serviceName);
                            return;
                        }
                        sc.Continue();
                    }
                    else
                    {
                        sc.Start();
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.StartService", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Start service", serviceName + ": " + ex.Message);
            }
            finally
            {
                string appliedState = ActivityLogService.CaptureServiceState(serviceName);
                ActivityLogService.RecordServiceChange(serviceName, previousState, appliedState);
            }
        }

        internal static void EnableFirewall()
        {
            RunCommand("netsh advfirewall set currentprofile state on");
        }

        internal static void EnableCommandPrompt()
        {
            using (RegistryKey key = ActivityRegistry.CreateSubKey(Registry.CurrentUser, "Software\\Policies\\Microsoft\\Windows\\System"))
            {
                ActivityRegistry.SetValue(key, "DisableCMD", 0, RegistryValueKind.DWord);
            }
        }

        internal static void EnableControlPanel()
        {
            using (RegistryKey key = ActivityRegistry.CreateSubKey(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer"))
            {
                ActivityRegistry.SetValue(key, "NoControlPanel", 0, RegistryValueKind.DWord);
            }
        }

        internal static void EnableFolderOptions()
        {
            using (RegistryKey key = ActivityRegistry.CreateSubKey(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer"))
            {
                ActivityRegistry.SetValue(key, "NoFolderOptions", 0, RegistryValueKind.DWord);
            }
        }

        internal static void EnableRunDialog()
        {
            using (RegistryKey key = ActivityRegistry.CreateSubKey(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer"))
            {
                ActivityRegistry.SetValue(key, "NoRun", 0, RegistryValueKind.DWord);
            }
        }

        internal static void EnableContextMenu()
        {
            using (RegistryKey key = ActivityRegistry.CreateSubKey(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer"))
            {
                ActivityRegistry.SetValue(key, "NoViewContextMenu", 0, RegistryValueKind.DWord);
            }
        }

        internal static void EnableTaskManager()
        {
            using (RegistryKey key = ActivityRegistry.CreateSubKey(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\System"))
            {
                ActivityRegistry.SetValue(key, "DisableTaskMgr", 0, RegistryValueKind.DWord);
            }
        }

        internal static void EnableRegistryEditor()
        {
            using (RegistryKey key = ActivityRegistry.CreateSubKey(Registry.CurrentUser, "Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\System"))
            {
                ActivityRegistry.SetValue(key, "DisableRegistryTools", 0, RegistryValueKind.DWord);
            }
        }

        internal static void RunCommand(string command)
        {
            if (string.IsNullOrEmpty(command)) return;
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("External command", command,
                    "This action invokes an external Windows command. Its full side effects are not snapshotted, so automatic restoration is disabled.");

            using (Process p = new Process())
            {
                p.StartInfo.WindowStyle = ProcessWindowStyle.Hidden;
                p.StartInfo.FileName = "cmd.exe";
                p.StartInfo.Arguments = "/C " + command;
                p.StartInfo.CreateNoWindow = true;

                try
                {
                    if (!p.Start()) throw new InvalidOperationException("The command processor could not be started.");
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                    {
                        string failure = "Command exited with code " + p.ExitCode + ": " + command;
                        Logger.LogError("Utilities.RunCommand", failure, null);
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure("External command", failure);
                    }
                    p.Close();
                }
                catch (Exception ex)
                {
                    Logger.LogError("Utilities.RunCommand", ex.Message, ex.StackTrace);
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure("External command", ex.Message);
                }
            }
        }

        internal static void FindFile(string fileName)
        {
            if (File.Exists(fileName)) Process.Start("explorer.exe", $"/select, \"{fileName}\"");
        }

        internal static void FindFolder(string folder)
        {
            if (Directory.Exists(folder)) RunCommand($"explorer.exe \"{folder}\"");
        }

        internal static string GetShortcutTargetFile(string shortcutFilename)
        {
            if (string.IsNullOrWhiteSpace(shortcutFilename) || !File.Exists(shortcutFilename))
                return string.Empty;

            object shellObject = null;
            object shortcutObject = null;
            try
            {
                // Use the Windows Script Host shortcut API instead of Shell32's FolderItem
                // interfaces, which can fail QueryInterface on some Windows 11 installations.
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return string.Empty;

                shellObject = Activator.CreateInstance(shellType);
                dynamic shell = shellObject;
                shortcutObject = shell.CreateShortcut(shortcutFilename);
                dynamic shortcut = shortcutObject;
                string targetPath = shortcut.TargetPath as string;
                return targetPath ?? string.Empty;
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.GetShortcutTargetFile", ex.Message, ex.StackTrace);
                return string.Empty;
            }
            finally
            {
                if (shortcutObject != null && Marshal.IsComObject(shortcutObject))
                    Marshal.FinalReleaseComObject(shortcutObject);
                if (shellObject != null && Marshal.IsComObject(shellObject))
                    Marshal.FinalReleaseComObject(shellObject);
            }
        }

        internal static void RestartExplorer()
        {
            const string explorer = "explorer.exe";
            string explorerPath = string.Format("{0}\\{1}", Environment.GetEnvironmentVariable("WINDIR"), explorer);

            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    if (string.Compare(process.MainModule.FileName, explorerPath, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        process.Kill();
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError("Utilities.RestartExplorer", ex.Message, ex.StackTrace);
                }
            }

            Thread.Sleep(TimeSpan.FromSeconds(1));
            Process.Start(explorer);
        }

        internal static void FindKeyInRegistry(string key)
        {
            try
            {
                ActivityRegistry.SetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Applets\Regedit", "LastKey", key);
                Process.Start("regedit");
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.FindKeyInRegistry", ex.Message, ex.StackTrace);
            }
        }

        internal static void Repair(bool withoutRestart = false)
        {
            string activityDirectory = Path.Combine(CoreHelper.CoreFolder, "Activity");
            string preservedActivityDirectory = Path.Combine(CleanHelper.ProgramData,
                "Optimizer-Activity-Preserved-" + Guid.NewGuid().ToString("N"));
            bool activityDirectoryMoved = false;
            string failureMessage = null;

            try
            {
                if (!ActivityLogService.Flush(TimeSpan.FromSeconds(5)))
                    throw new IOException("The activity journal could not be flushed safely. The repair operation was stopped to preserve audit history.");

                if (Directory.Exists(activityDirectory))
                {
                    Directory.Move(activityDirectory, preservedActivityDirectory);
                    activityDirectoryMoved = true;
                }

                if (Directory.Exists(CoreHelper.CoreFolder))
                    Directory.Delete(CoreHelper.CoreFolder, true);
                Directory.CreateDirectory(CoreHelper.CoreFolder);

                if (activityDirectoryMoved)
                {
                    Directory.Move(preservedActivityDirectory, activityDirectory);
                    activityDirectoryMoved = false;
                }
            }
            catch (Exception ex)
            {
                failureMessage = ex.Message;
                if (activityDirectoryMoved && Directory.Exists(preservedActivityDirectory))
                {
                    try
                    {
                        if (!Directory.Exists(CoreHelper.CoreFolder)) Directory.CreateDirectory(CoreHelper.CoreFolder);
                        if (!Directory.Exists(activityDirectory)) Directory.Move(preservedActivityDirectory, activityDirectory);
                        activityDirectoryMoved = false;
                    }
                    catch (Exception restoreException)
                    {
                        failureMessage += Environment.NewLine + "Activity history recovery also failed: " + restoreException.Message;
                    }
                }

                Logger.LogError("Utilities.ResetConfiguration", ex.Message, ex.StackTrace);
            }

            if (!withoutRestart)
            {
                if (!string.IsNullOrWhiteSpace(failureMessage))
                {
                    FluentMessageBox.Show(
                        "Optimizer could not complete Repair/reset. Existing configuration and activity history may be unchanged or partially recovered.\r\n\r\n" + failureMessage,
                        "Optimizer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                // BYPASS SINGLE-INSTANCE MECHANISM
                if (Program.MUTEX != null)
                {
                    Program.MUTEX.ReleaseMutex();
                    Program.MUTEX.Dispose();
                    Program.MUTEX = null;
                }

                Application.Restart();
            }
        }

        internal static Task RunAsync(this Process process)
        {
            var tcs = new TaskCompletionSource<object>();
            process.EnableRaisingEvents = true;
            process.Exited += (s, e) => tcs.TrySetResult(null);

            if (!process.Start()) tcs.SetException(new Exception("Failed to start process."));
            return tcs.Task;
        }

        internal static string SanitizeFileFolderName(string fileName)
        {
            char[] invalids = Path.GetInvalidFileNameChars();
            return string.Join("_", fileName.Split(invalids, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.');
        }

        // attempt to enable Local Group Policy Editor on Windows 10 Home editions
        internal static void EnableGPEDitor()
        {
            Utilities.RunBatchFile(CoreHelper.ScriptsFolder + "GPEditEnablerInHome.bat");
        }

        internal static bool TryDeleteRegistryValue(bool localMachine, string path, string valueName)
        {
            try
            {
                RegistryKey root = localMachine ? Registry.LocalMachine : Registry.CurrentUser;
                using (RegistryKey key = root.OpenSubKey(
                    path,
                    RegistryKeyPermissionCheck.ReadWriteSubTree,
                    RegistryRights.ReadKey | RegistryRights.SetValue))
                {
                    // A missing key/value is the expected state when returning Windows to defaults.
                    if (key != null) ActivityRegistry.DeleteValue(key, valueName, false);
                }

                return true;
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure("Utilities.TryDeleteRegistryValue", path + "\\" + valueName, ex);
                return false;
            }
        }

        internal static bool TryDeleteRegistryValueDefaultUsers(string path, string valueName)
        {
            try
            {
                using (RegistryKey key = Registry.Users.OpenSubKey(
                    path,
                    RegistryKeyPermissionCheck.ReadWriteSubTree,
                    RegistryRights.ReadKey | RegistryRights.SetValue))
                {
                    // A missing .DEFAULT key/value is also a normal no-op during reset.
                    if (key != null) ActivityRegistry.DeleteValue(key, valueName, false);
                }

                return true;
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure("Utilities.TryDeleteRegistryValueDefaultUsers", path + "\\" + valueName, ex);
                return false;
            }
        }

        internal static void DisableProtectedService(string serviceName)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return;
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Protected service ACL change", serviceName,
                    "This operation modifies registry ownership and access-control entries. Those security descriptors are not captured, so automatic restoration is disabled.");

            try
            {
                using (TokenPrivilegeHelper.TakeOwnership)
                using (RegistryKey allServicesKey = Registry.LocalMachine.OpenSubKeyWritable(@"SYSTEM\CurrentControlSet\Services"))
                {
                    if (allServicesKey == null) return;

                    allServicesKey.GrantFullControlOnSubKey(serviceName);
                    using (RegistryKey serviceKey = allServicesKey.OpenSubKeyWritable(serviceName))
                    {
                        if (serviceKey == null) return;

                        foreach (string subkeyName in serviceKey.GetSubKeyNames())
                        {
                            serviceKey.TakeOwnershipOnSubKey(subkeyName);
                            serviceKey.GrantFullControlOnSubKey(subkeyName);
                        }

                        ActivityRegistry.SetValue(serviceKey, "Start", 4, RegistryValueKind.DWord);
                    }
                }
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure("Utilities.DisableProtectedService", serviceName, ex);
            }
        }

        // old and untested method
        //internal static void RestoreWindowsPhotoViewer()
        //{
        //    const string PHOTO_VIEWER_SHELL_COMMAND =
        //        @"%SystemRoot%\System32\rundll32.exe ""%ProgramFiles%\Windows Photo Viewer\PhotoViewer.dll"", ImageView_Fullscreen %1";
        //    const string PHOTO_VIEWER_CLSID = "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}";

        //    ActivityRegistry.SetValue(@"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\open", "MuiVerb", "@photoviewer.dll,-3043");
        //    ActivityRegistry.SetValue(
        //        @"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\open\command", valueName: null,
        //        PHOTO_VIEWER_SHELL_COMMAND, RegistryValueKind.ExpandString
        //    );
        //    ActivityRegistry.SetValue(@"HKEY_CLASSES_ROOT\Applications\photoviewer.dll\shell\open\DropTarget", "Clsid", PHOTO_VIEWER_CLSID);

        //    string[] imageTypes = { "Paint.Picture", "giffile", "jpegfile", "pngfile" };
        //    foreach (string type in imageTypes)
        //    {
        //        ActivityRegistry.SetValue(
        //            $@"HKEY_CLASSES_ROOT\{type}\shell\open\command", valueName: null,
        //            PHOTO_VIEWER_SHELL_COMMAND, RegistryValueKind.ExpandString
        //        );
        //        ActivityRegistry.SetValue($@"HKEY_CLASSES_ROOT\{type}\shell\open\DropTarget", "Clsid", PHOTO_VIEWER_CLSID);
        //    }
        //}

        internal static void EnableProtectedService(string serviceName)
        {
            RestoreProtectedService(serviceName, 3);
        }

        private static void RestoreProtectedService(string serviceName, int startupType)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return;
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Protected service ACL restoration", serviceName,
                    "This operation modifies registry ownership and access-control entries. Those security descriptors are not captured, so automatic restoration is disabled.");

            try
            {
                using (TokenPrivilegeHelper.TakeOwnership)
                using (TokenPrivilegeHelper.Restore)
                using (RegistryKey servicesKey = Registry.LocalMachine.OpenSubKeyWritable(
                    @"SYSTEM\CurrentControlSet\Services",
                    RegistryRights.TakeOwnership | RegistryRights.ChangePermissions | RegistryRights.ReadPermissions))
                {
                    if (servicesKey == null) return;

                    using (RegistryKey serviceKey = servicesKey.OpenSubKeyWritable(
                        serviceName,
                        RegistryRights.FullControl | RegistryRights.TakeOwnership | RegistryRights.ChangePermissions | RegistryRights.ReadPermissions))
                    {
                        if (serviceKey == null) return;

                        ActivityRegistry.SetValue(serviceKey, "Start", startupType, RegistryValueKind.DWord);
                        serviceKey.Flush();

                        foreach (string subkeyName in serviceKey.GetSubKeyNames())
                        {
                            RestoreTrustedInstallerRegistryKey(serviceKey, subkeyName);
                        }
                    }

                    RestoreTrustedInstallerRegistryKey(servicesKey, serviceName);
                }
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure("Utilities.RestoreProtectedService", serviceName, ex);
            }
        }

        private static void RestoreTrustedInstallerRegistryKey(RegistryKey parentKey, string subkeyName)
        {
            try
            {
                using (RegistryKey key = parentKey.OpenSubKeyWritable(
                    subkeyName,
                    RegistryRights.TakeOwnership | RegistryRights.ChangePermissions | RegistryRights.ReadPermissions))
                {
                    if (key == null) return;

                    RegistrySecurity security = key.GetAccessControl();
                    SecurityIdentifier currentUser = RetrieveCurrentUserIdentifier();
                    RegistryAccessRule optimizerGrant = new RegistryAccessRule(
                        currentUser,
                        RegistryRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                        PropagationFlags.None,
                        AccessControlType.Allow);
                    security.RemoveAccessRuleSpecific(optimizerGrant);

                    SecurityIdentifier trustedInstaller = (SecurityIdentifier)new NTAccount("NT SERVICE", "TrustedInstaller")
                        .Translate(typeof(SecurityIdentifier));
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("Registry security descriptor", key.Name,
                            "The operation changes registry ownership and access rules. Security descriptors are not included in restoration snapshots.");
                    security.SetOwner(trustedInstaller);
                    key.SetAccessControl(security);
                }
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure("Utilities.RestoreTrustedInstallerRegistryKey", subkeyName, ex);
            }
        }


        /// <summary>
        /// Opens an existing registry subkey with write access. Returns null when the key is
        /// unavailable or access is denied; callers must always check the returned value.
        /// </summary>
        public static RegistryKey OpenSubKeyWritable(this RegistryKey registryKey, string subkeyName, RegistryRights? rights = null)
        {
            if (registryKey == null)
            {
                LogRegistryOperationFailure("Utilities.OpenSubKeyWritable", "The parent registry key is null.", null);
                return null;
            }

            if (string.IsNullOrWhiteSpace(subkeyName))
            {
                LogRegistryOperationFailure("Utilities.OpenSubKeyWritable", "The registry subkey path is empty.", null);
                return null;
            }

            try
            {
                // Ordinary writes need read/query and value-write rights, not FullControl.
                RegistryRights requestedRights = rights ?? (RegistryRights.ReadKey | RegistryRights.SetValue);
                RegistryKey subKey = registryKey.OpenSubKey(
                    subkeyName,
                    RegistryKeyPermissionCheck.ReadWriteSubTree,
                    requestedRights);

                if (subKey == null)
                {
                    LogRegistryOperationFailure(
                        "Utilities.OpenSubKeyWritable",
                        $"Registry subkey '{subkeyName}' does not exist or could not be opened.",
                        null);
                }

                return subKey;
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure(
                    "Utilities.OpenSubKeyWritable",
                    $"Unable to open registry subkey '{subkeyName}' with rights '{rights?.ToString() ?? "ReadKey | SetValue"}'.",
                    ex);
                return null;
            }
        }

        private static void LogRegistryOperationFailure(string operation, string details, Exception exception)
        {
            try
            {
                string message = details;
                if (exception != null)
                    message += Environment.NewLine + exception.GetType().FullName + ": " + exception.Message;

                Logger.LogError(operation, message, exception?.StackTrace ?? "-");
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure(operation, message);
            }
            catch
            {
                // Registry access failures must not become application failures because logging failed.
            }
        }

        internal static SecurityIdentifier RetrieveCurrentUserIdentifier()
            => WindowsIdentity.GetCurrent().User ?? throw new Exception("Unable to retrieve current user SID.");

        internal static void GrantFullControlOnSubKey(this RegistryKey registryKey, string subkeyName)
        {
            try
            {
                using (RegistryKey subKey = registryKey.OpenSubKeyWritable(subkeyName,
                    RegistryRights.TakeOwnership | RegistryRights.ChangePermissions | RegistryRights.ReadPermissions))
                {
                    if (subKey == null) return;

                    RegistrySecurity accessRules = subKey.GetAccessControl();
                    SecurityIdentifier currentUser = RetrieveCurrentUserIdentifier();
                    accessRules.SetOwner(currentUser);
                    RegistryAccessRule optimizerGrant = new RegistryAccessRule(
                        currentUser,
                        RegistryRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                        PropagationFlags.None,
                        AccessControlType.Allow);
                    // Replace only our own grant; preserve any pre-existing explicit ACEs
                    // assigned to the current user.
                    accessRules.RemoveAccessRuleSpecific(optimizerGrant);
                    accessRules.AddAccessRule(optimizerGrant);
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("Registry security descriptor", subKey.Name,
                            "The operation changes registry ownership and access rules. Security descriptors are not included in restoration snapshots.");
                    subKey.SetAccessControl(accessRules);
                }
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure("Utilities.GrantFullControlOnSubKey", subkeyName, ex);
            }
        }

        internal static void TakeOwnershipOnSubKey(this RegistryKey registryKey, string subkeyName)
        {
            try
            {
                using (RegistryKey subKey = registryKey.OpenSubKeyWritable(
                    subkeyName,
                    RegistryRights.TakeOwnership | RegistryRights.ReadPermissions))
                {
                    if (subKey == null) return;

                    RegistrySecurity accessRules = subKey.GetAccessControl();
                    accessRules.SetOwner(RetrieveCurrentUserIdentifier());
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("Registry security descriptor", subKey.Name,
                            "The operation changes registry ownership. Security descriptors are not included in restoration snapshots.");
                    subKey.SetAccessControl(accessRules);
                }
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure("Utilities.TakeOwnershipOnSubKey", subkeyName, ex);
            }
        }

        internal static string GetNETFramework()
        {
            string subkey = @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full\";
            int netRelease;

            using (RegistryKey ndpKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32).OpenSubKey(subkey))
            {
                if (ndpKey != null && ndpKey.GetValue("Release") != null)
                {
                    netRelease = (int)ndpKey.GetValue("Release");
                }
                else
                {
                    return "4.0";
                }
            }

            if (netRelease >= 528040)
                return "4.8";
            if (netRelease >= 461808)
                return "4.7.2";
            if (netRelease >= 461308)
                return "4.7.1";
            if (netRelease >= 460798)
                return "4.7";
            if (netRelease >= 394802)
                return "4.6.2";
            if (netRelease >= 394254)
                return "4.6.1";
            if (netRelease >= 393295)
                return "4.6";
            if (netRelease >= 379893)
                return "4.5.2";
            if (netRelease >= 378675)
                return "4.5.1";
            if (netRelease >= 378389)
                return "4.5";

            return "4.0";
        }

        internal static void SearchWith(string term, bool ddg)
        {
            try
            {
                if (ddg) Process.Start(string.Format("https://duckduckgo.com/?q={0}", term));
                if (!ddg) Process.Start(string.Format("https://www.google.com/search?q={0}", term));
            }
            catch { }
        }

        internal static void EnableLoginVerbose()
        {
            try
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "verbosestatus", 1, RegistryValueKind.DWord);
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.EnableLoginVerbose", ex.Message, ex.StackTrace);
            }
        }

        internal static void DisableLoginVerbose()
        {
            Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "verbosestatus");
        }

        // [!!!]
        internal static void UnlockAllCores()
        {
            try
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\ControlSet001\Control\Power\PowerSettings\54533251-82be-4824-96c1-47b60b740d00\0cc5b647-c1df-4637-891a-dec35c318583", "ValueMax", 0, RegistryValueKind.DWord);
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\ControlSet001\Control\Power\PowerSettings\54533251-82be-4824-96c1-47b60b740d00\0cc5b647-c1df-4637-891a-dec35c318583", "ValueMin", 0, RegistryValueKind.DWord);
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.UnlockAllCores", ex.Message, ex.StackTrace);
            }
        }

        internal const ulong DefaultSvcHostSplitThresholdInKb = 3670016UL;
        const string SvcHostControlRegistryPath = @"SYSTEM\CurrentControlSet\Control";
        const string SvcHostSplitThresholdValueName = "SvcHostSplitThresholdInKB";

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        internal static bool TryGetSvcHostProcessSplittingState(out ulong totalPhysicalMemoryKb, out bool enabled, out string error)
        {
            totalPhysicalMemoryKb = 0;
            enabled = false;
            error = null;

            try
            {
                totalPhysicalMemoryKb = GetTotalPhysicalMemoryKilobytes();

                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(SvcHostControlRegistryPath, false))
                {
                    if (key == null)
                    {
                        throw new InvalidOperationException("The Windows service-host control registry key could not be opened.");
                    }

                    object rawValue = key.GetValue(SvcHostSplitThresholdValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    ulong thresholdKb = DefaultSvcHostSplitThresholdInKb;

                    if (rawValue != null)
                    {
                        if (rawValue is int)
                        {
                            thresholdKb = unchecked((uint)(int)rawValue);
                        }
                        else if (rawValue is uint)
                        {
                            thresholdKb = (uint)rawValue;
                        }
                        else
                        {
                            throw new InvalidOperationException("The service-host split threshold is not a REG_DWORD value.");
                        }
                    }

                    // Windows splits eligible services when physical RAM is greater than this threshold.
                    enabled = totalPhysicalMemoryKb > thresholdKb;
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Logger.LogError("Utilities.TryGetSvcHostProcessSplittingState", ex.Message, ex.StackTrace);
                return false;
            }
        }

        internal static bool TrySetSvcHostProcessSplitting(bool enabled, out ulong totalPhysicalMemoryKb, out string error)
        {
            totalPhysicalMemoryKb = 0;
            error = null;

            try
            {
                totalPhysicalMemoryKb = GetTotalPhysicalMemoryKilobytes();

                uint thresholdKb;
                if (enabled)
                {
                    if (totalPhysicalMemoryKb <= DefaultSvcHostSplitThresholdInKb)
                    {
                        throw new InvalidOperationException("Windows uses grouped service-host processes on systems with 3.5 GiB of RAM or less. This PC does not meet the standard split threshold.");
                    }

                    thresholdKb = (uint)DefaultSvcHostSplitThresholdInKb;
                }
                else
                {
                    // The threshold must be strictly greater than physical RAM to force grouping.
                    if (totalPhysicalMemoryKb >= uint.MaxValue)
                    {
                        throw new InvalidOperationException("The detected physical memory exceeds the maximum threshold supported by this REG_DWORD setting.");
                    }

                    thresholdKb = (uint)(totalPhysicalMemoryKb + 1UL);
                }

                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(SvcHostControlRegistryPath, true))
                {
                    if (key == null)
                    {
                        throw new UnauthorizedAccessException("The Windows service-host control registry key could not be opened for writing. Run Optimizer as administrator.");
                    }

                    ActivityRegistry.SetValue(key, SvcHostSplitThresholdValueName, unchecked((int)thresholdKb), RegistryValueKind.DWord);
                    key.Flush();
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Logger.LogError("Utilities.TrySetSvcHostProcessSplitting", ex.Message, ex.StackTrace);
                return false;
            }
        }

        static ulong GetTotalPhysicalMemoryKilobytes()
        {
            MemoryStatusEx status = new MemoryStatusEx
            {
                Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx))
            };

            if (!GlobalMemoryStatusEx(ref status))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows could not detect the total physical memory.");
            }

            if (status.TotalPhys == 0)
            {
                throw new InvalidOperationException("Windows reported zero physical memory.");
            }

            ulong memoryKb = status.TotalPhys / 1024UL;
            if (status.TotalPhys % 1024UL != 0)
            {
                memoryKb++;
            }

            return memoryKb;
        }

        // Legacy silent/profile entry point. The supplied capacity is expressed in GiB.
        internal static void DisableSvcHostProcessSplitting(int ramInGb)
        {
            try
            {
                if (ramInGb <= 0)
                {
                    throw new ArgumentOutOfRangeException("ramInGb", "RAM capacity must be greater than zero.");
                }

                ulong ramKb = (ulong)ramInGb * 1024UL * 1024UL;
                if (ramKb >= uint.MaxValue)
                {
                    throw new InvalidOperationException("The supplied RAM capacity exceeds the maximum threshold supported by this REG_DWORD setting.");
                }

                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(SvcHostControlRegistryPath, true))
                {
                    if (key == null) throw new UnauthorizedAccessException("The service-host control registry key could not be opened for writing.");
                    ActivityRegistry.SetValue(key, SvcHostSplitThresholdValueName, unchecked((int)(uint)(ramKb + 1UL)), RegistryValueKind.DWord);
                    key.Flush();
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.DisableSvcHostProcessSplitting", ex.Message, ex.StackTrace);
            }
        }

        // Restore the Windows client threshold: split eligible services when RAM exceeds 3.5 GiB.
        internal static void EnableSvcHostProcessSplitting()
        {
            try
            {
                ActivityRegistry.SetValue(
                    @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control",
                    SvcHostSplitThresholdValueName,
                    (int)DefaultSvcHostSplitThresholdInKb,
                    RegistryValueKind.DWord);
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.EnableSvcHostProcessSplitting", ex.Message, ex.StackTrace);
            }
        }

        internal static void DisableHPET()
        {
            Utilities.RunCommand("bcdedit /deletevalue useplatformclock");
            Thread.Sleep(500);
            Utilities.RunCommand("bcdedit /set disabledynamictick yes");
        }

        internal static void EnableHPET()
        {
            Utilities.RunCommand("bcdedit /deletevalue useplatformclock");
            Utilities.RunCommand("bcdedit /deletevalue disabledynamictick");
        }

        internal static void RegisterAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true))
                {
                    ActivityRegistry.SetValue(k, "Optimizer", Assembly.GetEntryAssembly().Location);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.AddToStartup", ex.Message, ex.StackTrace);
            }
        }

        internal static void UnregisterAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true))
                {
                    ActivityRegistry.DeleteValue(k, "Optimizer", false);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.DeleteFromStartup", ex.Message, ex.StackTrace);
            }
        }

        internal static void AllowProcessToRun(string pName)
        {
            try
            {
                using (RegistryKey ifeo = Registry.LocalMachine.OpenSubKeyWritable(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", RegistryRights.FullControl))
                {
                    if (ifeo == null) return;

                    ifeo.GrantFullControlOnSubKey("Image File Execution Options");

                    using (RegistryKey k = ifeo.OpenSubKeyWritable("Image File Execution Options", RegistryRights.FullControl))
                    {
                        if (k == null) return;

                        using (RegistryKey existingKey = k.OpenSubKey(pName, false))
                        {
                            if (existingKey == null) return;

                            string debugger = existingKey.GetValue("Debugger", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                            if (!string.Equals(debugger, @"%windir%\System32\taskkill.exe", StringComparison.OrdinalIgnoreCase)) return;
                        }

                        k.GrantFullControlOnSubKey(pName);

                        bool removeKey;
                        using (RegistryKey processKey = k.OpenSubKeyWritable(pName, RegistryRights.FullControl))
                        {
                            if (processKey == null) return;
                            ActivityRegistry.DeleteValue(processKey, "Debugger", false);
                            removeKey = processKey.ValueCount == 0 && processKey.SubKeyCount == 0;
                        }

                        if (removeKey) ActivityRegistry.DeleteSubKey(k, pName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.AllowProcessToRun", ex.Message, ex.StackTrace);
            }
        }

        internal static void PreventProcessFromRunning(string pName)
        {
            try
            {
                using (RegistryKey ifeo = Registry.LocalMachine.OpenSubKeyWritable(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", RegistryRights.FullControl))
                {
                    if (ifeo == null) return;

                    ifeo.GrantFullControlOnSubKey("Image File Execution Options");

                    using (RegistryKey k = ifeo.OpenSubKeyWritable("Image File Execution Options", RegistryRights.FullControl))
                    {
                        if (k == null) return;

                        ActivityRegistry.CreateSubKey(k, pName);
                        k.GrantFullControlOnSubKey(pName);

                        using (RegistryKey f = k.OpenSubKeyWritable(pName, RegistryRights.FullControl))
                        {
                            if (f == null) return;

                            ActivityRegistry.SetValue(f, "Debugger", @"%windir%\System32\taskkill.exe");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.PreventProcessFromRunning", ex.Message, ex.StackTrace);
            }
        }

        internal static string GetUserDownloadsFolder()
        {
            try
            {
                return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders", "{374DE290-123F-4565-9164-39C4925E467B}", string.Empty).ToString();
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.GetUserDownloadsFolder", ex.Message, ex.StackTrace);
                return string.Empty;
            }
        }

        internal static void ReinforceCurrentTweaks()
        {
            SilentConfig silentConfig = new SilentConfig();
            Tweaks silentConfigTweaks = new Tweaks();
            silentConfig.Tweaks = silentConfigTweaks;

            #region Windows General
            silentConfig.Tweaks.EnablePerformanceTweaks = OptionsHelper.CurrentOptions.EnablePerformanceTweaks ? true : (bool?)null;
            silentConfig.Tweaks.EnableUtcTime = OptionsHelper.CurrentOptions.EnableUtcTime ? true : (bool?)null;
            silentConfig.Tweaks.ShowAllTrayIcons = OptionsHelper.CurrentOptions.ShowAllTrayIcons ? true : (bool?)null;
            silentConfig.Tweaks.RemoveMenusDelay = OptionsHelper.CurrentOptions.RemoveMenusDelay ? true : (bool?)null;
            silentConfig.Tweaks.DisableNetworkThrottling = OptionsHelper.CurrentOptions.DisableNetworkThrottling ? true : (bool?)null;
            silentConfig.Tweaks.DisableSystemRestore = OptionsHelper.CurrentOptions.DisableSystemRestore ? true : (bool?)null;
            silentConfig.Tweaks.DisablePrintService = OptionsHelper.CurrentOptions.DisablePrintService ? true : (bool?)null;
            silentConfig.Tweaks.DisableMediaPlayerSharing = OptionsHelper.CurrentOptions.DisableMediaPlayerSharing ? true : (bool?)null;
            silentConfig.Tweaks.DisableErrorReporting = OptionsHelper.CurrentOptions.DisableErrorReporting ? true : (bool?)null;
            silentConfig.Tweaks.DisableHomeGroup = OptionsHelper.CurrentOptions.DisableHomeGroup ? true : (bool?)null;
            silentConfig.Tweaks.DisableSuperfetch = OptionsHelper.CurrentOptions.DisableSuperfetch ? true : (bool?)null;
            silentConfig.Tweaks.DisableTelemetryTasks = OptionsHelper.CurrentOptions.DisableTelemetryTasks ? true : (bool?)null;
            silentConfig.Tweaks.DisableDefenderTelemetry = OptionsHelper.CurrentOptions.DisableDefenderTelemetry ? true : (bool?)null;
            silentConfig.Tweaks.DisableOffice2016Telemetry = OptionsHelper.CurrentOptions.DisableOffice2016Telemetry ? true : (bool?)null;
            silentConfig.Tweaks.DisableCompatibilityAssistant = OptionsHelper.CurrentOptions.DisableCompatibilityAssistant ? true : (bool?)null;
            silentConfig.Tweaks.DisableHibernation = OptionsHelper.CurrentOptions.DisableHibernation ? true : (bool?)null;
            silentConfig.Tweaks.DisableSMB1 = OptionsHelper.CurrentOptions.DisableSMB1 ? true : (bool?)null;
            silentConfig.Tweaks.DisableSMB2 = OptionsHelper.CurrentOptions.DisableSMB2 ? true : (bool?)null;
            silentConfig.Tweaks.DisableNTFSTimeStamp = OptionsHelper.CurrentOptions.DisableNTFSTimeStamp ? true : (bool?)null;
            silentConfig.Tweaks.DisableFaxService = OptionsHelper.CurrentOptions.DisableFaxService ? true : (bool?)null;
            silentConfig.Tweaks.DisableSmartScreen = OptionsHelper.CurrentOptions.DisableSmartScreen ? true : (bool?)null;
            silentConfig.Tweaks.DisableStickyKeys = OptionsHelper.CurrentOptions.DisableStickyKeys ? true : (bool?)null;
            silentConfig.Tweaks.DisableVisualStudioTelemetry = OptionsHelper.CurrentOptions.DisableVisualStudioTelemetry ? true : (bool?)null;
            silentConfig.Tweaks.DisableFirefoxTemeletry = OptionsHelper.CurrentOptions.DisableFirefoxTemeletry ? true : (bool?)null;
            silentConfig.Tweaks.DisableChromeTelemetry = OptionsHelper.CurrentOptions.DisableChromeTelemetry ? true : (bool?)null;
            silentConfig.Tweaks.DisableNVIDIATelemetry = OptionsHelper.CurrentOptions.DisableNVIDIATelemetry ? true : (bool?)null;
            silentConfig.Tweaks.DisableSearch = OptionsHelper.CurrentOptions.DisableSearch ? true : (bool?)null;
            #endregion
            #region Windows 8.1
            silentConfig.Tweaks.DisableOneDrive = OptionsHelper.CurrentOptions.DisableOneDrive ? true : (bool?)null;
            #endregion
            #region Windows 10
            silentConfig.Tweaks.DisableCloudClipboard = OptionsHelper.CurrentOptions.DisableCloudClipboard ? true : (bool?)null;
            silentConfig.Tweaks.EnableLegacyVolumeSlider = OptionsHelper.CurrentOptions.EnableLegacyVolumeSlider ? true : (bool?)null;
            silentConfig.Tweaks.DisableQuickAccessHistory = OptionsHelper.CurrentOptions.DisableQuickAccessHistory ? true : (bool?)null;
            silentConfig.Tweaks.DisableStartMenuAds = OptionsHelper.CurrentOptions.DisableStartMenuAds ? true : (bool?)null;
            silentConfig.Tweaks.UninstallOneDrive = OptionsHelper.CurrentOptions.UninstallOneDrive ? true : (bool?)null;
            silentConfig.Tweaks.DisableMyPeople = OptionsHelper.CurrentOptions.DisableMyPeople ? true : (bool?)null;
            silentConfig.Tweaks.DisableAutomaticUpdates = OptionsHelper.CurrentOptions.DisableAutomaticUpdates ? true : (bool?)null;
            silentConfig.Tweaks.ExcludeDrivers = OptionsHelper.CurrentOptions.ExcludeDrivers ? true : (bool?)null;
            silentConfig.Tweaks.DisableTelemetryServices = OptionsHelper.CurrentOptions.DisableTelemetryServices ? true : (bool?)null;
            silentConfig.Tweaks.DisablePrivacyOptions = OptionsHelper.CurrentOptions.DisablePrivacyOptions ? true : (bool?)null;
            silentConfig.Tweaks.DisableBiometrics = OptionsHelper.CurrentOptions.DisableBiometrics ? true : (bool?)null;
            silentConfig.Tweaks.DisableLocationServices = OptionsHelper.CurrentOptions.DisableLocationServices
                ? true
                : OptionsHelper.CurrentOptions.DisablePrivacyOptions ? (bool?)false : null;
            silentConfig.Tweaks.DisableCortana = OptionsHelper.CurrentOptions.DisableCortana ? true : (bool?)null;
            silentConfig.Tweaks.DisableSensorServices = OptionsHelper.CurrentOptions.DisableSensorServices ? true : (bool?)null;
            silentConfig.Tweaks.DisableWindowsInk = OptionsHelper.CurrentOptions.DisableWindowsInk ? true : (bool?)null;
            silentConfig.Tweaks.DisableSpellingTyping = OptionsHelper.CurrentOptions.DisableSpellingTyping ? true : (bool?)null;
            silentConfig.Tweaks.DisableXboxLive = OptionsHelper.CurrentOptions.DisableXboxLive ? true : (bool?)null;
            silentConfig.Tweaks.DisableGameBar = OptionsHelper.CurrentOptions.DisableGameBar ? true : (bool?)null;
            silentConfig.Tweaks.DisableInsiderService = OptionsHelper.CurrentOptions.DisableInsiderService ? true : (bool?)null;
            silentConfig.Tweaks.DisableStoreUpdates = OptionsHelper.CurrentOptions.DisableStoreUpdates ? true : (bool?)null;
            silentConfig.Tweaks.EnableLongPaths = OptionsHelper.CurrentOptions.EnableLongPaths ? true : (bool?)null;
            silentConfig.Tweaks.RemoveCastToDevice = OptionsHelper.CurrentOptions.RemoveCastToDevice ? true : (bool?)null;
            silentConfig.Tweaks.EnableGamingMode = OptionsHelper.CurrentOptions.EnableGamingMode ? true : (bool?)null;
            silentConfig.Tweaks.EnableHAGS = OptionsHelper.CurrentOptions.EnableHAGS ? true : (bool?)null;
            silentConfig.Tweaks.ReverseMouseWheel = OptionsHelper.CurrentOptions.ReverseMouseWheel ? true : (bool?)null;
            silentConfig.Tweaks.DisableTPMCheck = OptionsHelper.CurrentOptions.DisableTPMCheck ? true : (bool?)null;
            silentConfig.Tweaks.DisableVirtualizationBasedTechnology = OptionsHelper.CurrentOptions.DisableVBS ? true : (bool?)null;
            silentConfig.Tweaks.DisableEdgeDiscoverBar = OptionsHelper.CurrentOptions.DisableEdgeDiscoverBar ? true : (bool?)null;
            silentConfig.Tweaks.DisableEdgeTelemetry = OptionsHelper.CurrentOptions.DisableEdgeTelemetry ? true : (bool?)null;
            silentConfig.Tweaks.RestoreClassicPhotoViewer = OptionsHelper.CurrentOptions.RestoreClassicPhotoViewer ? true : (bool?)null;
            silentConfig.Tweaks.DisableNewsInterests = CurrentWindowsVersion == WindowsVersion.Windows10 &&
                OptionsHelper.CurrentOptions.DisableNewsInterests ? true : (bool?)null;
            silentConfig.Tweaks.HideTaskbarSearch = OptionsHelper.CurrentOptions.HideTaskbarSearch ? true : (bool?)null;
            silentConfig.Tweaks.HideTaskbarWeather = OptionsHelper.CurrentOptions.HideTaskbarWeather ? true : (bool?)null;
            silentConfig.Tweaks.DisableModernStandby = OptionsHelper.CurrentOptions.DisableModernStandby ? true : (bool?)null;
            #endregion
            #region Windows 11
            silentConfig.Tweaks.TaskbarToLeft = OptionsHelper.CurrentOptions.TaskbarToLeft ? true : (bool?)null;
            silentConfig.Tweaks.DisableStickers = OptionsHelper.CurrentOptions.DisableStickers ? true : (bool?)null;
            silentConfig.Tweaks.CompactMode = OptionsHelper.CurrentOptions.CompactMode ? true : (bool?)null;
            silentConfig.Tweaks.DisableSnapAssist = OptionsHelper.CurrentOptions.DisableSnapAssist ? true : (bool?)null;
            silentConfig.Tweaks.DisableChat = OptionsHelper.CurrentOptions.DisableChat ? true : (bool?)null;
            silentConfig.Tweaks.ClassicMenu = OptionsHelper.CurrentOptions.ClassicMenu ? true : (bool?)null;
            silentConfig.Tweaks.DisableCoPilotAI = OptionsHelper.CurrentOptions.DisableCoPilotAI ? true : (bool?)null;
            #endregion

            SilentOps.CurrentSilentConfig = silentConfig;

            if (CurrentWindowsVersion == WindowsVersion.Windows7)
            {
                SilentOps.ProcessTweaksGeneral();
            }
            if (CurrentWindowsVersion == WindowsVersion.Windows8)
            {
                SilentOps.ProcessTweaksGeneral();
                SilentOps.ProcessTweaksWindows8();
            }
            if (CurrentWindowsVersion == WindowsVersion.Windows10)
            {
                SilentOps.ProcessTweaksGeneral();
                SilentOps.ProcessTweaksWindows10();
            }
            if (CurrentWindowsVersion == WindowsVersion.Windows11)
            {
                SilentOps.ProcessTweaksGeneral();
                SilentOps.ProcessTweaksWindows10();
                SilentOps.ProcessTweaksWindows11();
            }
        }
    }
}
