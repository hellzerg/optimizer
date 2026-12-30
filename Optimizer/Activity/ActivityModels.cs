using System;
using System.Collections.Generic;

namespace Optimizer {
    internal static class ActivityOutcome {
        internal const string Running = "Running";
        internal const string Applied = "Applied";
        internal const string Partial = "Partial";
        internal const string Failed = "Failed";
        internal const string Completed = "Completed";
        internal const string Restored = "Restored";
        internal const string Interrupted = "Interrupted";
    }

    internal static class ActivityResourceType {
        internal const string RegistryValue = "RegistryValue";
        internal const string ServiceStatus = "ServiceStatus";
        internal const string RegistryKey = "RegistryKey";
        internal const string ScheduledTask = "ScheduledTask";
        internal const string HibernationState = "HibernationState";
        internal const string BootConfigurationValue = "BootConfigurationValue";
        internal const string PowerScheme = "PowerScheme";
        internal const string OneDriveInstallation = "OneDriveInstallation";
        internal const string Unsupported = "Unsupported";
    }

    internal sealed class ActivityRecord {
        public string Id { get; set; }
        public DateTime StartedAtUtc { get; set; }
        public DateTime? CompletedAtUtc { get; set; }
        public string TweakId { get; set; }
        public string DisplayName { get; set; }
        public bool IsGroup { get; set; }
        public string ParentActivityId { get; set; }
        public string Description { get; set; }
        public string Category { get; set; }
        public string Source { get; set; }
        public string Outcome { get; set; }
        public string FailureSummary { get; set; }
        public string AppVersion { get; set; }
        public string WindowsVersion { get; set; }
        public bool? PreviousToggleState { get; set; }
        public bool? RequestedToggleState { get; set; }
        public bool? ResultingToggleState { get; set; }
        public bool CanRestore { get; set; }
        public bool RestartRequired { get; set; }
        public bool IsRestored { get; set; }
        public string RestoredByActivityId { get; set; }
        public string RestoreOfActivityId { get; set; }
        public List<ActivityResourceChange> ResourceChanges { get; set; }
        public List<ActivityAuditObservation> AuditObservations { get; set; }

        internal ActivityRecord()
        {
            ResourceChanges = new List<ActivityResourceChange>();
            AuditObservations = new List<ActivityAuditObservation>();
            Outcome = ActivityOutcome.Running;
        }
    }

    internal sealed class ActivityResourceChange {
        public string Id { get; set; }
        public string ResourceType { get; set; }
        public string ResourceName { get; set; }
        public string ValueName { get; set; }
        public string RegistryView { get; set; }
        public ActivityValueSnapshot PreviousState { get; set; }
        public ActivityValueSnapshot AppliedState { get; set; }
        public bool CanRestore { get; set; }
        /// <summary>True when this resource was intentionally skipped because it was not installed or present.</summary>
        public bool IsSkipped { get; set; }
        public string Details { get; set; }
    }

    /// <summary>
    /// A read-only expected-state observation captured after a toggle action. These observations
    /// are deliberately separate from reversible ResourceChanges so audit baselines never affect
    /// Activity Logs restoration semantics.
    /// </summary>
    internal sealed class ActivityAuditObservation {
        public string Id { get; set; }
        public string ResourceType { get; set; }
        public string ResourceName { get; set; }
        public string ValueName { get; set; }
        public string RegistryView { get; set; }
        public ActivityValueSnapshot ExpectedState { get; set; }
        /// <summary>The resource state immediately before the operation changed or inspected it.</summary>
        public ActivityValueSnapshot PreviousState { get; set; }
        public DateTime CapturedAtUtc { get; set; }
        // Missing optional OS components (services/tasks/devices) are reported as skipped,
        // not as drift. Defaults to false for observations written by older versions.
        public bool IsOptional { get; set; }
    }

    internal sealed class ActivityValueSnapshot {
        public bool KeyExists { get; set; }
        public bool Exists { get; set; }
        public string Kind { get; set; }
        public string Data { get; set; }
    }

    internal sealed class ActivityJournalEvent {
        public int SchemaVersion { get; set; }
        public string EventType { get; set; }
        public string ActivityId { get; set; }
        public DateTime TimestampUtc { get; set; }
        public ActivityRecord Record { get; set; }
        public ActivityResourceChange ResourceChange { get; set; }
        public ActivityAuditObservation AuditObservation { get; set; }
        public string Outcome { get; set; }
        public string FailureSummary { get; set; }
        public bool CanRestore { get; set; }
        public bool RestartRequired { get; set; }
        public bool? ResultingToggleState { get; set; }
        public string RelatedActivityId { get; set; }
    }

    internal sealed class ActivityRestoreResult {
        internal bool Succeeded { get; set; }
        internal bool IsConflict { get; set; }
        internal string Message { get; set; }
        internal string RestoreActivityId { get; set; }
    }
}

