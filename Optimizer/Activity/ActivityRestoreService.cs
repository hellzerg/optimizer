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
            if (original.ResourceChanges.Any(change => !change.CanRestore ||
                (change.ResourceType != ActivityResourceType.RegistryValue &&
                 change.ResourceType != ActivityResourceType.ServiceStatus &&
                 change.ResourceType != ActivityResourceType.PowerScheme)))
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
                    .Select((change, index) => new { Change = change, Index = index })
                    .OrderBy(item => GetRestoreOrder(item.Change.ResourceType))
                    .ThenByDescending(item => item.Index)
                    .Select(item => item.Change)
                    .ToList();

                foreach (ActivityResourceChange change in restoreChanges)
                {
                    if (!IsAtAppliedState(change))
                        throw new InvalidOperationException("Restoration was stopped because this resource changed after the initial preflight: " +
                            change.ResourceName + (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) + ".");

                    if (change.ResourceType == ActivityResourceType.RegistryValue)
                    {
                        if (!ActivityRegistry.RestoreValue(change.ResourceName, change.ValueName, change.PreviousState,
                            change.RegistryView, change.AppliedState))
                            throw new InvalidOperationException("Could not restore registry value " + change.ResourceName + "\\" + change.ValueName +
                                ". It may have changed during restoration or Windows denied the write.");
                    }
                    else if (change.ResourceType == ActivityResourceType.ServiceStatus)
                    {
                        RestoreService(change.ResourceName,
                            change.PreviousState == null ? null : change.PreviousState.Data,
                            change.AppliedState == null ? null : change.AppliedState.Data);
                    }
                    else if (change.ResourceType == ActivityResourceType.PowerScheme)
                    {
                        RestorePowerScheme(
                            change.PreviousState == null ? null : change.PreviousState.Data,
                            change.AppliedState == null ? null : change.AppliedState.Data);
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

            ActivityLogService.MarkRestored(original.Id, restoreScope.ActivityId);
            return new ActivityRestoreResult
            {
                Succeeded = true,
                Message = "The previous configuration was restored and verified.",
                RestoreActivityId = restoreScope.ActivityId
            };
        }

        static bool CheckForConflicts(ActivityRecord record, out string message)
        {
            message = null;
            Dictionary<string, ActivityResourceChange> latest = new Dictionary<string, ActivityResourceChange>(StringComparer.OrdinalIgnoreCase);
            foreach (ActivityResourceChange change in record.ResourceChanges)
            {
                string key = GetResourceKey(change);
                latest[key] = change;
            }

            foreach (ActivityResourceChange change in latest.Values)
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
