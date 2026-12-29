using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Optimizer
{
    /// <summary>
    /// Append-only, local audit journal for Optimizer actions. Resource mutations are recorded
    /// by ActivityRegistry and the service helpers while an action scope is active.
    /// </summary>
    internal static class ActivityLogService
    {
        internal sealed class ActivitySession
        {
            internal ActivityRecord Record;
            internal ActivitySession Previous;
            internal readonly object Sync = new object();
            internal int PendingOperations;
            internal bool ScopeCompleted;
            internal bool CompletionPersisted;
            internal Exception CompletionException;
            internal bool? ResultingToggleState;
            internal bool AllResourceChangesRestorable = true;
        }

        sealed class JournalReplayIndexes
        {
            readonly Dictionary<string, HashSet<string>> _resourceChangeIds =
                new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, HashSet<string>> _auditObservationIds =
                new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, bool> _allResourceChangesRestorable =
                new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            internal void Initialize(string activityId, ActivityRecord record)
            {
                HashSet<string> resourceIds = new HashSet<string>(StringComparer.Ordinal);
                bool allRestorable = true;
                if (record.ResourceChanges != null)
                {
                    foreach (ActivityResourceChange change in record.ResourceChanges)
                    {
                        resourceIds.Add(change.Id);
                        allRestorable = allRestorable && change.CanRestore;
                    }
                }

                HashSet<string> observationIds = new HashSet<string>(StringComparer.Ordinal);
                if (record.AuditObservations != null)
                {
                    foreach (ActivityAuditObservation observation in record.AuditObservations)
                        observationIds.Add(observation.Id);
                }

                _resourceChangeIds[activityId] = resourceIds;
                _auditObservationIds[activityId] = observationIds;
                _allResourceChangesRestorable[activityId] = allRestorable;
            }

            internal bool TryAddResourceChange(string activityId, ActivityResourceChange change)
            {
                HashSet<string> ids;
                if (!_resourceChangeIds.TryGetValue(activityId, out ids))
                {
                    ids = new HashSet<string>(StringComparer.Ordinal);
                    _resourceChangeIds.Add(activityId, ids);
                }

                if (!ids.Add(change.Id)) return false;

                bool allRestorable;
                if (!_allResourceChangesRestorable.TryGetValue(activityId, out allRestorable)) allRestorable = true;
                _allResourceChangesRestorable[activityId] = allRestorable && change.CanRestore;
                return true;
            }

            internal bool TryAddAuditObservation(string activityId, ActivityAuditObservation observation)
            {
                HashSet<string> ids;
                if (!_auditObservationIds.TryGetValue(activityId, out ids))
                {
                    ids = new HashSet<string>(StringComparer.Ordinal);
                    _auditObservationIds.Add(activityId, ids);
                }

                return ids.Add(observation.Id);
            }

            internal bool AreAllResourceChangesRestorable(string activityId)
            {
                bool allRestorable;
                return _allResourceChangesRestorable.TryGetValue(activityId, out allRestorable) && allRestorable;
            }
        }

        static readonly AsyncLocal<ActivitySession> CurrentSession = new AsyncLocal<ActivitySession>();
        static readonly object RecordsSync = new object();
        static readonly object LoadSync = new object();
        static readonly Dictionary<string, ActivityRecord> Records = new Dictionary<string, ActivityRecord>(StringComparer.OrdinalIgnoreCase);
        static readonly ConcurrentQueue<ActivityJournalEvent> PendingEvents = new ConcurrentQueue<ActivityJournalEvent>();
        static readonly ConcurrentDictionary<string, ManualResetEventSlim> FlushWaiters = new ConcurrentDictionary<string, ManualResetEventSlim>(StringComparer.Ordinal);
        static readonly ConcurrentDictionary<string, ActivitySession> ActiveSessions = new ConcurrentDictionary<string, ActivitySession>(StringComparer.OrdinalIgnoreCase);
        static readonly AutoResetEvent WriterSignal = new AutoResetEvent(false);
        static readonly Thread WriterThread;
        static volatile bool _loaded;
        static volatile bool _stopping;
        static bool _activityDirectorySecured;
        static int _journalWriteFailures;
        static readonly object JournalFileSync = new object();
        static readonly object EnvironmentInfoSync = new object();
        static string _cachedAppVersion;
        static string _cachedWindowsVersion;
        internal static string LastWriteError { get; private set; }

        internal static event EventHandler RecordsChanged;

        static void NotifyRecordsChanged()
        {
            EventHandler handler = RecordsChanged;
            if (handler != null)
            {
                try { handler(null, EventArgs.Empty); }
                catch { }
            }
        }

        static ActivityLogService()
        {
            WriterThread = new Thread(WriterLoop)
            {
                IsBackground = true,
                Name = "Optimizer Activity Journal"
            };
            WriterThread.Start();
        }

        internal static bool IsRecording
        {
            get { return CurrentSession.Value != null; }
        }

        internal static ActivityLogScope BeginToggle(string tweakId, string displayName, string description,
            string category, bool previousState, bool requestedState, bool userInitiated)
        {
            ActivityRecord record = new ActivityRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                StartedAtUtc = DateTime.UtcNow,
                TweakId = NormalizeId(tweakId),
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? tweakId : displayName,
                Description = description ?? string.Empty,
                Category = string.IsNullOrWhiteSpace(category) ? "General" : category,
                Source = userInitiated ? "Manual" : "Programmatic",
                PreviousToggleState = previousState,
                RequestedToggleState = requestedState,
                AppVersion = GetAppVersion(),
                WindowsVersion = GetWindowsVersion()
            };

            return Begin(record);
        }

        internal static ActivityLogScope BeginGroup(string operationId, string displayName, string description, string category, string source)
        {
            ActivityRecord record = new ActivityRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                StartedAtUtc = DateTime.UtcNow,
                TweakId = NormalizeId(operationId),
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? operationId : displayName,
                Description = description ?? string.Empty,
                Category = string.IsNullOrWhiteSpace(category) ? "Activity" : category,
                Source = string.IsNullOrWhiteSpace(source) ? "Programmatic" : source,
                IsGroup = true,
                AppVersion = GetAppVersion(),
                WindowsVersion = GetWindowsVersion()
            };
            return Begin(record);
        }

        internal static ActivityLogScope BeginRestore(ActivityRecord original)
        {
            ActivityRecord record = new ActivityRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                StartedAtUtc = DateTime.UtcNow,
                TweakId = "activity.restore." + (original == null ? "unknown" : original.TweakId),
                DisplayName = "Restore previous state — " + (original == null ? "Activity" : original.DisplayName),
                Description = "Manual restoration of a previously recorded Optimizer change.",
                Category = original == null ? "Activity" : original.Category,
                Source = "Manual restore",
                AppVersion = GetAppVersion(),
                WindowsVersion = GetWindowsVersion(),
                RestoreOfActivityId = original == null ? null : original.Id
            };

            return Begin(record);
        }

        static ActivityLogScope Begin(ActivityRecord record)
        {
            try
            {
                EnsureLoaded();
                ActivitySession previous = CurrentSession.Value;
                if (previous != null && string.IsNullOrWhiteSpace(record.ParentActivityId))
                    record.ParentActivityId = previous.Record.Id;
                ActivitySession session = new ActivitySession { Record = record, Previous = previous };
                CurrentSession.Value = session;
                lock (RecordsSync) Records[record.Id] = record;
                ActiveSessions[record.Id] = session;
                Enqueue(new ActivityJournalEvent
                {
                    SchemaVersion = 1,
                    EventType = "Started",
                    ActivityId = record.Id,
                    TimestampUtc = record.StartedAtUtc,
                    Record = Clone(record)
                });
                NotifyRecordsChanged();
                return new ActivityLogScope(session);
            }
            catch (Exception ex)
            {
                LastWriteError = "Activity logging could not start: " + ex.Message;
                NotifyRecordsChanged();
                return null;
            }
        }

        internal static void RecordRegistryChange(string keyPath, string valueName,
            ActivityValueSnapshot previous, ActivityValueSnapshot applied)
        {
            RecordRegistryChange(keyPath, valueName, previous, applied, RegistryView.Default.ToString());
        }

        internal static void RecordRegistryChange(string keyPath, string valueName,
            ActivityValueSnapshot previous, ActivityValueSnapshot applied, string registryView)
        {
            if (previous == null || applied == null || ValueEquals(previous, applied)) return;

            ActivitySession session = CurrentSession.Value;
            if (session == null) return;

            bool canRestore = IsSupportedRegistrySnapshot(previous) && IsSupportedRegistrySnapshot(applied);
            ActivityResourceChange change = new ActivityResourceChange
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.RegistryValue,
                ResourceName = keyPath ?? string.Empty,
                ValueName = valueName ?? string.Empty,
                RegistryView = string.IsNullOrWhiteSpace(registryView) ? RegistryView.Default.ToString() : registryView,
                PreviousState = Clone(previous),
                AppliedState = Clone(applied),
                CanRestore = canRestore,
                Details = canRestore ? "Registry value changed." : "The registry value type could not be captured in a safely restorable format."
            };
            AddResourceChange(session, change);
        }

        static bool IsSupportedRegistrySnapshot(ActivityValueSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.KeyExists) return false;
            if (!snapshot.Exists) return true;
            RegistryValueKind kind;
            return Enum.TryParse(snapshot.Kind, true, out kind) && kind != RegistryValueKind.Unknown;
        }

        internal static void RecordAuditObservation(string resourceType, string resourceName, string valueName,
            string registryView, ActivityValueSnapshot expectedState)
        {
            ActivitySession session = CurrentSession.Value;
            if (session == null || string.IsNullOrWhiteSpace(resourceType) || string.IsNullOrWhiteSpace(resourceName)) return;

            ActivityAuditObservation observation = new ActivityAuditObservation
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = resourceType,
                ResourceName = resourceName,
                ValueName = valueName ?? string.Empty,
                RegistryView = string.IsNullOrWhiteSpace(registryView) ? RegistryView.Default.ToString() : registryView,
                ExpectedState = Clone(expectedState),
                CapturedAtUtc = DateTime.UtcNow
            };

            lock (RecordsSync)
            lock (session.Sync)
            {
                if (session.Record.AuditObservations == null)
                    session.Record.AuditObservations = new List<ActivityAuditObservation>();
                session.Record.AuditObservations.Add(observation);
            }

            Enqueue(new ActivityJournalEvent
            {
                SchemaVersion = 1,
                EventType = "AuditObservation",
                ActivityId = session.Record.Id,
                TimestampUtc = observation.CapturedAtUtc,
                AuditObservation = Clone(observation)
            });
        }

        internal static void RecordServiceChange(string serviceName, string previousState, string appliedState)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return;
            ActivitySession session = CurrentSession.Value;
            if (session == null) return;
            if (previousState == null && appliedState == null)
                return; // Callers distinguish an unavailable service from an unavailable state snapshot.
            if (appliedState == null)
            {
                MarkNonRestorable("Service state change", serviceName,
                    "The applied service state could not be captured. Restoration and audit verification are unavailable.");
                return;
            }

            RecordAuditObservation(ActivityResourceType.ServiceStatus, serviceName, string.Empty,
                RegistryView.Default.ToString(), new ActivityValueSnapshot
                {
                    KeyExists = true,
                    Exists = true,
                    Kind = "ServiceStatus",
                    Data = appliedState
                });

            if (previousState == null)
            {
                MarkNonRestorable("Service state change", serviceName,
                    "The previous service state was unavailable, but the applied state was captured for audit. Activity restoration is disabled.");
                return;
            }

            if (string.Equals(previousState, appliedState, StringComparison.OrdinalIgnoreCase)) return;

            bool restorable = IsStableServiceState(previousState) && IsStableServiceState(appliedState);
            if (!restorable)
                MarkFailure("Service state transition", "The service did not have stable, restorable states before and after the operation: " + serviceName + ".");
            ActivityResourceChange change = new ActivityResourceChange
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.ServiceStatus,
                ResourceName = serviceName,
                PreviousState = new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "ServiceStatus", Data = previousState },
                AppliedState = new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "ServiceStatus", Data = appliedState },
                CanRestore = restorable,
                Details = restorable ? "Windows service state changed." : "The service state could not be captured in a stable state."
            };
            AddResourceChange(session, change);
        }

        internal static void RecordPowerPlanChange(string previousSchemeGuid, string appliedSchemeGuid,
            string previousName, string appliedName)
        {
            Guid previousGuid;
            Guid appliedGuid;
            if (!Guid.TryParse(previousSchemeGuid, out previousGuid) || !Guid.TryParse(appliedSchemeGuid, out appliedGuid))
            {
                MarkNonRestorable("Active power plan change", "Active power scheme",
                    "The previous or resulting power scheme identifier could not be verified. Restoration is unavailable.");
                return;
            }

            if (previousGuid == appliedGuid) return;

            ActivitySession session = CurrentSession.Value;
            if (session == null) return;

            ActivityResourceChange change = new ActivityResourceChange
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.PowerScheme,
                ResourceName = "Active power scheme",
                ValueName = string.Empty,
                PreviousState = new ActivityValueSnapshot
                {
                    KeyExists = true,
                    Exists = true,
                    Kind = "PowerScheme",
                    Data = previousGuid.ToString("D")
                },
                AppliedState = new ActivityValueSnapshot
                {
                    KeyExists = true,
                    Exists = true,
                    Kind = "PowerScheme",
                    Data = appliedGuid.ToString("D")
                },
                CanRestore = true,
                Details = "Changed active power plan from " + (previousName ?? previousGuid.ToString("D")) +
                    " to " + (appliedName ?? appliedGuid.ToString("D")) + "."
            };

            AddResourceChange(session, change);
        }

        internal static string CaptureServiceState(string serviceName)
        {
            if (!IsRecording || string.IsNullOrWhiteSpace(serviceName)) return null;
            try
            {
                using (System.ServiceProcess.ServiceController controller = new System.ServiceProcess.ServiceController(serviceName))
                {
                    controller.Refresh();
                    return controller.Status.ToString();
                }
            }
            catch
            {
                return null;
            }
        }

        internal static string CaptureServiceStateForAudit(string serviceName)
        {
            if (string.IsNullOrWhiteSpace(serviceName)) return null;
            try
            {
                using (System.ServiceProcess.ServiceController controller = new System.ServiceProcess.ServiceController(serviceName))
                {
                    controller.Refresh();
                    return controller.Status.ToString();
                }
            }
            catch
            {
                return null;
            }
        }

        internal static void MarkNonRestorable(string operation, string resource, string reason)
        {
            ActivitySession session = CurrentSession.Value;
            if (session == null) return;

            AddResourceChange(session, new ActivityResourceChange
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.Unsupported,
                ResourceName = string.IsNullOrWhiteSpace(resource) ? operation : resource,
                CanRestore = false,
                Details = string.IsNullOrWhiteSpace(reason)
                    ? "This operation does not expose a complete reversible snapshot."
                    : reason
            });
        }

        internal static void MarkRestartRequired()
        {
            ActivitySession session = CurrentSession.Value;
            if (session == null) return;

            lock (RecordsSync)
            lock (session.Sync)
                session.Record.RestartRequired = true;

            Enqueue(new ActivityJournalEvent
            {
                SchemaVersion = 1,
                EventType = "RestartRequired",
                ActivityId = session.Record.Id,
                TimestampUtc = DateTime.UtcNow,
                RestartRequired = true
            });
            NotifyRecordsChanged();
        }

        internal static void MarkFailure(string operation, string message)
        {
            ActivitySession session = CurrentSession.Value;
            if (session == null) return;

            lock (RecordsSync)
            lock (session.Sync)
            {
                string summary = string.IsNullOrWhiteSpace(operation) ? message : operation + ": " + message;
                if (string.IsNullOrWhiteSpace(session.Record.FailureSummary))
                    session.Record.FailureSummary = summary;
                else
                    session.Record.FailureSummary += Environment.NewLine + summary;

                if (session.Record.CompletedAtUtc.HasValue)
                    session.Record.Outcome = session.Record.ResourceChanges.Count > 0 ? ActivityOutcome.Partial : ActivityOutcome.Failed;
            }

            Enqueue(new ActivityJournalEvent
            {
                SchemaVersion = 1,
                EventType = "Failure",
                ActivityId = session.Record.Id,
                TimestampUtc = DateTime.UtcNow,
                FailureSummary = string.IsNullOrWhiteSpace(operation) ? message : operation + ": " + message
            });
            NotifyRecordsChanged();
        }

        static void AddResourceChange(ActivitySession session, ActivityResourceChange change)
        {
            lock (RecordsSync)
            lock (session.Sync)
            {
                if (session.Record.ResourceChanges == null)
                    session.Record.ResourceChanges = new List<ActivityResourceChange>();
                session.Record.ResourceChanges.Add(change);
                session.AllResourceChangesRestorable = session.AllResourceChangesRestorable && change.CanRestore;
                session.Record.CanRestore = session.Record.ResourceChanges.Count > 0 &&
                    session.AllResourceChangesRestorable;
                if (session.Record.CompletedAtUtc.HasValue)
                {
                    session.Record.Outcome = string.IsNullOrWhiteSpace(session.Record.FailureSummary)
                        ? ActivityOutcome.Applied
                        : ActivityOutcome.Partial;
                }
            }

            Enqueue(new ActivityJournalEvent
            {
                SchemaVersion = 1,
                EventType = "ResourceChanged",
                ActivityId = session.Record.Id,
                TimestampUtc = DateTime.UtcNow,
                ResourceChange = Clone(change)
            });
            NotifyRecordsChanged();
        }

        internal static Task RunBackgroundOperation(Action operation, string operationName)
        {
            if (operation == null) throw new ArgumentNullException("operation");

            ActivitySession session = CurrentSession.Value;
            if (session == null)
            {
                return Task.Run(() =>
                {
                    try { operation(); }
                    catch (Exception ex)
                    {
                        Logger.LogError("ActivityLogService.RunBackgroundOperation | " + operationName, ex.Message, ex.StackTrace);
                    }
                });
            }

            lock (RecordsSync)
            lock (session.Sync)
            {
                if (session.ScopeCompleted || session.CompletionPersisted)
                    throw new InvalidOperationException("The activity scope has already completed and cannot accept background work.");
                session.PendingOperations++;
            }

            try
            {
                return Task.Run(() =>
                {
                    ActivitySession previous = CurrentSession.Value;
                    CurrentSession.Value = session;
                    try
                    {
                        operation();
                    }
                    catch (Exception ex)
                    {
                        MarkFailure(operationName, ex.Message);
                        Logger.LogError("ActivityLogService.RunBackgroundOperation | " + operationName, ex.Message, ex.StackTrace);
                    }
                    finally
                    {
                        CurrentSession.Value = previous;
                        CompleteBackgroundOperation(session);
                    }
                });
            }
            catch
            {
                CompleteBackgroundOperation(session);
                throw;
            }
        }

        internal static bool HasPendingOperations(string tweakId)
        {
            if (string.IsNullOrWhiteSpace(tweakId)) return false;
            return ActiveSessions.Values.Any(session => session != null && session.Record != null &&
                string.Equals(session.Record.TweakId, tweakId, StringComparison.OrdinalIgnoreCase));
        }

        static void CompleteBackgroundOperation(ActivitySession session)
        {
            if (session == null) return;
            bool shouldFinalize;
            lock (RecordsSync)
            lock (session.Sync)
            {
                if (session.PendingOperations > 0) session.PendingOperations--;
                shouldFinalize = session.ScopeCompleted && session.PendingOperations == 0 && !session.CompletionPersisted;
            }

            if (shouldFinalize) FinalizeSession(session);
        }

        internal static void Complete(ActivityLogScope scope, Exception exception, bool? resultingToggleState)
        {
            if (scope == null || scope.Session == null) return;
            ActivitySession session = scope.Session;
            bool shouldFinalize;

            lock (RecordsSync)
            lock (session.Sync)
            {
                if (!session.ScopeCompleted)
                {
                    session.ScopeCompleted = true;
                    session.CompletionException = exception;
                    session.ResultingToggleState = resultingToggleState;
                }
                shouldFinalize = session.PendingOperations == 0 && !session.CompletionPersisted;
            }

            if (shouldFinalize) FinalizeSession(session);

            if (ReferenceEquals(CurrentSession.Value, session))
                CurrentSession.Value = session.Previous;
        }

        static void FinalizeSession(ActivitySession session)
        {
            if (session == null || session.Record == null) return;
            ActivityRecord record = session.Record;

            lock (RecordsSync)
            lock (session.Sync)
            {
                if (session.CompletionPersisted || !session.ScopeCompleted || session.PendingOperations != 0) return;

                if (record.ResourceChanges == null)
                    record.ResourceChanges = new List<ActivityResourceChange>();
                record.CompletedAtUtc = DateTime.UtcNow;
                record.ResultingToggleState = session.ResultingToggleState;
                if (session.CompletionException != null)
                {
                    string summary = session.CompletionException.GetType().Name + ": " + session.CompletionException.Message;
                    if (string.IsNullOrWhiteSpace(record.FailureSummary)) record.FailureSummary = summary;
                    record.Outcome = record.ResourceChanges.Count > 0 ? ActivityOutcome.Partial : ActivityOutcome.Failed;
                }
                else if (!string.IsNullOrWhiteSpace(record.FailureSummary))
                {
                    record.Outcome = record.ResourceChanges.Count > 0 ? ActivityOutcome.Partial : ActivityOutcome.Failed;
                }
                else
                {
                    record.Outcome = record.ResourceChanges.Count > 0 ? ActivityOutcome.Applied : ActivityOutcome.Completed;
                }

                record.CanRestore = record.ResourceChanges.Count > 0 && session.AllResourceChangesRestorable;
                session.CompletionPersisted = true;
            }

            ActivitySession removed;
            ActiveSessions.TryRemove(record.Id ?? string.Empty, out removed);
            Enqueue(new ActivityJournalEvent
            {
                SchemaVersion = 1,
                EventType = "Completed",
                ActivityId = record.Id,
                TimestampUtc = record.CompletedAtUtc.Value,
                Outcome = record.Outcome,
                FailureSummary = record.FailureSummary,
                CanRestore = record.CanRestore,
                ResultingToggleState = record.ResultingToggleState
            });
            NotifyRecordsChanged();
        }

        internal static void MarkRestored(string originalActivityId, string restoreActivityId)
        {
            if (string.IsNullOrWhiteSpace(originalActivityId)) return;

            ActivityRecord record;
            lock (RecordsSync)
            {
                if (!Records.TryGetValue(originalActivityId, out record)) return;
                record.IsRestored = true;
                record.RestoredByActivityId = restoreActivityId;
            }

            Enqueue(new ActivityJournalEvent
            {
                SchemaVersion = 1,
                EventType = "Restored",
                ActivityId = originalActivityId,
                TimestampUtc = DateTime.UtcNow,
                RelatedActivityId = restoreActivityId
            });
            NotifyRecordsChanged();
        }

        internal static IList<ActivityRecord> GetRecords()
        {
            EnsureLoaded();
            lock (RecordsSync)
                return Records.Values
                    .Select(record => Clone(record))
                    .OrderByDescending(record => record.StartedAtUtc)
                    .ToList();
        }

        internal static ActivityRecord GetRecord(string id)
        {
            EnsureLoaded();
            lock (RecordsSync)
            {
                ActivityRecord record;
                return Records.TryGetValue(id ?? string.Empty, out record) ? Clone(record) : null;
            }
        }

        internal static bool Flush(TimeSpan timeout)
        {
            int failuresBefore = Interlocked.CompareExchange(ref _journalWriteFailures, 0, 0);
            _stopping = true;
            WriterSignal.Set();
            bool stopped = WriterThread == null
                ? PendingEvents.IsEmpty
                : WriterThread.IsAlive ? WriterThread.Join(timeout) : PendingEvents.IsEmpty;
            int failuresAfter = Interlocked.CompareExchange(ref _journalWriteFailures, 0, 0);
            return stopped && failuresAfter == failuresBefore;
        }

        static void EnsureLoaded()
        {
            if (_loaded) return;

            lock (LoadSync)
            {
                if (_loaded) return;
                try
                {
                    JournalReplayIndexes replayIndexes = new JournalReplayIndexes();
                    lock (JournalFileSync)
                    {
                        string directory = GetActivityDirectory();
                        if (!Directory.Exists(directory)) return;

                        foreach (string file in Directory.GetFiles(directory, "activity-*.jsonl").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                        {
                            foreach (string line in File.ReadLines(file, Encoding.UTF8))
                            {
                                if (string.IsNullOrWhiteSpace(line)) continue;
                                try
                                {
                                    ActivityJournalEvent journalEvent = JsonConvert.DeserializeObject<ActivityJournalEvent>(line);
                                    ApplyJournalEvent(journalEvent, replayIndexes);
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    LastWriteError = "Activity history could not be fully loaded: " + ex.Message;
                }
                finally
                {
                    _loaded = true;
                }

                List<ActivityRecord> interrupted;
                lock (RecordsSync)
                {
                    interrupted = Records.Values
                        .Where(record => string.Equals(record.Outcome, ActivityOutcome.Running, StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    foreach (ActivityRecord record in interrupted)
                    {
                        record.Outcome = ActivityOutcome.Interrupted;
                        record.CanRestore = false;
                        string reason = "Optimizer closed before this operation completed. Its restoration snapshot may be incomplete.";
                        record.FailureSummary = string.IsNullOrWhiteSpace(record.FailureSummary)
                            ? reason
                            : record.FailureSummary + Environment.NewLine + reason;
                    }
                }

                foreach (ActivityRecord record in interrupted)
                {
                    Enqueue(new ActivityJournalEvent
                    {
                        SchemaVersion = 1,
                        EventType = "Interrupted",
                        ActivityId = record.Id,
                        TimestampUtc = DateTime.UtcNow,
                        Outcome = ActivityOutcome.Interrupted,
                        FailureSummary = record.FailureSummary,
                        CanRestore = false
                    });
                }
            }
        }

        static void ApplyJournalEvent(ActivityJournalEvent journalEvent, JournalReplayIndexes replayIndexes)
        {
            if (journalEvent == null || string.IsNullOrWhiteSpace(journalEvent.ActivityId)) return;

            lock (RecordsSync)
            {
                ActivityRecord record;
                if (string.Equals(journalEvent.EventType, "Started", StringComparison.OrdinalIgnoreCase))
                {
                    if (journalEvent.Record != null)
                    {
                        if (journalEvent.Record.ResourceChanges == null)
                            journalEvent.Record.ResourceChanges = new List<ActivityResourceChange>();
                        if (journalEvent.Record.AuditObservations == null)
                            journalEvent.Record.AuditObservations = new List<ActivityAuditObservation>();
                        Records[journalEvent.ActivityId] = journalEvent.Record;
                        replayIndexes.Initialize(journalEvent.ActivityId, journalEvent.Record);
                    }
                    return;
                }

                if (!Records.TryGetValue(journalEvent.ActivityId, out record)) return;

                switch (journalEvent.EventType)
                {
                    case "AuditObservation":
                        if (record.AuditObservations == null)
                            record.AuditObservations = new List<ActivityAuditObservation>();
                        if (journalEvent.AuditObservation != null &&
                            replayIndexes.TryAddAuditObservation(journalEvent.ActivityId, journalEvent.AuditObservation))
                            record.AuditObservations.Add(Clone(journalEvent.AuditObservation));
                        break;
                    case "ResourceChanged":
                        if (record.ResourceChanges == null)
                            record.ResourceChanges = new List<ActivityResourceChange>();
                        if (journalEvent.ResourceChange != null &&
                            replayIndexes.TryAddResourceChange(journalEvent.ActivityId, journalEvent.ResourceChange))
                            record.ResourceChanges.Add(journalEvent.ResourceChange);
                        record.CanRestore = record.ResourceChanges.Count > 0 &&
                            replayIndexes.AreAllResourceChangesRestorable(journalEvent.ActivityId);
                        if (record.CompletedAtUtc.HasValue)
                            record.Outcome = string.IsNullOrWhiteSpace(record.FailureSummary) ? ActivityOutcome.Applied : ActivityOutcome.Partial;
                        break;
                    case "Completed":
                        record.CompletedAtUtc = journalEvent.TimestampUtc;
                        record.Outcome = journalEvent.Outcome;
                        record.FailureSummary = journalEvent.FailureSummary;
                        record.CanRestore = journalEvent.CanRestore;
                        record.ResultingToggleState = journalEvent.ResultingToggleState;
                        break;
                    case "Failure":
                        if (string.IsNullOrWhiteSpace(record.FailureSummary)) record.FailureSummary = journalEvent.FailureSummary;
                        else record.FailureSummary += Environment.NewLine + journalEvent.FailureSummary;
                        if (record.CompletedAtUtc.HasValue)
                            record.Outcome = record.ResourceChanges != null && record.ResourceChanges.Count > 0 ? ActivityOutcome.Partial : ActivityOutcome.Failed;
                        break;
                    case "Interrupted":
                        record.Outcome = ActivityOutcome.Interrupted;
                        record.FailureSummary = journalEvent.FailureSummary;
                        record.CanRestore = false;
                        break;
                    case "RestartRequired":
                        record.RestartRequired = journalEvent.RestartRequired;
                        break;
                    case "Restored":
                        record.IsRestored = true;
                        record.RestoredByActivityId = journalEvent.RelatedActivityId;
                        break;
                }
            }
        }

        static void Enqueue(ActivityJournalEvent journalEvent)
        {
            if (journalEvent == null || _stopping) return;
            PendingEvents.Enqueue(journalEvent);
            WriterSignal.Set();
        }

        internal static void ApplyRetentionPolicy()
        {
            int retentionDays = OptionsHelper.CurrentOptions == null ? 365 : OptionsHelper.CurrentOptions.ActivityLogRetentionDays;
            if (retentionDays <= 0) return;

            try
            {
                if (!FlushPendingEvents(TimeSpan.FromSeconds(10)))
                    throw new IOException("The activity journal did not flush before retention cleanup.");

                string directory = GetActivityDirectory();
                if (!Directory.Exists(directory)) return;

                lock (JournalFileSync)
                {
                    retentionDays = OptionsHelper.CurrentOptions == null ? 365 : OptionsHelper.CurrentOptions.ActivityLogRetentionDays;
                    if (retentionDays <= 0) return;
                    DateTime cutoff = DateTime.UtcNow.AddDays(-retentionDays);
                    string[] files = Directory.GetFiles(directory, "activity-*.jsonl");
                    HashSet<string> expiredActivityIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    // Retention is based on each activity's timestamp, not the month containing it.
                    // Discover expired IDs first so all events for an expired activity are removed
                    // together, even when the activity spans multiple journal files.
                    foreach (string file in files)
                    {
                        foreach (string line in File.ReadLines(file, Encoding.UTF8))
                        {
                            if (string.IsNullOrWhiteSpace(line)) continue;
                            try
                            {
                                ActivityJournalEvent item = JsonConvert.DeserializeObject<ActivityJournalEvent>(line);
                                if (item != null && string.Equals(item.EventType, "Started", StringComparison.OrdinalIgnoreCase) &&
                                    item.Record != null && item.Record.StartedAtUtc < cutoff)
                                    expiredActivityIds.Add(item.ActivityId);
                            }
                            catch { /* Preserve malformed lines during retention rather than silently deleting them. */ }
                        }
                    }

                    int currentRetentionDays = OptionsHelper.CurrentOptions == null ? 365 : OptionsHelper.CurrentOptions.ActivityLogRetentionDays;
                    if (currentRetentionDays != retentionDays) return;

                    if (expiredActivityIds.Count > 0)
                    {
                        foreach (string file in files)
                        {
                            List<string> retained = new List<string>();
                            bool changed = false;
                            foreach (string line in File.ReadLines(file, Encoding.UTF8))
                            {
                                bool remove = false;
                                if (!string.IsNullOrWhiteSpace(line))
                                {
                                    try
                                    {
                                        ActivityJournalEvent item = JsonConvert.DeserializeObject<ActivityJournalEvent>(line);
                                        remove = item != null && expiredActivityIds.Contains(item.ActivityId);
                                    }
                                    catch { }
                                }
                                if (remove) changed = true;
                                else retained.Add(line);
                            }

                            if (!changed) continue;
                            if (retained.Count == 0)
                            {
                                File.Delete(file);
                                continue;
                            }

                            string tempFile = file + ".retention.tmp";
                            using (FileStream tempStream = new FileStream(tempFile, FileMode.Create, FileAccess.Write, FileShare.None))
                            using (StreamWriter tempWriter = new StreamWriter(tempStream, new UTF8Encoding(false)))
                            {
                                foreach (string retainedLine in retained) tempWriter.WriteLine(retainedLine);
                                tempWriter.Flush();
                                tempStream.Flush(true);
                            }
                            if (File.Exists(file)) File.Replace(tempFile, file, null);
                            else File.Move(tempFile, file);
                        }

                        lock (RecordsSync)
                        {
                            foreach (string id in expiredActivityIds) Records.Remove(id);
                        }
                    }
                }
                if (!string.IsNullOrWhiteSpace(LastWriteError) && LastWriteError.StartsWith("Activity retention cleanup:", StringComparison.Ordinal))
                    LastWriteError = null;
            }
            catch (Exception ex) { LastWriteError = "Activity retention cleanup: " + ex.Message; }
            finally { NotifyRecordsChanged(); }
        }

        static bool FlushPendingEvents(TimeSpan timeout)
        {
            if (_stopping) return !WriterThread.IsAlive && PendingEvents.IsEmpty;
            int failuresBefore = Interlocked.CompareExchange(ref _journalWriteFailures, 0, 0);
            string id = Guid.NewGuid().ToString("N");
            ManualResetEventSlim signal = new ManualResetEventSlim(false);
            if (!FlushWaiters.TryAdd(id, signal))
            {
                signal.Dispose();
                return false;
            }

            PendingEvents.Enqueue(new ActivityJournalEvent
            {
                SchemaVersion = 1,
                EventType = "__flush",
                ActivityId = id,
                TimestampUtc = DateTime.UtcNow
            });
            WriterSignal.Set();
            try
            {
                bool flushed = signal.Wait(timeout);
                int failuresAfter = Interlocked.CompareExchange(ref _journalWriteFailures, 0, 0);
                return flushed && failuresAfter == failuresBefore;
            }
            finally
            {
                ManualResetEventSlim ignored;
                FlushWaiters.TryRemove(id, out ignored);
                signal.Dispose();
            }
        }

        static void WriterLoop()
        {
            while (!_stopping || !PendingEvents.IsEmpty)
            {
                ActivityJournalEvent journalEvent;
                if (!PendingEvents.TryDequeue(out journalEvent))
                {
                    WriterSignal.WaitOne(250);
                    continue;
                }

                if (string.Equals(journalEvent.EventType, "__flush", StringComparison.Ordinal))
                {
                    ManualResetEventSlim waiter;
                    if (FlushWaiters.TryGetValue(journalEvent.ActivityId, out waiter))
                    {
                        try { waiter.Set(); }
                        catch (ObjectDisposedException) { }
                    }
                    continue;
                }

                try
                {
                    string directory = GetActivityDirectory();
                    Directory.CreateDirectory(directory);
                    string file = Path.Combine(directory, "activity-" + journalEvent.TimestampUtc.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) + ".jsonl");
                    string line = JsonConvert.SerializeObject(journalEvent, Formatting.None);
                    lock (JournalFileSync)
                    {
                        SecureActivityDirectory(directory);
                        using (FileStream stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                        using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)))
                        {
                            writer.WriteLine(line);
                            writer.Flush();
                            stream.Flush(true);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref _journalWriteFailures);
                    LastWriteError = ex.GetType().Name + ": " + ex.Message;
                    NotifyRecordsChanged();
                }
            }
        }

        static void SecureActivityDirectory(string directory)
        {
            if (_activityDirectorySecured) return;
            try
            {
                SecurityIdentifier currentUser = WindowsIdentity.GetCurrent().User;
                SecurityIdentifier admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                SecurityIdentifier system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                FileSystemRights rights = FileSystemRights.FullControl;
                InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

                DirectorySecurity security = Directory.GetAccessControl(directory);
                security.SetAccessRuleProtection(true, false);
                if (currentUser != null)
                    security.AddAccessRule(new FileSystemAccessRule(currentUser, rights, inheritance, PropagationFlags.None, AccessControlType.Allow));
                security.AddAccessRule(new FileSystemAccessRule(admins, rights, inheritance, PropagationFlags.None, AccessControlType.Allow));
                security.AddAccessRule(new FileSystemAccessRule(system, rights, inheritance, PropagationFlags.None, AccessControlType.Allow));
                Directory.SetAccessControl(directory, security);

                foreach (string file in Directory.GetFiles(directory, "activity-*.jsonl"))
                {
                    FileSecurity fileSecurity = File.GetAccessControl(file);
                    fileSecurity.SetAccessRuleProtection(true, false);
                    if (currentUser != null)
                        fileSecurity.AddAccessRule(new FileSystemAccessRule(currentUser, rights, AccessControlType.Allow));
                    fileSecurity.AddAccessRule(new FileSystemAccessRule(admins, rights, AccessControlType.Allow));
                    fileSecurity.AddAccessRule(new FileSystemAccessRule(system, rights, AccessControlType.Allow));
                    File.SetAccessControl(file, fileSecurity);
                }
                _activityDirectorySecured = true;
            }
            catch (Exception ex)
            {
                LastWriteError = "Could not secure the activity log folder: " + ex.Message;
            }
        }

        static string GetActivityDirectory()
        {
            return Path.Combine(CoreHelper.CoreFolder, "Activity");
        }

        static string GetAppVersion()
        {
            if (_cachedAppVersion != null) return _cachedAppVersion;
            lock (EnvironmentInfoSync)
            {
                if (_cachedAppVersion == null)
                {
                    try { _cachedAppVersion = Program.Major.ToString() + "." + Program.Minor.ToString(); }
                    catch { _cachedAppVersion = "Unknown"; }
                }
                return _cachedAppVersion;
            }
        }

        static string GetWindowsVersion()
        {
            if (_cachedWindowsVersion != null) return _cachedWindowsVersion;
            lock (EnvironmentInfoSync)
            {
                if (_cachedWindowsVersion == null)
                {
                    try
                    {
                        WindowsIdentityInfo identity = SystemProfileDetector.ReadWindowsIdentity();
                        if (identity == null || !identity.IsKnown)
                            _cachedWindowsVersion = Environment.OSVersion.VersionString;
                        else
                        {
                            StringBuilder version = new StringBuilder(identity.ProductName ?? "Windows");
                            if (!string.IsNullOrWhiteSpace(identity.DisplayVersion))
                                version.Append(" ").Append(identity.DisplayVersion);
                            if (!string.IsNullOrWhiteSpace(identity.BuildDisplay))
                                version.Append(" (Build ").Append(identity.BuildDisplay).Append(')');
                            _cachedWindowsVersion = version.ToString();
                        }
                    }
                    catch { _cachedWindowsVersion = Environment.OSVersion.VersionString; }
                }
                return _cachedWindowsVersion;
            }
        }

        static string NormalizeId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return "unknown";
            return id.Trim();
        }

        static bool IsStableServiceState(string state)
        {
            return string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(state, "Stopped", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(state, "Paused", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool ValueEquals(ActivityValueSnapshot left, ActivityValueSnapshot right)
        {
            if (ReferenceEquals(left, right)) return true;
            if (left == null || right == null) return false;
            return left.KeyExists == right.KeyExists &&
                   left.Exists == right.Exists &&
                   string.Equals(left.Kind, right.Kind, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(left.Data, right.Data, StringComparison.Ordinal);
        }

        static ActivityRecord Clone(ActivityRecord value)
        {
            if (value == null) return null;
            return new ActivityRecord
            {
                Id = value.Id,
                StartedAtUtc = value.StartedAtUtc,
                CompletedAtUtc = value.CompletedAtUtc,
                TweakId = value.TweakId,
                DisplayName = value.DisplayName,
                IsGroup = value.IsGroup,
                ParentActivityId = value.ParentActivityId,
                Description = value.Description,
                Category = value.Category,
                Source = value.Source,
                Outcome = value.Outcome,
                FailureSummary = value.FailureSummary,
                AppVersion = value.AppVersion,
                WindowsVersion = value.WindowsVersion,
                PreviousToggleState = value.PreviousToggleState,
                RequestedToggleState = value.RequestedToggleState,
                ResultingToggleState = value.ResultingToggleState,
                CanRestore = value.CanRestore,
                RestartRequired = value.RestartRequired,
                IsRestored = value.IsRestored,
                RestoredByActivityId = value.RestoredByActivityId,
                RestoreOfActivityId = value.RestoreOfActivityId,
                ResourceChanges = value.ResourceChanges == null
                    ? new List<ActivityResourceChange>()
                    : value.ResourceChanges.Select(change => Clone(change)).ToList(),
                AuditObservations = value.AuditObservations == null
                    ? new List<ActivityAuditObservation>()
                    : value.AuditObservations.Select(observation => Clone(observation)).ToList()
            };
        }

        static ActivityAuditObservation Clone(ActivityAuditObservation value)
        {
            if (value == null) return null;
            return new ActivityAuditObservation
            {
                Id = value.Id,
                ResourceType = value.ResourceType,
                ResourceName = value.ResourceName,
                ValueName = value.ValueName,
                RegistryView = value.RegistryView,
                ExpectedState = Clone(value.ExpectedState),
                CapturedAtUtc = value.CapturedAtUtc,
                IsOptional = value.IsOptional
            };
        }

        static ActivityResourceChange Clone(ActivityResourceChange value)
        {
            if (value == null) return null;
            return new ActivityResourceChange
            {
                Id = value.Id,
                ResourceType = value.ResourceType,
                ResourceName = value.ResourceName,
                ValueName = value.ValueName,
                RegistryView = value.RegistryView,
                PreviousState = Clone(value.PreviousState),
                AppliedState = Clone(value.AppliedState),
                CanRestore = value.CanRestore,
                Details = value.Details
            };
        }

        static ActivityValueSnapshot Clone(ActivityValueSnapshot value)
        {
            if (value == null) return null;
            return new ActivityValueSnapshot
            {
                KeyExists = value.KeyExists,
                Exists = value.Exists,
                Kind = value.Kind,
                Data = value.Data
            };
        }
    }

    internal sealed class ActivityLogScope
    {
        internal readonly ActivityLogService.ActivitySession Session;
        internal ActivityLogScope(ActivityLogService.ActivitySession session) { Session = session; }

        internal void Complete(Exception exception = null, bool? resultingToggleState = null)
        {
            ActivityLogService.Complete(this, exception, resultingToggleState);
        }

        internal string ActivityId
        {
            get { return Session == null || Session.Record == null ? null : Session.Record.Id; }
        }
    }
}
