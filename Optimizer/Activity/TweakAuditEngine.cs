using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Optimizer {
    internal enum TweakAuditStatus {
        FullyApplied,
        VerifiedWithLimitedCoverage,
        PartiallyApplied,
        NotApplied,
        Unknown,
        NotApplicable
    }

    internal sealed class TweakAuditComponentResult {
        internal string ResourceType { get; set; }
        internal string ResourceName { get; set; }
        internal string ValueName { get; set; }
        internal string Detail { get; set; }
        internal string FailureReason { get; set; }
        internal ActivityValueSnapshot ExpectedState { get; set; }
        internal ActivityValueSnapshot ActualState { get; set; }
        internal bool IsSkipped { get; set; }
        internal bool? Matches { get; set; }
    }

    internal sealed class TweakAuditResult {
        internal string TweakId { get; set; }
        internal string ControlName { get; set; }
        internal string DisplayName { get; set; }
        internal string Category { get; set; }
        internal string ActivityRecordId { get; set; }
        internal TweakAuditStatus Status { get; set; }
        internal string Details { get; set; }
        internal int MatchingComponents { get; set; }
        internal int MismatchingComponents { get; set; }
        internal int TotalComponents { get; set; }
        internal bool DriftDetected { get; set; }
        internal bool HasVerifiedBaseline { get; set; }
        internal bool BaselineComplete { get; set; }
        internal bool BaselineHasUnsupportedEffects { get; set; }
        internal string BaselineDefinitionId { get; set; }
        internal string CoverageNote { get; set; }
        internal IList<ActivityAuditObservation> BaselineObservations { get; set; }
        internal IList<TweakAuditComponentResult> Components { get; set; }
    }

    internal sealed class TweakAuditSnapshotFile {
        public int SchemaVersion { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public Dictionary<string, TweakAuditSnapshotEntry> Entries { get; set; }

        public TweakAuditSnapshotFile()
        {
            SchemaVersion = 3;
            Entries = new Dictionary<string, TweakAuditSnapshotEntry>(StringComparer.OrdinalIgnoreCase);
        }
    }

    internal sealed class TweakAuditSnapshotEntry {
        public string ActivityRecordId { get; set; }
        public string Status { get; set; }
        public DateTime LastScanAtUtc { get; set; }
        public DateTime? LastFullyAppliedAtUtc { get; set; }
        public DateTime? LastVerifiedComponentsMatchAtUtc { get; set; }
        public bool BaselineComplete { get; set; }
        public bool BaselineHasUnsupportedEffects { get; set; }
        public string BaselineDefinitionId { get; set; }
        public string CoverageNote { get; set; }
        public List<ActivityAuditObservation> BaselineObservations { get; set; }

        public TweakAuditSnapshotEntry()
        {
            BaselineObservations = new List<ActivityAuditObservation>();
        }
    }

    /// <summary>
    /// Inspects the declared ON state for each toggle, using built-in definitions derived from the
    /// existing implementation and historical observations only where no reviewed definition exists.
    /// All system queries are read-only; unobservable secondary effects are reported as partial coverage.
    /// </summary>
    internal static class TweakAuditEngine {
        static readonly object SnapshotSync = new object();
        static TweakAuditSnapshotFile _snapshot;

        internal static TweakAuditResult Inspect(string tweakId, string controlName, string displayName,
            string category, ActivityRecord latestRecord, SystemProfile profile,
            TweakAuditSnapshotEntry previousSnapshot, ScheduledTaskAuditReader taskReader)
        {
            TweakAuditResult result = new TweakAuditResult
            {
                TweakId = tweakId,
                ControlName = controlName,
                DisplayName = displayName,
                Category = category,
                Status = TweakAuditStatus.Unknown,
                Details = string.Empty,
                ActivityRecordId = latestRecord == null ? null : latestRecord.Id
            };

            TweakCompatibilityResult compatibility = TweakCompatibility.Evaluate(controlName, profile);
            if (compatibility != null && compatibility.State == CompatibilityState.NotApplicable)
            {
                result.Status = TweakAuditStatus.NotApplicable;
                result.Details = TweakAuditText.Get("tweakAuditNotApplicableDetails", "This tweak is not applicable to the detected Windows version or hardware.");
                return result;
            }

            List<ActivityAuditObservation> observations = null;
            bool baselineComplete = false;
            bool unsupportedEffects = false;
            string coverageNote = null;
            string definitionId = null;
            bool hasDefinition = TweakAuditDefinitions.TryCreate(controlName, profile, out observations,
                out baselineComplete, out coverageNote, out definitionId);

            bool usableOnRecord = latestRecord != null && latestRecord.CompletedAtUtc.HasValue &&
                !latestRecord.IsRestored && latestRecord.ResultingToggleState.HasValue && latestRecord.ResultingToggleState.Value &&
                (string.Equals(latestRecord.Outcome, ActivityOutcome.Applied, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(latestRecord.Outcome, ActivityOutcome.Completed, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(latestRecord.Outcome, ActivityOutcome.Partial, StringComparison.OrdinalIgnoreCase));

            if (hasDefinition && observations != null && observations.Count > 0)
            {
                // The expectation comes from a reviewed definition based on the actual ON implementation.
                // Historical activity is supporting provenance, not a prerequisite for the first scan.
                observations = CloneObservations(observations);
                result.BaselineDefinitionId = definitionId;
                unsupportedEffects = !baselineComplete;
                result.ActivityRecordId = usableOnRecord ? latestRecord.Id :
                    (previousSnapshot == null ? null : previousSnapshot.ActivityRecordId);
            }
            else if (usableOnRecord)
            {
                observations = NormalizeObservations(latestRecord);
                baselineComplete = latestRecord.AuditObservations != null && latestRecord.AuditObservations.Count > 0 &&
                    !string.Equals(latestRecord.Outcome, ActivityOutcome.Partial, StringComparison.OrdinalIgnoreCase);
                unsupportedEffects = HasUnobservedUnsupportedEffects(latestRecord, observations);
                result.ActivityRecordId = latestRecord.Id;
                result.BaselineDefinitionId = "activity:" + latestRecord.Id;
                if (!baselineComplete)
                    coverageNote = TweakAuditText.Get("taDetailsHistoricalPartial", "This result uses the effects captured by the latest completed apply operation. Older or partially recorded operations may not describe every effect.");
            }
            else if (previousSnapshot != null && previousSnapshot.BaselineObservations != null && previousSnapshot.BaselineObservations.Count > 0)
            {
                observations = CloneObservations(previousSnapshot.BaselineObservations);
                baselineComplete = previousSnapshot.BaselineComplete;
                unsupportedEffects = previousSnapshot.BaselineHasUnsupportedEffects;
                result.ActivityRecordId = previousSnapshot.ActivityRecordId;
                result.BaselineDefinitionId = previousSnapshot.BaselineDefinitionId;
                coverageNote = previousSnapshot.CoverageNote;
            }
            else
            {
                result.CoverageNote = string.IsNullOrWhiteSpace(coverageNote) ? TweakAuditDefinitions.GetCoverageNote(controlName) : coverageNote;
                result.Details = TweakAuditText.Get("taDetailsNoDefinition", "Optimizer does not yet have a reviewed expected-state definition for this tweak. The current state cannot safely be classified.");
                result.Components = new List<TweakAuditComponentResult>();
                return result;
            }

            if (observations == null || observations.Count == 0)
            {
                result.CoverageNote = coverageNote;
                result.Details = TweakAuditText.Get("taDetailsNoProbes", "No inspectable system components are defined for this tweak.");
                result.Components = new List<TweakAuditComponentResult>();
                return result;
            }

            result.CoverageNote = coverageNote;
            result.BaselineHasUnsupportedEffects = unsupportedEffects;
            result.BaselineComplete = baselineComplete && !unsupportedEffects && observations.All(item => item != null && item.ExpectedState != null);
            result.BaselineObservations = CloneObservations(observations);

            List<TweakAuditComponentResult> components = new List<TweakAuditComponentResult>(observations.Count);
            bool inspectionFailed = false;
            foreach (ActivityAuditObservation observation in observations)
            {
                if (observation == null) continue;
                string failureReason;
                ActivityValueSnapshot actual = CaptureCurrentState(observation, taskReader, out failureReason);
                ActivityValueSnapshot expected = observation.ExpectedState;
                TweakAuditComponentResult component = new TweakAuditComponentResult
                {
                    ResourceType = observation.ResourceType,
                    ResourceName = observation.ResourceName,
                    ValueName = observation.ValueName,
                    ExpectedState = CloneValueSnapshot(expected),
                    ActualState = CloneValueSnapshot(actual),
                    FailureReason = failureReason
                };

                if (expected == null || actual == null)
                {
                    component.Matches = null;
                    component.Detail = TweakAuditText.Get("taComponentReadFailed", "Could not inspect reliably");
                    if (string.IsNullOrWhiteSpace(component.FailureReason))
                        component.FailureReason = expected == null
                            ? TweakAuditText.Get("taDetailsNoExpectedState", "No expected state was defined for this component.")
                            : TweakAuditText.Get("taDetailsInspectorReturnedNoState", "The inspector did not return a readable state.");
                    inspectionFailed = true;
                }
                else if (observation.IsOptional && IsOptionalComponentMissing(observation, actual))
                {
                    component.IsSkipped = true;
                    component.Matches = null;
                    component.Detail = TweakAuditText.Get("taDetailsOptionalSkipped", "Optional component is not present on this Windows installation; skipped.");
                    component.FailureReason = null;
                }
                else
                {
                    bool matches = AuditStateEquals(observation, expected, actual);
                    component.Matches = matches;
                    component.Detail = matches
                        ? TweakAuditText.Get("taComponentMatches", "Matches expected state")
                        : TweakAuditText.Get("taComponentDiffers", "Differs from expected state");
                    if (matches) result.MatchingComponents++;
                    else result.MismatchingComponents++;
                }
                components.Add(component);
            }

            result.Components = components;
            result.TotalComponents = components.Count(item => item != null && !item.IsSkipped);
            bool anyUnverified = components.Any(item => item == null || (!item.IsSkipped && !item.Matches.HasValue));
            result.HasVerifiedBaseline = observations.Count > 0 && observations.All(item => item != null && item.ExpectedState != null);

            int verifiedComponents = result.MatchingComponents + result.MismatchingComponents;
            bool requiresPartialVerification = !result.BaselineComplete || inspectionFailed || unsupportedEffects || anyUnverified;
            if (verifiedComponents == 0)
            {
                bool allComponentsSkipped = components.Count > 0 &&
                    components.All(item => item != null && item.IsSkipped);
                if (allComponentsSkipped && result.BaselineComplete)
                {
                    result.Status = TweakAuditStatus.NotApplicable;
                    result.Details = TweakAuditText.Get("tweakAuditNotApplicableDetails",
                        "All optional components defined for this tweak are absent on this Windows installation.");
                }
                else
                {
                    result.Status = TweakAuditStatus.Unknown;
                    result.Details = TweakAuditText.Get("taDetailsNothingVerified", "No components could be verified. Open View details to see the inspection errors.");
                }
            }
            else if (result.MismatchingComponents == 0)
            {
                if (inspectionFailed || anyUnverified)
                {
                    // A failed read is different from a known, intentionally unobservable side effect.
                    // Matching probes are useful evidence, but they cannot establish the overall state
                    // while any required probe failed.
                    result.Status = TweakAuditStatus.Unknown;
                    result.Details = TweakAuditText.Get("tweakAuditUnknownDetails",
                        "Some inspected components match, but at least one component could not be verified reliably. Overall application remains unknown.");
                }
                else if (requiresPartialVerification)
                {
                    // Every required probe succeeded and matched. Only reviewed, documented effects
                    // are outside the definition, so limited coverage is an accurate classification.
                    result.Status = TweakAuditStatus.VerifiedWithLimitedCoverage;
                    result.Details = TweakAuditText.Get("taDetailsPartialCoverage",
                        "The inspected components match, but some effects could not be fully verified. Open View details for coverage notes.");
                }
                else
                {
                    result.Status = TweakAuditStatus.FullyApplied;
                    result.Details = TweakAuditText.Get("tweakAuditFullDetails", "All defined system components match the expected ON state.");
                }
            }
            else if (result.MatchingComponents == 0 && !requiresPartialVerification)
            {
                result.Status = TweakAuditStatus.NotApplied;
                result.Details = TweakAuditText.Get("tweakAuditNotAppliedDetails", "None of the verified system components match the expected ON state.");
            }
            else if (result.MatchingComponents == 0)
            {
                // Every inspected component differs, but an incomplete definition or failed
                // inspector means the overall tweak may still have effects we could not verify.
                // Do not turn incomplete evidence into either NotApplied or PartiallyApplied.
                result.Status = TweakAuditStatus.Unknown;
                result.Details = TweakAuditText.Get("tweakAuditUnknownDetails",
                    "Inspected components differ, but audit coverage or inspection failures prevent a reliable overall classification. No repair status is assumed.");
            }
            else
            {
                result.Status = TweakAuditStatus.PartiallyApplied;
                result.Details = string.Format(TweakAuditText.Get("taDetailsDriftCountShort", "{0} drifted"), result.MismatchingComponents) + ".";
            }

            bool hasDefinitionIds = previousSnapshot != null &&
                !string.IsNullOrWhiteSpace(previousSnapshot.BaselineDefinitionId) &&
                !string.IsNullOrWhiteSpace(result.BaselineDefinitionId);
            bool sameBaseline = previousSnapshot != null && (hasDefinitionIds
                ? string.Equals(previousSnapshot.BaselineDefinitionId, result.BaselineDefinitionId, StringComparison.OrdinalIgnoreCase)
                : (!string.IsNullOrWhiteSpace(result.ActivityRecordId) &&
                   string.Equals(previousSnapshot.ActivityRecordId, result.ActivityRecordId, StringComparison.OrdinalIgnoreCase)));
            bool previousVerifiedMatch = previousSnapshot != null &&
                (previousSnapshot.LastVerifiedComponentsMatchAtUtc.HasValue || previousSnapshot.LastFullyAppliedAtUtc.HasValue);
            if (sameBaseline && previousVerifiedMatch &&
                (result.Status == TweakAuditStatus.PartiallyApplied || result.Status == TweakAuditStatus.NotApplied) &&
                result.MismatchingComponents > 0)
                result.DriftDetected = true;

            return result;
        }

        static bool IsOptionalComponentMissing(ActivityAuditObservation observation, ActivityValueSnapshot actual)
        {
            if (observation == null || actual == null || !observation.IsOptional) return false;
            if (string.Equals(observation.ResourceType, ActivityResourceType.ScheduledTask, StringComparison.OrdinalIgnoreCase))
                return !actual.Exists;
            if (string.Equals(observation.ResourceType, ActivityResourceType.ServiceStatus, StringComparison.OrdinalIgnoreCase))
                return !actual.Exists;
            if (string.Equals(observation.ResourceType, ActivityResourceType.RegistryValue, StringComparison.OrdinalIgnoreCase))
                return !actual.KeyExists;
            return false;
        }

        static ActivityValueSnapshot CloneValueSnapshot(ActivityValueSnapshot value)
        {
            return value == null ? null : new ActivityValueSnapshot
            {
                KeyExists = value.KeyExists,
                Exists = value.Exists,
                Kind = value.Kind,
                Data = value.Data
            };
        }

        internal static TweakAuditSnapshotFile LoadSnapshot()
        {
            lock (SnapshotSync)
            {
                if (_snapshot != null) return CloneSnapshot(_snapshot);

                try
                {
                    string path = GetSnapshotPath();
                    if (File.Exists(path))
                    {
                        TweakAuditSnapshotFile loaded = JsonConvert.DeserializeObject<TweakAuditSnapshotFile>(File.ReadAllText(path));
                        if (loaded != null)
                        {
                            if (loaded.Entries == null)
                                loaded.Entries = new Dictionary<string, TweakAuditSnapshotEntry>(StringComparer.OrdinalIgnoreCase);
                            foreach (TweakAuditSnapshotEntry entry in loaded.Entries.Values)
                            {
                                if (entry != null && entry.BaselineObservations == null)
                                    entry.BaselineObservations = new List<ActivityAuditObservation>();
                            }
                            _snapshot = loaded;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.LogError("TweakAuditEngine.LoadSnapshot", ex.Message, ex.StackTrace);
                }

                if (_snapshot == null) _snapshot = new TweakAuditSnapshotFile();
                return CloneSnapshot(_snapshot);
            }
        }

        internal static void InvalidateBaseline(string tweakId)
        {
            if (string.IsNullOrWhiteSpace(tweakId)) return;

            string path = GetSnapshotPath();
            if (_snapshot == null && !File.Exists(path)) return;

            TweakAuditSnapshotFile snapshot = LoadSnapshot();
            TweakAuditSnapshotEntry entry;
            if (snapshot.Entries == null || !snapshot.Entries.TryGetValue(tweakId, out entry) || entry == null) return;

            // Any subsequent ON/OFF action can change the system. Invalidate the previous
            // baseline immediately; the next scan must use the new completed activity record.
            entry.ActivityRecordId = null;
            entry.Status = TweakAuditStatus.Unknown.ToString();
            entry.LastFullyAppliedAtUtc = null;
            entry.LastVerifiedComponentsMatchAtUtc = null;
            entry.BaselineComplete = false;
            entry.BaselineHasUnsupportedEffects = false;
            entry.BaselineDefinitionId = null;
            entry.CoverageNote = null;
            entry.BaselineObservations = new List<ActivityAuditObservation>();
            SaveSnapshot(snapshot);
        }

        internal static void SaveSnapshot(TweakAuditSnapshotFile snapshot)
        {
            if (snapshot == null) return;
            lock (SnapshotSync)
            {
                try
                {
                    string path = GetSnapshotPath();
                    string directory = Path.GetDirectoryName(path);
                    Directory.CreateDirectory(directory);
                    snapshot.UpdatedAtUtc = DateTime.UtcNow;
                    if (snapshot.Entries == null)
                        snapshot.Entries = new Dictionary<string, TweakAuditSnapshotEntry>(StringComparer.OrdinalIgnoreCase);

                    string temporaryPath = path + ".tmp";
                    File.WriteAllText(temporaryPath, JsonConvert.SerializeObject(snapshot, Formatting.Indented), new System.Text.UTF8Encoding(false));
                    if (File.Exists(path))
                    {
                        try { File.Replace(temporaryPath, path, null); }
                        catch
                        {
                            File.Copy(temporaryPath, path, true);
                            File.Delete(temporaryPath);
                        }
                    }
                    else
                    {
                        File.Move(temporaryPath, path);
                    }
                    _snapshot = CloneSnapshot(snapshot);
                }
                catch (Exception ex)
                {
                    Logger.LogError("TweakAuditEngine.SaveSnapshot", ex.Message, ex.StackTrace);
                }
            }
        }

        static string GetSnapshotPath()
        {
            return Path.Combine(CoreHelper.CoreFolder, "Activity", "tweak-audit.json");
        }

        static TweakAuditSnapshotFile CloneSnapshot(TweakAuditSnapshotFile source)
        {
            TweakAuditSnapshotFile clone = new TweakAuditSnapshotFile
            {
                SchemaVersion = source.SchemaVersion,
                UpdatedAtUtc = source.UpdatedAtUtc
            };
            if (source.Entries != null)
            {
                foreach (KeyValuePair<string, TweakAuditSnapshotEntry> pair in source.Entries)
                {
                    TweakAuditSnapshotEntry value = pair.Value;
                    if (value == null) continue;
                    clone.Entries[pair.Key] = new TweakAuditSnapshotEntry
                    {
                        ActivityRecordId = value.ActivityRecordId,
                        Status = value.Status,
                        LastScanAtUtc = value.LastScanAtUtc,
                        LastFullyAppliedAtUtc = value.LastFullyAppliedAtUtc,
                        LastVerifiedComponentsMatchAtUtc = value.LastVerifiedComponentsMatchAtUtc,
                        BaselineComplete = value.BaselineComplete,
                        BaselineHasUnsupportedEffects = value.BaselineHasUnsupportedEffects,
                        BaselineDefinitionId = value.BaselineDefinitionId,
                        CoverageNote = value.CoverageNote,
                        BaselineObservations = CloneObservations(value.BaselineObservations)
                    };
                }
            }
            return clone;
        }

        static List<ActivityAuditObservation> CloneObservations(IEnumerable<ActivityAuditObservation> observations)
        {
            List<ActivityAuditObservation> clone = new List<ActivityAuditObservation>();
            if (observations == null) return clone;

            foreach (ActivityAuditObservation item in observations)
            {
                if (item == null) continue;
                ActivityValueSnapshot expected = item.ExpectedState;
                clone.Add(new ActivityAuditObservation
                {
                    Id = item.Id,
                    ResourceType = item.ResourceType,
                    ResourceName = item.ResourceName,
                    ValueName = item.ValueName,
                    RegistryView = item.RegistryView,
                    CapturedAtUtc = item.CapturedAtUtc,
                    IsOptional = item.IsOptional,
                    ExpectedState = expected == null ? null : new ActivityValueSnapshot
                    {
                        KeyExists = expected.KeyExists,
                        Exists = expected.Exists,
                        Kind = expected.Kind,
                        Data = expected.Data
                    }
                });
            }
            return clone;
        }

        static List<ActivityAuditObservation> NormalizeObservations(ActivityRecord record)
        {
            Dictionary<string, ActivityAuditObservation> latest = new Dictionary<string, ActivityAuditObservation>(StringComparer.OrdinalIgnoreCase);
            if (record.AuditObservations != null)
            {
                foreach (ActivityAuditObservation item in record.AuditObservations)
                {
                    if (item == null) continue;
                    string key = ObservationKey(item.ResourceType, item.ResourceName, item.ValueName, item.RegistryView);
                    ActivityAuditObservation current;
                    if (!latest.TryGetValue(key, out current) || item.CapturedAtUtc >= current.CapturedAtUtc)
                        latest[key] = item;
                }
            }

            // Older builds recorded only changed resources. Retain those as partial evidence, but
            // never treat that incomplete set as proof that an entire compound tweak is applied.
            if (record.ResourceChanges != null)
            {
                foreach (ActivityResourceChange change in record.ResourceChanges)
                {
                    if (change == null || change.AppliedState == null) continue;
                    if (!string.Equals(change.ResourceType, ActivityResourceType.RegistryValue, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(change.ResourceType, ActivityResourceType.ServiceStatus, StringComparison.OrdinalIgnoreCase)) continue;

                    string key = ObservationKey(change.ResourceType, change.ResourceName, change.ValueName, change.RegistryView);
                    if (latest.ContainsKey(key)) continue;
                    latest[key] = new ActivityAuditObservation
                    {
                        Id = "legacy-" + (change.Id ?? Guid.NewGuid().ToString("N")),
                        ResourceType = change.ResourceType,
                        ResourceName = change.ResourceName,
                        ValueName = change.ValueName,
                        RegistryView = change.RegistryView,
                        ExpectedState = change.AppliedState,
                        CapturedAtUtc = record.CompletedAtUtc ?? record.StartedAtUtc
                    };
                }
            }

            List<ActivityAuditObservation> normalized = latest.Values.ToList();
            List<string> deletedKeys = normalized
                .Where(item => string.Equals(item.ResourceType, ActivityResourceType.RegistryKey, StringComparison.OrdinalIgnoreCase) &&
                    item.ExpectedState != null && !item.ExpectedState.Exists)
                .Select(item => NormalizeResourceName(item.ResourceName))
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .ToList();

            if (deletedKeys.Count > 0)
            {
                normalized = normalized.Where(item =>
                {
                    // Keep the deletion marker itself; it proves the parent key is absent.
                    if (string.Equals(item.ResourceType, ActivityResourceType.RegistryKey, StringComparison.OrdinalIgnoreCase) &&
                        item.ExpectedState != null && !item.ExpectedState.Exists) return true;
                    if (!string.Equals(item.ResourceType, ActivityResourceType.RegistryValue, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(item.ResourceType, ActivityResourceType.RegistryKey, StringComparison.OrdinalIgnoreCase)) return true;
                    string resourcePath = NormalizeResourceName(item.ResourceName);
                    return !deletedKeys.Any(deletedPath =>
                        string.Equals(resourcePath, deletedPath, StringComparison.OrdinalIgnoreCase) ||
                        resourcePath.StartsWith(deletedPath + "\\", StringComparison.OrdinalIgnoreCase));
                }).ToList();
            }

            return normalized.OrderBy(item => item.CapturedAtUtc).ToList();
        }

        static string ObservationKey(string resourceType, string resourceName, string valueName, string registryView)
        {
            return (resourceType ?? string.Empty) + "|" + (resourceName ?? string.Empty) + "|" +
                (valueName ?? string.Empty) + "|" + (registryView ?? string.Empty);
        }

        static bool HasUnobservedUnsupportedEffects(ActivityRecord record, IList<ActivityAuditObservation> observations)
        {
            if (record.ResourceChanges == null) return false;
            foreach (ActivityResourceChange change in record.ResourceChanges)
            {
                if (change == null || !string.Equals(change.ResourceType, ActivityResourceType.Unsupported, StringComparison.OrdinalIgnoreCase)) continue;

                string details = change.Details ?? string.Empty;
                bool registryKeyDeletion = details.IndexOf("deletes a registry key", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    details.IndexOf("deletes a registry subtree", StringComparison.OrdinalIgnoreCase) >= 0;
                bool registryKeyCreation = details.IndexOf("created a registry key", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    details.IndexOf("registry write created a key", StringComparison.OrdinalIgnoreCase) >= 0;
                bool scheduledTaskDeletion = details.IndexOf("scheduled task definition is not backed up", StringComparison.OrdinalIgnoreCase) >= 0;
                bool scheduledTaskEnabledState = details.IndexOf("current enabled state is captured for audit", StringComparison.OrdinalIgnoreCase) >= 0;
                bool registryValuePreviousStateUnavailable = details.IndexOf("registry value could not be captured before and after the operation", StringComparison.OrdinalIgnoreCase) >= 0;
                bool servicePreviousStateUnavailable = details.IndexOf("previous service state was unavailable, but the applied state was captured for audit", StringComparison.OrdinalIgnoreCase) >= 0;
                bool serviceOriginalRuntimeStateUnavailable = details.IndexOf("original runtime state could not be captured", StringComparison.OrdinalIgnoreCase) >= 0;

                // A value write can prove a newly-created key exists; a key deletion requires
                // an explicit missing-key observation. A task enabled-state observation covers
                // only the enabled setting, never an unobserved running-state side effect.
                bool covered = observations.Any(item =>
                {
                    if (registryValuePreviousStateUnavailable)
                    {
                        return string.Equals(item.ResourceType, ActivityResourceType.RegistryValue, StringComparison.OrdinalIgnoreCase) &&
                            item.ExpectedState != null &&
                            string.Equals(NormalizeResourceName(item.ResourceName + "\\" + item.ValueName),
                                NormalizeResourceName(change.ResourceName), StringComparison.OrdinalIgnoreCase);
                    }

                    if (!string.Equals(NormalizeResourceName(item.ResourceName), NormalizeResourceName(change.ResourceName), StringComparison.OrdinalIgnoreCase))
                        return false;

                    if (registryKeyDeletion)
                        return string.Equals(item.ResourceType, ActivityResourceType.RegistryKey, StringComparison.OrdinalIgnoreCase) &&
                            item.ExpectedState != null && !item.ExpectedState.Exists;

                    if (registryKeyCreation)
                        return string.Equals(item.ResourceType, ActivityResourceType.RegistryKey, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(item.ResourceType, ActivityResourceType.RegistryValue, StringComparison.OrdinalIgnoreCase);

                    if (scheduledTaskDeletion)
                        return string.Equals(item.ResourceType, ActivityResourceType.ScheduledTask, StringComparison.OrdinalIgnoreCase) &&
                            item.ExpectedState != null && !item.ExpectedState.Exists;

                    if (scheduledTaskEnabledState)
                        return string.Equals(item.ResourceType, ActivityResourceType.ScheduledTask, StringComparison.OrdinalIgnoreCase) &&
                            item.ExpectedState != null && item.ExpectedState.Exists &&
                            string.Equals(item.ExpectedState.Kind, "ScheduledTask", StringComparison.OrdinalIgnoreCase);

                    if (servicePreviousStateUnavailable || serviceOriginalRuntimeStateUnavailable)
                        return string.Equals(item.ResourceType, ActivityResourceType.ServiceStatus, StringComparison.OrdinalIgnoreCase) &&
                            item.ExpectedState != null &&
                            string.Equals(NormalizeResourceName(item.ResourceName),
                                NormalizeResourceName(change.ResourceName), StringComparison.OrdinalIgnoreCase);

                    return false;
                });
                if (!covered) return true;
            }
            return false;
        }


        static bool AuditStateEquals(ActivityAuditObservation observation, ActivityValueSnapshot expected, ActivityValueSnapshot actual)
        {
            if (observation != null &&
                string.Equals(observation.ResourceType, ActivityResourceType.RegistryValue, StringComparison.OrdinalIgnoreCase) &&
                expected != null && actual != null && !expected.Exists && !actual.Exists)
            {
                // A delete-value tweak targets the absence of the value. The containing key may
                // legitimately be created later by Windows or another application without
                // reintroducing that value, so key existence is not part of this value's intent.
                return true;
            }

            return ActivityLogService.ValueEquals(expected, actual);
        }

        static string NormalizeResourceName(string value)
        {
            return (value ?? string.Empty).Trim().TrimEnd('\\').Replace('/', '\\');
        }

        static string BuildUnknownDetails(IList<TweakAuditComponentResult> components, bool unsupportedEffects, string baselineMessage)
        {
            if (unsupportedEffects)
                return TweakAuditText.Get("tweakAuditUnknownDetails",
                    "This tweak also changes resources that Optimizer cannot inspect reliably. Its full state cannot be confirmed.");
            if (!string.IsNullOrWhiteSpace(baselineMessage)) return baselineMessage;
            return TweakAuditText.Get("tweakAuditUnknownDetails",
                "Optimizer could not inspect every component reliably. No repair status is assumed.");
        }

        static ActivityValueSnapshot CaptureCurrentState(ActivityAuditObservation observation, ScheduledTaskAuditReader taskReader, out string failureReason)
        {
            failureReason = null;
            if (observation == null)
            {
                failureReason = TweakAuditText.Get("taDetailsNullObservation", "The audit definition contained an empty component.");
                return null;
            }

            try
            {
                switch (observation.ResourceType ?? string.Empty)
                {
                    case ActivityResourceType.RegistryValue:
                        return CaptureRegistryValue(observation.ResourceName, observation.ValueName, observation.RegistryView, out failureReason);
                    case ActivityResourceType.RegistryKey:
                        return CaptureRegistryKey(observation.ResourceName, observation.RegistryView, out failureReason);
                    case ActivityResourceType.ServiceStatus:
                        return CaptureServiceState(observation.ResourceName, out failureReason);
                    case ActivityResourceType.ScheduledTask:
                        if (taskReader == null)
                        {
                            failureReason = TweakAuditText.Get("taDetailsTaskReaderUnavailable", "Task Scheduler inspection was not initialized.");
                            return null;
                        }
                        return taskReader.Capture(observation.ResourceName, out failureReason);
                    case "BcdSetting":
                        return CaptureBcdSetting(observation.ResourceName, out failureReason);
                    case "NtfsLastAccess":
                        return CaptureNtfsLastAccess(out failureReason);
                    case "OneDriveInstallation":
                        return CaptureOneDriveInstallation(out failureReason);
                    case "SmbServerProtocol":
                        return CaptureSmbServerProtocol(observation.ResourceName, out failureReason);
                    case "SmbClientDependency":
                        return CaptureSmbClientDependency(observation.ResourceName, observation.ValueName, out failureReason);
                    case "SvcHostProcessSplitting":
                        return CaptureSvcHostProcessSplitting(out failureReason);
                    default:
                        failureReason = string.Format(TweakAuditText.Get("taDetailsUnsupportedResource", "No inspector is registered for resource type '{0}'."), observation.ResourceType);
                        return null;
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                failureReason = TweakAuditText.Get("taDetailsAccessDenied", "Access was denied while reading this system setting.") + " " + ex.Message;
                return null;
            }
            catch (SecurityException ex)
            {
                failureReason = TweakAuditText.Get("taDetailsAccessDenied", "Access was denied while reading this system setting.") + " " + ex.Message;
                return null;
            }
            catch (Exception ex)
            {
                failureReason = ex.Message;
                return null;
            }
        }

        static ActivityValueSnapshot CaptureRegistryValue(string fullKeyPath, string valueName, string registryViewName, out string failureReason)
        {
            failureReason = null;
            RegistryHive hive;
            string subKey;
            RegistryView view;
            if (!TryResolveRegistryPath(fullKeyPath, registryViewName, out hive, out subKey, out view))
            {
                failureReason = TweakAuditText.Get("taDetailsInvalidRegistryPath", "The registry path or registry view is not valid.");
                return null;
            }

            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = string.IsNullOrEmpty(subKey) ? root : root.OpenSubKey(subKey, false))
                {
                    if (key == null)
                        return new ActivityValueSnapshot { KeyExists = false, Exists = false, Kind = string.Empty, Data = string.Empty };
                    string normalizedName = valueName ?? string.Empty;
                    if (!key.GetValueNames().Any(name => string.Equals(name, normalizedName, StringComparison.OrdinalIgnoreCase)))
                        return new ActivityValueSnapshot { KeyExists = true, Exists = false, Kind = string.Empty, Data = string.Empty };
                    RegistryValueKind kind = key.GetValueKind(normalizedName);
                    object value = key.GetValue(normalizedName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    return new ActivityValueSnapshot
                    {
                        KeyExists = true,
                        Exists = true,
                        Kind = kind.ToString(),
                        Data = SerializeRegistryValue(value, kind)
                    };
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                failureReason = TweakAuditText.Get("taDetailsAccessDenied", "Access was denied while reading this system setting.") + " " + ex.Message;
                return null;
            }
            catch (SecurityException ex)
            {
                failureReason = TweakAuditText.Get("taDetailsAccessDenied", "Access was denied while reading this system setting.") + " " + ex.Message;
                return null;
            }
            catch (Exception ex)
            {
                failureReason = TweakAuditText.Get("taDetailsRegistryFailure", "The registry value could not be read.") + " " + ex.Message;
                return null;
            }
        }

        static ActivityValueSnapshot CaptureRegistryKey(string fullKeyPath, string registryViewName, out string failureReason)
        {
            failureReason = null;
            RegistryHive hive;
            string subKey;
            RegistryView view;
            if (!TryResolveRegistryPath(fullKeyPath, registryViewName, out hive, out subKey, out view))
            {
                failureReason = TweakAuditText.Get("taDetailsInvalidRegistryPath", "The registry path or registry view is not valid.");
                return null;
            }
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = string.IsNullOrEmpty(subKey) ? root : root.OpenSubKey(subKey, false))
                {
                    bool exists = key != null;
                    return new ActivityValueSnapshot { KeyExists = exists, Exists = exists, Kind = "RegistryKey", Data = string.Empty };
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                failureReason = TweakAuditText.Get("taDetailsAccessDenied", "Access was denied while reading this system setting.") + " " + ex.Message;
                return null;
            }
            catch (Exception ex)
            {
                failureReason = TweakAuditText.Get("taDetailsRegistryFailure", "The registry key could not be read.") + " " + ex.Message;
                return null;
            }
        }

        static bool TryResolveRegistryPath(string fullKeyPath, string registryViewName, out RegistryHive hive, out string subKey, out RegistryView view)
        {
            hive = RegistryHive.LocalMachine;
            subKey = null;
            view = RegistryView.Default;
            if (!string.IsNullOrWhiteSpace(registryViewName))
                Enum.TryParse<RegistryView>(registryViewName, true, out view);
            if (string.IsNullOrWhiteSpace(fullKeyPath)) return false;
            int separator = fullKeyPath.IndexOf('\\');
            string root = separator < 0 ? fullKeyPath : fullKeyPath.Substring(0, separator);
            if (separator >= 0) subKey = fullKeyPath.Substring(separator + 1);
            switch (root.ToUpperInvariant())
            {
                case "HKEY_LOCAL_MACHINE": case "HKLM": hive = RegistryHive.LocalMachine; return true;
                case "HKEY_CURRENT_USER": case "HKCU": hive = RegistryHive.CurrentUser; return true;
                case "HKEY_CLASSES_ROOT": case "HKCR": hive = RegistryHive.ClassesRoot; return true;
                case "HKEY_USERS": case "HKU": hive = RegistryHive.Users; return true;
                case "HKEY_CURRENT_CONFIG": case "HKCC": hive = RegistryHive.CurrentConfig; return true;
                default: return false;
            }
        }

        static string SerializeRegistryValue(object value, RegistryValueKind kind)
        {
            if (value == null) return string.Empty;
            switch (kind)
            {
                case RegistryValueKind.Binary:
                case RegistryValueKind.None:
                    return Convert.ToBase64String(value as byte[] ?? new byte[0]);
                case RegistryValueKind.MultiString:
                    return JsonConvert.SerializeObject(value as string[] ?? new string[0]);
                case RegistryValueKind.DWord:
                    return Convert.ToInt32(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                case RegistryValueKind.QWord:
                    return Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        }

        static ActivityValueSnapshot CaptureServiceState(string serviceName, out string failureReason)
        {
            failureReason = null;
            if (string.IsNullOrWhiteSpace(serviceName))
            {
                failureReason = TweakAuditText.Get("taDetailsInvalidServiceName", "The service name is empty.");
                return null;
            }
            try
            {
                using (ServiceController controller = new ServiceController(serviceName))
                {
                    controller.Refresh();
                    ServiceControllerStatus status = controller.Status;
                    return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "ServiceStatus", Data = status.ToString() };
                }
            }
            catch (InvalidOperationException ex)
            {
                // A failed Status lookup is not proof that the service is absent. Confirm absence
                // independently through the Service Control Manager; if that query fails or the
                // service is present, preserve Unknown instead of inventing a missing state.
                bool installed;
                string probeError;
                if (!TryIsServiceInstalled(serviceName, out installed, out probeError))
                {
                    failureReason = TweakAuditText.Get("taDetailsServiceFailure", "The service state could not be queried.") + " " + ex.Message + " " + probeError;
                    return null;
                }

                if (!installed)
                    return new ActivityValueSnapshot { KeyExists = true, Exists = false, Kind = "ServiceStatus", Data = string.Empty };

                failureReason = TweakAuditText.Get("taDetailsServiceFailure", "The service state could not be queried.") + " " + ex.Message;
                Logger.LogError("TweakAuditEngine.CaptureServiceState", failureReason, ex.StackTrace);
                return null;
            }
            catch (Win32Exception ex)
            {
                failureReason = TweakAuditText.Get("taDetailsServiceFailure", "The service state could not be queried.") + " " + ex.Message;
                return null;
            }
            catch (UnauthorizedAccessException ex)
            {
                failureReason = TweakAuditText.Get("taDetailsAccessDenied", "Access was denied while reading this system setting.") + " " + ex.Message;
                return null;
            }
            catch (Exception ex)
            {
                failureReason = TweakAuditText.Get("taDetailsServiceFailure", "The service state could not be queried.") + " " + ex.Message;
                return null;
            }
        }

        static bool TryIsServiceInstalled(string serviceName, out bool installed, out string failureReason)
        {
            installed = false;
            failureReason = null;
            ServiceController[] services = null;
            try
            {
                services = ServiceController.GetServices();
                installed = services.Any(service => string.Equals(service.ServiceName, serviceName, StringComparison.OrdinalIgnoreCase));
                return true;
            }
            catch (Exception ex)
            {
                failureReason = ex.Message;
                Logger.LogError("TweakAuditEngine.TryIsServiceInstalled", ex.Message, ex.StackTrace);
                return false;
            }
            finally
            {
                if (services != null)
                {
                    foreach (ServiceController service in services)
                    {
                        if (service == null) continue;
                        try { service.Dispose(); } catch { }
                    }
                }
            }
        }

        static ActivityValueSnapshot CaptureBcdSetting(string settingName, out string failureReason)
        {
            failureReason = null;
            string output;
            string error;
            if (!RunReadOnlyProcess(GetNativeSystemExecutablePath("bcdedit.exe"), "/enum {current}", 12000, out output, out error))
            {
                failureReason = TweakAuditText.Get("taDetailsBcdFailure", "The current boot configuration could not be queried.") + " " + error;
                return null;
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                failureReason = TweakAuditText.Get("taDetailsBcdFailure", "The current boot configuration could not be queried; bcdedit returned no output.");
                return null;
            }

            Match match = Regex.Match(output, @"(?im)^\s*" + Regex.Escape(settingName ?? string.Empty) + @"\s+([^\r\n]+?)\s*$");
            if (!match.Success)
                return new ActivityValueSnapshot { KeyExists = true, Exists = false, Kind = "BcdSetting", Data = string.Empty };
            return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "BcdSetting", Data = match.Groups[1].Value.Trim() };
        }

        static ActivityValueSnapshot CaptureNtfsLastAccess(out string failureReason)
        {
            failureReason = null;
            string output;
            string error;
            if (!RunReadOnlyProcess(GetNativeSystemExecutablePath("fsutil.exe"), "behavior query disablelastaccess", 12000, out output, out error))
            {
                failureReason = TweakAuditText.Get("taDetailsNtfsFailure", "The NTFS last-access setting could not be queried.") + " " + error;
                return null;
            }
            Match match = Regex.Match(output ?? string.Empty, @"(?im)DisableLastAccess(?:Update)?\s*=\s*(\d+)");
            if (!match.Success)
            {
                failureReason = TweakAuditText.Get("taDetailsNtfsParseFailure", "fsutil completed, but its output did not contain a recognizable DisableLastAccessUpdate value.");
                return null;
            }
            return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "NtfsLastAccess", Data = match.Groups[1].Value };
        }

        static ActivityValueSnapshot CaptureOneDriveInstallation(out string failureReason)
        {
            failureReason = null;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            if (string.IsNullOrWhiteSpace(local) || string.IsNullOrWhiteSpace(programFiles) ||
                (Environment.Is64BitOperatingSystem && string.IsNullOrWhiteSpace(programFilesX86)))
            {
                failureReason = TweakAuditText.Get("taDetailsOneDriveDirectoryFailure", "OneDrive installation locations could not be resolved reliably.");
                return null;
            }

            List<string> candidates = new List<string>();
            string basePath = Path.Combine(local, "Microsoft", "OneDrive");
            bool baseExists;
            if (!TryGetPathExists(basePath, out baseExists, out failureReason))
            {
                failureReason = TweakAuditText.Get("taDetailsOneDriveDirectoryFailure", "OneDrive installation paths could not be inspected.") + " " + failureReason;
                return null;
            }

            if (baseExists)
            {
                candidates.Add(Path.Combine(basePath, "OneDrive.exe"));
                try
                {
                    foreach (string versionDirectory in Directory.GetDirectories(basePath, "*", SearchOption.TopDirectoryOnly))
                        candidates.Add(Path.Combine(versionDirectory, "OneDrive.exe"));
                }
                catch (Exception ex)
                {
                    failureReason = TweakAuditText.Get("taDetailsOneDriveDirectoryFailure", "OneDrive version directories could not be enumerated.") + " " + ex.Message;
                    return null;
                }
            }

            candidates.Add(Path.Combine(programFiles, "Microsoft OneDrive", "OneDrive.exe"));
            if (!string.IsNullOrWhiteSpace(programFilesX86))
                candidates.Add(Path.Combine(programFilesX86, "Microsoft OneDrive", "OneDrive.exe"));

            foreach (string candidate in candidates)
            {
                bool exists;
                if (!TryGetPathExists(candidate, out exists, out failureReason))
                {
                    failureReason = TweakAuditText.Get("taDetailsOneDriveDirectoryFailure", "OneDrive installation paths could not be inspected.") + " " + failureReason;
                    return null;
                }

                if (exists)
                    return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "OneDriveInstallation", Data = "Installed" };
            }

            return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "OneDriveInstallation", Data = "NotInstalled" };
        }

        static bool TryGetPathExists(string path, out bool exists, out string failureReason)
        {
            exists = false;
            failureReason = null;
            try
            {
                File.GetAttributes(path);
                exists = true;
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
                failureReason = TweakAuditText.Get("taDetailsAccessDenied", "Access was denied while reading this system setting.") + " " + ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                failureReason = ex.Message;
                return false;
            }
        }

        static ActivityValueSnapshot CaptureSvcHostProcessSplitting(out string failureReason)
        {
            failureReason = null;
            bool enabled;
            if (!Utilities.TryGetSvcHostProcessSplittingState(out _, out enabled, out failureReason))
            {
                failureReason = TweakAuditText.Get("taDetailsRegistryFailure", "The service-host splitting configuration could not be read.") + " " + failureReason;
                return null;
            }

            return new ActivityValueSnapshot
            {
                KeyExists = true,
                Exists = true,
                Kind = "SvcHostProcessSplitting",
                Data = enabled ? "Enabled" : "Disabled"
            };
        }

        static ActivityValueSnapshot CaptureSmbServerProtocol(string protocol, out string failureReason)
        {
            failureReason = null;
            if (protocol != "1" && protocol != "2")
            {
                failureReason = TweakAuditText.Get("taDetailsSmbInvalidProtocol", "The SMB protocol identifier is invalid.");
                return null;
            }

            Version os = Environment.OSVersion.Version;
            if (os.Major < 6 || (os.Major == 6 && os.Minor <= 1))
            {
                string path = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters";
                string valueName = "SMB" + protocol;
                string registryFailure;
                ActivityValueSnapshot registryValue = CaptureRegistryValue(path, valueName, RegistryView.Default.ToString(), out registryFailure);
                if (registryValue == null) { failureReason = registryFailure; return null; }
                bool disabled = registryValue.Exists && string.Equals(registryValue.Data, "0", StringComparison.OrdinalIgnoreCase);
                bool enabled = registryValue.Exists && string.Equals(registryValue.Data, "1", StringComparison.OrdinalIgnoreCase);
                if (!registryValue.Exists) enabled = true; // SMB server protocol defaults to enabled on these legacy client releases.
                return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "SmbServerProtocol", Data = disabled ? "Disabled" : enabled ? "Enabled" : "Unknown" };
            }

            string ps = "try { $c = Get-SmbServerConfiguration -ErrorAction Stop; if ($c.EnableSMB" + protocol + "Protocol) { 'Enabled' } else { 'Disabled' } } catch { [Console]::Error.WriteLine($_.Exception.Message); exit 1 }";
            string arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + ps.Replace("\"", "\\\"") + "\"";
            string stdout;
            string stderr;
            string powershell = GetNativeSystemExecutablePath(Path.Combine("WindowsPowerShell", "v1.0", "powershell.exe"));
            if (!RunReadOnlyProcess(powershell, arguments, 15000, out stdout, out stderr))
            {
                failureReason = TweakAuditText.Get("taDetailsSmbQueryFailure", "SMB server configuration could not be queried. Run Optimizer elevated or verify that the SMB cmdlets are available.") + " " + stderr;
                return null;
            }
            string value = (stdout ?? string.Empty).Trim();
            if (!string.Equals(value, "Enabled", StringComparison.OrdinalIgnoreCase) && !string.Equals(value, "Disabled", StringComparison.OrdinalIgnoreCase))
            {
                failureReason = TweakAuditText.Get("taDetailsSmbParseFailure", "The SMB configuration query returned an unexpected result.") + " " + value;
                return null;
            }
            return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "SmbServerProtocol", Data = value };
        }

        static ActivityValueSnapshot CaptureSmbClientDependency(string serviceKeyPath, string dependencyServiceName, out string failureReason)
        {
            failureReason = null;
            string registryFailure;
            ActivityValueSnapshot dependencies = CaptureRegistryValue(serviceKeyPath, "DependOnService", RegistryView.Default.ToString(), out registryFailure);
            if (dependencies == null) { failureReason = registryFailure; return null; }
            if (!dependencies.KeyExists || !dependencies.Exists)
            {
                failureReason = TweakAuditText.Get("taDetailsSmbDependencyFailure", "The LanmanWorkstation dependency list could not be read.");
                return null;
            }
            string[] values;
            try { values = JsonConvert.DeserializeObject<string[]>(dependencies.Data ?? "[]") ?? new string[0]; }
            catch (Exception ex) { failureReason = TweakAuditText.Get("taDetailsSmbDependencyFailure", "The LanmanWorkstation dependency list could not be read.") + " " + ex.Message; return null; }
            bool present = values.Any(value => string.Equals(value, dependencyServiceName, StringComparison.OrdinalIgnoreCase));
            return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "SmbClientDependency", Data = present ? "Present" : "Absent" };
        }

        static string GetNativeSystemExecutablePath(string relativePath)
        {
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string systemDirectory = Environment.Is64BitOperatingSystem && !Environment.Is64BitProcess
                ? Path.Combine(windows, "Sysnative")
                : Path.Combine(windows, "System32");
            return Path.Combine(systemDirectory, relativePath ?? string.Empty);
        }

        static bool RunReadOnlyProcess(string executable, string arguments, int timeoutMilliseconds, out string standardOutput, out string standardError)
        {
            standardOutput = string.Empty;
            standardError = string.Empty;
            try
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process process = new Process { StartInfo = startInfo })
                {
                    if (!process.Start())
                    {
                        standardError = TweakAuditText.Get("taDetailsProcessStartFailure", "The read-only query process could not be started.");
                        return false;
                    }
                    Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
                    Task<string> stderrTask = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(timeoutMilliseconds))
                    {
                        try { process.Kill(); } catch { }
                        standardError = TweakAuditText.Get("taDetailsQueryTimeout", "The query timed out.");
                        return false;
                    }
                    process.WaitForExit();
                    standardOutput = stdoutTask.GetAwaiter().GetResult();
                    standardError = stderrTask.GetAwaiter().GetResult();
                    if (process.ExitCode != 0)
                    {
                        standardError = string.IsNullOrWhiteSpace(standardError) ? "Exit code " + process.ExitCode : standardError.Trim();
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                standardError = ex.Message;
                return false;
            }
        }
    }

    /// <summary>
    /// Declarative expected-state probes derived from the corresponding toggle implementation.
    /// These definitions make the first audit useful without requiring retained Activity Logs.
    /// Registry values and task/service states are observed read-only; unsupported side effects are
    /// explicitly marked as partial verification instead of silently claiming full coverage.
    /// </summary>
    internal static class TweakAuditDefinitions {
        sealed class Definition {
            internal readonly List<ActivityAuditObservation> Observations = new List<ActivityAuditObservation>();
            internal bool Complete = true;
            internal string CoverageNote;
        }

        static readonly Dictionary<string, Definition> Definitions = Build();

        internal static bool TryCreate(string controlName, SystemProfile profile,
            out List<ActivityAuditObservation> observations, out bool complete, out string coverageNote, out string definitionId)
        {
            observations = new List<ActivityAuditObservation>();
            complete = false;
            coverageNote = GetCoverageNote(controlName);
            definitionId = null;
            if (string.IsNullOrWhiteSpace(controlName)) return false;

            if (string.Equals(controlName, "mouseWheelSw", StringComparison.OrdinalIgnoreCase))
                return TryCreateMouseWheel(profile, out observations, out complete, out coverageNote, out definitionId);

            Definition definition;
            if (!Definitions.TryGetValue(controlName, out definition)) return false;

            foreach (ActivityAuditObservation observation in definition.Observations)
            {
                // The two additional Defender telemetry policies are only written on Windows 10+.
                if (string.Equals(controlName, "defenderTelemetrySw", StringComparison.OrdinalIgnoreCase) &&
                    profile != null && profile.Windows != null && profile.Windows.OptimizerVersion < WindowsVersion.Windows10 &&
                    (string.Equals(observation.ValueName, "DisableBlockAtFirstSeen", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(observation.ValueName, "MpEnablePus", StringComparison.OrdinalIgnoreCase)))
                    continue;

                observations.Add(CloneObservation(observation));
            }

            if (observations.Count == 0) return false;
            complete = definition.Complete;
            coverageNote = GetCoverageNote(controlName);
            string osVersion = profile == null || profile.Windows == null ? "unknown" : profile.Windows.OptimizerVersion.ToString();
            string osBuild = profile == null || profile.Windows == null || !profile.Windows.Build.HasValue ? "unknown" : profile.Windows.Build.Value.ToString(CultureInfo.InvariantCulture);
            definitionId = "builtin:" + controlName + ":1:" + osVersion + ":" + osBuild;
            return true;
        }

        internal static string GetCoverageNote(string controlName)
        {
            if (string.Equals(controlName, "svcHostSplittingToggle", StringComparison.OrdinalIgnoreCase))
                return TweakAuditText.Get("taDetailsPartialCoverage", "The configured split threshold can be inspected, but the live service-host process layout cannot be verified until Windows restarts.") + " " +
                    TweakAuditText.Get("restartAndApply", "Restart to apply changes.");

            Definition definition;
            if (!string.IsNullOrWhiteSpace(controlName) && Definitions.TryGetValue(controlName, out definition) &&
                !string.IsNullOrWhiteSpace(definition.CoverageNote))
                return definition.CoverageNote;

            if (string.Equals(controlName, "hpetSw", StringComparison.OrdinalIgnoreCase))
                return "The tweak modifies Boot Configuration Data (BCD). The read-only bcdedit query is used to verify both expected boot settings.";
            if (string.Equals(controlName, "uODSw", StringComparison.OrdinalIgnoreCase))
                return "The audit checks for the OneDrive client executable. It does not inspect user-owned files, cloud synchronization state, or whether every legacy component was removed.";
            if (string.Equals(controlName, "ntfsStampSw", StringComparison.OrdinalIgnoreCase))
                return "The tweak changes NTFS last-access behavior with fsutil. The audit verifies the effective value returned by the read-only fsutil query.";
            if (string.Equals(controlName, "smb1Sw", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(controlName, "smb2Sw", StringComparison.OrdinalIgnoreCase))
                return "The audit checks SMB server configuration, client driver startup, and the LanmanWorkstation dependency list. A failed PowerShell/SMB query is reported with its reason.";
            return TweakAuditText.Get("tweakAuditUnknownDetails", "No built-in expected-state definition is available for this tweak. A successful historical apply record is required to inspect it safely.");
        }

        static Dictionary<string, Definition> Build()
        {
            Dictionary<string, Definition> definitions = new Dictionary<string, Definition>(StringComparer.OrdinalIgnoreCase);

            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "accesssolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "olksolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "onenotesolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "pptsolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "projectsolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "publishersolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "visiosolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "wdsolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedapplications", "xlsolution", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedsolutiontypes", "agave", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedsolutiontypes", "appaddins", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedsolutiontypes", "comaddins", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedsolutiontypes", "documentfiles", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Policies\\microsoft\\office\\16.0\\osm\\preventedsolutiontypes", "templatefiles", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\15.0\\Outlook\\Options\\Mail", "EnableLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\15.0\\Outlook\\Options\\Calendar", "EnableCalendarLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\15.0\\Word\\Options", "EnableLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Office\\15.0\\OSM", "EnableLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Office\\15.0\\OSM", "EnableUpload", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\15.0\\Common", "QMEnable", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\15.0\\Common\\Feedback", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\16.0\\Outlook\\Options\\Mail", "EnableLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\16.0\\Outlook\\Options\\Calendar", "EnableCalendarLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\16.0\\Word\\Options", "EnableLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Office\\16.0\\OSM", "EnableLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Office\\16.0\\OSM", "EnableUpload", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\16.0\\Common\\ClientTelemetry", "DisableTelemetry", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\16.0\\Common\\ClientTelemetry", "VerboseLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\16.0\\Common", "QMEnable", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\16.0\\Common\\Feedback", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\Common\\ClientTelemetry", "DisableTelemetry", "DWord", "1", false);
            AddRegistryValue(definitions, "officeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Office\\Common\\ClientTelemetry", "VerboseLogging", "DWord", "0", false);
            AddScheduledTask(definitions, "officeTelemetrySw", "\\Microsoft\\Office\\OfficeTelemetryAgentFallBack2016", false, true);
            AddScheduledTask(definitions, "officeTelemetrySw", "\\Microsoft\\Office\\OfficeTelemetryAgentLogOn2016", false, true);
            AddScheduledTask(definitions, "officeTelemetrySw", "\\Microsoft\\Office\\OfficeTelemetryAgentFallBack", false, true);
            AddScheduledTask(definitions, "officeTelemetrySw", "\\Microsoft\\Office\\OfficeTelemetryAgentLogOn", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Customer Experience Improvement Program\\Consolidator", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Customer Experience Improvement Program\\BthSQM", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Customer Experience Improvement Program\\KernelCeipTask", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Customer Experience Improvement Program\\UsbCeip", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Customer Experience Improvement Program\\Uploader", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Application Experience\\Microsoft Compatibility Appraiser", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Application Experience\\ProgramDataUpdater", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Application Experience\\StartupAppTask", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\DiskDiagnostic\\Microsoft-Windows-DiskDiagnosticDataCollector", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\DiskDiagnostic\\Microsoft-Windows-DiskDiagnosticResolver", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Power Efficiency Diagnostics\\AnalyzeSystem", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Shell\\FamilySafetyMonitor", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Shell\\FamilySafetyRefresh", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Shell\\FamilySafetyUpload", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Autochk\\Proxy", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Maintenance\\WinSAT", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Application Experience\\AitAgent", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Windows Error Reporting\\QueueReporting", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\CloudExperienceHost\\CreateObjectTask", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\DiskFootprint\\Diagnostics", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\FileHistory\\File History (maintenance mode)", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\PI\\Sqm-Tasks", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\NetTrace\\GatherNetworkInfo", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\AppID\\SmartScreenSpecific", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\WindowsUpdate\\Automatic App Update", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\HelloFace\\FODCleanupTask", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Feedback\\Siuf\\DmClient", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Feedback\\Siuf\\DmClientOnScenarioDownload", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Application Experience\\PcaPatchDbTask", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Device Information\\Device", false, true);
            AddScheduledTask(definitions, "telemetryTasksSw", "\\Microsoft\\Windows\\Device Information\\Device User", false, true);
            SetCoverage(definitions, "telemetryTasksSw", "This toggle also applies ACL/permission changes to Windows components. The current audit verifies scheduled-task enabled states, but does not validate every ACL change.");
            AddRegistryValue(definitions, "defenderTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows Defender\\Spynet", "SpynetReporting", "DWord", "0", false);
            AddRegistryValue(definitions, "defenderTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows Defender\\Spynet", "SubmitSamplesConsent", "DWord", "2", false);
            AddRegistryValue(definitions, "defenderTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\MRT", "DontReportInfectionInformation", "DWord", "1", false);
            AddRegistryValue(definitions, "defenderTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows Defender\\Spynet", "DisableBlockAtFirstSeen", "DWord", "1", false);
            AddRegistryValue(definitions, "defenderTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows Defender\\MpEngine", "MpEnablePus", "DWord", "0", false);
            AddRegistryValue(definitions, "superfetchSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\SysMain", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "superfetchSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters", "EnableSuperfetch", "DWord", "0", false);
            AddRegistryValue(definitions, "superfetchSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters", "EnablePrefetcher", "DWord", "0", false);
            AddRegistryValue(definitions, "superfetchSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Memory Management\\PrefetchParameters", "SfTracingState", "DWord", "1", false);
            AddServiceStatus(definitions, "superfetchSw", "SysMain", "Stopped", true);
            AddRegistryValue(definitions, "homegroupSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\HomeGroup", "DisableHomeGroup", "DWord", "1", false);
            AddRegistryValue(definitions, "homegroupSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\HomeGroupListener", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "homegroupSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\HomeGroupProvider", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "homegroupSw", "HomeGroupListener", "Stopped", true);
            AddServiceStatus(definitions, "homegroupSw", "HomeGroupProvider", "Stopped", true);
            AddRegistryValue(definitions, "reportingSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Error Reporting", "Disabled", "DWord", "1", false);
            AddRegistryValue(definitions, "reportingSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\PCHealth\\ErrorReporting", "DoReport", "DWord", "0", false);
            AddRegistryValue(definitions, "reportingSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\Windows Error Reporting", "Disabled", "DWord", "1", false);
            AddRegistryValue(definitions, "reportingSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\WerSvc", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "reportingSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\wercplsupport", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "reportingSw", "WerSvc", "Stopped", true);
            AddServiceStatus(definitions, "reportingSw", "wercplsupport", "Stopped", true);
            AddRegistryValue(definitions, "mediaSharingSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\WMPNetworkSvc", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "mediaSharingSw", "WMPNetworkSvc", "Stopped", true);
            AddRegistryValue(definitions, "printSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\Spooler", "Start", "DWord", "3", false);
            AddServiceStatus(definitions, "printSw", "Spooler", "Stopped", true);
            AddRegistryValue(definitions, "systemRestoreSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows NT\\SystemRestore", "DisableSR", "DWord", "1", false);
            AddRegistryValue(definitions, "systemRestoreSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows NT\\SystemRestore", "DisableConfig", "DWord", "1", false);
            AddServiceStatus(definitions, "systemRestoreSw", "VSS", "Stopped", true);
            SetCoverage(definitions, "systemRestoreSw", "This toggle disables System Restore and invokes a one-time deletion of existing restore points. The registry and VSS service state are inspectable, but the prior restore-point deletion cannot be verified as a persistent setting.");
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoComplete", "Append Completion", "String", "yes", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\AutoComplete", "AutoSuggest", "String", "yes", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\CrashControl", "CrashDumpEnabled", "DWord", "3", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\System\\CurrentControlSet\\Control\\Remote Assistance", "fAllowToGetHelp", "DWord", "0", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "DisallowShaking", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CLASSES_ROOT\\AllFilesystemObjects\\shellex\\ContextMenuHandlers\\Copy To", "", "String", "{C2FBB630-2971-11D1-A18C-00C04FD75D13}", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CLASSES_ROOT\\AllFilesystemObjects\\shellex\\ContextMenuHandlers\\Move To", "", "String", "{C2FBB631-2971-11D1-A18C-00C04FD75D13}", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Control Panel\\Desktop", "AutoEndTasks", "String", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Control Panel\\Desktop", "HungAppTimeout", "String", "1000", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Control Panel\\Desktop", "WaitToKillAppTimeout", "String", "2000", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Control Panel\\Desktop", "LowLevelHooksTimeout", "String", "1000", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoLowDiskSpaceChecks", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "LinkResolveIgnoreLinkInfo", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoResolveSearch", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoResolveTrack", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "NoInternetOpenWith", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control", "WaitToKillServiceTimeout", "String", "2000", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\DiagTrack", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\diagsvc", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\diagnosticshub.standardcollector.service", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\dmwappushservice", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "HideFileExt", "DWord", "0", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "Hidden", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "SystemResponsiveness", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "NoLazyMode", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", "AlwaysOn", "DWord", "1", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "GPU Priority", "DWord", "8", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Priority", "DWord", "6", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "Scheduling Category", "String", "High", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Games", "SFIO Priority", "String", "High", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\WOW6432Node\\Microsoft\\Windows Media Foundation", "EnableFrameServerMode", "DWord", "0", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Low Latency", "GPU Priority", "DWord", "0", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Low Latency", "Priority", "DWord", "8", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Low Latency", "Scheduling Category", "String", "Medium", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile\\Tasks\\Low Latency", "SFIO Priority", "String", "High", false);
            AddRegistryValue(definitions, "performanceSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\RemoteRegistry", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "performanceSw", "DiagTrack", "Stopped", true);
            AddServiceStatus(definitions, "performanceSw", "diagsvc", "Stopped", true);
            AddServiceStatus(definitions, "performanceSw", "diagnosticshub.standardcollector.service", "Stopped", true);
            AddServiceStatus(definitions, "performanceSw", "dmwappushservice", "Stopped", true);
            AddRegistryValue(definitions, "noMenuDelaySw", "HKEY_CURRENT_USER\\Control Panel\\Desktop", "MenuShowDelay", "String", "0", false);
            AddRegistryValue(definitions, "noMenuDelaySw", "HKEY_CURRENT_USER\\Control Panel\\Mouse", "MouseHoverTime", "String", "0", false);
            AddRegistryValue(definitions, "allTrayIconsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer", "EnableAutoTray", "DWord", "0", false);
            AddRegistryValue(definitions, "networkSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Psched", "NonBestEffortLimit", "DWord", "0", false);
            AddRegistryValue(definitions, "spellSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\TabletTip\\1.7", "EnableAutocorrection", "DWord", "0", false);
            AddRegistryValue(definitions, "spellSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\TabletTip\\1.7", "EnableSpellchecking", "DWord", "0", false);
            AddRegistryValue(definitions, "spellSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Input\\Settings", "InsightsEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "spellSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\TabletTip\\1.7", "EnableDoubleTapSpace", "DWord", "0", false);
            AddRegistryValue(definitions, "spellSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\TabletTip\\1.7", "EnablePredictionSpaceInsertion", "DWord", "0", false);
            AddRegistryValue(definitions, "spellSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\TabletTip\\1.7", "EnableTextPrediction", "DWord", "0", false);
            AddRegistryValue(definitions, "inkSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\WindowsInkWorkspace", "AllowWindowsInkWorkspace", "DWord", "0", false);
            AddRegistryValue(definitions, "inkSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\WindowsInkWorkspace", "AllowSuggestedAppsInWindowsInkWorkspace", "DWord", "0", false);
            AddRegistryValue(definitions, "inkSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\TabletTip\\1.7", "EnableInkingWithTouch", "DWord", "0", false);
            AddRegistryValue(definitions, "driversSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate", "ExcludeWUDriversInQualityUpdate", "DWord", "1", false);
            AddRegistryValue(definitions, "driversSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "ExcludeWUDriversInQualityUpdate", "DWord", "1", false);
            AddRegistryValue(definitions, "driversSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\PolicyManager\\default\\Update\\ExcludeWUDriversInQualityUpdate", "value", "DWord", "1", false);
            AddRegistryValue(definitions, "driversSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\PolicyManager\\default\\Update", "ExcludeWUDriversInQualityUpdate", "DWord", "1", false);
            AddRegistryValue(definitions, "driversSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Update", "ExcludeWUDriversInQualityUpdate", "DWord", "1", false);
            AddRegistryValue(definitions, "sensorSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\SensrSvc", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "sensorSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\SensorService", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "sensorSw", "SensrSvc", "Stopped", true);
            AddServiceStatus(definitions, "sensorSw", "SensorService", "Stopped", true);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "DisableTailoredExperiencesWithDiagnosticData", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "DoNotShowFeedbackNotifications", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Bluetooth", "AllowAdvertising", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System", "DisableAutomaticRestartSignOn", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AdvertisingInfo", "DisabledByGroupPolicy", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\TabletPC", "PreventHandwritingDataSharing", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\TextInput", "AllowLinguisticDataCollection", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\InputPersonalization", "AllowInputPersonalization", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\SearchSettings", "SafeSearchMode", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "UploadUserActivities", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "AllowCrossDeviceClipboard", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows\\Messaging", "AllowMessageSync", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows\\SettingSync", "DisableCredentialsSettingSync", "DWord", "2", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows\\SettingSync", "DisableCredentialsSettingSyncUserOverride", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows\\SettingSync", "DisableApplicationSettingSync", "DWord", "2", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows\\SettingSync", "DisableApplicationSettingSyncUserOverride", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppPrivacy", "LetAppsActivateWithVoice", "DWord", "2", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "EnableActivityFeed", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "EnableCdp", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_USERS\\.DEFAULT\\Software\\Microsoft\\Windows\\CurrentVersion\\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Diagnostics\\DiagTrack", "ShowedToastAtLevel", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_USERS\\.DEFAULT\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Diagnostics\\DiagTrack", "ShowedToastAtLevel", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Speech_OneCore\\Settings\\OnlineSpeechPrivacy", "HasAccepted", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Feeds", "ShellFeedsTaskbarOpenOnHover", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\CDP", "CdpSessionUserAuthzPolicy", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\CDP", "NearShareChannelUserAuthzPolicy", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\CDP", "RomeSdkChannelUserAuthzPolicy", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows NT\\CurrentVersion\\Software Protection Platform", "NoGenTicket", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\AdvertisingInfo", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\AppHost", "EnableWebContentEvaluation", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\AppHost\\EnableWebContentEvaluation", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Control Panel\\International\\User Profile", "HttpAcceptLanguageOptOut", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\SmartGlass", "UserAuthPolicy", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Personalization\\Settings", "AcceptedPrivacyPolicy", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\SettingSync\\Groups\\Language", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\InputPersonalization", "RestrictImplicitTextCollection", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\InputPersonalization", "RestrictImplicitInkCollection", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\InputPersonalization\\TrainedDataStore", "HarvestContacts", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Input\\TIPC", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppPrivacy", "LetAppsSyncWithDevices", "DWord", "2", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DeviceAccess\\Global\\LooselyCoupled", "Value", "String", "Deny", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\DataCollection", "MaxTelemetryAllowed", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Siuf\\Rules", "PeriodInNanoSeconds", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Siuf\\Rules", "NumberOfSIUFInPeriod", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\DataCollection", "AllowTelemetry", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\DataCollection", "AllowTelemetry", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SYSTEM\\ControlSet001\\Control\\WMI\\AutoLogger\\AutoLogger-Diagtrack-Listener", "Start", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\WMI\\AutoLogger\\AutoLogger-Diagtrack-Listener", "Start", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\WcmSvc\\wifinetworkmanager\\config", "AutoConnectAllowedOEM", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\WcmSvc\\Tethering", "Hotspot2SignUp", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\WlanSvc\\AnqpCache", "OsuRegistrationStatus", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\WcmSvc\\Tethering", "RemoteStartupDisabled", "DWord", "1", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Connect", "AllowProjectionToPC", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows\\System", "EnableMmx", "DWord", "0", false);
            AddRegistryValue(definitions, "privacySw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows\\System", "RSoPLogging", "DWord", "0", false);
            AddRegistryValue(definitions, "biometricsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Biometrics", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "locationServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\FindMyDevice", "AllowFindMyDevice", "DWord", "0", false);
            AddRegistryValue(definitions, "locationServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Settings\\FindMyDevice", "LocationSyncEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "locationServicesSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\CapabilityAccessManager\\ConsentStore\\location", "Value", "String", "Deny", false);
            AddRegistryValue(definitions, "locationServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\LocationAndSensors", "DisableLocation", "DWord", "1", false);
            AddRegistryValue(definitions, "locationServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\LocationAndSensors", "DisableLocationScripting", "DWord", "1", false);
            AddRegistryValue(definitions, "locationServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\LocationAndSensors", "DisableWindowsLocationProvider", "DWord", "1", false);
            AddRegistryValue(definitions, "locationServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Sensor\\Overrides\\{BFA794E4-F964-4FDB-90F6-51056BFE4B44}", "SensorPermissionState", "DWord", "0", false);
            AddRegistryValue(definitions, "locationServicesSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\lfsvc\\Service\\Configuration", "Status", "DWord", "0", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\DiagTrack", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\diagnosticshub.standardcollector.service", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\dmwappushservice", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\DcpSvc", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\PolicyManager\\default\\WiFi\\AllowAutoConnectToWiFiSenseHotspots", "value", "DWord", "0", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\PolicyManager\\default\\WiFi\\AllowWiFiHotSpotReporting", "value", "DWord", "0", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\WdiServiceHost", "Start", "DWord", "4", true);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat", "DisableEngine", "DWord", "1", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat", "SbEnable", "DWord", "0", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Wow6432Node\\Policies\\Microsoft\\Windows\\AppCompat", "DisableEngine", "DWord", "1", true);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Wow6432Node\\Policies\\Microsoft\\Windows\\AppCompat", "SbEnable", "DWord", "0", true);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Wow6432Node\\Policies\\Microsoft\\Windows\\AppCompat", "DisablePCA", "DWord", "1", true);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "PublishUserActivities", "DWord", "0", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\SQMClient\\Windows", "CEIPEnable", "DWord", "0", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat", "AITEnable", "DWord", "0", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat", "DisableInventory", "DWord", "1", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat", "DisablePCA", "DWord", "1", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\AppCompat", "DisableUAR", "DWord", "1", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Device Metadata", "PreventDeviceMetadataFromNetwork", "DWord", "1", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\WMI\\AutoLogger\\SQMLogger", "Start", "DWord", "0", false);
            AddRegistryValue(definitions, "telemetryServicesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\System", "AllowExperimentation", "DWord", "0", false);
            AddServiceStatus(definitions, "telemetryServicesSw", "DiagTrack", "Stopped", true);
            AddServiceStatus(definitions, "telemetryServicesSw", "diagnosticshub.standardcollector.service", "Stopped", true);
            AddServiceStatus(definitions, "telemetryServicesSw", "dmwappushservice", "Stopped", true);
            AddServiceStatus(definitions, "telemetryServicesSw", "DcpSvc", "Stopped", true);
            SetCoverage(definitions, "telemetryServicesSw", "The registry and runtime states are inspected. The tweak also changes the protected WdiServiceHost service registry ACL; the security descriptor is not independently verified.");
            AddRegistryValue(definitions, "autoUpdatesSw", "HKEY_USERS\\S-1-5-20\\Software\\Microsoft\\Windows\\CurrentVersion\\DeliveryOptimization\\Settings", "DownloadMode", "DWord", "0", false);
            AddRegistryValue(definitions, "autoUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\WindowsUpdate\\UX\\Settings", "UxOption", "DWord", "1", false);
            AddRegistryValue(definitions, "autoUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoUpdate", "DWord", "0", false);
            AddRegistryValue(definitions, "autoUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "AUOptions", "DWord", "2", false);
            AddRegistryValue(definitions, "autoUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsUpdate\\AU", "NoAutoRebootWithLoggedOnUsers", "DWord", "1", false);
            AddRegistryValue(definitions, "autoUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\DeliveryOptimization\\Config", "DODownloadMode", "DWord", "0", false);
            AddRegistryValue(definitions, "autoUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Speech", "AllowSpeechModelUpdate", "DWord", "0", false);
            AddRegistryValue(definitions, "peopleSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced\\People", "PeopleBand", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Mobility", "OptedIn", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Notifications\\Settings\\Windows.SystemToast.Suggested", "Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-88000326Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\UserProfileEngagement", "ScoobeSystemSettingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "ContentDeliveryAllowed", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "PreInstalledAppsEverEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SilentInstalledAppsEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-314559Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338387Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338389Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SystemPaneSuggestionsEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338393Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-353694Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-353696Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-310093Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContent-338388Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SubscribedContentEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SoftLandingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "FeatureManagementEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_CURRENT_USER\\Software\\Policies\\Microsoft\\Windows\\Explorer", "DisableSearchBoxSuggestions", "DWord", "1", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_LOCAL_MACHINE\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "AllowOnlineTips", "DWord", "0", false);
            AddRegistryValue(definitions, "adsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Explorer", "DisableSearchBoxSuggestions", "DWord", "1", false);
            AddRegistryValue(definitions, "xboxSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\XboxNetApiSvc", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "xboxSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\XblAuthManager", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "xboxSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\XblGameSave", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "xboxSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\XboxGipSvc", "Start", "DWord", "4", false);
            AddRegistryValue(definitions, "xboxSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\xbgm", "Start", "DWord", "4", false);
            AddScheduledTask(definitions, "xboxSw", "\\Microsoft\\XblGameSave\\XblGameSaveTask", false, true);
            AddScheduledTask(definitions, "xboxSw", "\\Microsoft\\XblGameSave\\XblGameSaveTaskLogon", false, true);
            AddServiceStatus(definitions, "xboxSw", "XboxNetApiSvc", "Stopped", true);
            AddServiceStatus(definitions, "xboxSw", "XblAuthManager", "Stopped", true);
            AddServiceStatus(definitions, "xboxSw", "XblGameSave", "Stopped", true);
            AddServiceStatus(definitions, "xboxSw", "XboxGipSvc", "Stopped", true);
            AddServiceStatus(definitions, "xboxSw", "xbgm", "Stopped", true);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\SearchSettings", "IsDeviceSearchHistoryEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Search", "AllowCortana", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Search", "DisableWebSearch", "DWord", "1", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Search", "ConnectedSearchUseWeb", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Search", "ConnectedSearchUseWebOverMeteredConnections", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Search", "HistoryViewEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Search", "DeviceHistoryEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Search", "AllowSearchToUseLocation", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Search", "BingSearchEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Search", "CortanaConsent", "DWord", "0", false);
            AddRegistryValue(definitions, "cortanaSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Search", "AllowCloudSearch", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeAiSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "HubsSidebarEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeAiSw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Edge", "HubsSidebarEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeAiSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "WebWidgetAllowed", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeAiSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "DefaultBrowserSettingsCampaignEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "PersonalizationReportingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Edge", "PersonalizationReportingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Edge", "UserFeedbackAllowed", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "UserFeedbackAllowed", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "MetricsReportingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Edge", "MetricsReportingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\MicrosoftEdge\\BooksLibrary", "EnableExtendedBooksTelemetry", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\MicrosoftEdge\\BooksLibrary", "EnableExtendedBooksTelemetry", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Edge\\SmartScreenEnabled", "", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Edge\\SmartScreenPuaEnabled", "", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "ExtensionManifestV2Availability", "DWord", "2", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "Edge3PSerpTelemetryEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "SpotlightExperiencesAndRecommendationsEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "edgeTelemetrySw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Edge", "SpotlightExperiencesAndRecommendationsEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "gameBarSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AppCaptureEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "gameBarSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AudioCaptureEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "gameBarSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "CursorCaptureEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "gameBarSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\GameBar", "UseNexusForGameBarEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "gameBarSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\GameBar", "ShowStartupPanel", "DWord", "0", false);
            AddRegistryValue(definitions, "gameBarSw", "HKEY_CURRENT_USER\\System\\GameConfigStore", "GameDVR_Enabled", "DWord", "0", false);
            AddRegistryValue(definitions, "gameBarSw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows\\GameDVR", "AllowGameDVR", "DWord", "0", false);
            AddRegistryValue(definitions, "oldMixerSw", "HKEY_LOCAL_MACHINE\\Software\\Microsoft\\Windows NT\\CurrentVersion\\MTCUVC", "EnableMtcUvc", "DWord", "0", false);
            AddRegistryValue(definitions, "disableOneDriveSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\OneDrive", "DisableFileSyncNGSC", "DWord", "1", false);
            AddRegistryValue(definitions, "oldExplorerSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ShowTaskViewButton", "DWord", "0", false);
            AddRegistryValue(definitions, "oldExplorerSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\OperationStatusManager", "EnthusiastMode", "DWord", "1", false);
            AddRegistryValue(definitions, "oldExplorerSw", "HKEY_CURRENT_USER\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ShowSyncProviderNotifications", "DWord", "0", false);
            AddRegistryValue(definitions, "compatSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\PcaSvc", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "compatSw", "PcaSvc", "Stopped", true);
            AddRegistryValue(definitions, "faxSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\Fax", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "faxSw", "Fax", "Stopped", true);
            AddRegistryValue(definitions, "insiderSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\wisvc", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "insiderSw", "wisvc", "Stopped", true);
            AddRegistryValue(definitions, "storeUpdatesSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "SilentInstalledAppsEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "storeUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent", "DisableSoftLanding", "DWord", "1", false);
            AddRegistryValue(definitions, "storeUpdatesSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "PreInstalledAppsEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "storeUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\CloudContent", "DisableWindowsConsumerFeatures", "DWord", "1", false);
            AddRegistryValue(definitions, "storeUpdatesSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\ContentDeliveryManager", "OemPreInstalledAppsEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "storeUpdatesSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\WindowsStore", "AutoDownload", "DWord", "2", false);
            AddRegistryValue(definitions, "smartScreenSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Attachments", "SaveZoneInformation", "DWord", "1", false);
            AddRegistryValue(definitions, "smartScreenSw", "HKEY_LOCAL_MACHINE\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Attachments", "ScanWithAntiVirus", "DWord", "1", false);
            AddRegistryValue(definitions, "smartScreenSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "ShellSmartScreenLevel", "String", "Warn", false);
            AddRegistryValue(definitions, "smartScreenSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "EnableSmartScreen", "DWord", "0", false);
            AddRegistryValue(definitions, "smartScreenSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer", "SmartScreenEnabled", "String", "Off", false);
            AddRegistryValue(definitions, "smartScreenSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Internet Explorer\\PhishingFilter", "EnabledV9", "DWord", "0", false);
            AddRegistryValue(definitions, "smartScreenSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\AppHost", "PreventOverride", "DWord", "0", false);
            AddRegistryValue(definitions, "ccSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "AllowClipboardHistory", "DWord", "0", false);
            AddRegistryValue(definitions, "ccSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\System", "AllowCrossDeviceClipboard", "DWord", "0", false);
            AddRegistryValue(definitions, "ccSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Clipboard", "EnableClipboardHistory", "DWord", "0", false);
            AddRegistryValue(definitions, "ccSw", "HKEY_LOCAL_MACHINE\\Software\\Microsoft\\Clipboard", "EnableClipboardHistory", "DWord", "0", false);
            AddRegistryValue(definitions, "stickySw", "HKEY_CURRENT_USER\\Control Panel\\Accessibility\\StickyKeys", "Flags", "String", "506", false);
            AddRegistryValue(definitions, "stickySw", "HKEY_CURRENT_USER\\Control Panel\\Accessibility\\Keyboard Response", "Flags", "String", "122", false);
            AddRegistryValue(definitions, "stickySw", "HKEY_CURRENT_USER\\Control Panel\\Accessibility\\ToggleKeys", "Flags", "String", "58", false);
            AddRegistryValue(definitions, "stickySw", "HKEY_USERS\\.DEFAULT\\Control Panel\\Accessibility\\StickyKeys", "Flags", "String", "506", false);
            AddRegistryValue(definitions, "stickySw", "HKEY_USERS\\.DEFAULT\\Control Panel\\Accessibility\\Keyboard Response", "Flags", "String", "122", false);
            AddRegistryValue(definitions, "stickySw", "HKEY_USERS\\.DEFAULT\\Control Panel\\Accessibility\\ToggleKeys", "Flags", "String", "58", false);
            AddRegistryValue(definitions, "longPathsSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\FileSystem", "LongPathsEnabled", "DWord", "1", false);
            AddRegistryValue(definitions, "leftTaskbarSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "TaskbarAl", "DWord", "0", false);
            AddRegistryValue(definitions, "snapAssistSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "EnableSnapAssistFlyout", "DWord", "0", false);
            AddRegistryValue(definitions, "snapAssistSw", "HKEY_CURRENT_USER\\Control Panel\\Desktop", "DockMoving", "String", "0", false);
            AddRegistryValue(definitions, "chatSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "HideSCAMeetNow", "DWord", "1", false);
            AddRegistryValue(definitions, "chatSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\Explorer", "HideSCAMeetNow", "DWord", "1", false);
            AddRegistryValue(definitions, "chatSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "TaskbarMn", "DWord", "0", false);
            AddRegistryValueAbsent(definitions, "stickersSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\PolicyManager\\current\\device\\Stickers", "EnableStickers", false);
            AddRegistryValue(definitions, "classicContextSw", "HKEY_CURRENT_USER\\Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\\InprocServer32", "", "String", "", false);
            AddRegistryValue(definitions, "ffTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Mozilla\\Firefox", "DisableTelemetry", "DWord", "1", false);
            AddRegistryValue(definitions, "ffTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Mozilla\\Firefox", "DisableDefaultBrowserAgent", "DWord", "1", false);
            AddScheduledTask(definitions, "ffTelemetrySw", "\\Mozilla\\Firefox Default Browser Agent 308046B0AF4A39CB", false, true);
            AddScheduledTask(definitions, "ffTelemetrySw", "\\Mozilla\\Firefox Default Browser Agent D2CEEC440E2074BD", false, true);
            AddRegistryValue(definitions, "chromeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Google\\Chrome", "MetricsReportingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "chromeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Google\\Chrome", "ChromeCleanupReportingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "chromeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Google\\Chrome", "ChromeCleanupEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "chromeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Google\\Chrome", "UserFeedbackAllowed", "DWord", "0", false);
            AddRegistryValue(definitions, "chromeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Google\\Chrome", "DeviceMetricsReportingEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "chromeTelemetrySw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Google\\Chrome", "ExtensionManifestV2Availability", "DWord", "2", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\VisualStudio\\Telemetry", "TurnOffSwitch", "DWord", "1", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\VisualStudio\\Feedback", "DisableFeedbackDialog", "DWord", "1", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\VisualStudio\\Feedback", "DisableEmailInput", "DWord", "1", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\VisualStudio\\Feedback", "DisableScreenshotCapture", "DWord", "1", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\VisualStudio\\SQM", "OptIn", "DWord", "0", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\VisualStudio\\Setup", "ConcurrentDownloads", "DWord", "2", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\VSCommon\\14.0\\SQM", "OptIn", "DWord", "0", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\VSCommon\\15.0\\SQM", "OptIn", "DWord", "0", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\VSCommon\\16.0\\SQM", "OptIn", "DWord", "0", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Wow6432Node\\Microsoft\\VSCommon\\14.0\\SQM", "OptIn", "DWord", "0", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Wow6432Node\\Microsoft\\VSCommon\\15.0\\SQM", "OptIn", "DWord", "0", false);
            AddRegistryValue(definitions, "vsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Wow6432Node\\Microsoft\\VSCommon\\16.0\\SQM", "OptIn", "DWord", "0", false);
            AddRegistryValue(definitions, "gameModeSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\GameBar", "AllowAutoGameMode", "DWord", "1", false);
            AddRegistryValue(definitions, "gameModeSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\GameBar", "AutoGameModeEnabled", "DWord", "1", false);
            AddRegistryValue(definitions, "gameModeSw", "HKEY_CURRENT_USER\\System\\GameConfigStore", "GameDVR_FSEBehaviorMode", "DWord", "2", false);
            AddRegistryValue(definitions, "hagsSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\GraphicsDrivers", "HwSchMode", "DWord", "2", false);
            AddRegistryValue(definitions, "compactModeSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "UseCompactMode", "DWord", "1", false);
            AddRegistryValue(definitions, "tpmSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\Setup\\MoSetup", "AllowUpgradesWithUnsupportedTPMOrCPU", "DWord", "1", false);
            AddRegistryValue(definitions, "tpmSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\Setup\\LabConfig", "BypassCPUCheck", "DWord", "1", false);
            AddRegistryValue(definitions, "tpmSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\Setup\\LabConfig", "BypassStorageCheck", "DWord", "1", false);
            AddRegistryValue(definitions, "tpmSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\Setup\\LabConfig", "BypassTPMCheck", "DWord", "1", false);
            AddRegistryValue(definitions, "tpmSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\Setup\\LabConfig", "BypassRAMCheck", "DWord", "1", false);
            AddRegistryValue(definitions, "tpmSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\Setup\\LabConfig", "BypassSecureBootCheck", "DWord", "1", false);
            AddRegistryValue(definitions, "tpmSw", "HKEY_CURRENT_USER\\Control Panel\\UnsupportedHardwareNotificationCache", "SV2", "DWord", "0", false);
            AddRegistryValue(definitions, "winSearchSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\WSearch", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "winSearchSw", "WSearch", "Stopped", true);
            AddRegistryValue(definitions, "nvidiaTelemetrySw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Services\\NvTelemetryContainer", "Start", "DWord", "4", false);
            AddServiceStatus(definitions, "nvidiaTelemetrySw", "NvTelemetryContainer", "Stopped", true);
            AddScheduledTask(definitions, "nvidiaTelemetrySw", "\\NvTmRepOnLogon_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}", false, true);
            AddScheduledTask(definitions, "nvidiaTelemetrySw", "\\NvTmRep_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}", false, true);
            AddScheduledTask(definitions, "nvidiaTelemetrySw", "\\NvTmMon_{B2FE1952-0186-46C3-BAEC-A80AA35AC5B8}", false, true);
            AddRegistryValue(definitions, "vbsSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\DeviceGuard", "EnableVirtualizationBasedSecurity", "DWord", "0", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\Applications\\photoviewer.dll\\shell\\open", "MuiVerb", "String", "@photoviewer.dll,-3043", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\Applications\\photoviewer.dll\\shell\\open\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\Applications\\photoviewer.dll\\shell\\open\\DropTarget", "Clsid", "String", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Bitmap", "ImageOptionFlags", "DWord", "1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Bitmap", "FriendlyTypeName", "ExpandString", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3056", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Bitmap\\DefaultIcon", "", "String", "%SystemRoot%\\System32\\imageres.dll,-70", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Bitmap\\shell\\open\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Bitmap\\shell\\open\\DropTarget", "Clsid", "String", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\Applications\\photoviewer.dll\\shell\\print", "NeverDefault", "String", "", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\Applications\\photoviewer.dll\\shell\\print\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\Applications\\photoviewer.dll\\shell\\print\\DropTarget", "Clsid", "String", "{60fd46de-f830-4894-a628-6fa81bc0190d}", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.JFIF", "EditFlags", "DWord", "65536", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.JFIF", "ImageOptionFlags", "DWord", "1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.JFIF", "FriendlyTypeName", "ExpandString", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3055", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.JFIF\\DefaultIcon", "", "String", "%SystemRoot%\\System32\\imageres.dll,-72", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.JFIF\\shell\\open", "MuiVerb", "ExpandString", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3043", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.JFIF\\shell\\open\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.JFIF\\shell\\open\\DropTarget", "Clsid", "String", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Jpeg", "EditFlags", "DWord", "65536", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Jpeg", "ImageOptionFlags", "DWord", "1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Jpeg", "FriendlyTypeName", "ExpandString", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3055", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Jpeg\\DefaultIcon", "", "String", "%SystemRoot%\\System32\\imageres.dll,-72", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Jpeg\\shell\\open", "MuiVerb", "ExpandString", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3043", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Jpeg\\shell\\open\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Jpeg\\shell\\open\\DropTarget", "Clsid", "String", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Gif", "ImageOptionFlags", "DWord", "1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Gif", "FriendlyTypeName", "ExpandString", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3057", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Gif\\DefaultIcon", "", "String", "%SystemRoot%\\System32\\imageres.dll,-83", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Gif\\shell\\open\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Gif\\shell\\open\\DropTarget", "Clsid", "String", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Png", "ImageOptionFlags", "DWord", "1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Png", "FriendlyTypeName", "ExpandString", "@%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll,-3057", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Png\\DefaultIcon", "", "String", "%SystemRoot%\\System32\\imageres.dll,-71", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Png\\shell\\open\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Png\\shell\\open\\DropTarget", "Clsid", "String", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Wdp", "EditFlags", "DWord", "65536", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Wdp", "ImageOptionFlags", "DWord", "1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Wdp\\DefaultIcon", "", "String", "%SystemRoot%\\System32\\wmphoto.dll,-400", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Wdp\\shell\\open", "MuiVerb", "ExpandString", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3043", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Wdp\\shell\\open\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\PhotoViewer.FileAssoc.Wdp\\shell\\open\\DropTarget", "Clsid", "String", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\SystemFileAssociations\\image\\shell\\Image Preview\\command", "", "ExpandString", "%SystemRoot%\\System32\\rundll32.exe \"%ProgramFiles%\\Windows Photo Viewer\\PhotoViewer.dll\", ImageView_Fullscreen %1", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_CLASSES_ROOT\\SystemFileAssociations\\image\\shell\\Image Preview\\DropTarget", "{FFE2A43C-56B9-4bf5-9A79-CC6D4285608A}", "String", "", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities", "ApplicationDescription", "String", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3069", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities", "ApplicationName", "String", "@%ProgramFiles%\\Windows Photo Viewer\\photoviewer.dll,-3009", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".cr2", "String", "PhotoViewer.FileAssoc.Tiff", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".jpg", "String", "PhotoViewer.FileAssoc.Jpeg", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".wdp", "String", "PhotoViewer.FileAssoc.Wdp", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".jfif", "String", "PhotoViewer.FileAssoc.JFIF", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".dib", "String", "PhotoViewer.FileAssoc.Bitmap", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".png", "String", "PhotoViewer.FileAssoc.Png", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".jxr", "String", "PhotoViewer.FileAssoc.Wdp", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".bmp", "String", "PhotoViewer.FileAssoc.Bitmap", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".jpe", "String", "PhotoViewer.FileAssoc.Jpeg", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".jpeg", "String", "PhotoViewer.FileAssoc.Jpeg", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".gif", "String", "PhotoViewer.FileAssoc.Gif", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".tif", "String", "PhotoViewer.FileAssoc.Tiff", false);
            AddRegistryValue(definitions, "classicPhotoViewerSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows Photo Viewer\\Capabilities\\FileAssociations", ".tiff", "String", "PhotoViewer.FileAssoc.Tiff", false);
            AddRegistryValue(definitions, "copilotSw", "HKEY_CURRENT_USER\\Software\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAIDataAnalysis", "DWord", "1", false);
            AddRegistryValue(definitions, "copilotSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsAI", "DisableAIDataAnalysis", "DWord", "1", false);
            AddRegistryValue(definitions, "copilotSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "ShowCopilotButton", "DWord", "0", false);
            AddRegistryValue(definitions, "copilotSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Edge", "ComposeInlineEnabled", "DWord", "0", false);
            AddRegistryValue(definitions, "copilotSw", "HKEY_CURRENT_USER\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsCopilot", "TurnOffWindowsCopilot", "DWord", "1", false);
            AddRegistryValue(definitions, "copilotSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\WindowsCopilot", "TurnOffWindowsCopilot", "DWord", "1", false);
            AddRegistryValue(definitions, "hideWeatherSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Feeds", "ShellFeedsTaskbarViewMode", "DWord", "2", false);
            AddRegistryValue(definitions, "hideSearchSw", "HKEY_CURRENT_USER\\Software\\Microsoft\\Windows\\CurrentVersion\\Search", "SearchboxTaskbarMode", "DWord", "0", false);
            AddRegistryValue(definitions, "modernStandbySw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\Power", "PlatformAoAcOverride", "DWord", "0", false);
            AddRegistryValue(definitions, "newsInterestsSw", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Policies\\Microsoft\\Windows\\Windows Feeds", "EnableFeeds", "DWord", "0", false);
            AddRegistryValue(definitions, "enableUtcSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\TimeZoneInformation", "RealTimeIsUniversal", "DWord", "1", false);
            AddRegistryValue(definitions, "regBackupSw", "HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Configuration Manager", "EnablePeriodicBackup", "DWord", "1", false);
            AddRegistryValue(definitions, "PMB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\Power Menu", "MUIVerb", "String", "Power Menu", false);
            AddRegistryValue(definitions, "PMB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\Power Menu", "SubCommands", "String", "lock;logoff;switch;sleep;hibernate;restart;safemode;shutdown;hybridshutdown", false);
            AddRegistryValue(definitions, "PMB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\Power Menu", "Icon", "String", "shell32.dll,215", false);
            AddRegistryValue(definitions, "PMB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\Power Menu", "Position", "String", "bottom", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\lock", "", "String", "Lock", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\lock\\command", "", "String", "Rundll32 User32.dll,LockWorkStation", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\logoff", "", "String", "Log Off", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\logoff\\command", "", "String", "Shutdown -l", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\switch", "", "String", "Switch User", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\switch\\command", "", "String", "tsdiscon.exe", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\sleep", "", "String", "Sleep", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\sleep\\command", "", "String", "rundll32.exe powrprof.dll,SetSuspendState Sleep", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\hibernate", "", "String", "Hibernate", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\hibernate\\command", "", "String", "Shutdown -h", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\restart", "", "String", "Restart", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\restart\\command", "", "String", "Shutdown -r -f -t 00", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\safemode", "", "String", "Restart with Boot Options Menu", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\safemode\\command", "", "String", "Shutdown -r -o -f -t 00", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\shutdown", "", "String", "Shut Down", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\shutdown\\command", "", "String", "Shutdown -s -f -t 00", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\hybridshutdown", "", "String", "Shut Down (Hybrid)", false);
            AddRegistryValue(definitions, "PMB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\hybridshutdown\\command", "", "String", "Shutdown -s -f -t 00 -hybrid", false);
            AddRegistryValue(definitions, "SSB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\SystemShortcuts", "MUIVerb", "String", "System Shortcuts", false);
            AddRegistryValue(definitions, "SSB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\SystemShortcuts", "SubCommands", "String", "admintools;datetime;regional;folderoptions;gmode;internetoptions;network;power;appwiz;rbin;run;search;services;sysdm;user;user2;flip3d", false);
            AddRegistryValue(definitions, "SSB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\SystemShortcuts", "icon", "String", "sysdm.cpl", false);
            AddRegistryValueAbsent(definitions, "SSB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\SystemShortcuts", "Position", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\admintools", "", "String", "Administrative Tools", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\admintools", "icon", "String", "imageres.dll,109", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\admintools\\command", "", "String", "control admintools", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\datetime", "", "String", "Change Date and Time", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\datetime", "icon", "String", "timedate.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\datetime\\command", "", "String", "control timedate.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\regional", "", "String", "Change Regional Settings", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\regional", "icon", "String", "intl.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\regional\\command", "", "String", "control intl.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\folderoptions", "", "String", "Folder Options", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\folderoptions", "icon", "String", "explorer.exe", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\folderoptions\\command", "", "String", "control folders", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\gmode", "", "String", "God Mode", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\gmode", "icon", "String", "control.exe", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\gmode\\command", "", "String", "explorer shell:::{ED7BA470-8E54-465E-825C-99712043E01C}", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\internetoptions", "", "String", "Internet Options", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\internetoptions", "icon", "String", "inetcpl.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\internetoptions\\command", "", "String", "control inetcpl.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\network", "", "String", "Network Connections", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\network", "icon", "String", "ncpa.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\network\\command", "", "String", "control ncpa.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\power", "", "String", "Power Options", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\power", "icon", "String", "powercfg.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\power\\command", "", "String", "control powercfg.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\appwiz", "", "String", "Programs and Features", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\appwiz", "icon", "String", "appwiz.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\appwiz\\command", "", "String", "control appwiz.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\rbin", "", "String", "Recycle Bin", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\rbin", "icon", "String", "imageres.dll,50", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\rbin\\command", "", "String", "explorer shell:::{645FF040-5081-101B-9F08-00AA002F954E}", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\run", "", "String", "Run", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\run", "icon", "String", "shell32.dll,24", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\run\\command", "", "String", "explorer shell:::{2559A1F3-21D7-11D4-BDAF-00C04F60B9F0}", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\search", "", "String", "Search", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\search", "icon", "String", "shell32.dll,22", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\Search\\command", "", "String", "explorer shell:::{2559A1F0-21D7-11D4-BDAF-00C04F60B9F0}", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\services", "", "String", "Services", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\services", "icon", "String", "filemgmt.dll", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\services\\command", "", "ExpandString", "%SystemRoot%\\system32\\mmc.exe /s %SystemRoot%\\system32\\services.msc", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\sysdm", "", "String", "System Properties", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\sysdm", "icon", "String", "sysdm.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\sysdm\\command", "", "String", "control sysdm.cpl", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\user", "", "String", "User Accounts", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\user", "icon", "String", "imageres.dll,74", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\user\\command", "", "String", "Control userpasswords", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\user2", "", "String", "User Accounts Classic", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\user2", "icon", "String", "shell32.dll,111", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\user2\\command", "", "String", "Control userpasswords2", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\flip3d", "", "String", "Window Switcher", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\flip3d", "icon", "String", "imageres.dll,0", false);
            AddRegistryValue(definitions, "SSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\flip3d\\command", "", "String", "explorer shell:::{3080F90E-D7AD-11D9-BD98-0000947B0257}", false);
            AddRegistryValue(definitions, "WAB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\WindowsApps", "MUIVerb", "String", "Windows Apps", false);
            AddRegistryValue(definitions, "WAB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\WindowsApps", "SubCommands", "String", "calc;chmap;cmd;dfrg;ie;notepad;paint;psr;snip;srd;srt;tsch;wmp;wordpad", false);
            AddRegistryValue(definitions, "WAB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\WindowsApps", "icon", "String", "imageres.dll,152", false);
            AddRegistryValueAbsent(definitions, "WAB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\WindowsApps", "Position", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\calc", "", "String", "Calculator", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\calc", "icon", "String", "calc.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\calc\\command", "", "String", "calc.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\chmap", "", "String", "Character Map", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\chmap", "icon", "String", "charmap.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\chmap\\command", "", "String", "charmap.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cmd", "", "String", "Command Prompt", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cmd", "icon", "String", "cmd.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cmd\\command", "", "String", "cmd.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\dfrg", "", "String", "Disk Defragmenter", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\dfrg", "icon", "String", "dfrgui.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\dfrg\\command", "", "String", "dfrgui.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\ie", "", "String", "Internet Explorer", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\ie", "icon", "String", "shell32.dll,220", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\ie\\command", "", "String", "iexplore.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\notepad", "", "String", "Notepad", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\notepad", "icon", "String", "notepad.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\notepad\\command", "", "String", "notepad.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\paint", "", "String", "Paint", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\paint", "icon", "String", "mspaint.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\paint\\command", "", "String", "mspaint.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\psr", "", "String", "Problem Steps Recorder", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\psr", "icon", "String", "psr.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\psr\\command", "", "String", "psr.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\snip", "", "String", "Snipping Tool", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\snip", "icon", "String", "SnippingTool.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\snip\\command", "", "String", "SnippingTool.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\srd", "", "String", "Sound Recorder", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\srd", "icon", "String", "SoundRecorder.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\srd\\command", "", "String", "SoundRecorder.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\srt", "", "String", "System Restore", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\srt", "icon", "String", "rstrui.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\srt\\command", "", "String", "rstrui.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\tsch", "", "String", "Task Scheduler", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\tsch", "icon", "String", "miguiresource.dll,1", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\tsch\\command", "", "String", "Control schedtasks", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wmp", "", "String", "Windows Media Player", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wmp", "icon", "String", "shell32.dll,137", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wmp\\command", "", "String", "wmplayer.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wordpad", "", "String", "Wordpad", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wordpad", "icon", "String", "write.exe", false);
            AddRegistryValue(definitions, "WAB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wordpad\\command", "", "String", "wordpad.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\SystemTools", "MUIVerb", "String", "System Tools", false);
            AddRegistryValue(definitions, "STB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\SystemTools", "SubCommands", "String", "control;cleanmgr;devmgr;event;regedit;secctr;msconfig;taskmgr;taskschd;wu", false);
            AddRegistryValue(definitions, "STB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\SystemTools", "icon", "String", "imageres.dll,104", false);
            AddRegistryValueAbsent(definitions, "STB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\SystemTools", "Position", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\control", "", "String", "Control Panel", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\control", "icon", "String", "control.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\control\\command", "", "String", "control.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cleanmgr", "", "String", "Disk Cleanup", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cleanmgr", "icon", "String", "cleanmgr.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cleanmgr\\command", "", "String", "cleanmgr.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\devmgr", "", "String", "Device Manager", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\devmgr", "Icon", "ExpandString", "devmgr.dll", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\devmgr\\command", "", "ExpandString", "%SystemRoot%\\system32\\mmc.exe /s %SystemRoot%\\system32\\devmgmt.msc", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\event", "", "String", "Event Viewer", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\event", "icon", "String", "eventvwr.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\event\\command", "", "ExpandString", "%SystemRoot%\\system32\\mmc.exe /s %SystemRoot%\\system32\\eventvwr.msc", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\regedit", "", "String", "Registry Editor", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\regedit", "icon", "String", "regedit.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\regedit\\command", "", "String", "regedit.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\secctr", "", "String", "Security Center", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\secctr", "icon", "String", "wscui.cpl", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\secctr\\command", "", "String", "control wscui.cpl", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\msconfig", "", "String", "System Configuration", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\msconfig", "icon", "String", "msconfig.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\msconfig\\command", "", "String", "msconfig.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\taskmgr", "", "String", "Task Manager", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\taskmgr", "icon", "String", "taskmgr.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\taskmgr\\command", "", "String", "taskmgr.exe", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\taskschd", "", "String", "Task Scheduler", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\taskschd", "icon", "String", "miguiresource.dll,1", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\taskschd\\command", "", "String", "Control schedtasks", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wu", "", "String", "Windows Update", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wu", "icon", "String", "wucltux.dll", false);
            AddRegistryValue(definitions, "STB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wu\\command", "", "String", "wuapp.exe", false);
            AddRegistryValue(definitions, "DSB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\DesktopShortcuts", "MUIVerb", "String", "Desktop Shortcuts", false);
            AddRegistryValue(definitions, "DSB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\DesktopShortcuts", "SubCommands", "String", "theme;wallpaper;scrnsavr;desktopicons;sound;cursor;DPI;color", false);
            AddRegistryValue(definitions, "DSB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\DesktopShortcuts", "icon", "String", "desk.cpl", false);
            AddRegistryValueAbsent(definitions, "DSB", "HKEY_CLASSES_ROOT\\DesktopBackground\\Shell\\DesktopShortcuts", "Position", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\theme", "", "String", "Change Theme", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\theme", "icon", "String", "imageres.dll,145", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\theme\\command", "", "String", "control desk.cpl,,@themes", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wallpaper", "", "String", "Change Wallpaper", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wallpaper", "icon", "String", "desk.cpl", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\wallpaper\\command", "", "String", "control desk.cpl,,@desktop", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\scrnsavr", "", "String", "Change Screen Saver", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\scrnsavr", "icon", "String", "desk.cpl", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\scrnsavr\\command", "", "String", "control desk.cpl,,1", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\desktopicons", "", "String", "Change Desktop Icons Settings", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\desktopicons", "icon", "String", "desk.cpl", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\desktopicons\\command", "", "String", "control desk.cpl,,0", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\sound", "", "String", "Change Sound Scheme", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\sound", "icon", "String", "mmsys.cpl", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\sound\\command", "", "String", "control mmsys.cpl,,2", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cursor", "", "String", "Change Mouse Pointers", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cursor", "icon", "String", "main.cpl", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\cursor\\command", "", "String", "control main.cpl,,1", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\DPI", "", "String", "Change DPI Scaling", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\DPI", "icon", "String", "desk.cpl", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\DPI\\command", "", "String", "dpiscaling", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\color", "", "String", "Change Window Color and Appearance", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\color", "icon", "String", "desk.cpl", false);
            AddRegistryValue(definitions, "DSB", "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Explorer\\CommandStore\\shell\\color\\command", "", "String", "explorer shell:::{26EE0668-A00A-44D7-9371-BEB064C98683}\\1\\::{ED834ED6-4B5A-4bfe-8F11-A626DCB6A921}\\pageColorization", false);
            AddRegistryValue(definitions, "AddOwnerB", "HKEY_CLASSES_ROOT\\*\\shell\\runas", "", "String", "Take Ownership", false);
            AddRegistryValue(definitions, "AddOwnerB", "HKEY_CLASSES_ROOT\\*\\shell\\runas", "NoWorkingDirectory", "String", "", false);
            AddRegistryValue(definitions, "AddOwnerB", "HKEY_CLASSES_ROOT\\*\\shell\\runas\\command", "", "String", "cmd.exe /c takeown /f \"%1\" && icacls \"%1\" /grant administrators:F", false);
            AddRegistryValue(definitions, "AddOwnerB", "HKEY_CLASSES_ROOT\\*\\shell\\runas\\command", "IsolatedCommand", "String", "cmd.exe /c takeown /f \"%1\" && icacls \"%1\" /grant administrators:F", false);
            AddRegistryValue(definitions, "AddOwnerB", "HKEY_CLASSES_ROOT\\Directory\\shell\\runas", "", "String", "Take Ownership", false);
            AddRegistryValue(definitions, "AddOwnerB", "HKEY_CLASSES_ROOT\\Directory\\shell\\runas", "NoWorkingDirectory", "String", "", false);
            AddRegistryValue(definitions, "AddOwnerB", "HKEY_CLASSES_ROOT\\Directory\\shell\\runas\\command", "", "String", "cmd.exe /c takeown /f \"%1\" /r /d y && icacls \"%1\" /grant administrators:F /t", false);
            AddRegistryValue(definitions, "AddOwnerB", "HKEY_CLASSES_ROOT\\Directory\\shell\\runas\\command", "IsolatedCommand", "String", "cmd.exe /c takeown /f \"%1\" /r /d y && icacls \"%1\" /grant administrators:F /t", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Directory\\shell\\OpenWithCMD", "", "String", "Open Command Prompt here", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Directory\\shell\\OpenWithCMD", "Icon", "String", "cmd.exe", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Directory\\shell\\OpenWithCMD", "NoWorkingDirectory", "String", "", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Directory\\shell\\OpenWithCMD\\command", "", "String", "cmd.exe /s /k pushd \"%V\"", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Directory\\Background\\shell\\OpenWithCMD", "", "String", "Open Command Prompt here", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Directory\\Background\\shell\\OpenWithCMD", "Icon", "String", "cmd.exe", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Directory\\Background\\shell\\OpenWithCMD", "NoWorkingDirectory", "String", "", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Directory\\Background\\shell\\OpenWithCMD\\command", "", "String", "cmd.exe /s /k pushd \"%V\"", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Drive\\shell\\OpenWithCMD", "", "String", "Open Command Prompt here", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Drive\\shell\\OpenWithCMD", "Icon", "String", "cmd.exe", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Drive\\shell\\OpenWithCMD", "NoWorkingDirectory", "String", "", false);
            AddRegistryValue(definitions, "AddCMDB", "HKEY_CLASSES_ROOT\\Drive\\shell\\OpenWithCMD\\command", "", "String", "cmd.exe /s /k pushd \"%V\"", false);
            // Cast-to-device is implemented by blocking a single registered shell extension.
            // Its exact registry value is the whole persistent ON state, despite being written via REG ADD.
            AddRegistryValue(definitions, "castSw", @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked", "{7AD84985-87B4-4a16-BE58-8B72A5B390F7}", "String", "Play to Menu", false);
            SetDefinitionComplete(definitions, "castSw", "The audit verifies the exact blocked shell-extension value written by the toggle.");

            // These utility-driven toggles write their exact persistent values before/alongside system actions.
            AddRegistryValue(definitions, "hibernateSw", @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", "DWord", "0", false);
            SetCoverage(definitions, "hibernateSw", "The HibernateEnabled registry value is verified. The toggle also invokes powercfg to change the hibernation feature and hibernation-file state, which is not independently verified by the registry probe.");
            AddRegistryValue(definitions, "loginVerboseSw", @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "verbosestatus", "DWord", "1", false);

            // The hibernation and verbose-status handlers are implemented directly in Utilities.cs.


            // Mouse wheel, BCD, NTFS and SMB are custom probes because their actual state is not represented by one static registry write.
            AddCoverage(definitions, "hpetSw", "The tweak modifies Boot Configuration Data (BCD). The read-only bcdedit query verifies both expected boot settings.");
            AddCoverage(definitions, "ntfsStampSw", "The tweak changes NTFS last-access behavior with fsutil. The audit verifies the effective value returned by the read-only fsutil query.");
            AddCoverage(definitions, "uODSw", "The audit checks for the OneDrive client executable. It does not inspect user-owned files, cloud synchronization state, or whether every legacy component was removed.");
            AddCoverage(definitions, "smb1Sw", "The audit checks SMB server configuration, client driver startup, and the LanmanWorkstation dependency list. A failed PowerShell/SMB query is reported with its reason.");
            AddCoverage(definitions, "smb2Sw", "The audit checks SMB server configuration, client driver startup, and the LanmanWorkstation dependency list. A failed PowerShell/SMB query is reported with its reason.");

            // A legacy OneDrive uninstall is audited conservatively by checking the client, not user data.
            AddCustom(definitions, "uODSw", "OneDriveInstallation", "Known client executable locations", string.Empty,
                new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "OneDriveInstallation", Data = "NotInstalled" }, false);
            SetCoverage(definitions, "uODSw", "The audit checks for the OneDrive client executable. It does not inspect user-owned files, cloud synchronization state, or whether every legacy component was removed.");

            // SMB client/server configuration is inspected using read-only queries and current service registry state.
            AddCustom(definitions, "smb1Sw", "SmbServerProtocol", "1", string.Empty,
                new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "SmbServerProtocol", Data = "Disabled" }, false);
            AddRegistryValue(definitions, "smb1Sw", @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\MRxSmb10", "Start", "DWord", "4", true);
            AddCustom(definitions, "smb1Sw", "SmbClientDependency", @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\LanmanWorkstation", "MRxSmb10",
                new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "SmbClientDependency", Data = "Absent" }, false);
            AddCustom(definitions, "smb2Sw", "SmbServerProtocol", "2", string.Empty,
                new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "SmbServerProtocol", Data = "Disabled" }, false);
            AddRegistryValue(definitions, "smb2Sw", @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\MRxSmb20", "Start", "DWord", "4", true);
            AddCustom(definitions, "smb2Sw", "SmbClientDependency", @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\LanmanWorkstation", "MRxSmb20",
                new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "SmbClientDependency", Data = "Absent" }, false);

            AddCustom(definitions, "ntfsStampSw", "NtfsLastAccess", "fsutil behavior query disablelastaccess", string.Empty,
                new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "NtfsLastAccess", Data = "1" }, false);

            AddCustom(definitions, "hpetSw", "BcdSetting", "useplatformclock", string.Empty,
                new ActivityValueSnapshot { KeyExists = true, Exists = false, Kind = "BcdSetting", Data = string.Empty }, false);
            AddCustom(definitions, "hpetSw", "BcdSetting", "disabledynamictick", string.Empty,
                new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "BcdSetting", Data = "Yes" }, false);

            // This runtime-created Registry tab toggle observes the effective threshold behavior,
            // not a hard-coded DWORD value: Windows can have splitting enabled by its default.
            AddCustom(definitions, "svcHostSplittingToggle", "SvcHostProcessSplitting",
                @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SvcHostSplitThresholdInKB", "SvcHostSplitThresholdInKB",
                new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "SvcHostProcessSplitting", Data = "Enabled" }, false);
            SetCoverage(definitions, "svcHostSplittingToggle", "The audit verifies the effective split-threshold configuration. Windows' running service-host process layout cannot be confirmed until after restart.");
            return definitions;
        }

        static Definition GetOrAdd(Dictionary<string, Definition> definitions, string controlName)
        {
            Definition definition;
            if (!definitions.TryGetValue(controlName, out definition))
            {
                definition = new Definition();
                definitions.Add(controlName, definition);
            }
            return definition;
        }

        static void SetCoverage(Dictionary<string, Definition> definitions, string controlName, string note)
        {
            Definition definition = GetOrAdd(definitions, controlName);
            definition.Complete = false;
            if (!string.IsNullOrWhiteSpace(note)) definition.CoverageNote = note;
        }

        static void SetDefinitionComplete(Dictionary<string, Definition> definitions, string controlName, string note)
        {
            Definition definition = GetOrAdd(definitions, controlName);
            definition.Complete = true;
            if (!string.IsNullOrWhiteSpace(note)) definition.CoverageNote = note;
        }

        static void AddCoverage(Dictionary<string, Definition> definitions, string controlName, string note)
        {
            // Informational coverage notes do not make a completely inspectable definition partial.
            // SetCoverage is reserved for effects that this inspector genuinely cannot verify.
            Definition definition = GetOrAdd(definitions, controlName);
            if (!string.IsNullOrWhiteSpace(note)) definition.CoverageNote = note;
        }

        static void AddRegistryValue(Dictionary<string, Definition> definitions, string controlName,
            string path, string valueName, string kind, string data, bool optional)
        {
            AddObservation(definitions, controlName, new ActivityAuditObservation
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.RegistryValue,
                ResourceName = path,
                ValueName = valueName,
                RegistryView = RegistryView.Default.ToString(),
                IsOptional = optional,
                ExpectedState = new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = kind, Data = data },
                CapturedAtUtc = DateTime.UtcNow
            });
        }

        static void AddRegistryValueAbsent(Dictionary<string, Definition> definitions, string controlName,
            string path, string valueName, bool optional)
        {
            AddObservation(definitions, controlName, new ActivityAuditObservation
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.RegistryValue,
                ResourceName = path,
                ValueName = valueName,
                RegistryView = RegistryView.Default.ToString(),
                IsOptional = optional,
                ExpectedState = new ActivityValueSnapshot { KeyExists = true, Exists = false, Kind = string.Empty, Data = string.Empty },
                CapturedAtUtc = DateTime.UtcNow
            });
        }

        static void AddRegistryKeyAbsent(Dictionary<string, Definition> definitions, string controlName, string path, bool optional)
        {
            AddObservation(definitions, controlName, new ActivityAuditObservation
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.RegistryKey,
                ResourceName = path,
                ValueName = string.Empty,
                RegistryView = RegistryView.Default.ToString(),
                IsOptional = optional,
                ExpectedState = new ActivityValueSnapshot { KeyExists = false, Exists = false, Kind = "RegistryKey", Data = string.Empty },
                CapturedAtUtc = DateTime.UtcNow
            });
        }

        static void AddServiceStatus(Dictionary<string, Definition> definitions, string controlName, string serviceName, string expectedState, bool optional)
        {
            AddObservation(definitions, controlName, new ActivityAuditObservation
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.ServiceStatus,
                ResourceName = serviceName,
                ValueName = string.Empty,
                RegistryView = string.Empty,
                IsOptional = optional,
                ExpectedState = new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "ServiceStatus", Data = expectedState },
                CapturedAtUtc = DateTime.UtcNow
            });
        }

        static void AddScheduledTask(Dictionary<string, Definition> definitions, string controlName, string taskPath, bool enabled, bool optional)
        {
            AddObservation(definitions, controlName, new ActivityAuditObservation
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = ActivityResourceType.ScheduledTask,
                ResourceName = taskPath,
                ValueName = string.Empty,
                RegistryView = string.Empty,
                IsOptional = optional,
                ExpectedState = new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "ScheduledTask", Data = "Enabled=" + enabled.ToString() },
                CapturedAtUtc = DateTime.UtcNow
            });
        }

        static void AddCustom(Dictionary<string, Definition> definitions, string controlName,
            string resourceType, string resourceName, string valueName, ActivityValueSnapshot expected, bool optional)
        {
            AddObservation(definitions, controlName, new ActivityAuditObservation
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = resourceType,
                ResourceName = resourceName,
                ValueName = valueName,
                RegistryView = string.Empty,
                IsOptional = optional,
                ExpectedState = expected,
                CapturedAtUtc = DateTime.UtcNow
            });
        }

        static void AddObservation(Dictionary<string, Definition> definitions, string controlName, ActivityAuditObservation observation)
        {
            Definition definition = GetOrAdd(definitions, controlName);
            string key = (observation.ResourceType ?? string.Empty) + "|" + (observation.ResourceName ?? string.Empty) + "|" +
                (observation.ValueName ?? string.Empty) + "|" + (observation.RegistryView ?? string.Empty);
            if (definition.Observations.Any(item => string.Equals(
                (item.ResourceType ?? string.Empty) + "|" + (item.ResourceName ?? string.Empty) + "|" +
                (item.ValueName ?? string.Empty) + "|" + (item.RegistryView ?? string.Empty), key, StringComparison.OrdinalIgnoreCase)))
                return;
            definition.Observations.Add(observation);
        }

        static ActivityAuditObservation CloneObservation(ActivityAuditObservation observation)
        {
            if (observation == null) return null;
            ActivityValueSnapshot expected = observation.ExpectedState;
            return new ActivityAuditObservation
            {
                Id = observation.Id,
                ResourceType = observation.ResourceType,
                ResourceName = observation.ResourceName,
                ValueName = observation.ValueName,
                RegistryView = observation.RegistryView,
                CapturedAtUtc = observation.CapturedAtUtc,
                IsOptional = observation.IsOptional,
                ExpectedState = expected == null ? null : new ActivityValueSnapshot
                {
                    KeyExists = expected.KeyExists,
                    Exists = expected.Exists,
                    Kind = expected.Kind,
                    Data = expected.Data
                }
            };
        }

        static bool TryCreateMouseWheel(SystemProfile profile, out List<ActivityAuditObservation> observations,
            out bool complete, out string coverageNote, out string definitionId)
        {
            observations = new List<ActivityAuditObservation>();
            complete = false;
            int build = profile != null && profile.Windows != null && profile.Windows.Build.HasValue ? profile.Windows.Build.Value : 0;
            string osVersion = profile == null || profile.Windows == null ? "unknown" : profile.Windows.OptimizerVersion.ToString();
            definitionId = "builtin:mouseWheelSw:1:" + osVersion + ":" + (build > 0 ? build.ToString(CultureInfo.InvariantCulture) : "unknown");
            coverageNote = "Mouse-wheel direction is stored either in a per-user Windows 11 setting or in per-device HID registry values. The audit checks the active storage model and legacy overrides.";

            if (build <= 0)
            {
                coverageNote = "Windows build information is unavailable, so Optimizer cannot select the correct mouse-wheel setting model safely.";
                return false;
            }

            List<string> deviceIds;
            string queryFailure;
            if (!TryGetMouseDeviceIds(out deviceIds, out queryFailure))
            {
                coverageNote = "Could not enumerate pointing devices to verify mouse-wheel overrides: " + queryFailure;
                return false;
            }

            if (build >= 26100)
            {
                observations.Add(CreateRegistryObservation("HKEY_CURRENT_USER\\Control Panel\\Mouse", "ReverseMouseWheelDirection", "RegistryValue",
                    new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "DWord", Data = "1" }, false));
                foreach (string id in deviceIds)
                    observations.Add(CreateRegistryObservation("HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Enum\\" + id + "\\Device Parameters", "FlipFlopWheel", "RegistryValue",
                        new ActivityValueSnapshot { KeyExists = true, Exists = false, Kind = string.Empty, Data = string.Empty }, false));
            }
            else
            {
                if (deviceIds.Count == 0)
                {
                    coverageNote = "Windows did not report a compatible physical mouse, so there is no per-device setting to verify.";
                    return false;
                }
                foreach (string id in deviceIds)
                    observations.Add(CreateRegistryObservation("HKEY_LOCAL_MACHINE\\SYSTEM\\CurrentControlSet\\Enum\\" + id + "\\Device Parameters", "FlipFlopWheel", "RegistryValue",
                        new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "DWord", Data = "1" }, false));
            }

            complete = true;
            return observations.Count > 0;
        }

        static ActivityAuditObservation CreateRegistryObservation(string path, string valueName, string resourceType,
            ActivityValueSnapshot expected, bool optional)
        {
            return new ActivityAuditObservation
            {
                Id = Guid.NewGuid().ToString("N"),
                ResourceType = resourceType,
                ResourceName = path,
                ValueName = valueName,
                RegistryView = RegistryView.Default.ToString(),
                IsOptional = optional,
                ExpectedState = expected,
                CapturedAtUtc = DateTime.UtcNow
            };
        }

        static bool TryGetMouseDeviceIds(out List<string> deviceIds, out string failureReason)
        {
            deviceIds = new List<string>();
            failureReason = null;
            try
            {
                const string query = "SELECT PNPDeviceID FROM Win32_PointingDevice WHERE PointingType = 3";
                using (System.Management.ManagementObjectSearcher searcher = new System.Management.ManagementObjectSearcher("root\\CIMV2", query))
                using (System.Management.ManagementObjectCollection devices = searcher.Get())
                {
                    foreach (System.Management.ManagementObject device in devices)
                    {
                        using (device)
                        {
                            string id = device["PNPDeviceID"] as string;
                            if (string.IsNullOrWhiteSpace(id) || id.Length > 512 || id.StartsWith("\\", StringComparison.Ordinal) ||
                                id.IndexOf('/') >= 0 || id.IndexOf("..", StringComparison.Ordinal) >= 0)
                                continue;
                            deviceIds.Add(id);
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                failureReason = ex.Message;
                return false;
            }
        }
    }

    internal static class TweakAuditText {
        internal static string Get(string key, string fallback)
        {
            try
            {
                JObject translations = (object)OptionsHelper.TranslationList as JObject;
                string value = translations == null ? null : (string)translations[key];
                return string.IsNullOrWhiteSpace(value) ? fallback : value;
            }
            catch
            {
                return fallback;
            }
        }
    }

    /// <summary>One Task Scheduler COM connection per scan, with folder objects cached by path.</summary>
    internal sealed class ScheduledTaskAuditReader : IDisposable {
        object _serviceObject;
        readonly Dictionary<string, object> _folders = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        bool _disposed;

        internal ActivityValueSnapshot Capture(string taskPathValue)
        {
            string ignored;
            return Capture(taskPathValue, out ignored);
        }

        internal ActivityValueSnapshot Capture(string taskPathValue, out string failureReason)
        {
            failureReason = null;
            if (_disposed)
            {
                failureReason = TweakAuditText.Get("taDetailsTaskReaderDisposed", "The Task Scheduler reader has already been disposed.");
                return null;
            }
            if (string.IsNullOrWhiteSpace(taskPathValue))
            {
                failureReason = TweakAuditText.Get("taDetailsTaskPathEmpty", "The scheduled task path is empty.");
                return null;
            }
            object taskObject = null;
            try
            {
                EnsureConnected();
                string taskPath = NormalizePath(taskPathValue);
                int separator = taskPath.LastIndexOf('\\');
                if (separator < 0 || separator == taskPath.Length - 1)
                {
                    failureReason = TweakAuditText.Get("taDetailsTaskPathInvalid", "The scheduled task path is invalid.");
                    return null;
                }
                string folderPath = separator == 0 ? "\\" : taskPath.Substring(0, separator);
                string taskName = taskPath.Substring(separator + 1);
                object folderObject;
                if (!_folders.TryGetValue(folderPath, out folderObject))
                {
                    dynamic service = _serviceObject;
                    folderObject = service.GetFolder(folderPath);
                    _folders.Add(folderPath, folderObject);
                }
                dynamic folder = folderObject;
                taskObject = folder.GetTask(taskName);
                dynamic task = taskObject;
                bool enabled = Convert.ToBoolean(task.Enabled);
                return new ActivityValueSnapshot { KeyExists = true, Exists = true, Kind = "ScheduledTask", Data = "Enabled=" + enabled.ToString() };
            }
            catch (COMException ex)
            {
                if (IsNotFound(ex))
                    return new ActivityValueSnapshot { KeyExists = true, Exists = false, Kind = "ScheduledTask", Data = string.Empty };
                failureReason = TweakAuditText.Get("taDetailsTaskSchedulerFailure", "Task Scheduler returned an error while querying this task.") + " HRESULT=0x" + ex.ErrorCode.ToString("X8") + ": " + ex.Message;
                return null;
            }
            catch (UnauthorizedAccessException ex)
            {
                failureReason = TweakAuditText.Get("taDetailsAccessDenied", "Access was denied while reading this system setting.") + " " + ex.Message;
                return null;
            }
            catch (Exception ex)
            {
                failureReason = TweakAuditText.Get("taDetailsTaskSchedulerFailure", "Task Scheduler returned an error while querying this task.") + " " + ex.Message;
                return null;
            }
            finally { Release(taskObject); }
        }

        void EnsureConnected()
        {
            if (_serviceObject != null) return;
            Type serviceType = Type.GetTypeFromProgID("Schedule.Service");
            if (serviceType == null)
                throw new InvalidOperationException("The Windows Task Scheduler COM service is unavailable.");
            _serviceObject = Activator.CreateInstance(serviceType);
            dynamic service = _serviceObject;
            service.Connect();
        }

        static string NormalizePath(string path)
        {
            string result = path.Trim().Replace('/', '\\');
            return result.StartsWith("\\", StringComparison.Ordinal) ? result : "\\" + result;
        }

        static bool IsNotFound(COMException exception)
        {
            return exception.ErrorCode == unchecked((int)0x80070002) ||
                exception.ErrorCode == unchecked((int)0x80070003) ||
                exception.ErrorCode == unchecked((int)0x8004130F);
        }

        static void Release(object value)
        {
            try { if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
            catch { }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (object folder in _folders.Values) Release(folder);
            _folders.Clear();
            Release(_serviceObject);
            _serviceObject = null;
        }
    }
}
