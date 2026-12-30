using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceProcess;

namespace Optimizer {
    /// <summary>
    /// Performs conservative restoration from a recorded snapshot. A restore is refused if any
    /// affected resource has changed since Optimizer recorded the original applied state.
    /// </summary>
    internal static class ActivityRestoreService {
        static readonly object RestoreSync = new object();

        internal static ActivityRestoreResult TryRestore(string activityId)
        {
            lock (RestoreSync) return TryRestoreCore(activityId);
        }

        static ActivityRestoreResult TryRestoreCore(string activityId)
        {
            ActivityRecord original = ActivityLogService.GetRecord(activityId);
            if (original == null)
                return Failure("The selected activity could not be found.");
            if (original.IsRestored)
                return Failure("This activity has already been restored.");
            if (!original.CanRestore || original.ResourceChanges == null || original.ResourceChanges.Count == 0)
                return Failure("This activity does not contain a complete, supported restoration snapshot.");
            if (original.ResourceChanges.Any(candidateChange => !candidateChange.IsSkipped && (!candidateChange.CanRestore ||
                (candidateChange.ResourceType != ActivityResourceType.RegistryValue &&
                 candidateChange.ResourceType != ActivityResourceType.ServiceStatus &&
                 candidateChange.ResourceType != ActivityResourceType.ScheduledTask &&
                 candidateChange.ResourceType != ActivityResourceType.PowerScheme))))
                return Failure("At least one affected resource cannot be restored safely. No changes were made.");

            string conflict;
            if (!CheckForConflicts(original, out conflict))
                return new ActivityRestoreResult { Succeeded = false, IsConflict = true, Message = conflict };

            ActivityLogScope restoreScope = ActivityLogService.BeginRestore(original);
            if (restoreScope == null)
                return Failure("The restore operation could not be initialized.");

            Exception failure = null;
            try
            {
                if (original.RestartRequired) ActivityLogService.MarkRestartRequired();

                // Restore registry configuration before runtime service state. Many tweaks first
                // disable a service through its Start value and then stop it; reversing that order
                // would attempt to start a still-disabled service. Preserve reverse order within
                // each resource type so repeated writes to the same value unwind correctly.
                List<ActivityResourceChange> restoreChanges = original.ResourceChanges
                    .Select((candidateChange, index) => new { Change = candidateChange, Index = index })
                    .OrderBy(item => GetRestoreOrder(item.Change.ResourceType))
                    .ThenByDescending(item => item.Index)
                    .Select(item => item.Change)
                    .ToList();

                foreach (ActivityResourceChange restoreChange in restoreChanges)
                {
                    if (restoreChange.IsSkipped) continue;

                    if (restoreChange.ResourceType == ActivityResourceType.ServiceStatus)
                    {
                        bool serviceInstalled;
                        string serviceInspectionError;
                        if (!ActivityLogService.TryIsServiceInstalled(restoreChange.ResourceName, out serviceInstalled, out serviceInspectionError))
                            throw new InvalidOperationException("Could not verify whether service " + restoreChange.ResourceName + " is installed: " + serviceInspectionError);
                        if (!serviceInstalled)
                        {
                            ActivityLogService.RecordSkippedResource("Manual restoration", ActivityResourceType.ServiceStatus,
                                restoreChange.ResourceName, "Service was not found; restoration was skipped. No change was required.");
                            continue;
                        }
                    }
                    else if (restoreChange.ResourceType == ActivityResourceType.ScheduledTask)
                    {
                        bool taskExists;
                        bool taskEnabled;
                        string taskInspectionError;
                        if (!Utilities.TryGetScheduledTaskEnabled(restoreChange.ResourceName, out taskExists, out taskEnabled, out taskInspectionError))
                            throw new InvalidOperationException("Could not verify whether scheduled task " + restoreChange.ResourceName + " exists: " + taskInspectionError);
                        if (!taskExists)
                        {
                            ActivityLogService.RecordSkippedResource("Manual restoration", ActivityResourceType.ScheduledTask,
                                restoreChange.ResourceName, "Scheduled task was not found; restoration was skipped. No change was required.");
                            continue;
                        }
                    }

                    if (restoreChange.ResourceType == ActivityResourceType.RegistryValue && TrySkipMissingServiceRegistryResource(restoreChange))
                        continue;

                    if (!IsAtAppliedState(restoreChange))
                    {
                        // A service or task can be uninstalled after preflight. Confirm absence
                        // independently; do not mistake an inspection error for an absent resource.
                        if (restoreChange.ResourceType == ActivityResourceType.ServiceStatus)
                        {
                            bool installed;
                            string inspectionError;
                            if (!ActivityLogService.TryIsServiceInstalled(restoreChange.ResourceName, out installed, out inspectionError))
                                throw new InvalidOperationException("Could not verify whether service " + restoreChange.ResourceName + " is installed: " + inspectionError);
                            if (!installed)
                            {
                                ActivityLogService.RecordSkippedResource("Manual restoration", ActivityResourceType.ServiceStatus,
                                    restoreChange.ResourceName, "Service was not found before restoration; skipped. No change was required.");
                                continue;
                            }
                        }
                        else if (restoreChange.ResourceType == ActivityResourceType.ScheduledTask)
                        {
                            bool exists;
                            bool enabled;
                            string inspectionError;
                            if (!Utilities.TryGetScheduledTaskEnabled(restoreChange.ResourceName, out exists, out enabled, out inspectionError))
                                throw new InvalidOperationException("Could not inspect scheduled task " + restoreChange.ResourceName + ": " + inspectionError);
                            if (!exists)
                            {
                                ActivityLogService.RecordSkippedResource("Manual restoration", ActivityResourceType.ScheduledTask,
                                    restoreChange.ResourceName, "Scheduled task was not found before restoration; skipped. No change was required.");
                                continue;
                            }
                        }

                        throw new InvalidOperationException("Restoration was stopped because this resource changed after the initial preflight: " +
                            restoreChange.ResourceName + (string.IsNullOrEmpty(restoreChange.ValueName) ? string.Empty : "\\" + restoreChange.ValueName) + ".");
                    }

                    if (restoreChange.ResourceType == ActivityResourceType.RegistryValue)
                    {
                        if (!ActivityRegistry.RestoreValue(restoreChange.ResourceName, restoreChange.ValueName, restoreChange.PreviousState,
                            restoreChange.RegistryView, restoreChange.AppliedState))
                            throw new InvalidOperationException("Could not restore registry value " + restoreChange.ResourceName + "\\" + restoreChange.ValueName +
                                ". It may have changed during restoration or Windows denied the write.");
                    }
                    else if (restoreChange.ResourceType == ActivityResourceType.ServiceStatus)
                    {
                        RestoreService(restoreChange.ResourceName,
                            restoreChange.PreviousState == null ? null : restoreChange.PreviousState.Data,
                            restoreChange.AppliedState == null ? null : restoreChange.AppliedState.Data);
                    }
                    else if (restoreChange.ResourceType == ActivityResourceType.ScheduledTask)
                    {
                        RestoreScheduledTask(restoreChange);
                    }
                    else if (restoreChange.ResourceType == ActivityResourceType.PowerScheme)
                    {
                        RestorePowerScheme(
                            restoreChange.PreviousState == null ? null : restoreChange.PreviousState.Data,
                            restoreChange.AppliedState == null ? null : restoreChange.AppliedState.Data);
                    }
                }
            }
            catch (Exception ex)
            {
                failure = ex;
                ActivityLogService.MarkFailure("Manual restoration", ex.Message);
            }
            finally
            {
                restoreScope.Complete(failure);
            }

            if (failure != null)
            {
                return new ActivityRestoreResult
                {
                    Succeeded = false,
                    Message = "Restoration did not complete. Some resources may already have been restored. Review the new activity entry before retrying.",
                    RestoreActivityId = restoreScope.ActivityId
                };
            }

            ActivityRecord restoreRecord = ActivityLogService.GetRecord(restoreScope.ActivityId);
            bool skippedResources = restoreRecord != null && restoreRecord.ResourceChanges != null &&
                restoreRecord.ResourceChanges.Any(restoredChange => restoredChange != null && restoredChange.IsSkipped);

            ActivityLogService.MarkRestored(original.Id, restoreScope.ActivityId);
            return new ActivityRestoreResult
            {
                Succeeded = true,
                Message = skippedResources
                    ? "The available resources were restored and verified; missing services or tasks were skipped."
                    : "The previous configuration was restored and verified.",
                RestoreActivityId = restoreScope.ActivityId
            };
        }

