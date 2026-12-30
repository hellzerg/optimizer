using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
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

        internal static bool SetScheduledTasksEnabled(string operation, string[] taskPaths, bool enabled, bool stopRunning)
        {
            if (taskPaths == null || taskPaths.Length == 0) return true;

            object serviceObject = null;
            bool succeeded = true;
            Dictionary<string, object> folders = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Type serviceType = Type.GetTypeFromProgID("Schedule.Service");
                if (serviceType == null)
                    throw new InvalidOperationException("The Windows Task Scheduler COM service is unavailable.");

                serviceObject = Activator.CreateInstance(serviceType);
                dynamic service = serviceObject;
                service.Connect();

                foreach (string taskPathValue in taskPaths)
                {
                    string taskPath = NormalizeScheduledTaskPath(taskPathValue);
                    int separator = taskPath.LastIndexOf('\\');
                    if (separator < 0 || separator == taskPath.Length - 1)
                    {
                        MarkScheduledTaskFailure(operation, taskPath, "The scheduled task path is invalid.");
                        succeeded = false;
                        continue;
                    }

                    string folderPath = separator == 0 ? "\\" : taskPath.Substring(0, separator);
                    string taskName = taskPath.Substring(separator + 1);
                    object folderObject = null;
                    object taskObject = null;
                    bool taskSucceeded = true;
                    bool mutationAttempted = false;

                    try
                    {
                        if (!folders.TryGetValue(folderPath, out folderObject))
                        {
                            folderObject = service.GetFolder(folderPath);
                            folders.Add(folderPath, folderObject);
                        }

                        dynamic folder = folderObject;
                        taskObject = folder.GetTask(taskName);
                        dynamic task = taskObject;

                        bool previousEnabled = Convert.ToBoolean(task.Enabled);
                        bool targetEnabled = enabled;
                        ActivityValueSnapshot originalTaskState;
                        ActivityValueSnapshot appliedTaskState;
                        bool hasToggleBaseline = ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                            ActivityResourceType.ScheduledTask, taskPath, string.Empty, RegistryView.Default.ToString(),
                            out originalTaskState, out appliedTaskState);

                        if (ActivityLogService.CurrentRequestedToggleState == false && !hasToggleBaseline)
                        {
                            MarkScheduledTaskFailure(operation, taskPath,
                                "The original enabled state was not captured by the previous ON operation. The reset was not applied because enabling the task would guess its Windows default.");
                            taskSucceeded = false;
                            succeeded = false;
                            continue;
                        }

                        if (hasToggleBaseline && ActivityLogService.CurrentRequestedToggleState == false)
                        {
                            ActivityValueSnapshot currentTaskState = CreateScheduledTaskSnapshot(previousEnabled);
                            if (ActivityLogService.ValueEquals(currentTaskState, originalTaskState))
                            {
                                targetEnabled = previousEnabled;
                            }
                            else if (ActivityLogService.ValueEquals(currentTaskState, appliedTaskState))
                            {
                                bool originalEnabled;
                                if (!TryParseScheduledTaskEnabled(originalTaskState, out originalEnabled))
                                {
                                    MarkScheduledTaskFailure(operation, taskPath, "The original enabled state could not be decoded. The reset was not applied.");
                                    taskSucceeded = false;
                                    succeeded = false;
                                    continue;
                                }
                                targetEnabled = originalEnabled;
                            }
                            else
                            {
                                MarkScheduledTaskFailure(operation, taskPath,
                                    "The task enabled state changed outside Optimizer after the tweak was applied. The external state was left untouched.");
                                taskSucceeded = false;
                                succeeded = false;
                                continue;
                            }
                        }

                        bool isRunning = Convert.ToInt32(task.State) == 4; // TASK_STATE_RUNNING
                        bool shouldStop = stopRunning && isRunning;

                        if (shouldStop)
                        {
                            try
                            {
                                mutationAttempted = true;
                                task.Stop(0);
                                DateTime stopDeadline = DateTime.UtcNow.AddSeconds(10);
                                while (Convert.ToInt32(task.State) == 4 && DateTime.UtcNow < stopDeadline)
                                    Thread.Sleep(100);
                                if (Convert.ToInt32(task.State) == 4)
                                {
                                    MarkScheduledTaskFailure(operation, taskPath + " (stop)", "The task remained in the running state after the stop request.");
                                    taskSucceeded = false;
                                    succeeded = false;
                                }
                                else if (ActivityLogService.IsRecording)
                                {
                                    ActivityLogService.MarkNonRestorable("Scheduled task running-state change", taskPath,
                                        "The task was running and Optimizer stopped it. Its transient running state is not recreated during restoration.");
                                }
                            }
                            catch (Exception ex)
                            {
                                MarkScheduledTaskFailure(operation, taskPath + " (stop)", ex.Message);
                                taskSucceeded = false;
                                succeeded = false;
                            }
                        }

                        bool enableWriteAttempted = previousEnabled != targetEnabled;
                        if (enableWriteAttempted)
                        {
                            try
                            {
                                mutationAttempted = true;
                                task.Enabled = targetEnabled;
                            }
                            catch (Exception ex)
                            {
                                MarkScheduledTaskFailure(operation, taskPath + " (enable state)", ex.Message);
                                taskSucceeded = false;
                                succeeded = false;
                            }
                        }

                        // Re-open the task through Task Scheduler instead of trusting the setter's
                        // in-memory COM object. Record the observed result even when a write failed,
                        // because the setter may have partially applied before raising an error.
                        bool actualExists;
                        bool actualEnabled;
                        string stateReadError;
                        if (!TryGetScheduledTaskEnabled(taskPath, out actualExists, out actualEnabled, out stateReadError))
                        {
                            MarkScheduledTaskFailure(operation, taskPath + " (read-back)",
                                string.IsNullOrWhiteSpace(stateReadError) ? "The task state could not be read after the update." : stateReadError);
                            taskSucceeded = false;
                            succeeded = false;
                            if (mutationAttempted)
                            {
                                ActivityLogService.MarkNonRestorable("Scheduled task enabled-state verification", taskPath,
                                    "Task Scheduler did not provide a readable post-operation state; a safe rollback could not be established.");
                            }
                        }
                        else if (!actualExists)
                        {
                            if (mutationAttempted)
                            {
                                MarkScheduledTaskFailure(operation, taskPath + " (read-back)",
                                    "The task disappeared during the operation after a mutation was attempted; the final state could not be verified.");
                                taskSucceeded = false;
                                succeeded = false;
                                ActivityLogService.MarkNonRestorable("Scheduled task enabled-state verification", taskPath,
                                    "The task disappeared after a mutation attempt, so the resulting state could not be verified.");
                            }
                            else
                            {
                                MarkScheduledTaskSkipped(operation, taskPath);
                            }
                        }
                        else
                        {
                            ActivityLogService.RecordScheduledTaskChange(taskPath, previousEnabled, actualEnabled);
                            if (actualEnabled != targetEnabled)
                            {
                                MarkScheduledTaskFailure(operation, taskPath + " (read-back)",
                                    "Task Scheduler did not retain the requested enabled state after the update.");
                                taskSucceeded = false;
                                succeeded = false;
                            }

                            if (!taskSucceeded && actualEnabled != previousEnabled)
                            {
                                string rollbackError;
                                bool rolledBack = TryRollbackScheduledTaskEnabled(taskPath, previousEnabled, actualEnabled, out rollbackError);
                                if (rolledBack)
                                {
                                    bool rollbackExists;
                                    bool rollbackEnabled;
                                    string rollbackReadError;
                                    if (!TryGetScheduledTaskEnabled(taskPath, out rollbackExists, out rollbackEnabled, out rollbackReadError) ||
                                        !rollbackExists || rollbackEnabled != previousEnabled)
                                    {
                                        rolledBack = false;
                                        rollbackError = string.IsNullOrWhiteSpace(rollbackReadError)
                                            ? "The enabled state did not match its pre-operation value after rollback."
                                            : rollbackReadError;
                                    }
                                    else
                                    {
                                        ActivityLogService.RecordScheduledTaskChange(taskPath, actualEnabled, rollbackEnabled);
                                    }
                                }

                                if (!rolledBack)
                                {
                                    ActivityLogService.MarkNonRestorable("Scheduled task enabled-state rollback", taskPath,
                                        "A partial task update could not be returned to its original enabled state: " + rollbackError);
                                    MarkScheduledTaskFailure(operation, taskPath + " (rollback)", rollbackError);
                                }
                            }
                        }
                    }
                    catch (COMException ex)
                    {
                        if (IsScheduledTaskNotFound(ex) && !mutationAttempted)
                        {
                            // A task that is absent before any mutation is an optional component, not a failure.
                            MarkScheduledTaskSkipped(operation, taskPath);
                        }
                        else
                        {
                            MarkScheduledTaskFailure(operation, taskPath,
                                IsScheduledTaskNotFound(ex)
                                    ? "The task disappeared after a mutation was attempted; its resulting state could not be verified."
                                    : ex.Message);
                            taskSucceeded = false;
                            succeeded = false;
                            if (IsScheduledTaskNotFound(ex))
                                ActivityLogService.MarkNonRestorable("Scheduled task state verification", taskPath,
                                    "The task disappeared after a mutation attempt, so the resulting state could not be verified.");
                        }
                    }
                    catch (Exception ex)
                    {
                        MarkScheduledTaskFailure(operation, taskPath, ex.Message);
                        taskSucceeded = false;
                        succeeded = false;
                    }
                    finally
                    {
                        ReleaseComObject(taskObject);
                    }
                }
            }
            catch (Exception ex)
            {
                MarkScheduledTaskFailure(operation, "Task Scheduler", ex.Message);
                succeeded = false;
            }
            finally
            {
                foreach (object folder in folders.Values) ReleaseComObject(folder);
                ReleaseComObject(serviceObject);
            }
            return succeeded;
        }

        internal static void DeleteScheduledTasks(string operation, string[] taskPaths)
        {
            if (taskPaths == null || taskPaths.Length == 0) return;

            object serviceObject = null;
            Dictionary<string, object> folders = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Type serviceType = Type.GetTypeFromProgID("Schedule.Service");
                if (serviceType == null)
                    throw new InvalidOperationException("The Windows Task Scheduler COM service is unavailable.");

                serviceObject = Activator.CreateInstance(serviceType);
                dynamic service = serviceObject;
                service.Connect();

                foreach (string taskPathValue in taskPaths)
                {
                    string taskPath = NormalizeScheduledTaskPath(taskPathValue);
                    int separator = taskPath.LastIndexOf('\\');
                    if (separator < 0 || separator == taskPath.Length - 1)
                    {
                        MarkScheduledTaskFailure(operation, taskPath, "The scheduled task path is invalid.");
                        continue;
                    }

                    string folderPath = separator == 0 ? "\\" : taskPath.Substring(0, separator);
                    string taskName = taskPath.Substring(separator + 1);
                    object folderObject = null;
                    object taskObject = null;
                    bool deletionAttempted = false;
                    try
                    {
                        if (!folders.TryGetValue(folderPath, out folderObject))
                        {
                            folderObject = service.GetFolder(folderPath);
                            folders.Add(folderPath, folderObject);
                        }

                        dynamic folder = folderObject;
                        taskObject = folder.GetTask(taskName);
                        deletionAttempted = true;
                        folder.DeleteTask(taskName, 0);

                        bool remainingExists;
                        bool remainingEnabled;
                        string inspectionError;
                        if (!TryGetScheduledTaskEnabled(taskPath, out remainingExists, out remainingEnabled, out inspectionError))
                            throw new InvalidOperationException("The deleted task could not be verified: " + inspectionError);
                        if (remainingExists)
                            throw new InvalidOperationException("Task Scheduler still reports the task after the delete request.");

                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkNonRestorable("Scheduled task deletion", taskPath,
                                "The scheduled task definition is not backed up by Optimizer, so deletion cannot be restored automatically.");
                        ActivityLogService.RecordAuditObservation(ActivityResourceType.ScheduledTask, taskPath,
                            string.Empty, RegistryView.Default.ToString(), new ActivityValueSnapshot
                            {
                                KeyExists = true,
                                Exists = false,
                                Kind = "ScheduledTask",
                                Data = string.Empty
                            });
                    }
                    catch (COMException ex)
                    {
                        if (IsScheduledTaskNotFound(ex) && !deletionAttempted)
                        {
                            MarkScheduledTaskSkipped(operation, taskPath);
                        }
                        else if (IsScheduledTaskNotFound(ex))
                        {
                            bool remainingExists;
                            bool remainingEnabled;
                            string inspectionError;
                            if (TryGetScheduledTaskEnabled(taskPath, out remainingExists, out remainingEnabled, out inspectionError) && !remainingExists)
                            {
                                if (ActivityLogService.IsRecording)
                                    ActivityLogService.MarkNonRestorable("Scheduled task deletion", taskPath,
                                        "The task was deleted, but its definition is not backed up by Optimizer and cannot be restored automatically.");
                                ActivityLogService.RecordAuditObservation(ActivityResourceType.ScheduledTask, taskPath,
                                    string.Empty, RegistryView.Default.ToString(), new ActivityValueSnapshot
                                    {
                                        KeyExists = true,
                                        Exists = false,
                                        Kind = "ScheduledTask",
                                        Data = string.Empty
                                    });
                            }
                            else
                            {
                                MarkScheduledTaskFailure(operation, taskPath,
                                    string.IsNullOrWhiteSpace(inspectionError) ? "The task deletion could not be verified." : inspectionError);
                            }
                        }
                        else
                            MarkScheduledTaskFailure(operation, taskPath, ex.Message);
                    }
                    catch (Exception ex)
                    {
                        MarkScheduledTaskFailure(operation, taskPath, ex.Message);
                    }
                    finally
                    {
                        ReleaseComObject(taskObject);
                    }
                }
            }
            catch (Exception ex)
            {
                MarkScheduledTaskFailure(operation, "Task Scheduler", ex.Message);
            }
            finally
            {
                foreach (object folder in folders.Values) ReleaseComObject(folder);
                ReleaseComObject(serviceObject);
            }
        }

        /// <summary>Inspects the known per-user and machine-wide OneDrive sync-client executable locations.</summary>
        /// <remarks>A successful result with <paramref name="installed"/> set to false means the client is absent; inspection errors are returned separately.</remarks>
        internal static bool TryGetOneDriveInstallationState(out bool installed, out string error)
        {
            installed = false;
            error = null;

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (string.IsNullOrWhiteSpace(localAppData) || string.IsNullOrWhiteSpace(programFiles) ||
                (Environment.Is64BitOperatingSystem && string.IsNullOrWhiteSpace(programFilesX86)))
            {
                error = "OneDrive installation locations could not be resolved reliably.";
                return false;
            }

            List<string> candidates = new List<string>();
            string userInstallPath = Path.Combine(localAppData, "Microsoft", "OneDrive");
            bool userInstallPathExists;
            if (!TryGetFileSystemPathExists(userInstallPath, true, out userInstallPathExists, out error))
                return false;

            if (userInstallPathExists)
            {
                candidates.Add(Path.Combine(userInstallPath, "OneDrive.exe"));
                try
                {
                    foreach (string versionDirectory in Directory.GetDirectories(userInstallPath, "*", SearchOption.TopDirectoryOnly))
                        candidates.Add(Path.Combine(versionDirectory, "OneDrive.exe"));
                }
                catch (Exception ex)
                {
                    error = "OneDrive version directories could not be enumerated. " + ex.Message;
                    return false;
                }
            }

            candidates.Add(Path.Combine(programFiles, "Microsoft OneDrive", "OneDrive.exe"));
            if (!string.IsNullOrWhiteSpace(programFilesX86))
                candidates.Add(Path.Combine(programFilesX86, "Microsoft OneDrive", "OneDrive.exe"));

            HashSet<string> inspectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                if (!inspectedPaths.Add(candidate)) continue;

                bool exists;
                if (!TryGetFileSystemPathExists(candidate, false, out exists, out error))
                    return false;

                if (exists)
                {
                    installed = true;
                    return true;
                }
            }

            return true;
        }

        static bool TryGetFileSystemPathExists(string path, bool expectDirectory, out bool exists, out string error)
        {
            exists = false;
            error = null;
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                bool isDirectory = (attributes & FileAttributes.Directory) == FileAttributes.Directory;
                exists = isDirectory == expectDirectory;
                return true;
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (UnauthorizedAccessException ex)
            {
                error = ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        internal static bool TryGetScheduledTaskEnabled(string taskPath, out bool exists, out bool enabled, out string error)
        {
            exists = false;
            enabled = false;
            error = null;
            object serviceObject = null;
            object folderObject = null;
            object taskObject = null;
            try
            {
                string normalized = NormalizeScheduledTaskPath(taskPath);
                int separator = normalized.LastIndexOf('\\');
                if (separator <= 0 || separator == normalized.Length - 1)
                    throw new ArgumentException("The scheduled task path is invalid.", nameof(taskPath));

                Type serviceType = Type.GetTypeFromProgID("Schedule.Service");
                if (serviceType == null)
                    throw new InvalidOperationException("The Windows Task Scheduler COM service is unavailable.");

                serviceObject = Activator.CreateInstance(serviceType);
                dynamic service = serviceObject;
                service.Connect();
                string folderPath = separator == 0 ? "\\" : normalized.Substring(0, separator);
                string taskName = normalized.Substring(separator + 1);
                folderObject = service.GetFolder(folderPath);
                dynamic folder = folderObject;
                taskObject = folder.GetTask(taskName);
                dynamic task = taskObject;
                enabled = Convert.ToBoolean(task.Enabled);
                exists = true;
                return true;
            }
            catch (COMException ex)
            {
                if (IsScheduledTaskNotFound(ex))
                {
                    exists = false;
                    return true;
                }
                error = ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                ReleaseComObject(taskObject);
                ReleaseComObject(folderObject);
                ReleaseComObject(serviceObject);
            }
        }

        internal static bool TrySetScheduledTaskEnabled(string taskPath, bool enabled, out string error)
        {
            error = null;
            object serviceObject = null;
            object folderObject = null;
            object taskObject = null;
            bool writeSucceeded = false;
            try
            {
                string normalized = NormalizeScheduledTaskPath(taskPath);
                int separator = normalized.LastIndexOf('\\');
                if (separator <= 0 || separator == normalized.Length - 1)
                    throw new ArgumentException("The scheduled task path is invalid.", nameof(taskPath));

                Type serviceType = Type.GetTypeFromProgID("Schedule.Service");
                if (serviceType == null)
                    throw new InvalidOperationException("The Windows Task Scheduler COM service is unavailable.");

                serviceObject = Activator.CreateInstance(serviceType);
                dynamic service = serviceObject;
                service.Connect();
                string folderPath = separator == 0 ? "\\" : normalized.Substring(0, separator);
                string taskName = normalized.Substring(separator + 1);
                folderObject = service.GetFolder(folderPath);
                dynamic folder = folderObject;
                taskObject = folder.GetTask(taskName);
                dynamic task = taskObject;
                task.Enabled = enabled;
                writeSucceeded = true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            finally
            {
                ReleaseComObject(taskObject);
                ReleaseComObject(folderObject);
                ReleaseComObject(serviceObject);
            }

            if (!writeSucceeded) return false;

            bool exists;
            bool actualEnabled;
            if (!TryGetScheduledTaskEnabled(taskPath, out exists, out actualEnabled, out error) || !exists)
            {
                if (string.IsNullOrWhiteSpace(error))
                    error = "The task could not be found after its enabled state was updated.";
                return false;
            }

            if (actualEnabled != enabled)
            {
                error = "Task Scheduler did not retain the requested enabled state after the update.";
                return false;
            }

            return true;
        }

        static bool TryRollbackScheduledTaskEnabled(string taskPath, bool previousEnabled,
            bool expectedCurrentEnabled, out string error)
        {
            bool exists;
            bool currentEnabled;
            if (!TryGetScheduledTaskEnabled(taskPath, out exists, out currentEnabled, out error) || !exists)
                return false;
            if (currentEnabled == previousEnabled) return true;
            if (currentEnabled != expectedCurrentEnabled)
            {
                error = "The task's enabled state changed again after Optimizer's operation; the external state was left untouched.";
                return false;
            }

            if (!TrySetScheduledTaskEnabled(taskPath, previousEnabled, out error)) return false;
            bool verifiedExists;
            bool verifiedEnabled;
            if (!TryGetScheduledTaskEnabled(taskPath, out verifiedExists, out verifiedEnabled, out error) || !verifiedExists)
            {
                if (string.IsNullOrWhiteSpace(error)) error = "The task could not be inspected after rollback.";
                return false;
            }
            if (verifiedEnabled != previousEnabled)
            {
                error = "Task Scheduler did not retain the pre-operation enabled state after rollback.";
                return false;
            }
            return true;
        }

        static ActivityValueSnapshot CreateScheduledTaskSnapshot(bool enabled)
        {
            return new ActivityValueSnapshot
            {
                KeyExists = true,
                Exists = true,
                Kind = "ScheduledTask",
                Data = "Enabled=" + enabled.ToString()
            };
        }

        static bool TryParseScheduledTaskEnabled(ActivityValueSnapshot snapshot, out bool enabled)
        {
            enabled = false;
            if (snapshot == null || !snapshot.Exists ||
                !string.Equals(snapshot.Kind, "ScheduledTask", StringComparison.OrdinalIgnoreCase))
                return false;

            const string prefix = "Enabled=";
            if (string.IsNullOrEmpty(snapshot.Data) || !snapshot.Data.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            return bool.TryParse(snapshot.Data.Substring(prefix.Length), out enabled);
        }

        static bool IsStableServiceRuntimeState(string state)
        {
            return string.Equals(state, ServiceControllerStatus.Running.ToString(), StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(state, ServiceControllerStatus.Stopped.ToString(), StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(state, ServiceControllerStatus.Paused.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        static bool TryCaptureStableServiceState(string operation, string serviceName, out string state)
        {
            state = ActivityLogService.CaptureServiceState(serviceName);
            if (state == null)
            {
                bool installed;
                string inspectionError;
                if (!ActivityLogService.TryIsServiceInstalled(serviceName, out installed, out inspectionError))
                {
                    ActivityLogService.MarkFailure("Inspect service state", serviceName +
                        ": the service could not be checked in the Service Control Manager. No change was attempted. " + inspectionError);
                    return false;
                }

                if (!installed)
                {
                    ActivityLogService.RecordSkippedResource(operation, ActivityResourceType.ServiceStatus, serviceName,
                        "Service was not found; skipped. No change was required.");
                    return true;
                }

                ActivityLogService.MarkFailure("Inspect service state", serviceName +
                    ": the service is installed, but its runtime state could not be read. No change was attempted.");
                return false;
            }

            if (!IsStableServiceRuntimeState(state))
            {
                ActivityLogService.MarkFailure("Inspect service state", serviceName + ": the service is currently in the transitional '" +
                    state + "' state. No change was attempted.");
                return false;
            }

            return true;
        }

        static bool TryRollbackServiceRuntimeState(string serviceName, string previousState,
            string expectedOperationState, out string error)
        {
            error = null;
            if (!IsStableServiceRuntimeState(previousState))
            {
                error = "The original service state was unavailable or transitional, so a safe rollback target could not be established.";
                return false;
            }

            string currentState = ActivityLogService.CaptureServiceState(serviceName);
            if (currentState == null)
            {
                error = "The current service state could not be inspected for rollback.";
                return false;
            }
            if (string.Equals(currentState, previousState, StringComparison.OrdinalIgnoreCase)) return true;
            if (!IsStableServiceRuntimeState(currentState))
            {
                error = "The service is in a transitional state; rollback was not attempted against an unstable state.";
                return false;
            }
            if (!string.Equals(currentState, expectedOperationState, StringComparison.OrdinalIgnoreCase))
            {
                error = "The service moved to a state other than the requested operation state. A possible external change was left untouched.";
                return false;
            }

            try
            {
                SetServiceRuntimeState(serviceName, previousState);
                string restored = ActivityLogService.CaptureServiceState(serviceName);
                if (!string.Equals(restored, previousState, StringComparison.OrdinalIgnoreCase))
                {
                    error = "The service did not return to its original runtime state.";
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        internal static bool RestoreServiceStateFromPreviousToggle(string serviceName)
        {
            ActivityValueSnapshot original;
            ActivityValueSnapshot applied;
            if (!ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                ActivityResourceType.ServiceStatus, serviceName, string.Empty, RegistryView.Default.ToString(),
                out original, out applied))
                return false;

            string current = ActivityLogService.CaptureServiceState(serviceName);
            if (current == null)
            {
                ActivityLogService.MarkFailure("Reset service state", serviceName, "The current service state could not be read.");
                throw new InvalidOperationException("The current service state could not be read: " + serviceName);
            }

            string originalState = original.Data;
            string appliedState = applied.Data;
            if (string.Equals(current, originalState, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.Equals(current, appliedState, StringComparison.OrdinalIgnoreCase))
            {
                ActivityLogService.MarkFailure("Reset service state", serviceName,
                    "The service state changed outside Optimizer after the tweak was applied. The external state was left untouched.");
                throw new InvalidOperationException("The service changed outside Optimizer and was not overwritten: " + serviceName);
            }

            SetServiceRuntimeState(serviceName, originalState);
            string restored = ActivityLogService.CaptureServiceState(serviceName);
            if (!string.Equals(restored, originalState, StringComparison.OrdinalIgnoreCase))
            {
                ActivityLogService.MarkFailure("Reset service state", serviceName, "Windows did not retain the original service state.");
                throw new InvalidOperationException("The original service state could not be restored: " + serviceName);
            }
            return true;
        }

        static void SetServiceRuntimeState(string serviceName, string stateName)
        {
            ServiceControllerStatus target;
            if (!Enum.TryParse(stateName, true, out target) ||
                (target != ServiceControllerStatus.Running && target != ServiceControllerStatus.Stopped && target != ServiceControllerStatus.Paused))
                throw new InvalidOperationException("The captured service state is not restorable: " + serviceName);

            using (ServiceController controller = new ServiceController(serviceName))
            {
                controller.Refresh();
                ServiceControllerStatus current = controller.Status;
                if (current == target) return;

                if (target == ServiceControllerStatus.Stopped)
                {
                    if (!controller.CanStop)
                        throw new InvalidOperationException("Windows does not allow this service to be stopped: " + serviceName);
                    controller.Stop();
                }
                else if (target == ServiceControllerStatus.Running)
                {
                    if (current == ServiceControllerStatus.Paused)
                        controller.Continue();
                    else
                        controller.Start();
                }
                else
                {
                    if (current == ServiceControllerStatus.Stopped)
                    {
                        controller.Start();
                        controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                        controller.Refresh();
                    }
                    if (!controller.CanPauseAndContinue)
                        throw new InvalidOperationException("Windows does not allow this service to be paused: " + serviceName);
                    controller.Pause();
                }

                controller.WaitForStatus(target, TimeSpan.FromSeconds(30));
                controller.Refresh();
                if (controller.Status != target)
                    throw new InvalidOperationException("The service did not reach the requested state: " + serviceName);
            }
        }

        internal static bool RestoreRemainingToggleResources()
        {
            IList<ActivityRecord> previousToggleRecords = ActivityLogService.GetPreviousToggleRecords();
            if (previousToggleRecords == null || previousToggleRecords.Count == 0) return true;

            bool succeeded = true;
            Dictionary<string, ActivityAuditObservation> baselines =
                new Dictionary<string, ActivityAuditObservation>(StringComparer.OrdinalIgnoreCase);

            foreach (ActivityRecord previousToggle in previousToggleRecords.OrderBy(record => record.StartedAtUtc))
            {
                if (previousToggle == null) continue;

                foreach (ActivityAuditObservation observation in (previousToggle.AuditObservations ?? new List<ActivityAuditObservation>())
                    .Where(item => item != null)
                    .OrderBy(item => item.CapturedAtUtc))
                {
                    if (!IsAutomaticallyRestorableResource(observation.ResourceType) ||
                        observation.PreviousState == null || observation.ExpectedState == null)
                        continue;

                    MergeToggleBaseline(baselines, observation.ResourceType, observation.ResourceName,
                        observation.ValueName, observation.RegistryView, observation.PreviousState,
                        observation.ExpectedState);
                }

                // Older activity records may contain only reversible ResourceChanges. Merge those
                // after observations for the same record so the latest applied state wins while
                // the first captured original state is retained.
                foreach (ActivityResourceChange change in previousToggle.ResourceChanges ?? new List<ActivityResourceChange>())
                {
                    if (change == null || !change.CanRestore || !IsAutomaticallyRestorableResource(change.ResourceType) ||
                        change.PreviousState == null || change.AppliedState == null)
                        continue;

                    MergeToggleBaseline(baselines, change.ResourceType, change.ResourceName,
                        change.ValueName, change.RegistryView, change.PreviousState, change.AppliedState);
                }
            }

            foreach (ActivityAuditObservation baseline in baselines.Values
                .OrderBy(item => item.ResourceType == ActivityResourceType.RegistryValue ? 0 :
                    item.ResourceType == ActivityResourceType.ScheduledTask ? 1 : 2))
            {
                try
                {
                    if (ActivityLogService.ValueEquals(baseline.PreviousState, baseline.ExpectedState)) continue;

                    if (baseline.ResourceType == ActivityResourceType.RegistryValue)
                    {
                        ActivityValueSnapshot current = ActivityRegistry.CaptureValue(
                            baseline.ResourceName, baseline.ValueName, baseline.RegistryView);
                        if (current == null)
                            throw new InvalidOperationException("The current registry value could not be inspected.");

                        string serviceName;
                        if (ActivityLogService.TryGetServiceNameFromRegistryPath(baseline.ResourceName, out serviceName))
                        {
                            bool serviceInstalled;
                            string serviceInspectionError;
                            if (!ActivityLogService.TryIsServiceOrDriverInstalled(serviceName, out serviceInstalled, out serviceInspectionError))
                                throw new InvalidOperationException("The service or driver installation state could not be verified for " + serviceName + ". " + serviceInspectionError);
                            if (!serviceInstalled)
                            {
                                ActivityLogService.RecordSkippedResource("Reset service registry settings", ActivityResourceType.ServiceStatus,
                                    serviceName, "Service was not found; registry restoration was skipped. No change was required.");
                                continue;
                            }
                        }

                        if (ActivityRegistry.IsRestoredRegistryValue(current, baseline.PreviousState)) continue;
                        if (!ActivityLogService.ValueEquals(current, baseline.ExpectedState) ||
                            !ActivityRegistry.RestoreValue(baseline.ResourceName, baseline.ValueName,
                                baseline.PreviousState, baseline.RegistryView, baseline.ExpectedState))
                            throw new InvalidOperationException("The registry value changed externally or could not be restored.");
                    }
                    else if (baseline.ResourceType == ActivityResourceType.ServiceStatus)
                    {
                        if (!RestoreServiceResource(baseline.ResourceName, baseline.PreviousState, baseline.ExpectedState))
                            throw new InvalidOperationException("The original service state could not be restored.");
                    }
                    else if (baseline.ResourceType == ActivityResourceType.ScheduledTask)
                    {
                        bool exists;
                        bool enabled;
                        string error;
                        if (!TryGetScheduledTaskEnabled(baseline.ResourceName, out exists, out enabled, out error))
                            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ?
                                "The scheduled task state could not be inspected." : error);
                        if (!exists)
                        {
                            ActivityLogService.RecordSkippedResource("Reset scheduled task", ActivityResourceType.ScheduledTask,
                                baseline.ResourceName, "Scheduled task was not found; reset was skipped. No change was required.");
                            continue;
                        }

                        ActivityValueSnapshot current = CreateScheduledTaskSnapshot(enabled);
                        if (ActivityLogService.ValueEquals(current, baseline.PreviousState)) continue;
                        if (!ActivityLogService.ValueEquals(current, baseline.ExpectedState))
                            throw new InvalidOperationException("The task enabled state changed outside Optimizer.");

                        bool targetEnabled;
                        if (!TryParseScheduledTaskEnabled(baseline.PreviousState, out targetEnabled) ||
                            !TrySetScheduledTaskEnabled(baseline.ResourceName, targetEnabled, out error))
                            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ?
                                "The original enabled state could not be restored." : error);

                        bool verifiedExists;
                        bool verifiedEnabled;
                        if (!TryGetScheduledTaskEnabled(baseline.ResourceName, out verifiedExists, out verifiedEnabled, out error) ||
                            !verifiedExists || verifiedEnabled != targetEnabled)
                            throw new InvalidOperationException(string.IsNullOrWhiteSpace(error) ?
                                "The restored task state could not be verified." : error);

                        ActivityLogService.RecordScheduledTaskChange(baseline.ResourceName, enabled, verifiedEnabled);
                    }
                    else if (baseline.ResourceType == ActivityResourceType.BootConfigurationValue)
                    {
                        ActivityValueSnapshot current = CaptureBcdConfigurationValue(baseline.ValueName);
                        if (current == null)
                            throw new InvalidOperationException("The current BCD value could not be inspected.");
                        if (ActivityLogService.ValueEquals(current, baseline.PreviousState)) continue;
                        if (!ActivityLogService.ValueEquals(current, baseline.ExpectedState))
                            throw new InvalidOperationException("The BCD value changed outside Optimizer.");
                        if (!TrySetBcdConfigurationValue(baseline.ValueName, baseline.PreviousState))
                            throw new InvalidOperationException("The original BCD value could not be restored and verified.");
                        ActivityValueSnapshot restored = CaptureBcdConfigurationValue(baseline.ValueName);
                        if (restored == null || !ActivityLogService.ValueEquals(restored, baseline.PreviousState))
                            throw new InvalidOperationException("The restored BCD value did not match its original state.");
                        ActivityLogService.RecordBootConfigurationValueChange(baseline.ValueName, current, restored);
                        ActivityLogService.MarkRestartRequired();
                    }
                }
                catch (Exception ex)
                {
                    succeeded = false;
                    ActivityLogService.MarkFailure("Reset original Windows resource", baseline.ResourceName +
                        (string.IsNullOrEmpty(baseline.ValueName) ? string.Empty : "\\" + baseline.ValueName), ex.Message);
                    Logger.LogError("Utilities.RestoreRemainingToggleResources", baseline.ResourceName + ": " + ex.Message, ex.StackTrace);
                }
            }
            return succeeded;
        }

        static bool IsAutomaticallyRestorableResource(string resourceType)
        {
            return string.Equals(resourceType, ActivityResourceType.RegistryValue, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(resourceType, ActivityResourceType.ServiceStatus, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(resourceType, ActivityResourceType.ScheduledTask, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(resourceType, ActivityResourceType.BootConfigurationValue, StringComparison.OrdinalIgnoreCase);
        }

        static void MergeToggleBaseline(Dictionary<string, ActivityAuditObservation> baselines,
            string resourceType, string resourceName, string valueName, string registryView,
            ActivityValueSnapshot previousState, ActivityValueSnapshot appliedState)
        {
            string normalizedView = string.IsNullOrWhiteSpace(registryView)
                ? RegistryView.Default.ToString()
                : registryView;
            string key = resourceType + "|" + normalizedView + "|" + (resourceName ?? string.Empty) + "|" +
                (valueName ?? string.Empty);

            ActivityAuditObservation baseline;
            if (!baselines.TryGetValue(key, out baseline))
            {
                baseline = new ActivityAuditObservation
                {
                    ResourceType = resourceType,
                    ResourceName = resourceName ?? string.Empty,
                    ValueName = valueName ?? string.Empty,
                    RegistryView = normalizedView,
                    PreviousState = CloneActivitySnapshot(previousState),
                    ExpectedState = CloneActivitySnapshot(appliedState)
                };
                baselines.Add(key, baseline);
                return;
            }

            if (baseline.PreviousState == null && previousState != null)
                baseline.PreviousState = CloneActivitySnapshot(previousState);
            if (appliedState != null)
                baseline.ExpectedState = CloneActivitySnapshot(appliedState);
        }

        static ActivityValueSnapshot CloneActivitySnapshot(ActivityValueSnapshot snapshot)
        {
            return snapshot == null ? null : new ActivityValueSnapshot
            {
                KeyExists = snapshot.KeyExists,
                Exists = snapshot.Exists,
                Kind = snapshot.Kind,
                Data = snapshot.Data
            };
        }

        static bool RestoreServiceResource(string serviceName, ActivityValueSnapshot original, ActivityValueSnapshot expected)
        {
            string current = ActivityLogService.CaptureServiceState(serviceName);
            if (current == null)
            {
                bool installed;
                string inspectionError;
                if (ActivityLogService.TryIsServiceInstalled(serviceName, out installed, out inspectionError) && !installed)
                {
                    ActivityLogService.RecordSkippedResource("Reset service", ActivityResourceType.ServiceStatus,
                        serviceName, "Service was not found; reset was skipped. No change was required.");
                    return true;
                }
                return false;
            }
            if (string.Equals(current, original == null ? null : original.Data, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.Equals(current, expected == null ? null : expected.Data, StringComparison.OrdinalIgnoreCase)) return false;
            SetServiceRuntimeState(serviceName, original.Data);
            string restored = ActivityLogService.CaptureServiceState(serviceName);
            ActivityLogService.RecordServiceChange(serviceName, current, restored);
            return string.Equals(restored, original.Data, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeScheduledTaskPath(string taskPath)
        {
            if (string.IsNullOrWhiteSpace(taskPath)) return string.Empty;
            string normalized = taskPath.Trim().Replace('/', '\\');
            return normalized.StartsWith("\\", StringComparison.Ordinal) ? normalized : "\\" + normalized;
        }

        private static bool IsScheduledTaskNotFound(COMException exception)
        {
            return exception.ErrorCode == unchecked((int)0x80070002) ||
                exception.ErrorCode == unchecked((int)0x80070003) ||
                exception.ErrorCode == unchecked((int)0x8004130F);
        }

        private static void MarkScheduledTaskSkipped(string operation, string taskPath)
        {
            ActivityLogService.RecordSkippedResource(operation, ActivityResourceType.ScheduledTask, taskPath,
                "Scheduled task was not found; skipped. No change was required.");
        }

        private static void MarkScheduledTaskFailure(string operation, string resource, string message)
        {
            Logger.LogError("Utilities." + operation + " | " + resource, message, null);
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkFailure(operation, resource + ": " + message);
        }

        private static void ReleaseComObject(object value)
        {
            if (value != null && Marshal.IsComObject(value))
            {
                try { Marshal.FinalReleaseComObject(value); }
                catch { }
            }
        }

        internal static void Reboot()
        {
            OptionsHelper.SaveSettings();
            if (!StartProcess(SystemToolPath("shutdown.exe"), "/r", "/t", "0"))
                Logger.LogError("Utilities.Reboot", "Windows shutdown could not be started.", string.Empty);
        }

        internal static bool DisableHibernation()
        {
            const string keyPath = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power";
            const string valueName = "HibernateEnabled";

            bool previousHibernationEnabled;
            string stateError;
            if (!TryGetHibernationFileState(out previousHibernationEnabled, out stateError))
            {
                ActivityLogService.MarkFailure("Inspect hibernation state", stateError);
                return false;
            }

            ActivityValueSnapshot previousRegistryState = ActivityRegistry.CaptureValue(keyPath, valueName);
            if (previousRegistryState == null)
            {
                ActivityLogService.MarkFailure("Inspect hibernation registry state", "HibernateEnabled could not be read before the operation.");
                return false;
            }

            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Power configuration", "Hibernation file",
                    "The hibernation file is removed by powercfg. Its size/type and file contents are not backed up for manual Activity History restoration.");

            ProcessExecutionResult result = RunProcess(SystemToolPath("powercfg.exe"), "-h", "off");
            ActivityValueSnapshot appliedRegistryState;
            try
            {
                appliedRegistryState = ActivityRegistry.RecordExternalValueChange(
                    keyPath, valueName, RegistryView.Default, previousRegistryState);
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.DisableHibernation.ReadBack", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Disable hibernation verification", ex.Message);
                return false;
            }

            bool actualHibernationEnabled;
            if (!TryGetHibernationFileState(out actualHibernationEnabled, out stateError))
            {
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Verify hibernation state", stateError);
                return false;
            }

            ActivityLogService.RecordAuditObservation(ActivityResourceType.HibernationState, "hiberfil.sys",
                string.Empty, RegistryView.Default.ToString(), CreateHibernationStateSnapshot(actualHibernationEnabled),
                CreateHibernationStateSnapshot(previousHibernationEnabled));

            bool registryDisabled = !appliedRegistryState.Exists ||
                (string.Equals(appliedRegistryState.Kind, RegistryValueKind.DWord.ToString(), StringComparison.OrdinalIgnoreCase) &&
                 string.Equals(appliedRegistryState.Data, "0", StringComparison.Ordinal));
            bool operationVerified = result.Succeeded && !actualHibernationEnabled && registryDisabled;
            if (!operationVerified)
            {
                string failure = !result.Succeeded
                    ? "powercfg failed: " + result.FailureMessage
                    : actualHibernationEnabled
                        ? "hiberfil.sys is still present after the operation."
                        : "HibernateEnabled did not match the disabled state.";

                bool rolledBack = TryRollbackHibernationAfterFailedDisable(
                    previousHibernationEnabled, actualHibernationEnabled, previousRegistryState, appliedRegistryState);

                bool finalHibernationEnabled;
                string finalHibernationError;
                if (TryGetHibernationFileState(out finalHibernationEnabled, out finalHibernationError))
                {
                    ActivityLogService.RecordAuditObservation(ActivityResourceType.HibernationState, "hiberfil.sys",
                        string.Empty, RegistryView.Default.ToString(), CreateHibernationStateSnapshot(finalHibernationEnabled),
                        CreateHibernationStateSnapshot(actualHibernationEnabled));
                }
                else
                {
                    rolledBack = false;
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure("Verify hibernation rollback", finalHibernationError);
                }

                ActivityValueSnapshot finalRegistryState = ActivityRegistry.CaptureValue(keyPath, valueName);
                if (finalRegistryState != null)
                {
                    ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyPath, valueName,
                        RegistryView.Default.ToString(), finalRegistryState, appliedRegistryState);
                }
                else
                {
                    rolledBack = false;
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure("Verify hibernation registry rollback", "HibernateEnabled could not be inspected after rollback.");
                }

                bool fullyRestored = rolledBack && finalHibernationEnabled == previousHibernationEnabled &&
                    finalRegistryState != null && ActivityRegistry.IsRestoredRegistryValue(finalRegistryState, previousRegistryState);
                if (!fullyRestored)
                    ActivityLogService.MarkNonRestorable("Hibernation rollback", "hiberfil.sys and HibernateEnabled",
                        "The failed operation could not be fully returned to its pre-operation state.");

                string detail = failure + (fullyRestored
                    ? " The previous hibernation state and registry value were restored."
                    : " Rollback was incomplete; inspect Activity History for the observed partial state.");
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Disable hibernation", detail);
                Logger.LogWarning("Utilities.DisableHibernation", detail);
                return false;
            }

            return true;
        }

        static bool TryRollbackHibernationAfterFailedDisable(bool previousHibernationEnabled,
            bool currentHibernationEnabled, ActivityValueSnapshot previousRegistryState,
            ActivityValueSnapshot appliedRegistryState)
        {
            try
            {
                if (currentHibernationEnabled != previousHibernationEnabled)
                {
                    ProcessExecutionResult rollbackResult = RunProcess(SystemToolPath("powercfg.exe"), "-h",
                        previousHibernationEnabled ? "on" : "off");
                    // A non-zero exit can still leave the requested state applied; the state checks below
                    // determine whether the rollback actually completed.
                    if (rollbackResult == null) return false;
                }

                bool restoredHibernationState;
                string stateError;
                if (!TryGetHibernationFileState(out restoredHibernationState, out stateError) ||
                    restoredHibernationState != previousHibernationEnabled)
                    return false;

                ActivityValueSnapshot currentRegistryState = ActivityRegistry.CaptureValue(
                    @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled");
                if (currentRegistryState == null) return false;
                if (ActivityRegistry.IsRestoredRegistryValue(currentRegistryState, previousRegistryState))
                    return true;

                // Only undo the value that this failed powercfg operation actually left behind.
                if (appliedRegistryState == null || !ActivityLogService.ValueEquals(currentRegistryState, appliedRegistryState))
                    return false;

                return ActivityRegistry.RestoreValue(
                    @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled",
                    previousRegistryState, RegistryView.Default.ToString(), appliedRegistryState);
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.TryRollbackHibernationAfterFailedDisable", ex.Message, ex.StackTrace);
                return false;
            }
        }

        internal static bool EnableHibernation()
        {
            const string keyPath = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power";
            const string valueName = "HibernateEnabled";

            ActivityValueSnapshot originalHibernationState;
            ActivityValueSnapshot appliedHibernationState;
            bool hasHibernationBaseline = ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                ActivityResourceType.HibernationState, "hiberfil.sys", string.Empty, RegistryView.Default.ToString(),
                out originalHibernationState, out appliedHibernationState);

            ActivityValueSnapshot originalRegistryState;
            ActivityValueSnapshot appliedRegistryState;
            bool hasRegistryBaseline = ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                ActivityResourceType.RegistryValue, keyPath, valueName, RegistryView.Default.ToString(),
                out originalRegistryState, out appliedRegistryState);

            if (ActivityLogService.CurrentRequestedToggleState == false &&
                (!hasHibernationBaseline || !hasRegistryBaseline))
            {
                const string message = "The previous hibernation file and registry states were not both captured. Reset was refused to avoid guessing the original Windows configuration.";
                ActivityLogService.MarkFailure("Restore hibernation state", message);
                Logger.LogWarning("Utilities.EnableHibernation", message);
                return false;
            }

            // The hibernation file is the authoritative runtime indicator. The registry value is
            // tracked independently because powercfg may rewrite it while recreating hiberfil.sys.
            bool targetEnabled = true;
            if (hasHibernationBaseline)
            {
                if (originalHibernationState == null || !originalHibernationState.Exists ||
                    !bool.TryParse(originalHibernationState.Data, out targetEnabled))
                {
                    const string message = "The previous hibernation file state could not be decoded. Hibernation was not changed.";
                    if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Restore hibernation state", message);
                    Logger.LogError("Utilities.EnableHibernation", message, string.Empty);
                    return false;
                }
            }
            else if (hasRegistryBaseline && originalRegistryState.Exists)
            {
                int originalValue;
                if (!string.Equals(originalRegistryState.Kind, RegistryValueKind.DWord.ToString(), StringComparison.OrdinalIgnoreCase) ||
                    !int.TryParse(originalRegistryState.Data, out originalValue) || (originalValue != 0 && originalValue != 1))
                {
                    const string message = "The previous HibernateEnabled value is not a recognized DWORD state. Hibernation was not changed.";
                    if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Restore hibernation state", message);
                    Logger.LogError("Utilities.EnableHibernation", message, string.Empty);
                    return false;
                }
                targetEnabled = originalValue == 1;
            }

            bool previousHibernationEnabled;
            string stateError;
            if (!TryGetHibernationFileState(out previousHibernationEnabled, out stateError))
            {
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Inspect hibernation state", stateError);
                return false;
            }

            ActivityValueSnapshot currentRegistryBefore = ActivityRegistry.CaptureValue(keyPath, valueName);
            if (currentRegistryBefore == null)
            {
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Inspect hibernation registry state", "HibernateEnabled could not be read before reset.");
                return false;
            }

            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Power configuration", "Hibernation file",
                    "The hibernation file is recreated by powercfg. Its size/type and file contents are not backed up for manual Activity History restoration.");

            ProcessExecutionResult result = RunProcess(SystemToolPath("powercfg.exe"), "-h", targetEnabled ? "on" : "off");

            bool actualHibernationEnabled = false;
            bool hibernationStateReadable = TryGetHibernationFileState(out actualHibernationEnabled, out stateError);
            if (hibernationStateReadable)
            {
                ActivityLogService.RecordAuditObservation(ActivityResourceType.HibernationState, "hiberfil.sys",
                    string.Empty, RegistryView.Default.ToString(), CreateHibernationStateSnapshot(actualHibernationEnabled),
                    CreateHibernationStateSnapshot(previousHibernationEnabled));
            }
            else if (ActivityLogService.IsRecording)
            {
                ActivityLogService.MarkFailure("Verify hibernation state", stateError);
            }

            ActivityValueSnapshot registryAfterPowerCfg = null;
            try
            {
                registryAfterPowerCfg = ActivityRegistry.RecordExternalValueChange(
                    keyPath, valueName, RegistryView.Default, currentRegistryBefore);
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.EnableHibernation.ReadBack", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Verify hibernation registry state", ex.Message);
            }

            bool registryRestored = false;
            string registryRestoreError = null;
            try
            {
                if (registryAfterPowerCfg == null)
                    throw new InvalidOperationException("HibernateEnabled could not be inspected after powercfg completed.");

                if (hasRegistryBaseline)
                {
                    if (!ActivityRegistry.RestorePreviousToggleBaselineAfterExternalOperation(
                        keyPath, valueName, RegistryView.Default, registryAfterPowerCfg))
                        throw new InvalidOperationException("The original HibernateEnabled baseline was unavailable during restoration.");

                    ActivityValueSnapshot restoredRegistry = ActivityRegistry.CaptureValue(keyPath, valueName);
                    registryRestored = restoredRegistry != null &&
                        ActivityLogService.ValueEquals(restoredRegistry, originalRegistryState);
                    if (!registryRestored)
                        throw new InvalidOperationException("HibernateEnabled did not match its original value after restoration.");
                }
                else if (ActivityLogService.CurrentRequestedToggleState == false)
                {
                    throw new InvalidOperationException("The original HibernateEnabled registry value was not captured; the override was not deleted.");
                }
                else
                {
                    // Legacy non-toggle callers have no per-toggle baseline. Removing the explicit
                    // override is their documented default-restoration behavior.
                    if (!TryDeleteRegistryValue(true, @"SYSTEM\CurrentControlSet\Control\Power", valueName))
                        throw new InvalidOperationException("The HibernateEnabled override could not be removed.");
                    ActivityValueSnapshot restoredDefault = ActivityRegistry.CaptureValue(keyPath, valueName);
                    registryRestored = restoredDefault != null && !restoredDefault.Exists;
                    if (!registryRestored)
                        throw new InvalidOperationException("The HibernateEnabled override remains after reset.");
                }
            }
            catch (Exception ex)
            {
                registryRestoreError = ex.Message;
                Logger.LogError("Utilities.EnableHibernation", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Restore hibernation registry state", ex.Message);
            }

            bool hibernationVerified = hibernationStateReadable && actualHibernationEnabled == targetEnabled;
            if (!result.Succeeded || !hibernationVerified || !registryRestored)
            {
                string message = !result.Succeeded
                    ? "powercfg did not complete successfully: " + result.FailureMessage
                    : !hibernationStateReadable
                        ? "The resulting hibernation file state could not be inspected: " + stateError
                        : !hibernationVerified
                            ? "The hibernation file state does not match the captured pre-tweak state."
                            : "The original HibernateEnabled registry value could not be restored: " + registryRestoreError;

                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Restore hibernation state", message);
                Logger.LogWarning("Utilities.EnableHibernation", message);
                return false;
            }

            return true;
        }

        static ActivityValueSnapshot CreateHibernationStateSnapshot(bool enabled)
        {
            return new ActivityValueSnapshot
            {
                KeyExists = true,
                Exists = true,
                Kind = ActivityResourceType.HibernationState,
                Data = enabled.ToString()
            };
        }

        static bool TryGetHibernationFileState(out bool enabled, out string error)
        {
            enabled = false;
            error = null;
            try
            {
                File.GetAttributes(GetHibernationFilePath());
                enabled = true;
                return true;
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        static string GetHibernationFilePath()
        {
            string systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string systemDrive = Path.GetPathRoot(systemRoot);
            if (string.IsNullOrWhiteSpace(systemDrive))
                throw new InvalidOperationException("The Windows system drive could not be resolved.");
            return Path.Combine(systemDrive, "hiberfil.sys");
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

        static ActivityValueSnapshot CreateRegistryDwordSnapshot(ActivityValueSnapshot beforeState, int value)
        {
            return new ActivityValueSnapshot
            {
                KeyExists = beforeState != null && beforeState.KeyExists,
                Exists = true,
                Kind = RegistryValueKind.DWord.ToString(),
                Data = value.ToString(CultureInfo.InvariantCulture)
            };
        }

        static bool TryRollbackRegistryMutation(string keyPath, string valueName,
            ActivityValueSnapshot beforeState, ActivityValueSnapshot expectedAfterState, out string error)
        {
            error = null;
            if (beforeState == null)
            {
                error = "The pre-operation registry state was not captured.";
                return false;
            }

            ActivityValueSnapshot current = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
            if (current == null)
            {
                error = "The current registry state could not be inspected for rollback.";
                return false;
            }
            if (ActivityLogService.ValueEquals(current, beforeState)) return true;
            if (expectedAfterState == null || !ActivityLogService.ValueEquals(current, expectedAfterState))
            {
                error = "The registry value no longer matches the state expected from this operation; a possible external change was left untouched.";
                return false;
            }

            if (!ActivityRegistry.RestoreValue(keyPath, valueName, beforeState,
                RegistryView.Default.ToString(), expectedAfterState))
            {
                error = "The pre-operation registry state could not be restored.";
                return false;
            }

            ActivityValueSnapshot restored = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
            if (restored == null || !ActivityLogService.ValueEquals(restored, beforeState))
            {
                error = "The registry state did not match its pre-operation value after rollback.";
                return false;
            }
            return true;
        }

        internal static bool TrySetServiceRegistryValue(string operation, string serviceName,
            string subKeyPath, string valueName, object value, RegistryValueKind valueKind)
        {
            if (string.IsNullOrWhiteSpace(serviceName) || string.IsNullOrWhiteSpace(valueName) ||
                (!string.IsNullOrWhiteSpace(subKeyPath) && subKeyPath.Split('\\').Any(segment =>
                    string.Equals(segment, ".", StringComparison.Ordinal) ||
                    string.Equals(segment, "..", StringComparison.Ordinal))))
            {
                string message = "The service name, registry value name, or subkey path is invalid.";
                ActivityLogService.MarkFailure(operation, message);
                return false;
            }

            bool installed;
            string inspectionError;
            if (!ActivityLogService.TryIsServiceInstalled(serviceName, out installed, out inspectionError))
            {
                ActivityLogService.MarkFailure(operation, serviceName +
                    ": service installation could not be verified. No registry change was attempted. " + inspectionError);
                return false;
            }
            if (!installed)
            {
                ActivityLogService.RecordSkippedResource(operation, ActivityResourceType.ServiceStatus,
                    serviceName, "Service was not found; registry change was skipped. No change was required.");
                return true;
            }

            string normalizedSubKey = string.IsNullOrWhiteSpace(subKeyPath) ? string.Empty : "\\" + subKeyPath.Trim('\\');
            string serviceRegistryPath = @"SYSTEM\CurrentControlSet\Services\" + serviceName;
            string registryPath = serviceRegistryPath + normalizedSubKey;
            try
            {
                using (RegistryKey serviceKey = Registry.LocalMachine.OpenSubKey(serviceRegistryPath, false))
                {
                    if (serviceKey == null)
                        throw new InvalidOperationException("The service registry key is missing although the service is installed: " + serviceName);
                }

                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\" + registryPath, valueName, value, valueKind);
                return true;
            }
            catch (Exception ex)
            {
                LogRegistryOperationFailure("Utilities.TrySetServiceRegistryValue", registryPath + "\\" + valueName, ex);
                return false;
            }
        }

        internal static bool TryDeleteServiceRegistryValue(string operation, string serviceName,
            string subKeyPath, string valueName)
        {
            if (string.IsNullOrWhiteSpace(serviceName) || string.IsNullOrWhiteSpace(valueName) ||
                (!string.IsNullOrWhiteSpace(subKeyPath) && subKeyPath.Split('\\').Any(segment =>
                    string.Equals(segment, ".", StringComparison.Ordinal) ||
                    string.Equals(segment, "..", StringComparison.Ordinal))))
            {
                ActivityLogService.MarkFailure(operation, "The service name, registry value name, or subkey path is invalid.");
                return false;
            }

            bool installed;
            string inspectionError;
            if (!ActivityLogService.TryIsServiceInstalled(serviceName, out installed, out inspectionError))
            {
                ActivityLogService.MarkFailure(operation, serviceName +
                    ": service installation could not be verified. No registry change was attempted. " + inspectionError);
                return false;
            }
            if (!installed)
            {
                ActivityLogService.RecordSkippedResource(operation, ActivityResourceType.ServiceStatus,
                    serviceName, "Service was not found; registry change was skipped. No change was required.");
                return true;
            }

            string normalizedSubKey = string.IsNullOrWhiteSpace(subKeyPath) ? string.Empty : "\\" + subKeyPath.Trim('\\');
            return TryDeleteRegistryValue(true,
                @"SYSTEM\CurrentControlSet\Services\" + serviceName + normalizedSubKey, valueName);
        }

        internal static bool TrySetServiceStartupType(string serviceName, int startupType)
        {
            if (string.IsNullOrWhiteSpace(serviceName) || startupType < 0 || startupType > 4)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Service startup type", "The service name or requested startup type is invalid.");
                return false;
            }

            bool serviceInstalled;
            string serviceInspectionError;
            if (!ActivityLogService.TryIsServiceInstalled(serviceName, out serviceInstalled, out serviceInspectionError))
            {
                ActivityLogService.MarkFailure("Inspect service state", serviceName +
                    ": installation could not be verified. The startup type was not changed. " + serviceInspectionError);
                return false;
            }
            if (!serviceInstalled)
            {
                ActivityLogService.RecordSkippedResource("Set service startup type", ActivityResourceType.ServiceStatus,
                    serviceName, "Service was not found; startup-type change was skipped. No change was required.");
                return true;
            }

            string serviceKeyPath = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\" + serviceName;
            ActivityValueSnapshot beforeState = null;
            ActivityValueSnapshot expectedAfterState = null;
            try
            {
                using (RegistryKey serviceKey = Registry.LocalMachine.OpenSubKeyWritable(
                    @"SYSTEM\CurrentControlSet\Services\" + serviceName,
                    RegistryRights.SetValue))
                {
                    if (serviceKey == null)
                    {
                        bool stillInstalled;
                        string recheckError;
                        if (!ActivityLogService.TryIsServiceInstalled(serviceName, out stillInstalled, out recheckError))
                            throw new InvalidOperationException("The service registry key could not be opened and service presence could not be verified: " + recheckError);
                        if (!stillInstalled)
                        {
                            ActivityLogService.RecordSkippedResource("Set service startup type", ActivityResourceType.ServiceStatus,
                                serviceName, "Service was no longer present when its startup type was checked; skipped. No change was required.");
                            return true;
                        }
                        throw new InvalidOperationException("The service registry key could not be opened although the service is installed: " + serviceName);
                    }

                    beforeState = ActivityRegistry.CaptureValue(serviceKey.Name, "Start", RegistryView.Default.ToString());
                    if (beforeState == null)
                        throw new InvalidOperationException("The original service startup type could not be inspected: " + serviceName);

                    ActivityValueSnapshot originalStartupState;
                    ActivityValueSnapshot appliedStartupState;
                    bool restoringOriginal = ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                        ActivityResourceType.RegistryValue, serviceKey.Name, "Start", RegistryView.Default.ToString(),
                        out originalStartupState, out appliedStartupState);

                    if (ActivityLogService.CurrentRequestedToggleState == false && !restoringOriginal)
                        throw new InvalidOperationException(serviceName +
                            ": the original startup type was not captured by the previous ON operation. The reset was not applied because the Windows default cannot be inferred safely.");

                    expectedAfterState = restoringOriginal
                        ? originalStartupState
                        : CreateRegistryDwordSnapshot(beforeState, startupType);

                    ActivityRegistry.SetValue(serviceKey, "Start", startupType, RegistryValueKind.DWord);
                    serviceKey.Flush();

                    ActivityValueSnapshot actualStartupState = ActivityRegistry.CaptureValue(
                        serviceKey.Name, "Start", RegistryView.Default.ToString());
                    if (actualStartupState == null || !ActivityLogService.ValueEquals(actualStartupState, expectedAfterState))
                        throw new InvalidOperationException("Windows did not retain the requested or original startup type for " + serviceName + ".");
                    return true;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.TrySetServiceStartupType | " + serviceName, ex.Message, ex.StackTrace);
                string rollbackError;
                bool rolledBack = TryRollbackRegistryMutation(serviceKeyPath, "Start",
                    beforeState, expectedAfterState, out rollbackError);
                if (ActivityLogService.IsRecording)
                {
                    if (!rolledBack && beforeState != null)
                        ActivityLogService.MarkNonRestorable("Service startup type rollback", serviceName,
                            "The failed service startup-type operation could not be returned to its pre-operation registry state: " + rollbackError);
                    ActivityLogService.MarkFailure("Service startup type", serviceName + ": " + ex.Message +
                        (rolledBack ? " The pre-operation startup type was preserved or restored." : " Rollback: " + rollbackError));
                }
                return false;
            }
        }

        internal static bool StopService(string serviceName)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return false;

            string previousState;
            if (!TryCaptureStableServiceState("Stop service", serviceName, out previousState)) return false;
            if (previousState == null) return true; // The service was confirmed absent and recorded as skipped.

            try
            {
                if (ActivityLogService.CurrentRequestedToggleState == false)
                {
                    if (RestoreServiceStateFromPreviousToggle(serviceName)) return true;
                    ActivityLogService.MarkFailure("Reset service state", serviceName +
                        ": the original runtime state was not captured by the previous ON operation. The reset was not applied.");
                    return false;
                }

                using (ServiceController controller = new ServiceController(serviceName))
                {
                    controller.Refresh();
                    ServiceControllerStatus status = controller.Status;
                    if (status != ServiceControllerStatus.Stopped)
                    {
                        if (!controller.CanStop)
                            throw new InvalidOperationException("Windows does not allow this service to be stopped: " + serviceName);
                        controller.Stop();
                        controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                    }
                    controller.Refresh();
                    if (controller.Status != ServiceControllerStatus.Stopped)
                        throw new InvalidOperationException("The service did not reach the stopped state: " + serviceName);
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.StopService | " + serviceName, ex.Message, ex.StackTrace);
                string rollbackError;
                if (!TryRollbackServiceRuntimeState(serviceName, previousState, ServiceControllerStatus.Stopped.ToString(), out rollbackError))
                {
                    ActivityLogService.MarkNonRestorable("Service stop rollback", serviceName,
                        "The failed stop operation could not be returned to its original runtime state: " + rollbackError);
                    ActivityLogService.MarkFailure("Stop service", serviceName + ": " + ex.Message + " Rollback: " + rollbackError);
                }
                else if (ActivityLogService.IsRecording)
                {
                    ActivityLogService.MarkFailure("Stop service", serviceName + ": " + ex.Message + " The original runtime state was restored.");
                }
                return false;
            }
            finally
            {
                string appliedState = ActivityLogService.CaptureServiceState(serviceName);
                ActivityLogService.RecordServiceChange(serviceName, previousState, appliedState);
            }
        }

        internal static bool StartService(string serviceName)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return false;

            string previousState;
            if (!TryCaptureStableServiceState("Start service", serviceName, out previousState)) return false;
            if (previousState == null) return true; // The service was confirmed absent and recorded as skipped.

            try
            {
                if (ActivityLogService.CurrentRequestedToggleState == false)
                {
                    if (RestoreServiceStateFromPreviousToggle(serviceName)) return true;
                    ActivityLogService.MarkFailure("Reset service state", serviceName +
                        ": the original runtime state was not captured by the previous ON operation. The reset was not applied.");
                    return false;
                }

                using (ServiceController controller = new ServiceController(serviceName))
                {
                    controller.Refresh();
                    ServiceControllerStatus status = controller.Status;
                    if (status == ServiceControllerStatus.Stopped)
                        controller.Start();
                    else if (status == ServiceControllerStatus.Paused)
                    {
                        if (!controller.CanPauseAndContinue)
                            throw new InvalidOperationException("Windows does not allow this service to resume: " + serviceName);
                        controller.Continue();
                    }

                    controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                    controller.Refresh();
                    if (controller.Status != ServiceControllerStatus.Running)
                        throw new InvalidOperationException("The service did not reach the running state: " + serviceName);
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.StartService | " + serviceName, ex.Message, ex.StackTrace);
                string rollbackError;
                if (!TryRollbackServiceRuntimeState(serviceName, previousState, ServiceControllerStatus.Running.ToString(), out rollbackError))
                {
                    ActivityLogService.MarkNonRestorable("Service start rollback", serviceName,
                        "The failed start operation could not be returned to its original runtime state: " + rollbackError);
                    ActivityLogService.MarkFailure("Start service", serviceName + ": " + ex.Message + " Rollback: " + rollbackError);
                }
                else if (ActivityLogService.IsRecording)
                {
                    ActivityLogService.MarkFailure("Start service", serviceName + ": " + ex.Message + " The original runtime state was restored.");
                }
                return false;
            }
            finally
            {
                string appliedState = ActivityLogService.CaptureServiceState(serviceName);
                ActivityLogService.RecordServiceChange(serviceName, previousState, appliedState);
            }
        }

        internal static bool EnableFirewall()
        {
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Firewall configuration", "Windows Defender Firewall current profile", "The previous firewall profile state is not captured for automatic restoration.");
            return RunProcess(SystemToolPath("netsh.exe"), "advfirewall", "set", "currentprofile", "state", "on").Succeeded;
        }

        internal static void EnableCommandPrompt()
        {
            TryDeleteRegistryValue(false, @"Software\Policies\Microsoft\Windows\System", "DisableCMD");
        }

        internal static void EnableControlPanel()
        {
            TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoControlPanel");
        }

        internal static void EnableFolderOptions()
        {
            TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoFolderOptions");
        }

        internal static void EnableRunDialog()
        {
            TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoRun");
        }

        internal static void EnableContextMenu()
        {
            TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer", "NoViewContextMenu");
        }

        internal static void EnableTaskManager()
        {
            TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Policies\System", "DisableTaskMgr");
        }

        internal static void EnableRegistryEditor()
        {
            TryDeleteRegistryValue(false, @"Software\Microsoft\Windows\CurrentVersion\Policies\System", "DisableRegistryTools");
        }

        internal sealed class ProcessExecutionResult {
            internal bool Started { get; set; }
            internal bool TimedOut { get; set; }
            internal int? ExitCode { get; set; }
            internal string StandardOutput { get; set; }
            internal string StandardError { get; set; }
            internal Exception Exception { get; set; }
            internal bool Succeeded { get { return Started && !TimedOut && Exception == null && ExitCode == 0; } }

            internal string FailureMessage
            {
                get
                {
                    if (TimedOut) return "The process exceeded its execution timeout.";
                    if (Exception != null) return Exception.Message;
                    if (!Started) return "The process could not be started.";
                    string details = string.IsNullOrWhiteSpace(StandardError) ? StandardOutput : StandardError;
                    return "The process exited with code " + (ExitCode.HasValue ? ExitCode.Value.ToString() : "unknown") +
                        (string.IsNullOrWhiteSpace(details) ? string.Empty : ": " + details.Trim());
                }
            }
        }

        const int DefaultProcessTimeoutMilliseconds = 60000;

        internal static string SystemToolPath(string executableName)
        {
            if (string.IsNullOrWhiteSpace(executableName)) throw new ArgumentException("An executable name is required.", "executableName");
            return Path.Combine(Environment.SystemDirectory, executableName);
        }

        internal static string JoinCommandLineArguments(IEnumerable<string> arguments)
        {
            return string.Join(" ", (arguments ?? Enumerable.Empty<string>()).Select(QuoteCommandLineArgument));
        }

        static string QuoteCommandLineArgument(string argument)
        {
            argument = argument ?? string.Empty;
            StringBuilder quoted = new StringBuilder(argument.Length + 2);
            quoted.Append('"');

            int backslashCount = 0;
            foreach (char character in argument)
            {
                if (character == '\\')
                {
                    backslashCount++;
                    continue;
                }

                if (character == '"')
                {
                    quoted.Append('\\', backslashCount * 2 + 1);
                    quoted.Append('"');
                }
                else
                {
                    quoted.Append('\\', backslashCount);
                    quoted.Append(character);
                }

                backslashCount = 0;
            }

            quoted.Append('\\', backslashCount * 2);
            quoted.Append('"');
            return quoted.ToString();
        }

        internal static ProcessExecutionResult RunProcess(string executable, params string[] arguments)
        {
            return RunProcess(executable, DefaultProcessTimeoutMilliseconds, arguments);
        }

        internal static ProcessExecutionResult RunProcess(string executable, int timeoutMilliseconds, params string[] arguments)
        {
            ProcessExecutionResult result = new ProcessExecutionResult
            {
                StandardOutput = string.Empty,
                StandardError = string.Empty
            };

            if (string.IsNullOrWhiteSpace(executable))
            {
                result.Exception = new ArgumentException("An executable path is required.", "executable");
                return result;
            }
            if (timeoutMilliseconds <= 0)
            {
                result.Exception = new ArgumentOutOfRangeException("timeoutMilliseconds");
                return result;
            }

            StringBuilder standardOutput = new StringBuilder();
            StringBuilder standardError = new StringBuilder();
            object outputSync = new object();

            try
            {
                using (Process process = new Process())
                {
                    process.StartInfo = new ProcessStartInfo
                    {
                        FileName = executable,
                        Arguments = JoinCommandLineArguments(arguments),
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    process.OutputDataReceived += (sender, eventArgs) =>
                    {
                        if (eventArgs.Data == null) return;
                        lock (outputSync) standardOutput.AppendLine(eventArgs.Data);
                    };
                    process.ErrorDataReceived += (sender, eventArgs) =>
                    {
                        if (eventArgs.Data == null) return;
                        lock (outputSync) standardError.AppendLine(eventArgs.Data);
                    };

                    if (!process.Start()) throw new InvalidOperationException("The process could not be started.");
                    result.Started = true;
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();

                    bool exited = process.WaitForExit(timeoutMilliseconds);
                    if (!exited)
                    {
                        result.TimedOut = true;
                        try { process.Kill(); }
                        catch (Exception killException)
                        {
                            Logger.LogError("Utilities.RunProcess.Kill", killException.Message, killException.StackTrace);
                        }

                        exited = process.WaitForExit(5000);
                    }

                    if (exited)
                    {
                        process.WaitForExit(); // Flush asynchronous output callbacks after exit.
                        if (!result.TimedOut) result.ExitCode = process.ExitCode;
                    }
                }
            }
            catch (Exception ex)
            {
                result.Exception = ex;
            }
            finally
            {
                lock (outputSync)
                {
                    result.StandardOutput = standardOutput.ToString();
                    result.StandardError = standardError.ToString();
                }
            }

            if (!result.Succeeded)
            {
                string failure = result.FailureMessage;
                Logger.LogError("Utilities.RunProcess | " + Path.GetFileName(executable), failure,
                    result.Exception == null ? result.StandardError : result.Exception.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("External process " + Path.GetFileName(executable), failure);
            }

            return result;
        }

        internal static bool StartProcess(string executable, params string[] arguments)
        {
            if (string.IsNullOrWhiteSpace(executable)) return false;
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = JoinCommandLineArguments(arguments),
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (Process process = Process.Start(startInfo))
                {
                    return process != null;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.StartProcess | " + Path.GetFileName(executable), ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Start process " + Path.GetFileName(executable), ex.Message);
                return false;
            }
        }

        internal static void FindFile(string fileName)
        {
            if (File.Exists(fileName))
                StartProcess(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,", fileName);
        }

        internal static void FindFolder(string folder)
        {
            if (Directory.Exists(folder))
                StartProcess(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), folder);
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

        // Enables the Local Group Policy Editor packages on Windows Home editions.
        internal static void EnableGPEDitor()
        {
            try
            {
                string packagesFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows), "servicing", "Packages");
                string[] packageFiles = Directory.GetFiles(packagesFolder,
                    "Microsoft-Windows-GroupPolicy-ClientExtensions-Package~3*.mum")
                    .Concat(Directory.GetFiles(packagesFolder,
                        "Microsoft-Windows-GroupPolicy-ClientTools-Package~3*.mum"))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (packageFiles.Length == 0)
                    throw new FileNotFoundException("No Group Policy Editor client packages were found.", packagesFolder);

                string dismPath = SystemToolPath("dism.exe");
                foreach (string packageFile in packageFiles)
                {
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("DISM package installation", packageFile,
                            "DISM package installation changes the Windows component store and cannot be reversed by Optimizer.");

                    ProcessExecutionResult result = RunProcess(
                        dismPath,
                        300000,
                        "/Online",
                        "/NoRestart",
                        "/Add-Package:" + packageFile);

                    if (!result.Succeeded)
                    {
                        string detail = string.IsNullOrWhiteSpace(result.StandardError)
                            ? result.StandardOutput
                            : result.StandardError;
                        string failure = "DISM failed for package " + packageFile + ": " + result.FailureMessage +
                            (string.IsNullOrWhiteSpace(detail) ? string.Empty : " " + detail.Trim());
                        Logger.LogError("Utilities.EnableGPEDitor", failure, result.Exception == null ? string.Empty : result.Exception.StackTrace);
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkFailure("Enable Group Policy Editor", failure);
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.EnableGPEDitor", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Enable Group Policy Editor", ex.Message);
            }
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
                    if (key != null)
                    {
                        ActivityRegistry.DeleteValue(key, valueName, false);
                    }
                    else
                    {
                        string fullKeyPath = (localMachine ? Registry.LocalMachine.Name : Registry.CurrentUser.Name) + "\\" + path;
                        ActivityValueSnapshot state = ActivityRegistry.CaptureValue(fullKeyPath, valueName);
                        if (state == null)
                            throw new UnauthorizedAccessException("The registry key could not be inspected before treating the value as already absent.");

                        ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue,
                            fullKeyPath, valueName, RegistryView.Default.ToString(), state);
                    }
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
                    if (key != null)
                    {
                        ActivityRegistry.DeleteValue(key, valueName, false);
                    }
                    else
                    {
                        string fullKeyPath = Registry.Users.Name + "\\" + path;
                        ActivityValueSnapshot state = ActivityRegistry.CaptureValue(fullKeyPath, valueName);
                        if (state == null)
                            throw new UnauthorizedAccessException("The .DEFAULT registry key could not be inspected before treating the value as already absent.");

                        ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue,
                            fullKeyPath, valueName, RegistryView.Default.ToString(), state);
                    }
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
            bool installed;
            string inspectionError;
            if (!ActivityLogService.TryIsServiceInstalled(serviceName, out installed, out inspectionError))
            {
                ActivityLogService.MarkFailure("Inspect protected service", serviceName +
                    ": installation could not be verified. No change was attempted. " + inspectionError);
                return;
            }
            if (!installed)
            {
                ActivityLogService.RecordSkippedResource("Disable protected service", ActivityResourceType.ServiceStatus,
                    serviceName, "Service was not found; protected-service change was skipped. No change was required.");
                return;
            }
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkNonRestorable("Protected service ACL change", serviceName,
                    "This operation modifies registry ownership and access-control entries. Those security descriptors are not captured, so automatic restoration is disabled.");

            try
            {
                using (TokenPrivilegeHelper.TakeOwnership)
                using (RegistryKey allServicesKey = Registry.LocalMachine.OpenSubKeyWritable(@"SYSTEM\CurrentControlSet\Services"))
                {
                    if (allServicesKey == null) return;

                    if (allServicesKey == null)
                        throw new InvalidOperationException("The Windows services registry key could not be opened.");

                    allServicesKey.GrantFullControlOnSubKey(serviceName);
                    using (RegistryKey serviceKey = allServicesKey.OpenSubKeyWritable(serviceName))
                    {
                        if (serviceKey == null)
                            throw new InvalidOperationException("The protected service registry key could not be opened: " + serviceName);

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
            bool installed;
            string inspectionError;
            if (!ActivityLogService.TryIsServiceInstalled(serviceName, out installed, out inspectionError))
            {
                ActivityLogService.MarkFailure("Inspect protected service", serviceName +
                    ": installation could not be verified. No change was attempted. " + inspectionError);
                return;
            }
            if (!installed)
            {
                ActivityLogService.RecordSkippedResource("Restore protected service", ActivityResourceType.ServiceStatus,
                    serviceName, "Service was not found; protected-service restoration was skipped. No change was required.");
                return;
            }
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
                    if (servicesKey == null)
                        throw new InvalidOperationException("The Windows services registry key could not be opened.");

                    using (RegistryKey serviceKey = servicesKey.OpenSubKeyWritable(
                        serviceName,
                        RegistryRights.FullControl | RegistryRights.TakeOwnership | RegistryRights.ChangePermissions | RegistryRights.ReadPermissions))
                    {
                        if (serviceKey == null)
                            throw new InvalidOperationException("The protected service registry key could not be opened: " + serviceName);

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

        internal static bool EnableLoginVerbose()
        {
            try
            {
                ActivityRegistry.SetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "verbosestatus", 1, RegistryValueKind.DWord);
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.EnableLoginVerbose", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Enable login verbose status", ex.Message);
                return false;
            }
        }

        internal static bool DisableLoginVerbose()
        {
            return Utilities.TryDeleteRegistryValue(true, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "verbosestatus");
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
        struct MemoryStatusEx {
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
            const string valueName = SvcHostSplitThresholdValueName;
            string keyPath = @"HKEY_LOCAL_MACHINE\" + SvcHostControlRegistryPath;
            totalPhysicalMemoryKb = 0;
            error = null;
            ActivityValueSnapshot beforeState = null;
            ActivityValueSnapshot expectedAfterState = null;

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
                        throw new InvalidOperationException("The detected physical memory exceeds the maximum threshold supported by this REG_DWORD setting.");

                    thresholdKb = (uint)(totalPhysicalMemoryKb + 1UL);
                }

                beforeState = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
                if (beforeState == null)
                    throw new InvalidOperationException("The current service-host threshold could not be inspected before the change.");

                ActivityValueSnapshot originalState = null;
                ActivityValueSnapshot previousAppliedState = null;
                bool restoringOriginal = ActivityLogService.CurrentRequestedToggleState == false &&
                    ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                        ActivityResourceType.RegistryValue, keyPath, valueName, RegistryView.Default.ToString(),
                        out originalState, out previousAppliedState);

                if (ActivityLogService.CurrentRequestedToggleState == false && !restoringOriginal)
                    throw new InvalidOperationException("The original service-host threshold was not captured by the previous ON operation. The reset was not applied.");

                expectedAfterState = restoringOriginal
                    ? originalState
                    : CreateRegistryDwordSnapshot(beforeState, unchecked((int)thresholdKb));
                if (expectedAfterState == null)
                    throw new InvalidOperationException("The expected service-host threshold could not be established.");

                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(SvcHostControlRegistryPath, true))
                {
                    if (key == null)
                        throw new UnauthorizedAccessException("The Windows service-host control registry key could not be opened for writing. Run Optimizer as administrator.");

                    ActivityRegistry.SetValue(key, valueName, unchecked((int)thresholdKb), RegistryValueKind.DWord);
                    key.Flush();
                }

                ActivityValueSnapshot actualRegistryState = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
                if (actualRegistryState == null || !ActivityLogService.ValueEquals(actualRegistryState, expectedAfterState))
                    throw new InvalidOperationException("Windows did not retain the requested or original service-host threshold.");

                ulong verifiedMemoryKb;
                bool actualEnabled;
                string verificationError;
                if (!TryGetSvcHostProcessSplittingState(out verifiedMemoryKb, out actualEnabled, out verificationError))
                    throw new InvalidOperationException("The resulting service-host state could not be inspected: " + verificationError);

                bool expectedEnabled = enabled;
                if (restoringOriginal)
                {
                    ulong originalThresholdKb = DefaultSvcHostSplitThresholdInKb;
                    if (originalState.Exists)
                    {
                        if (!string.Equals(originalState.Kind, RegistryValueKind.DWord.ToString(), StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("The original service-host threshold is not a REG_DWORD value.");
                        int originalThreshold;
                        if (!int.TryParse(originalState.Data, NumberStyles.Integer, CultureInfo.InvariantCulture, out originalThreshold))
                            throw new InvalidOperationException("The original service-host threshold could not be decoded.");
                        originalThresholdKb = unchecked((uint)originalThreshold);
                    }
                    expectedEnabled = verifiedMemoryKb > originalThresholdKb;
                }
                if (actualEnabled != expectedEnabled)
                    throw new InvalidOperationException("The resulting service-host state does not match the requested or restored threshold.");
                totalPhysicalMemoryKb = verifiedMemoryKb;

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                string rollbackError;
                bool rolledBack = TryRollbackRegistryMutation(keyPath, valueName,
                    beforeState, expectedAfterState, out rollbackError);
                if (ActivityLogService.IsRecording)
                {
                    if (!rolledBack && beforeState != null)
                        ActivityLogService.MarkNonRestorable("Service-host splitting rollback", keyPath + "\\" + valueName,
                            "The failed service-host threshold operation could not be returned to its pre-operation state: " + rollbackError);
                    ActivityLogService.MarkFailure("Service-host process splitting", ex.Message +
                        (rolledBack ? " The pre-operation threshold was preserved or restored." : " Rollback: " + rollbackError));
                }
                Logger.LogError("Utilities.TrySetSvcHostProcessSplitting", ex.Message +
                    (rolledBack ? " The pre-operation threshold was preserved or restored." : " Rollback: " + rollbackError), ex.StackTrace);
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

        // Legacy silent/profile entry point. Preserve the supplied RAM hint, but never let an
        // underestimated value leave splitting enabled on the actual hardware.
        internal static bool DisableSvcHostProcessSplitting(int ramInGb)
        {
            const string keyPath = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control";
            const string valueName = SvcHostSplitThresholdValueName;
            ActivityValueSnapshot beforeState = null;
            ActivityValueSnapshot expectedAfterState = null;
            try
            {
                if (ramInGb <= 0)
                    throw new ArgumentOutOfRangeException("ramInGb", "RAM capacity must be greater than zero.");

                ulong suppliedMemoryKb = (ulong)ramInGb * 1024UL * 1024UL;
                ulong actualMemoryKb = GetTotalPhysicalMemoryKilobytes();
                ulong thresholdKb = Math.Max(suppliedMemoryKb, actualMemoryKb);
                if (thresholdKb >= uint.MaxValue)
                    throw new InvalidOperationException("The detected RAM capacity exceeds the maximum threshold supported by this REG_DWORD setting.");
                thresholdKb++;

                beforeState = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
                if (beforeState == null)
                    throw new InvalidOperationException("The current service-host threshold could not be inspected before the change.");
                expectedAfterState = CreateRegistryDwordSnapshot(beforeState, unchecked((int)(uint)thresholdKb));

                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(SvcHostControlRegistryPath, true))
                {
                    if (key == null)
                        throw new UnauthorizedAccessException("The Windows service-host control registry key could not be opened for writing.");
                    ActivityRegistry.SetValue(key, valueName, unchecked((int)(uint)thresholdKb), RegistryValueKind.DWord);
                    key.Flush();
                }

                ActivityValueSnapshot actualRegistryState = ActivityRegistry.CaptureValue(keyPath, valueName);
                if (actualRegistryState == null || !ActivityLogService.ValueEquals(actualRegistryState, expectedAfterState))
                    throw new InvalidOperationException("Windows did not retain the service-host grouping threshold.");

                ulong verifiedMemoryKb;
                bool splittingEnabled;
                string verificationError;
                if (!TryGetSvcHostProcessSplittingState(out verifiedMemoryKb, out splittingEnabled, out verificationError) || splittingEnabled)
                    throw new InvalidOperationException("Service-host grouping could not be verified: " + (verificationError ?? "Windows still reports splitting enabled."));

                return true;
            }
            catch (Exception ex)
            {
                string rollbackError;
                bool rolledBack = TryRollbackRegistryMutation(keyPath, valueName, beforeState, expectedAfterState, out rollbackError);
                Logger.LogError("Utilities.DisableSvcHostProcessSplitting", ex.Message +
                    (rolledBack ? " The pre-operation threshold was preserved or restored." : " Rollback: " + rollbackError), ex.StackTrace);
                if (ActivityLogService.IsRecording)
                {
                    if (!rolledBack && beforeState != null)
                        ActivityLogService.MarkNonRestorable("Service-host grouping rollback", keyPath + "\\" + valueName,
                            "The failed service-host grouping operation could not be returned to its pre-operation state: " + rollbackError);
                    ActivityLogService.MarkFailure("Disable service-host process splitting", ex.Message +
                        (rolledBack ? " The pre-operation threshold was preserved or restored." : " Rollback: " + rollbackError));
                }
                return false;
            }
        }

        internal static bool EnableSvcHostProcessSplitting()
        {
            const string keyPath = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control";
            const string valueName = SvcHostSplitThresholdValueName;
            ActivityValueSnapshot beforeState = null;
            ActivityValueSnapshot expectedAfterState = null;
            try
            {
                beforeState = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
                if (beforeState == null)
                    throw new InvalidOperationException("The current service-host threshold could not be inspected before the change.");

                ActivityValueSnapshot originalState = null;
                ActivityValueSnapshot previousAppliedState = null;
                bool restoringOriginal = ActivityLogService.CurrentRequestedToggleState == false &&
                    ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                        ActivityResourceType.RegistryValue, keyPath, valueName, RegistryView.Default.ToString(),
                        out originalState, out previousAppliedState);

                if (ActivityLogService.CurrentRequestedToggleState == false && !restoringOriginal)
                    throw new InvalidOperationException("The original service-host threshold was not captured by the previous ON operation. The reset was not applied.");

                expectedAfterState = restoringOriginal
                    ? originalState
                    : CreateRegistryDwordSnapshot(beforeState, (int)DefaultSvcHostSplitThresholdInKb);

                ActivityRegistry.SetValue(keyPath, valueName, (int)DefaultSvcHostSplitThresholdInKb, RegistryValueKind.DWord);
                ActivityValueSnapshot actualRegistryState = ActivityRegistry.CaptureValue(keyPath, valueName, RegistryView.Default.ToString());
                if (actualRegistryState == null || !ActivityLogService.ValueEquals(actualRegistryState, expectedAfterState))
                    throw new InvalidOperationException(restoringOriginal
                        ? "The original service-host threshold was not restored exactly."
                        : "Windows did not retain the standard service-host splitting threshold.");

                ulong verifiedMemoryKb;
                bool splittingEnabled;
                string verificationError;
                if (!TryGetSvcHostProcessSplittingState(out verifiedMemoryKb, out splittingEnabled, out verificationError))
                    throw new InvalidOperationException("The resulting service-host state could not be inspected: " + verificationError);

                // Verify the observed state against the effective threshold, including any
                // pre-existing threshold restored by an OFF operation.
                ulong expectedThresholdKb = DefaultSvcHostSplitThresholdInKb;
                if (restoringOriginal && originalState != null && originalState.Exists)
                {
                    int originalThreshold;
                    if (!int.TryParse(originalState.Data, NumberStyles.Integer, CultureInfo.InvariantCulture, out originalThreshold))
                        throw new InvalidOperationException("The captured service-host threshold could not be interpreted safely.");
                    expectedThresholdKb = unchecked((uint)originalThreshold);
                }
                bool expectedSplittingEnabled = verifiedMemoryKb > expectedThresholdKb;
                if (splittingEnabled != expectedSplittingEnabled)
                    throw new InvalidOperationException("The resulting service-host state does not match the effective registry threshold.");

                return true;
            }
            catch (Exception ex)
            {
                string rollbackError;
                bool rolledBack = TryRollbackRegistryMutation(keyPath, valueName, beforeState, expectedAfterState, out rollbackError);
                Logger.LogError("Utilities.EnableSvcHostProcessSplitting", ex.Message +
                    (rolledBack ? " The pre-operation threshold was preserved or restored." : " Rollback: " + rollbackError), ex.StackTrace);
                if (ActivityLogService.IsRecording)
                {
                    if (!rolledBack && beforeState != null)
                        ActivityLogService.MarkNonRestorable("Service-host splitting rollback", keyPath + "\\" + valueName,
                            "The failed service-host reset could not be returned to its pre-operation state: " + rollbackError);
                    ActivityLogService.MarkFailure("Enable service-host process splitting", ex.Message +
                        (rolledBack ? " The pre-operation threshold was preserved or restored." : " Rollback: " + rollbackError));
                }
                return false;
            }
        }

        internal static bool DisableHPET()
        {
            ActivityValueSnapshot previousPlatformClock = CaptureBcdConfigurationValue("useplatformclock");
            ActivityValueSnapshot previousDynamicTick = CaptureBcdConfigurationValue("disabledynamictick");
            if (previousPlatformClock == null || previousDynamicTick == null)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Inspect boot configuration", "The current BCD values could not be read before changing HPET settings.");
                return false;
            }

            ActivityValueSnapshot expectedPlatformClock = CreateBcdConfigurationSnapshot(false, string.Empty);
            ActivityValueSnapshot expectedDynamicTick = CreateBcdConfigurationSnapshot(true, "Yes");

            bool platformClockRemoved = TrySetBcdConfigurationValue("useplatformclock", expectedPlatformClock);
            bool dynamicTickDisabled = false;
            if (platformClockRemoved)
                dynamicTickDisabled = TrySetBcdConfigurationValue("disabledynamictick", expectedDynamicTick);

            ActivityValueSnapshot appliedPlatformClock = CaptureBcdConfigurationValue("useplatformclock");
            ActivityValueSnapshot appliedDynamicTick = CaptureBcdConfigurationValue("disabledynamictick");
            if (appliedPlatformClock != null)
                ActivityLogService.RecordBootConfigurationValueChange("useplatformclock", previousPlatformClock, appliedPlatformClock);
            else if (ActivityLogService.IsRecording)
                ActivityLogService.MarkFailure("Verify HPET configuration", "useplatformclock could not be read after the update.");
            if (appliedDynamicTick != null)
                ActivityLogService.RecordBootConfigurationValueChange("disabledynamictick", previousDynamicTick, appliedDynamicTick);
            else if (ActivityLogService.IsRecording)
                ActivityLogService.MarkFailure("Verify HPET configuration", "disabledynamictick could not be read after the update.");

            bool verified = appliedPlatformClock != null && ActivityLogService.ValueEquals(appliedPlatformClock, expectedPlatformClock) &&
                appliedDynamicTick != null && ActivityLogService.ValueEquals(appliedDynamicTick, expectedDynamicTick);
            if (platformClockRemoved && dynamicTickDisabled && verified)
            {
                if (!ActivityLogService.ValueEquals(previousPlatformClock, appliedPlatformClock) ||
                    !ActivityLogService.ValueEquals(previousDynamicTick, appliedDynamicTick))
                    ActivityLogService.MarkRestartRequired();
                return true;
            }

            bool platformRollback = TryRollbackBcdValueAfterFailedOperation(
                "useplatformclock", previousPlatformClock, expectedPlatformClock, appliedPlatformClock);
            bool dynamicTickRollback = TryRollbackBcdValueAfterFailedOperation(
                "disabledynamictick", previousDynamicTick, expectedDynamicTick, appliedDynamicTick);

            ActivityValueSnapshot finalPlatformClock = CaptureBcdConfigurationValue("useplatformclock");
            ActivityValueSnapshot finalDynamicTick = CaptureBcdConfigurationValue("disabledynamictick");
            bool platformRestored = finalPlatformClock != null && ActivityLogService.ValueEquals(finalPlatformClock, previousPlatformClock);
            bool dynamicTickRestored = finalDynamicTick != null && ActivityLogService.ValueEquals(finalDynamicTick, previousDynamicTick);

            if (finalPlatformClock != null && appliedPlatformClock != null &&
                !ActivityLogService.ValueEquals(finalPlatformClock, appliedPlatformClock))
                ActivityLogService.RecordBootConfigurationValueChange("useplatformclock", appliedPlatformClock, finalPlatformClock);
            if (finalDynamicTick != null && appliedDynamicTick != null &&
                !ActivityLogService.ValueEquals(finalDynamicTick, appliedDynamicTick))
                ActivityLogService.RecordBootConfigurationValueChange("disabledynamictick", appliedDynamicTick, finalDynamicTick);

            if (!platformRestored || !dynamicTickRestored)
                ActivityLogService.MarkRestartRequired();

            string rollbackDetails = "The HPET operation did not reach both requested BCD states." +
                (platformRollback && dynamicTickRollback && platformRestored && dynamicTickRestored
                    ? " The original BCD values were restored."
                    : " One or more BCD values could not be restored; inspect Activity History for the partial result.");
            if (ActivityLogService.IsRecording)
                ActivityLogService.MarkFailure("Verify HPET configuration", rollbackDetails);
            Logger.LogWarning("Utilities.DisableHPET", rollbackDetails);
            return false;
        }

        internal static bool EnableHPET()
        {
            bool platformClockRestored = RestoreBcdConfigurationValueFromPreviousToggle("useplatformclock");
            bool dynamicTickRestored = RestoreBcdConfigurationValueFromPreviousToggle("disabledynamictick");
            if (!platformClockRestored || !dynamicTickRestored) return false;

            return true;
        }

        static bool TryRollbackBcdValueAfterFailedOperation(string valueName, ActivityValueSnapshot originalState,
            ActivityValueSnapshot expectedAppliedState, ActivityValueSnapshot observedAppliedState)
        {
            if (originalState == null || observedAppliedState == null) return false;
            if (ActivityLogService.ValueEquals(observedAppliedState, originalState)) return true;
            if (!ActivityLogService.ValueEquals(observedAppliedState, expectedAppliedState)) return false;

            ActivityValueSnapshot current = CaptureBcdConfigurationValue(valueName);
            if (current == null || !ActivityLogService.ValueEquals(current, observedAppliedState)) return false;
            if (!TrySetBcdConfigurationValue(valueName, originalState)) return false;

            ActivityValueSnapshot restored = CaptureBcdConfigurationValue(valueName);
            return restored != null && ActivityLogService.ValueEquals(restored, originalState);
        }

        internal static ActivityValueSnapshot CaptureBcdConfigurationValue(string valueName)
        {
            if (string.IsNullOrWhiteSpace(valueName)) return null;
            ProcessExecutionResult result = RunProcess(SystemToolPath("bcdedit.exe"), "/enum", "{current}");
            if (!result.Succeeded) return null;

            string value = null;
            foreach (string line in (result.StandardOutput ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string trimmed = line.Trim();
                if (!trimmed.StartsWith(valueName, StringComparison.OrdinalIgnoreCase)) continue;
                if (trimmed.Length > valueName.Length && !char.IsWhiteSpace(trimmed[valueName.Length])) continue;
                value = trimmed.Substring(valueName.Length).Trim();
                if (value.Length == 0) return null;
                break;
            }

            return CreateBcdConfigurationSnapshot(value != null, value ?? string.Empty);
        }

        static ActivityValueSnapshot CreateBcdConfigurationSnapshot(bool exists, string value)
        {
            return new ActivityValueSnapshot
            {
                KeyExists = true,
                Exists = exists,
                Kind = ActivityResourceType.BootConfigurationValue,
                Data = exists ? value : string.Empty
            };
        }

        internal static bool TrySetBcdConfigurationValue(string valueName, ActivityValueSnapshot targetState)
        {
            if (targetState == null || !string.Equals(targetState.Kind, ActivityResourceType.BootConfigurationValue, StringComparison.OrdinalIgnoreCase))
                return false;

            ActivityValueSnapshot current = CaptureBcdConfigurationValue(valueName);
            if (current == null) return false;
            if (ActivityLogService.ValueEquals(current, targetState)) return true;

            ProcessExecutionResult result = targetState.Exists
                ? RunProcess(SystemToolPath("bcdedit.exe"), "/set", "{current}", valueName, targetState.Data ?? string.Empty)
                : RunProcess(SystemToolPath("bcdedit.exe"), "/deletevalue", "{current}", valueName);
            if (!result.Succeeded) return false;

            ActivityValueSnapshot actual = CaptureBcdConfigurationValue(valueName);
            return actual != null && ActivityLogService.ValueEquals(actual, targetState);
        }

        static bool RestoreBcdConfigurationValueFromPreviousToggle(string valueName)
        {
            ActivityValueSnapshot original;
            ActivityValueSnapshot applied;
            if (!ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                ActivityResourceType.BootConfigurationValue, "{current}", valueName,
                RegistryView.Default.ToString(), out original, out applied))
            {
                if (ActivityLogService.CurrentRequestedToggleState == false)
                {
                    const string message = "The original BCD value was not captured by the previous ON operation. Reset was refused instead of deleting a possibly pre-existing custom value.";
                    if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Restore boot configuration", valueName + ": " + message);
                    return false;
                }

                // Legacy non-toggle callers have no per-toggle BCD baseline. Keep their explicit
                // Windows-default behavior, but verify the delete operation.
                ActivityValueSnapshot legacyCurrent = CaptureBcdConfigurationValue(valueName);
                if (legacyCurrent == null) return false;
                ActivityValueSnapshot windowsDefault = CreateBcdConfigurationSnapshot(false, string.Empty);
                if (ActivityLogService.ValueEquals(legacyCurrent, windowsDefault)) return true;
                if (!TrySetBcdConfigurationValue(valueName, windowsDefault)) return false;
                if (ActivityLogService.IsRecording) ActivityLogService.MarkRestartRequired();
                return true;
            }

            ActivityValueSnapshot current = CaptureBcdConfigurationValue(valueName);
            if (current == null)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Restore boot configuration", valueName + " could not be inspected.");
                return false;
            }
            if (ActivityLogService.ValueEquals(current, original)) return true;
            if (!ActivityLogService.ValueEquals(current, applied))
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Restore boot configuration", valueName + " changed outside Optimizer; the external value was left untouched.");
                return false;
            }

            if (!TrySetBcdConfigurationValue(valueName, original))
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Restore boot configuration", valueName + " could not be restored and verified.");
                return false;
            }

            ActivityValueSnapshot restored = CaptureBcdConfigurationValue(valueName);
            if (restored == null || !ActivityLogService.ValueEquals(restored, original))
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Verify boot configuration restoration", valueName + " does not match its original value.");
                return false;
            }

            ActivityLogService.RecordBootConfigurationValueChange(valueName, current, restored);
            if (ActivityLogService.IsRecording) ActivityLogService.MarkRestartRequired();
            return true;
        }

        internal static bool RegisterAutoStart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true))
                {
                    if (key == null) throw new InvalidOperationException("The current-user Run registry key could not be opened.");
                    string executablePath = Assembly.GetEntryAssembly() == null ? null : Assembly.GetEntryAssembly().Location;
                    if (string.IsNullOrWhiteSpace(executablePath))
                        throw new InvalidOperationException("The Optimizer executable path could not be resolved.");
                    ActivityRegistry.SetValue(key, "Optimizer", JoinCommandLineArguments(new[] { executablePath }));
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.RegisterAutoStart", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Register Optimizer at startup", ex.Message);
                return false;
            }
        }

        internal static bool UnregisterAutoStart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey("SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", true))
                {
                    if (key == null) throw new InvalidOperationException("The current-user Run registry key could not be opened.");
                    ActivityRegistry.DeleteValue(key, "Optimizer", false);
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.UnregisterAutoStart", ex.Message, ex.StackTrace);
                if (ActivityLogService.IsRecording) ActivityLogService.MarkFailure("Unregister Optimizer at startup", ex.Message);
                return false;
            }
        }

        internal static bool AllowProcessToRun(string pName)
        {
            try
            {
                using (RegistryKey ifeo = Registry.LocalMachine.OpenSubKeyWritable(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", RegistryRights.FullControl))
                {
                    if (ifeo == null) return false;

                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("Registry security descriptor", ifeo.Name + @"\Image File Execution Options",
                            "This operation changes registry key permissions. The security descriptor is not captured, so the complete tweak state cannot be verified.");
                    ifeo.GrantFullControlOnSubKey("Image File Execution Options");

                    using (RegistryKey key = ifeo.OpenSubKeyWritable("Image File Execution Options", RegistryRights.FullControl))
                    {
                        if (key == null) return false;

                        using (RegistryKey existingKey = key.OpenSubKey(pName, false))
                        {
                            if (existingKey == null) return true;

                            string debugger = existingKey.GetValue("Debugger", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                            if (!string.Equals(debugger, @"%windir%\System32\taskkill.exe", StringComparison.OrdinalIgnoreCase))
                                return string.IsNullOrEmpty(debugger);
                        }

                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkNonRestorable("Registry security descriptor", key.Name + @"\" + pName,
                                "This operation changes registry key permissions. The security descriptor is not captured, so the complete tweak state cannot be verified.");
                        key.GrantFullControlOnSubKey(pName);

                        using (RegistryKey processKey = key.OpenSubKeyWritable(pName, RegistryRights.FullControl))
                        {
                            if (processKey == null) return false;
                            ActivityRegistry.DeleteValue(processKey, "Debugger", false);
                        }

                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.AllowProcessToRun", ex.Message, ex.StackTrace);
                return false;
            }
        }

        internal static bool PreventProcessFromRunning(string pName)
        {
            try
            {
                using (RegistryKey ifeo = Registry.LocalMachine.OpenSubKeyWritable(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", RegistryRights.FullControl))
                {
                    if (ifeo == null) return false;

                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkNonRestorable("Registry security descriptor", ifeo.Name + @"\Image File Execution Options",
                            "This operation changes registry key permissions. The security descriptor is not captured, so the complete tweak state cannot be verified.");
                    ifeo.GrantFullControlOnSubKey("Image File Execution Options");

                    using (RegistryKey key = ifeo.OpenSubKeyWritable("Image File Execution Options", RegistryRights.FullControl))
                    {
                        if (key == null) return false;

                        ActivityRegistry.CreateSubKey(key, pName);
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkNonRestorable("Registry security descriptor", key.Name + @"\" + pName,
                                "This operation changes registry key permissions. The security descriptor is not captured, so the complete tweak state cannot be verified.");
                        key.GrantFullControlOnSubKey(pName);

                        using (RegistryKey processKey = key.OpenSubKeyWritable(pName, RegistryRights.FullControl))
                        {
                            if (processKey == null) return false;
                            ActivityRegistry.SetValue(processKey, "Debugger", @"%windir%\System32\taskkill.exe");
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                Logger.LogError("Utilities.PreventProcessFromRunning", ex.Message, ex.StackTrace);
                return false;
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
