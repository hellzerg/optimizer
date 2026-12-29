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
            if (original.ResourceChanges.Any(change => change == null || !change.CanRestore ||
                change.PreviousState == null || change.AppliedState == null ||
                (change.ResourceType != ActivityResourceType.RegistryValue &&
                 change.ResourceType != ActivityResourceType.ServiceStatus &&
                 change.ResourceType != ActivityResourceType.ScheduledTask &&
                 change.ResourceType != ActivityResourceType.BootConfigurationValue &&
                 change.ResourceType != ActivityResourceType.PowerScheme)))
                return Failure("At least one affected resource cannot be restored safely. No changes were made.");

            Dictionary<string, List<ActivityValueSnapshot>> knownResourceStates = BuildKnownResourceStates(original);
            string conflict;
            if (!CheckForConflicts(original, knownResourceStates, out conflict))
                return new ActivityRestoreResult { Succeeded = false, IsConflict = true, Message = conflict };

            ActivityLogScope restoreScope = ActivityLogService.BeginRestore(original);
            if (restoreScope == null)
                return Failure("The restore operation could not be initialized.");

            Exception failure = null;
            try
            {
                if (original.RestartRequired) ActivityLogService.MarkRestartRequired();

                // Restore each resource directly to its first captured state. Replaying all
                // intermediate writes is unnecessary and makes recovery harder after a partial
                // restore. The order between resource types still preserves configuration before
                // runtime service state.
                List<ActivityResourceChange> restoreResources = original.ResourceChanges
                    .Select((change, index) => new { Change = change, Index = index })
                    .GroupBy(item => GetResourceKey(item.Change), StringComparer.OrdinalIgnoreCase)
                    .Select(group => new
                    {
                        Change = group.OrderBy(item => item.Index).First().Change,
                        LastIndex = group.Max(item => item.Index)
                    })
                    .OrderBy(item => GetRestoreOrder(item.Change.ResourceType))
                    .ThenByDescending(item => item.LastIndex)
                    .Select(item => item.Change)
                    .ToList();

                foreach (ActivityResourceChange change in restoreResources)
                {
                    ActivityValueSnapshot current = CaptureResourceState(change);
                    if (current == null)
                        throw new InvalidOperationException("The current resource state could not be inspected: " +
                            change.ResourceName + (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) + ".");

                    // This resource may already have reached its original state in a previous
                    // partial restore. Verify it and leave it untouched.
                    if (ActivityLogService.ValueEquals(current, change.PreviousState)) continue;

                    if (change.ResourceType == ActivityResourceType.ServiceStatus && !IsStableServiceState(current.Data))
                        throw new InvalidOperationException("The service is still transitioning. Retry restoration after it reaches a stable state: " + change.ResourceName);

                    if (!IsKnownResourceState(change, current, knownResourceStates))
                        throw new InvalidOperationException("Restoration was stopped because this resource changed after the initial preflight: " +
                            change.ResourceName + (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) + ".");

                    if (change.ResourceType == ActivityResourceType.RegistryValue)
                    {
                        if (!ActivityRegistry.RestoreValue(change.ResourceName, change.ValueName, change.PreviousState,
                            change.RegistryView, current))
                            throw new InvalidOperationException("Could not restore registry value " + change.ResourceName + "\\" + change.ValueName +
                                ". It may have changed during restoration or Windows denied the write.");
                    }
                    else if (change.ResourceType == ActivityResourceType.ServiceStatus)
                    {
                        RestoreService(change.ResourceName, change.PreviousState.Data, current.Data);
                    }
                    else if (change.ResourceType == ActivityResourceType.ScheduledTask)
                    {
                        RestoreScheduledTask(change.ResourceName, change.PreviousState, current);
                    }
                    else if (change.ResourceType == ActivityResourceType.BootConfigurationValue)
                    {
                        RestoreBootConfigurationValue(change.ValueName, change.PreviousState, current);
                    }
                    else if (change.ResourceType == ActivityResourceType.PowerScheme)
                    {
                        RestorePowerScheme(change.PreviousState.Data, current.Data);
                    }
                }

                // Verify all original states again after the full restore. A resource changed by
                // another process during a later step must not be reported as successfully restored.
                foreach (ActivityResourceChange change in restoreResources)
                {
                    ActivityValueSnapshot current = CaptureResourceState(change);
                    if (current == null || !ActivityLogService.ValueEquals(current, change.PreviousState))
                        throw new InvalidOperationException("The restored state could not be verified for " +
                            change.ResourceName + (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) + ".");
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

        static Dictionary<string, List<ActivityValueSnapshot>> BuildKnownResourceStates(ActivityRecord original)
        {
            Dictionary<string, List<ActivityValueSnapshot>> states =
                new Dictionary<string, List<ActivityValueSnapshot>>(StringComparer.OrdinalIgnoreCase);

            foreach (ActivityResourceChange change in original.ResourceChanges)
            {
                if (change == null) continue;
                string key = GetResourceKey(change);
                AddKnownResourceState(states, key, change.PreviousState);
                AddKnownResourceState(states, key, change.AppliedState);
            }

            // A failed manual restore can leave a stable intermediate state (for example, a
            // service resumed successfully before pausing timed out). Only accept states recorded
            // by a failed restore attempt linked to this exact original activity; arbitrary external
            // states remain conflicts.
            foreach (ActivityRecord restoreAttempt in ActivityLogService.GetRecords())
            {
                if (restoreAttempt == null || !restoreAttempt.CompletedAtUtc.HasValue ||
                    !string.Equals(restoreAttempt.RestoreOfActivityId, original.Id, StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(restoreAttempt.FailureSummary))
                    continue;

                foreach (ActivityResourceChange change in restoreAttempt.ResourceChanges ?? new List<ActivityResourceChange>())
                {
                    if (change == null) continue;
                    string key = GetResourceKey(change);
                    AddKnownResourceState(states, key, change.PreviousState);
                    AddKnownResourceState(states, key, change.AppliedState);
                }
            }

            return states;
        }

        static void AddKnownResourceState(Dictionary<string, List<ActivityValueSnapshot>> states,
            string resourceKey, ActivityValueSnapshot snapshot)
        {
            if (snapshot == null) return;

            List<ActivityValueSnapshot> snapshots;
            if (!states.TryGetValue(resourceKey, out snapshots))
            {
                snapshots = new List<ActivityValueSnapshot>();
                states.Add(resourceKey, snapshots);
            }

            if (!snapshots.Any(existing => ActivityLogService.ValueEquals(existing, snapshot)))
                snapshots.Add(snapshot);
        }

        static bool CheckForConflicts(ActivityRecord record,
            Dictionary<string, List<ActivityValueSnapshot>> knownResourceStates, out string message)
        {
            message = null;
            Dictionary<string, ActivityResourceChange> latest = new Dictionary<string, ActivityResourceChange>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<ActivityResourceChange>> changesByResource =
                new Dictionary<string, List<ActivityResourceChange>>(StringComparer.OrdinalIgnoreCase);

            foreach (ActivityResourceChange change in record.ResourceChanges)
            {
                string key = GetResourceKey(change);
                latest[key] = change;

                List<ActivityResourceChange> resourceChanges;
                if (!changesByResource.TryGetValue(key, out resourceChanges))
                {
                    resourceChanges = new List<ActivityResourceChange>();
                    changesByResource.Add(key, resourceChanges);
                }
                resourceChanges.Add(change);
            }

            foreach (KeyValuePair<string, ActivityResourceChange> entry in latest)
            {
                ActivityResourceChange change = entry.Value;
                ActivityValueSnapshot current = CaptureResourceState(change);
                if (current == null)
                {
                    message = "Restoration was blocked because this resource could not be inspected: " +
                        change.ResourceName + (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) +
                        ". No resources were modified.";
                    return false;
                }

                List<ActivityResourceChange> resourceChanges = changesByResource[entry.Key];
                if (change.ResourceType == ActivityResourceType.PowerScheme &&
                    (resourceChanges[0].PreviousState == null ||
                     !PowerPlanHelper.SchemeExists(resourceChanges[0].PreviousState.Data)))
                {
                    message = "Restoration was blocked because the original power plan is no longer available. No resources were modified.";
                    return false;
                }

                if (!IsKnownResourceState(change, current, knownResourceStates))
                {
                    message = "Restoration was blocked because this resource has changed since Optimizer applied it: " +
                        change.ResourceName + (string.IsNullOrEmpty(change.ValueName) ? string.Empty : "\\" + change.ValueName) +
                        ". No resources were modified.";
                    return false;
                }
            }

            return true;
        }

        static bool IsKnownResourceState(ActivityResourceChange change, ActivityValueSnapshot current,
            Dictionary<string, List<ActivityValueSnapshot>> knownResourceStates)
        {
            if (change == null || current == null) return false;

            List<ActivityValueSnapshot> states;
            return knownResourceStates.TryGetValue(GetResourceKey(change), out states) &&
                states.Any(state => ActivityLogService.ValueEquals(current, state));
        }

        static ActivityValueSnapshot CaptureResourceState(ActivityResourceChange change)
        {
            if (change == null) return null;

            if (change.ResourceType == ActivityResourceType.RegistryValue)
                return ActivityRegistry.CaptureValue(change.ResourceName, change.ValueName, change.RegistryView);

            if (change.ResourceType == ActivityResourceType.ServiceStatus)
            {
                string serviceState = ReadServiceState(change.ResourceName);
                return serviceState == null ? null : new ActivityValueSnapshot
                {
                    KeyExists = true,
                    Exists = true,
                    Kind = ActivityResourceType.ServiceStatus,
                    Data = serviceState
                };
            }

            if (change.ResourceType == ActivityResourceType.ScheduledTask)
                return CaptureScheduledTaskState(change.ResourceName);

            if (change.ResourceType == ActivityResourceType.BootConfigurationValue)
                return Utilities.CaptureBcdConfigurationValue(change.ValueName);

            if (change.ResourceType == ActivityResourceType.PowerScheme)
            {
                string activeGuid;
                string activeFailure;
                return PowerPlanHelper.TryGetActiveSchemeGuid(out activeGuid, out activeFailure)
                    ? new ActivityValueSnapshot
                    {
                        KeyExists = true,
                        Exists = true,
                        Kind = ActivityResourceType.PowerScheme,
                        Data = activeGuid
                    }
                    : null;
            }

            return null;
        }

        static bool IsStableServiceState(string state)
        {
            return string.Equals(state, ServiceControllerStatus.Running.ToString(), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, ServiceControllerStatus.Stopped.ToString(), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(state, ServiceControllerStatus.Paused.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        static int GetRestoreOrder(string resourceType)
        {
            if (resourceType == ActivityResourceType.RegistryValue) return 0;
            if (resourceType == ActivityResourceType.BootConfigurationValue) return 1;
            if (resourceType == ActivityResourceType.ScheduledTask) return 2;
            if (resourceType == ActivityResourceType.ServiceStatus) return 3;
            return 4;
        }

        static ActivityValueSnapshot CaptureScheduledTaskState(string taskPath)
        {
            bool exists;
            bool enabled;
            string error;
            bool inspected = Utilities.TryGetScheduledTaskEnabled(taskPath, out exists, out enabled, out error);
            if (!inspected || !exists)
            {
                if (!inspected && !string.IsNullOrWhiteSpace(error))
                    Logger.LogWarning("ActivityRestoreService.CaptureScheduledTaskState", taskPath + ": " + error);
                return null;
            }

            return new ActivityValueSnapshot
            {
                KeyExists = true,
                Exists = true,
                Kind = ActivityResourceType.ScheduledTask,
                Data = "Enabled=" + enabled.ToString()
            };
        }

        static bool TryParseScheduledTaskEnabled(ActivityValueSnapshot snapshot, out bool enabled)
        {
            enabled = false;
            if (snapshot == null || !snapshot.Exists ||
                !string.Equals(snapshot.Kind, ActivityResourceType.ScheduledTask, StringComparison.OrdinalIgnoreCase))
                return false;

            const string prefix = "Enabled=";
            return !string.IsNullOrEmpty(snapshot.Data) &&
                snapshot.Data.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                bool.TryParse(snapshot.Data.Substring(prefix.Length), out enabled);
        }

        static void RestoreScheduledTask(string taskPath, ActivityValueSnapshot requestedState, ActivityValueSnapshot expectedCurrentState)
        {
            bool requestedEnabled;
            if (!TryParseScheduledTaskEnabled(requestedState, out requestedEnabled))
                throw new InvalidOperationException("The original scheduled task state is invalid: " + taskPath);

            ActivityValueSnapshot current = CaptureScheduledTaskState(taskPath);
            if (current == null || !ActivityLogService.ValueEquals(current, expectedCurrentState))
                throw new InvalidOperationException("The scheduled task changed or could not be inspected before restoration: " + taskPath);

            bool currentEnabled;
            if (!TryParseScheduledTaskEnabled(current, out currentEnabled))
                throw new InvalidOperationException("The current scheduled task state is invalid: " + taskPath);

            string error = null;
            bool setSucceeded = false;
            Exception setException = null;
            ActivityValueSnapshot observed = null;
            try
            {
                setSucceeded = Utilities.TrySetScheduledTaskEnabled(taskPath, requestedEnabled, out error);
            }
            catch (Exception ex)
            {
                setException = ex;
            }
            finally
            {
                observed = CaptureScheduledTaskState(taskPath);
                if (observed != null)
                {
                    bool observedEnabled;
                    if (TryParseScheduledTaskEnabled(observed, out observedEnabled))
                        ActivityLogService.RecordScheduledTaskChange(taskPath, currentEnabled, observedEnabled);
                }
                else
                {
                    ActivityLogService.MarkNonRestorable("Scheduled task restoration", taskPath,
                        "The resulting task enabled state could not be observed after the restore attempt.");
                }
            }

            if (observed == null || !ActivityLogService.ValueEquals(observed, requestedState))
            {
                string details = setException != null ? setException.Message :
                    (string.IsNullOrWhiteSpace(error)
                        ? (setSucceeded ? "Windows did not retain the requested original task state." :
                            "Task Scheduler reported failure and the original task state was not observed.")
                        : error);
                throw new InvalidOperationException("Could not restore scheduled task " + taskPath + ". " + details, setException);
            }
        }

        static void RestoreBootConfigurationValue(string valueName, ActivityValueSnapshot requestedState, ActivityValueSnapshot expectedCurrentState)
        {
            if (string.IsNullOrWhiteSpace(valueName) || requestedState == null ||
                !string.Equals(requestedState.Kind, ActivityResourceType.BootConfigurationValue, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The original BCD value snapshot is invalid: " + (valueName ?? string.Empty));

            ActivityValueSnapshot current = Utilities.CaptureBcdConfigurationValue(valueName);
            if (current == null || !ActivityLogService.ValueEquals(current, expectedCurrentState))
                throw new InvalidOperationException("The BCD value changed or could not be inspected before restoration: " + valueName);

            bool setSucceeded = false;
            ActivityValueSnapshot observed = null;
            Exception setException = null;
            try
            {
                setSucceeded = Utilities.TrySetBcdConfigurationValue(valueName, requestedState);
            }
            catch (Exception ex)
            {
                setException = ex;
            }
            finally
            {
                observed = Utilities.CaptureBcdConfigurationValue(valueName);
                ActivityLogService.RecordBootConfigurationValueChange(valueName, current, observed);
                if (observed == null || !ActivityLogService.ValueEquals(observed, current))
                    ActivityLogService.MarkRestartRequired();
            }

            if (observed == null || !ActivityLogService.ValueEquals(observed, requestedState))
            {
                if (observed == null)
                    ActivityLogService.MarkNonRestorable("BCD value restoration", valueName,
                        "The resulting boot configuration value could not be observed after the restore attempt.");

                string details = setException != null ? setException.Message :
                    (setSucceeded ? "The requested BCD state no longer matched the post-attempt readback." :
                        "The requested original BCD value was not observed after the update.");
                throw new InvalidOperationException("Could not restore BCD value " + valueName + ". " + details);
            }

            ActivityLogService.MarkRestartRequired();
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

            bool commandSucceeded = false;
            Exception commandException = null;
            try
            {
                commandSucceeded = PowerPlanHelper.TrySetActiveScheme(requested.ToString("D"), out failure);
            }
            catch (Exception ex)
            {
                commandException = ex;
                failure = ex.Message;
            }

            // Confirm the actual state even if powercfg exits unsuccessfully or throws: activation
            // may have completed before the process reported a failure.
            string appliedGuid = null;
            string verificationFailure = null;
            Exception verificationException = null;
            bool activeSchemeVerified = false;
            try
            {
                activeSchemeVerified = PowerPlanHelper.TryGetActiveSchemeGuid(out appliedGuid, out verificationFailure);
            }
            catch (Exception ex)
            {
                verificationException = ex;
                verificationFailure = ex.Message;
            }

            if (!activeSchemeVerified)
            {
                ActivityLogService.MarkNonRestorable(
                    "Power plan restoration", requested.ToString("D"),
                    "The resulting active scheme could not be verified after the restore attempt.");
                string details = "Could not verify restoration of the previous power plan. " +
                    (string.IsNullOrWhiteSpace(failure) ? string.Empty : failure + Environment.NewLine) +
                    (verificationFailure ?? string.Empty);
                throw new InvalidOperationException(details.Trim(), verificationException ?? commandException);
            }

            // Journal the observed state after every attempted mutation, including a command
            // that leaves Windows on an unexpected plan. A process exit code is not the final
            // source of truth for the active power scheme.
            ActivityLogService.RecordPowerPlanChange(
                expected.ToString("D"), appliedGuid, "Previously active power plan", "Observed active power plan");

            if (!string.Equals(appliedGuid, requested.ToString("D"), StringComparison.OrdinalIgnoreCase))
            {
                if (!commandSucceeded && string.Equals(appliedGuid, expected.ToString("D"), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Could not restore the previous power plan. " + (failure ?? string.Empty), commandException);

                ActivityLogService.MarkNonRestorable(
                    "Power plan restoration", appliedGuid,
                    "The resulting active scheme did not match the requested restored plan.");
                throw new InvalidOperationException("Windows did not restore the previous power plan. " +
                    (string.IsNullOrWhiteSpace(failure) ? verificationFailure : failure), commandException);
            }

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

            string previous = null;
            string observed = null;
            bool mutationAttempted = false;
            Exception operationException = null;
            try
            {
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
                            mutationAttempted = true;
                            controller.Stop();
                            controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(20));
                        }
                    }
                    else if (target == ServiceControllerStatus.Running)
                    {
                        if (controller.Status == ServiceControllerStatus.Stopped)
                        {
                            mutationAttempted = true;
                            controller.Start();
                            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                        }
                        else if (controller.Status == ServiceControllerStatus.Paused)
                        {
                            if (!controller.CanPauseAndContinue)
                                throw new InvalidOperationException("The service cannot be resumed: " + serviceName);
                            mutationAttempted = true;
                            controller.Continue();
                            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                        }
                    }
                    else
                    {
                        if (controller.Status == ServiceControllerStatus.Stopped)
                        {
                            mutationAttempted = true;
                            controller.Start();
                            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                            controller.Refresh();
                        }
                        if (controller.Status == ServiceControllerStatus.Running)
                        {
                            if (!controller.CanPauseAndContinue)
                                throw new InvalidOperationException("The service cannot be paused: " + serviceName);
                            mutationAttempted = true;
                            controller.Pause();
                            controller.WaitForStatus(ServiceControllerStatus.Paused, TimeSpan.FromSeconds(20));
                        }
                    }

                    controller.Refresh();
                    observed = controller.Status.ToString();
                    if (!string.Equals(observed, target.ToString(), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("The service did not reach its original state: " + serviceName);
                }
            }
            catch (Exception ex)
            {
                operationException = ex;
            }
            finally
            {
                // Service-control operations can change Windows state and then time out or throw.
                // Always inspect the final state and journal attempted transitions.
                string finalState = ReadServiceState(serviceName);
                if (finalState != null) observed = finalState;
                if (mutationAttempted && previous != null)
                    ActivityLogService.RecordServiceChange(serviceName, previous, observed);
            }

            if (string.Equals(observed, target.ToString(), StringComparison.OrdinalIgnoreCase))
                return;

            if (operationException != null)
                throw new InvalidOperationException("Could not restore service " + serviceName + " to " + target +
                    (string.IsNullOrWhiteSpace(observed) ? ". The resulting service state could not be inspected." : ". Observed state: " + observed + "."),
                    operationException);

            throw new InvalidOperationException("The service did not reach its original state: " + serviceName +
                (string.IsNullOrWhiteSpace(observed) ? ". The resulting service state could not be inspected." : ". Observed state: " + observed + "."));
        }

        static ActivityRestoreResult Failure(string message)
        {
            return new ActivityRestoreResult { Succeeded = false, Message = message };
        }
    }
}