        static bool CheckForConflicts(ActivityRecord record, out string message)
        {
            message = null;
            Dictionary<string, ActivityResourceChange> latest = new Dictionary<string, ActivityResourceChange>(StringComparer.OrdinalIgnoreCase);
            foreach (ActivityResourceChange change in record.ResourceChanges)
            {
                if (change == null || change.IsSkipped) continue;
                string key = GetResourceKey(change);
                latest[key] = change;
            }

            foreach (ActivityResourceChange change in latest.Values)
            {
                ActivityValueSnapshot current;
                if (change.ResourceType == ActivityResourceType.RegistryValue)
                {
                    current = ActivityRegistry.CaptureValue(change.ResourceName, change.ValueName, change.RegistryView);
                    string serviceName;
                    if (current != null &&
                        ActivityLogService.TryGetServiceNameFromRegistryPath(change.ResourceName, out serviceName))
                    {
                        bool installed;
                        string inspectionError;
                        if (!ActivityLogService.TryIsServiceOrDriverInstalled(serviceName, out installed, out inspectionError))
                        {
                            message = "Restoration was blocked because service or driver " + serviceName +
                                " could not be checked in the Service Control Manager: " + inspectionError;
                            return false;
                        }
                        if (!installed) continue;
                    }
                }
                else if (change.ResourceType == ActivityResourceType.ServiceStatus)
                {
                    bool installed;
                    string inspectionError;
                    if (!ActivityLogService.TryIsServiceInstalled(change.ResourceName, out installed, out inspectionError))
                    {
                        message = "Restoration was blocked because the service installation state could not be verified: " +
                            change.ResourceName + ". " + inspectionError;
                        return false;
                    }
                    if (!installed) continue;

                    string serviceState = ReadServiceState(change.ResourceName);
                    current = serviceState == null ? null : new ActivityValueSnapshot
                    {
                        KeyExists = true,
                        Exists = true,
                        Kind = "ServiceStatus",
                        Data = serviceState
                    };
                }
                else if (change.ResourceType == ActivityResourceType.ScheduledTask)
                {
                    bool exists;
                    bool enabled;
                    string inspectionError;
                    if (!Utilities.TryGetScheduledTaskEnabled(change.ResourceName, out exists, out enabled, out inspectionError))
                    {
                        message = "Restoration was blocked because the scheduled task state could not be verified: " +
                            change.ResourceName + ". " + inspectionError;
                        return false;
                    }
                    if (!exists) continue;
                    current = CreateScheduledTaskSnapshot(enabled);
                }
                else if (change.ResourceType == ActivityResourceType.PowerScheme)
                {
                    string activeGuid;
                    string activeFailure;
                    current = PowerPlanHelper.TryGetActiveSchemeGuid(out activeGuid, out activeFailure)
                        ? new ActivityValueSnapshot
                        {
                            KeyExists = true,
                            Exists = true,
                            Kind = "PowerScheme",
                            Data = activeGuid
                        }
                        : null;

                    string previousGuid = change.PreviousState == null ? null : change.PreviousState.Data;
                    if (!PowerPlanHelper.SchemeExists(previousGuid))
                    {
                        message = "Restoration was blocked because the original power plan is no longer available. No resources were modified.";
                        return false;
                    }
                }
                else
                {
                    current = null;
                }

                if (current == null || !ActivityLogService.ValueEquals(current, change.AppliedState))
                {
                    message = "Restoration was blocked because this resource has changed since Optimizer applied it: " +
                        change.ResourceName + (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) +
                        ". No resources were modified.";
                    return false;
                }
            }

            return true;
        }


        static bool IsAtAppliedState(ActivityResourceChange change)
        {
            ActivityValueSnapshot current;
            if (change.ResourceType == ActivityResourceType.RegistryValue)
            {
                current = ActivityRegistry.CaptureValue(change.ResourceName, change.ValueName, change.RegistryView);
            }
            else if (change.ResourceType == ActivityResourceType.ServiceStatus)
            {
                string serviceState = ReadServiceState(change.ResourceName);
                current = serviceState == null ? null : new ActivityValueSnapshot
                {
                    KeyExists = true,
                    Exists = true,
                    Kind = "ServiceStatus",
                    Data = serviceState
                };
            }
            else if (change.ResourceType == ActivityResourceType.ScheduledTask)
            {
                bool exists;
                bool enabled;
                string error;
                current = Utilities.TryGetScheduledTaskEnabled(change.ResourceName, out exists, out enabled, out error) && exists
                    ? CreateScheduledTaskSnapshot(enabled)
                    : null;
            }
            else if (change.ResourceType == ActivityResourceType.PowerScheme)
            {
                string activeGuid;
                string activeFailure;
                current = PowerPlanHelper.TryGetActiveSchemeGuid(out activeGuid, out activeFailure)
                    ? new ActivityValueSnapshot
                    {
                        KeyExists = true,
                        Exists = true,
                        Kind = "PowerScheme",
                        Data = activeGuid
                    }
                    : null;
            }
            else
            {
                return false;
            }

            return current != null && ActivityLogService.ValueEquals(current, change.AppliedState);
        }

        static bool TrySkipMissingServiceRegistryResource(ActivityResourceChange change)
        {
            if (change == null || change.ResourceType != ActivityResourceType.RegistryValue) return false;

            string serviceName;
            if (!ActivityLogService.TryGetServiceNameFromRegistryPath(change.ResourceName, out serviceName)) return false;

            bool installed;
            string error;
            if (!ActivityLogService.TryIsServiceOrDriverInstalled(serviceName, out installed, out error))
                throw new InvalidOperationException("Could not verify whether service or driver " + serviceName +
                    " is installed before restoring its registry settings: " + error);
            if (!installed)
            {
                ActivityLogService.RecordSkippedResource("Manual restoration", ActivityResourceType.ServiceStatus,
                    serviceName, "Service was not found; its registry settings were skipped. No change was required.");
                return true;
            }

            // An installed service or driver with a missing registry key is not equivalent to an
            // absent component. Leave that case to the normal conflict check, not key recreation.
            return false;
        }

        static void RestoreScheduledTask(ActivityResourceChange change)
        {
            bool targetEnabled;
            if (!TryParseScheduledTaskEnabled(change.PreviousState, out targetEnabled))
                throw new InvalidOperationException("The original enabled state could not be decoded for scheduled task " + change.ResourceName + ".");

            bool currentExists;
            bool currentEnabled;
            string error;
            if (!Utilities.TryGetScheduledTaskEnabled(change.ResourceName, out currentExists, out currentEnabled, out error))
                throw new InvalidOperationException("Could not inspect scheduled task " + change.ResourceName + " before restoration: " + error);
            if (!currentExists)
            {
                ActivityLogService.RecordSkippedResource("Manual restoration", ActivityResourceType.ScheduledTask,
                    change.ResourceName, "Scheduled task was not found; restoration was skipped. No change was required.");
                return;
            }

            bool expectedEnabled;
            if (!TryParseScheduledTaskEnabled(change.AppliedState, out expectedEnabled))
                throw new InvalidOperationException("The recorded applied state is invalid for scheduled task " + change.ResourceName + ".");
            if (currentEnabled != expectedEnabled)
                throw new InvalidOperationException("The scheduled task's enabled state changed before restoration: " + change.ResourceName + ".");

            // Read back even if Task Scheduler reports a setter exception; COM calls may fail after
            // the state has already changed. The observed final state, not the setter return alone,
            // determines whether restoration succeeded.
            string setError;
            Utilities.TrySetScheduledTaskEnabled(change.ResourceName, targetEnabled, out setError);

            bool restoredExists;
            bool restoredEnabled;
            string verifyError;
            if (!Utilities.TryGetScheduledTaskEnabled(change.ResourceName, out restoredExists, out restoredEnabled, out verifyError))
                throw new InvalidOperationException("Could not verify scheduled task restoration for " + change.ResourceName + ": " + verifyError);
            if (!restoredExists)
            {
                ActivityLogService.RecordSkippedResource("Manual restoration", ActivityResourceType.ScheduledTask,
                    change.ResourceName, "Scheduled task was removed during restoration; no task definition was recreated.");
                return;
            }
            if (restoredEnabled != targetEnabled)
                throw new InvalidOperationException("The scheduled task did not reach its original enabled state: " +
                    change.ResourceName + (string.IsNullOrWhiteSpace(setError) ? string.Empty : ". " + setError));

            ActivityLogService.RecordScheduledTaskChange(change.ResourceName, currentEnabled, restoredEnabled);
        }

        static bool TryParseScheduledTaskEnabled(ActivityValueSnapshot snapshot, out bool enabled)
        {
            enabled = false;
            if (snapshot == null || !snapshot.Exists ||
                !string.Equals(snapshot.Kind, "ScheduledTask", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(snapshot.Data)) return false;

            const string prefix = "Enabled=";
            return snapshot.Data.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                bool.TryParse(snapshot.Data.Substring(prefix.Length), out enabled);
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

        static int GetRestoreOrder(string resourceType)
        {
            if (resourceType == ActivityResourceType.RegistryValue) return 0;
            if (resourceType == ActivityResourceType.ServiceStatus) return 1;
            return 2;
        }

        static void RestorePowerScheme(string requestedGuid, string expectedCurrentGuid)
        {
            Guid requested;
            Guid expected;
            if (!Guid.TryParse(requestedGuid, out requested) || !Guid.TryParse(expectedCurrentGuid, out expected))
                throw new InvalidOperationException("The original power scheme identifier is invalid.");

            string currentGuid;
            string failure;
            if (!PowerPlanHelper.TryGetActiveSchemeGuid(out currentGuid, out failure) ||
                !string.Equals(currentGuid, expected.ToString("D"), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The active power plan changed before restoration. " + (failure ?? string.Empty));

            if (!PowerPlanHelper.SchemeExists(requested.ToString("D")))
                throw new InvalidOperationException("The original power plan is no longer available: " + requested.ToString("D"));

            bool commandSucceeded = PowerPlanHelper.TrySetActiveScheme(requested.ToString("D"), out failure);

            // Confirm the actual state even if powercfg exits unsuccessfully: the activation may
            // have completed before an error or timeout was reported by the process.
            string appliedGuid;
            string verificationFailure;
            if (!PowerPlanHelper.TryGetActiveSchemeGuid(out appliedGuid, out verificationFailure))
            {
                ActivityLogService.MarkNonRestorable(
                    "Power plan restoration", requested.ToString("D"),
                    "The restore command completed without a verifiable active scheme.");
                throw new InvalidOperationException("Could not verify restoration of the previous power plan. " +
                    (string.IsNullOrWhiteSpace(failure) ? verificationFailure : failure + Environment.NewLine + verificationFailure));
            }

            if (!string.Equals(appliedGuid, requested.ToString("D"), StringComparison.OrdinalIgnoreCase))
            {
                if (!commandSucceeded && string.Equals(appliedGuid, expected.ToString("D"), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Could not restore the previous power plan. " + (failure ?? string.Empty));

                ActivityLogService.MarkNonRestorable(
                    "Power plan restoration", appliedGuid,
                    "The resulting active scheme did not match the requested restored plan.");
                throw new InvalidOperationException("Windows did not restore the previous power plan. " +
                    (string.IsNullOrWhiteSpace(failure) ? verificationFailure : failure));
            }

            // A non-zero exit can still be an effective state change. Preserve the actual result
            // in Activity History rather than reporting a false restoration failure.
            ActivityLogService.RecordPowerPlanChange(
                expected.ToString("D"), requested.ToString("D"), "Previously active power plan", "Restored power plan");
        }

        static string GetResourceKey(ActivityResourceChange change)
        {
            return change.ResourceType + "|" + (change.RegistryView ?? RegistryView.Default.ToString()) + "|" + change.ResourceName + "|" + (change.ValueName ?? string.Empty);
        }

        static string ReadServiceState(string serviceName)
        {
            try
            {
                using (ServiceController controller = new ServiceController(serviceName))
                {
                    controller.Refresh();
                    return controller.Status.ToString();
                }
            }
            catch { return null; }
        }

        static void RestoreService(string serviceName, string requestedState, string expectedCurrentState)
        {
            ServiceControllerStatus target;
            if (!Enum.TryParse(requestedState, true, out target) ||
                (target != ServiceControllerStatus.Running && target != ServiceControllerStatus.Stopped && target != ServiceControllerStatus.Paused))
                throw new InvalidOperationException("The original service state is not a stable restorable state: " + serviceName);

            string previous;
            using (ServiceController controller = new ServiceController(serviceName))
            {
                controller.Refresh();
                previous = controller.Status.ToString();
                if (!string.Equals(previous, expectedCurrentState, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The service changed after preflight. Restoration was stopped: " + serviceName);

                if (target == ServiceControllerStatus.Stopped)
                {
                    if (controller.Status != ServiceControllerStatus.Stopped)
                    {
                        if (!controller.CanStop)
                            throw new InvalidOperationException("The service cannot be stopped: " + serviceName);
                        controller.Stop();
                        controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
                    }
                }
                else if (target == ServiceControllerStatus.Running)
                {
                    if (controller.Status == ServiceControllerStatus.Stopped)
                    {
                        controller.Start();
                        controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                    }
                    else if (controller.Status == ServiceControllerStatus.Paused)
                    {
                        if (!controller.CanPauseAndContinue)
                            throw new InvalidOperationException("The service cannot be resumed: " + serviceName);
                        controller.Continue();
                        controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                    }
                }
                else
                {
                    if (controller.Status == ServiceControllerStatus.Stopped)
                    {
                        controller.Start();
                        controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                        controller.Refresh();
                    }
                    if (controller.Status == ServiceControllerStatus.Running)
                    {
                        if (!controller.CanPauseAndContinue)
                            throw new InvalidOperationException("The service cannot be paused: " + serviceName);
                        controller.Pause();
                        controller.WaitForStatus(ServiceControllerStatus.Paused, TimeSpan.FromSeconds(20));
                    }
                }

                controller.Refresh();
                if (controller.Status != target)
                    throw new InvalidOperationException("The service did not reach its original state: " + serviceName);
            }

            string applied = ReadServiceState(serviceName);
            ActivityLogService.RecordServiceChange(serviceName, previous, applied);
        }

        static ActivityRestoreResult Failure(string message)
        {
            return new ActivityRestoreResult { Succeeded = false, Message = message };
        }
    }
}
