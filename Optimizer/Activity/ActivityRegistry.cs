using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Globalization;
using System.Linq;

namespace Optimizer {
    /// <summary>
    /// Registry mutation facade. Calls are transparent when no audit scope is active; during an
    /// audited operation the previous and applied values are captured for conflict-safe restoration.
    /// </summary>
    internal static class ActivityRegistry {
        static bool TryRestorePreviousToggleBaseline(string keyPath, string valueName, RegistryView registryView)
        {
            ActivityValueSnapshot original;
            ActivityValueSnapshot applied;
            if (!ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                ActivityResourceType.RegistryValue, keyPath, valueName, registryView.ToString(),
                out original, out applied))
                return false;

            ActivityValueSnapshot current = CaptureValue(keyPath, valueName, registryView.ToString());
            if (current == null)
            {
                ActivityLogService.MarkFailure("Reset registry value", keyPath + "\\" + valueName,
                    "The current registry value could not be read. The reset was not applied.");
                throw new InvalidOperationException("The current registry value could not be read: " + keyPath + "\\" + valueName);
            }

            if (IsRestoredRegistryValue(current, original))
                return true;

            if (!ActivityLogService.ValueEquals(current, applied))
            {
                ActivityLogService.MarkFailure("Reset registry value", keyPath + "\\" + valueName,
                    "The registry value changed after Optimizer applied the tweak. The reset left the external change untouched.");
                throw new InvalidOperationException("The registry value changed outside Optimizer and was not overwritten: " + keyPath + "\\" + valueName);
            }

            if (!RestoreValue(keyPath, valueName, original, registryView.ToString(), applied))
            {
                ActivityLogService.MarkFailure("Reset registry value", keyPath + "\\" + valueName,
                    "The original registry value could not be restored and verified.");
                throw new InvalidOperationException("The original registry value could not be restored: " + keyPath + "\\" + valueName);
            }

            return true;
        }

        internal static bool IsRestoredRegistryValue(ActivityValueSnapshot current, ActivityValueSnapshot original)
        {
            if (current == null || original == null) return false;
            if (!original.KeyExists && !original.Exists)
                return !current.Exists;
            return ActivityLogService.ValueEquals(current, original);
        }

        internal static bool RestorePreviousToggleBaselineAfterExternalOperation(string keyPath, string valueName,
            RegistryView registryView, ActivityValueSnapshot expectedCurrentState)
        {
            ActivityValueSnapshot original;
            ActivityValueSnapshot applied;
            if (!ActivityLogService.TryGetPreviousToggleResourceSnapshot(
                ActivityResourceType.RegistryValue, keyPath, valueName, registryView.ToString(),
                out original, out applied))
                return false;

            if (expectedCurrentState == null)
                throw new InvalidOperationException("The registry value could not be inspected after the external operation.");

            ActivityValueSnapshot current = CaptureValue(keyPath, valueName, registryView.ToString());
            if (current == null || !ActivityLogService.ValueEquals(current, expectedCurrentState))
                throw new InvalidOperationException("The registry value changed after the external operation; the original value was not restored.");

            if (IsRestoredRegistryValue(current, original)) return true;
            if (!RestoreValue(keyPath, valueName, original, registryView.ToString(), expectedCurrentState))
                throw new InvalidOperationException("The original registry value could not be restored and verified.");

            return true;
        }


        static bool RejectUntrackedToggleReset(string keyPath, string valueName, RegistryView registryView, bool allowAlreadyAbsent)
        {
            if (ActivityLogService.CurrentRequestedToggleState != false) return false;

            ActivityValueSnapshot current = CaptureValue(keyPath, valueName, registryView.ToString());
            if (current == null)
            {
                const string message = "The current registry state could not be inspected. The reset was not applied.";
                ActivityLogService.MarkFailure("Reset registry value", keyPath + "\\" + valueName, message);
                throw new InvalidOperationException(message + " " + keyPath + "\\" + valueName);
            }

            if (allowAlreadyAbsent && !current.Exists) return true;

            const string missingBaselineMessage = "The original registry value was not captured by the previous ON operation. The reset was refused instead of writing or deleting a guessed default.";
            ActivityLogService.MarkFailure("Reset registry value", keyPath + "\\" + valueName, missingBaselineMessage);
            throw new InvalidOperationException(missingBaselineMessage + " " + keyPath + "\\" + valueName);
        }

        static RegistryKey OpenWritableKey(string fullKeyPath, RegistryView registryView)
        {
            RegistryHive hive;
            string subKey;
            RegistryView resolvedView;
            if (!TryResolveRoot(fullKeyPath, registryView.ToString(), out hive, out subKey, out resolvedView))
                return null;

            RegistryKey root = RegistryKey.OpenBaseKey(hive, resolvedView);
            if (string.IsNullOrEmpty(subKey)) return root;
            try
            {
                return root.OpenSubKey(subKey, true);
            }
            finally
            {
                root.Dispose();
            }
        }

        static bool MatchesInferredValue(ActivityValueSnapshot actual, object expectedValue)
        {
            if (actual == null || !actual.Exists) return false;

            RegistryValueKind kind;
            if (!Enum.TryParse(actual.Kind, true, out kind)) return false;

            try
            {
                return string.Equals(actual.Data, SerializeValue(expectedValue, kind), StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
        }

        static bool TryRollbackFailedRegistryWrite(string keyPath, string valueName, RegistryView registryView,
            ActivityValueSnapshot previousState, ActivityValueSnapshot appliedState)
        {
            if (previousState == null) return false;

            ActivityValueSnapshot current = CaptureValue(keyPath, valueName, registryView.ToString());
            if (current == null) return false;
            if (ActivityLogService.ValueEquals(current, previousState)) return true;

            // Roll back only when the observed state can be attributed to this write. If the
            // post-write snapshot failed and the current value differs from the original, do not
            // overwrite a possible concurrent external change.
            if (appliedState == null || !ActivityLogService.ValueEquals(current, appliedState)) return false;
            return RestoreValue(keyPath, valueName, previousState, registryView.ToString(), appliedState);
        }

        static bool TryRestoreSensitiveValue(string keyPath, string valueName, ActivityValueSnapshot previousState,
            ActivityValueSnapshot expectedCurrentState, RegistryView registryView)
        {
            if (previousState == null || expectedCurrentState == null) return false;

            try
            {
                ActivityValueSnapshot current = CaptureValue(keyPath, valueName, registryView.ToString());
                if (current == null) return false;
                if (IsRestoredRegistryValue(current, previousState)) return true;

                // Never restore a sensitive value over a state that cannot be attributed to
                // the failed mutation. Secret contents stay in memory and are not journaled.
                if (!ActivityLogService.ValueEquals(current, expectedCurrentState)) return false;

                using (RegistryKey key = OpenWritableKey(keyPath, registryView))
                {
                    if (key == null) return false;

                    // Re-read after acquiring the writable handle to narrow the race with an
                    // independent writer between the initial check and the mutation.
                    current = CaptureValue(keyPath, valueName, registryView.ToString());
                    if (current == null) return false;
                    if (IsRestoredRegistryValue(current, previousState)) return true;
                    if (!ActivityLogService.ValueEquals(current, expectedCurrentState)) return false;

                    if (!previousState.Exists)
                    {
                        key.DeleteValue(valueName, false);
                    }
                    else
                    {
                        RegistryValueKind previousKind;
                        if (!Enum.TryParse(previousState.Kind, true, out previousKind)) return false;
                        object previousValue = DeserializeValue(previousState.Data, previousKind);
                        key.SetValue(valueName, previousValue, previousKind);
                    }

                    key.Flush();
                    ActivityValueSnapshot restored = CaptureValue(keyPath, valueName, registryView.ToString());
                    return IsRestoredRegistryValue(restored, previousState);
                }
            }
            catch
            {
                return false;
            }
        }

        internal static ActivityValueSnapshot RecordExternalValueChange(string keyPath, string valueName,
            RegistryView registryView, ActivityValueSnapshot previousState)
        {
            ActivityValueSnapshot appliedState = CaptureValue(keyPath, valueName, registryView.ToString());
            if (appliedState == null)
                throw new InvalidOperationException("The registry value could not be inspected after the external operation: " +
                    keyPath + "\\" + valueName);

            if (ActivityLogService.IsRecording && !IsSensitiveValueName(valueName))
            {
                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyPath, valueName,
                    registryView.ToString(), appliedState, previousState);
                RecordMutation(keyPath, valueName, previousState, appliedState, registryView);
            }
            else if (ActivityLogService.IsRecording)
            {
                ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName,
                    "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log.");
            }

            return appliedState;
        }

        internal static void SetValue(string keyName, string valueName, object value)
        {
            if (ActivityLogService.IsRecording && TryRestorePreviousToggleBaseline(keyName, valueName, RegistryView.Default)) return;
            if (ActivityLogService.IsRecording)
                RejectUntrackedToggleReset(keyName, valueName, RegistryView.Default, false);

            ActivityValueSnapshot previous = CaptureValue(keyName, valueName);
            if (previous == null)
                throw new InvalidOperationException("The registry value could not be inspected before the write: " + keyName + "\\" + valueName);

            if (IsSensitiveValueName(valueName))
            {
                bool sensitiveWriteVerified = false;
                try
                {
                    Registry.SetValue(keyName, valueName, value);
                    ActivityValueSnapshot sensitiveApplied = CaptureValue(keyName, valueName);
                    if (!MatchesInferredValue(sensitiveApplied, value))
                        throw new InvalidOperationException("The sensitive registry value did not match the requested value after the write.");
                    sensitiveWriteVerified = true;
                }
                catch (Exception ex)
                {
                    ActivityValueSnapshot current = CaptureValue(keyName, valueName);
                    bool rolledBack = current != null &&
                        (IsRestoredRegistryValue(current, previous) ||
                         (MatchesInferredValue(current, value) &&
                          TryRestoreSensitiveValue(keyName, valueName, previous, current, RegistryView.Default)));
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure("Sensitive registry write " + keyName + "\\" + valueName,
                            ex.Message + (rolledBack ? " The previous value was restored without logging its contents." : " Rollback could not be verified."));
                    if (!rolledBack)
                    {
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkNonRestorable("Sensitive registry value", keyName + "\\" + valueName,
                                "The failed write could not be rolled back safely; the value contents were excluded from the activity log.");
                        throw new InvalidOperationException(ex.Message + " The sensitive registry value could not be restored safely.", ex);
                    }
                    throw;
                }
                finally
                {
                    if (ActivityLogService.IsRecording && sensitiveWriteVerified)
                        ActivityLogService.MarkNonRestorable("Sensitive registry value", keyName + "\\" + valueName,
                            "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log.");
                }
                return;
            }

            ActivityValueSnapshot applied = null;
            try
            {
                Registry.SetValue(keyName, valueName, value);
                applied = CaptureValue(keyName, valueName);
                if (!MatchesInferredValue(applied, value))
                    throw new InvalidOperationException("The registry value did not match the requested value after the write.");

                if (ActivityLogService.IsRecording)
                {
                    ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyName, valueName,
                        RegistryView.Default.ToString(), applied, previous);
                    RecordMutation(keyName, valueName, previous, applied, RegistryView.Default);
                }
            }
            catch (Exception ex)
            {
                bool rolledBack = TryRollbackFailedRegistryWrite(keyName, valueName, RegistryView.Default, previous, applied);
                if (ActivityLogService.IsRecording)
                {
                    if (!rolledBack)
                        ActivityLogService.MarkNonRestorable("Registry write rollback", keyName + "\\" + valueName,
                            "The write failed verification and the prior registry value could not be restored safely.");
                    ActivityLogService.MarkFailure("Registry write " + keyName + "\\" + valueName,
                        ex.Message + (rolledBack ? " The previous value was restored." : " Rollback could not be verified."));
                }
                if (!rolledBack)
                    throw new InvalidOperationException(ex.Message + " The previous registry value could not be restored.", ex);
                throw;
            }
        }

        internal static void SetValue(string keyName, string valueName, object value, RegistryValueKind valueKind)
        {
            if (ActivityLogService.IsRecording && TryRestorePreviousToggleBaseline(keyName, valueName, RegistryView.Default)) return;
            if (ActivityLogService.IsRecording)
                RejectUntrackedToggleReset(keyName, valueName, RegistryView.Default, false);

            ActivityValueSnapshot previous = CaptureValue(keyName, valueName);
            if (previous == null)
                throw new InvalidOperationException("The registry value could not be inspected before the write: " + keyName + "\\" + valueName);

            if (IsSensitiveValueName(valueName))
            {
                bool sensitiveWriteVerified = false;
                try
                {
                    Registry.SetValue(keyName, valueName, value, valueKind);
                    ActivityValueSnapshot sensitiveApplied = CaptureValue(keyName, valueName);
                    if (sensitiveApplied == null || !sensitiveApplied.Exists ||
                        !string.Equals(sensitiveApplied.Kind, valueKind.ToString(), StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(sensitiveApplied.Data, SerializeValue(value, valueKind), StringComparison.Ordinal))
                        throw new InvalidOperationException("The sensitive registry value did not match the requested value after the write.");
                    sensitiveWriteVerified = true;
                }
                catch (Exception ex)
                {
                    ActivityValueSnapshot expectedApplied = new ActivityValueSnapshot
                    {
                        KeyExists = true,
                        Exists = true,
                        Kind = valueKind.ToString(),
                        Data = SerializeValue(value, valueKind)
                    };
                    bool rolledBack = TryRestoreSensitiveValue(
                        keyName, valueName, previous, expectedApplied, RegistryView.Default);
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure("Sensitive registry write " + keyName + "\\" + valueName,
                            ex.Message + (rolledBack ? " The previous value was restored without logging its contents." : " Rollback could not be verified."));
                    if (!rolledBack)
                    {
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkNonRestorable("Sensitive registry value", keyName + "\\" + valueName,
                                "The failed write could not be rolled back safely; the value contents were excluded from the activity log.");
                        throw new InvalidOperationException(ex.Message + " The sensitive registry value could not be restored safely.", ex);
                    }
                    throw;
                }
                finally
                {
                    if (ActivityLogService.IsRecording && sensitiveWriteVerified)
                        ActivityLogService.MarkNonRestorable("Sensitive registry value", keyName + "\\" + valueName,
                            "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log.");
                }
                return;
            }

            ActivityValueSnapshot applied = null;
            try
            {
                Registry.SetValue(keyName, valueName, value, valueKind);
                applied = CaptureValue(keyName, valueName);
                ActivityValueSnapshot expected = new ActivityValueSnapshot
                {
                    KeyExists = applied != null && applied.KeyExists,
                    Exists = true,
                    Kind = valueKind.ToString(),
                    Data = SerializeValue(value, valueKind)
                };
                if (applied == null || !ActivityLogService.ValueEquals(applied, expected))
                    throw new InvalidOperationException("The registry value did not match the requested value after the write.");

                if (ActivityLogService.IsRecording)
                {
                    ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyName, valueName,
                        RegistryView.Default.ToString(), applied, previous);
                    RecordMutation(keyName, valueName, previous, applied, RegistryView.Default);
                }
            }
            catch (Exception ex)
            {
                bool rolledBack = TryRollbackFailedRegistryWrite(keyName, valueName, RegistryView.Default, previous, applied);
                if (ActivityLogService.IsRecording)
                {
                    if (!rolledBack)
                        ActivityLogService.MarkNonRestorable("Registry write rollback", keyName + "\\" + valueName,
                            "The write failed verification and the prior registry value could not be restored safely.");
                    ActivityLogService.MarkFailure("Registry write " + keyName + "\\" + valueName,
                        ex.Message + (rolledBack ? " The previous value was restored." : " Rollback could not be verified."));
                }
                if (!rolledBack)
                    throw new InvalidOperationException(ex.Message + " The previous registry value could not be restored.", ex);
                throw;
            }
        }

        internal static void SetValue(RegistryKey key, string valueName, object value)
        {
            SetValue(key, valueName, value, RegistryView.Default);
        }

        internal static void SetValue(RegistryKey key, string valueName, object value, RegistryView registryView)
        {
            if (key == null) throw new ArgumentNullException("key");

            string keyPath = GetKeyPath(key);
            RegistryView effectiveView = GetEffectiveView(key, registryView);
            if (ActivityLogService.IsRecording && TryRestorePreviousToggleBaseline(keyPath, valueName, effectiveView)) return;
            if (ActivityLogService.IsRecording)
                RejectUntrackedToggleReset(keyPath, valueName, effectiveView, false);

            ActivityValueSnapshot previous = CaptureValue(keyPath, valueName, effectiveView.ToString());
            if (previous == null)
                throw new InvalidOperationException("The registry value could not be inspected before the write: " + keyPath + "\\" + valueName);

            if (IsSensitiveValueName(valueName))
            {
                bool sensitiveWriteVerified = false;
                try
                {
                    key.SetValue(valueName, value);
                    ActivityValueSnapshot sensitiveApplied = CaptureValue(keyPath, valueName, effectiveView.ToString());
                    if (!MatchesInferredValue(sensitiveApplied, value))
                        throw new InvalidOperationException("The sensitive registry value did not match the requested value after the write.");
                    sensitiveWriteVerified = true;
                }
                catch (Exception ex)
                {
                    ActivityValueSnapshot current = CaptureValue(keyPath, valueName, effectiveView.ToString());
                    bool rolledBack = current != null &&
                        (IsRestoredRegistryValue(current, previous) ||
                         (MatchesInferredValue(current, value) &&
                          TryRestoreSensitiveValue(keyPath, valueName, previous, current, effectiveView)));
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure("Sensitive registry write " + keyPath + "\\" + valueName,
                            ex.Message + (rolledBack ? " The previous value was restored without logging its contents." : " Rollback could not be verified."));
                    if (!rolledBack)
                    {
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName,
                                "The failed write could not be rolled back safely; the value contents were excluded from the activity log.");
                        throw new InvalidOperationException(ex.Message + " The sensitive registry value could not be restored safely.", ex);
                    }
                    throw;
                }
                finally
                {
                    if (ActivityLogService.IsRecording && sensitiveWriteVerified)
                        ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName,
                            "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log.");
                }
                return;
            }

            ActivityValueSnapshot applied = null;
            try
            {
                key.SetValue(valueName, value);
                applied = CaptureValue(keyPath, valueName, effectiveView.ToString());
                if (!MatchesInferredValue(applied, value))
                    throw new InvalidOperationException("The registry value did not match the requested value after the write.");

                if (ActivityLogService.IsRecording)
                {
                    ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyPath, valueName,
                        effectiveView.ToString(), applied, previous);
                    RecordMutation(keyPath, valueName, previous, applied, effectiveView);
                }
            }
            catch (Exception ex)
            {
                bool rolledBack = TryRollbackFailedRegistryWrite(keyPath, valueName, effectiveView, previous, applied);
                if (ActivityLogService.IsRecording)
                {
                    if (!rolledBack)
                        ActivityLogService.MarkNonRestorable("Registry write rollback", keyPath + "\\" + valueName,
                            "The write failed verification and the prior registry value could not be restored safely.");
                    ActivityLogService.MarkFailure("Registry write " + keyPath + "\\" + valueName,
                        ex.Message + (rolledBack ? " The previous value was restored." : " Rollback could not be verified."));
                }
                if (!rolledBack)
                    throw new InvalidOperationException(ex.Message + " The previous registry value could not be restored.", ex);
                throw;
            }
        }

        internal static void SetValue(RegistryKey key, string valueName, object value, RegistryValueKind valueKind)
        {
            SetValue(key, valueName, value, valueKind, RegistryView.Default);
        }

        internal static void SetValue(RegistryKey key, string valueName, object value, RegistryValueKind valueKind, RegistryView registryView)
        {
            if (key == null) throw new ArgumentNullException("key");

            string keyPath = GetKeyPath(key);
            RegistryView effectiveView = GetEffectiveView(key, registryView);
            if (ActivityLogService.IsRecording && TryRestorePreviousToggleBaseline(keyPath, valueName, effectiveView)) return;
            if (ActivityLogService.IsRecording)
                RejectUntrackedToggleReset(keyPath, valueName, effectiveView, false);

            ActivityValueSnapshot previous = CaptureValue(keyPath, valueName, effectiveView.ToString());
            if (previous == null)
                throw new InvalidOperationException("The registry value could not be inspected before the write: " + keyPath + "\\" + valueName);

            if (IsSensitiveValueName(valueName))
            {
                bool sensitiveWriteVerified = false;
                try
                {
                    key.SetValue(valueName, value, valueKind);
                    ActivityValueSnapshot sensitiveApplied = CaptureValue(keyPath, valueName, effectiveView.ToString());
                    if (sensitiveApplied == null || !sensitiveApplied.Exists ||
                        !string.Equals(sensitiveApplied.Kind, valueKind.ToString(), StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(sensitiveApplied.Data, SerializeValue(value, valueKind), StringComparison.Ordinal))
                        throw new InvalidOperationException("The sensitive registry value did not match the requested value after the write.");
                    sensitiveWriteVerified = true;
                }
                catch (Exception ex)
                {
                    ActivityValueSnapshot expectedApplied = new ActivityValueSnapshot
                    {
                        KeyExists = previous.KeyExists,
                        Exists = true,
                        Kind = valueKind.ToString(),
                        Data = SerializeValue(value, valueKind)
                    };
                    bool rolledBack = TryRestoreSensitiveValue(
                        keyPath, valueName, previous, expectedApplied, effectiveView);
                    if (ActivityLogService.IsRecording)
                        ActivityLogService.MarkFailure("Sensitive registry write " + keyPath + "\\" + valueName,
                            ex.Message + (rolledBack ? " The previous value was restored without logging its contents." : " Rollback could not be verified."));
                    if (!rolledBack)
                    {
                        if (ActivityLogService.IsRecording)
                            ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName,
                                "The failed write could not be rolled back safely; the value contents were excluded from the activity log.");
                        throw new InvalidOperationException(ex.Message + " The sensitive registry value could not be restored safely.", ex);
                    }
                    throw;
                }
                finally
                {
                    if (ActivityLogService.IsRecording && sensitiveWriteVerified)
                        ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName,
                            "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log.");
                }
                return;
            }

            ActivityValueSnapshot applied = null;
            try
            {
                key.SetValue(valueName, value, valueKind);
                applied = CaptureValue(keyPath, valueName, effectiveView.ToString());
                ActivityValueSnapshot expected = new ActivityValueSnapshot
                {
                    KeyExists = applied != null && applied.KeyExists,
                    Exists = true,
                    Kind = valueKind.ToString(),
                    Data = SerializeValue(value, valueKind)
                };
                if (applied == null || !ActivityLogService.ValueEquals(applied, expected))
                    throw new InvalidOperationException("The registry value did not match the requested value after the write.");

                if (ActivityLogService.IsRecording)
                {
                    ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyPath, valueName,
                        effectiveView.ToString(), applied, previous);
                    RecordMutation(keyPath, valueName, previous, applied, effectiveView);
                }
            }
            catch (Exception ex)
            {
                bool rolledBack = TryRollbackFailedRegistryWrite(keyPath, valueName, effectiveView, previous, applied);
                if (ActivityLogService.IsRecording)
                {
                    if (!rolledBack)
                        ActivityLogService.MarkNonRestorable("Registry write rollback", keyPath + "\\" + valueName,
                            "The write failed verification and the prior registry value could not be restored safely.");
                    ActivityLogService.MarkFailure("Registry write " + keyPath + "\\" + valueName,
                        ex.Message + (rolledBack ? " The previous value was restored." : " Rollback could not be verified."));
                }
                if (!rolledBack)
                    throw new InvalidOperationException(ex.Message + " The previous registry value could not be restored.", ex);
                throw;
            }
        }

        static RegistryView GetEffectiveView(RegistryKey key, RegistryView requestedView)
        {
            if (requestedView != RegistryView.Default || key == null) return requestedView;
            try { return key.View; }
            catch { return requestedView; }
        }

        internal static void DeleteValue(RegistryKey key, string valueName, bool throwOnMissing)
        {
            DeleteValue(key, valueName, throwOnMissing, RegistryView.Default);
        }

        internal static void DeleteValue(RegistryKey key, string valueName, bool throwOnMissing, RegistryView registryView)
        {
            if (key == null) return;
            string keyPath = GetKeyPath(key);
            RegistryView effectiveView = GetEffectiveView(key, registryView);
            if (ActivityLogService.IsRecording)
            {
                if (TryRestorePreviousToggleBaseline(keyPath, valueName, effectiveView)) return;
                if (RejectUntrackedToggleReset(keyPath, valueName, effectiveView, true)) return;
            }

            ActivityValueSnapshot previous = CaptureValue(keyPath, valueName, effectiveView.ToString());
            if (previous == null)
                throw new InvalidOperationException("The registry value could not be inspected before deletion: " + keyPath + "\\" + valueName);

            bool sensitive = IsSensitiveValueName(valueName);
            bool deletionVerified = false;
            try
            {
                key.DeleteValue(valueName, throwOnMissing);
                ActivityValueSnapshot applied = CaptureValue(keyPath, valueName, effectiveView.ToString());
                if (applied == null || applied.Exists)
                    throw new InvalidOperationException("The registry value still exists after deletion: " + keyPath + "\\" + valueName);
                deletionVerified = true;

                if (ActivityLogService.IsRecording && !sensitive)
                {
                    ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyPath, valueName,
                        effectiveView.ToString(), applied, previous);
                    RecordMutation(keyPath, valueName, previous, applied, effectiveView);
                }
            }
            catch (Exception ex)
            {
                ActivityValueSnapshot current = CaptureValue(keyPath, valueName, effectiveView.ToString());
                ActivityValueSnapshot expectedDeleted = new ActivityValueSnapshot
                {
                    KeyExists = previous.KeyExists,
                    Exists = false,
                    Kind = string.Empty,
                    Data = string.Empty
                };
                bool rolledBack = current != null && IsRestoredRegistryValue(current, previous);
                if (!rolledBack && current != null && ActivityLogService.ValueEquals(current, expectedDeleted))
                {
                    if (sensitive)
                        rolledBack = TryRestoreSensitiveValue(
                            keyPath, valueName, previous, expectedDeleted, effectiveView);
                    else
                        rolledBack = RestoreValue(keyPath, valueName, previous,
                            effectiveView.ToString(), expectedDeleted);
                }

                if (ActivityLogService.IsRecording)
                {
                    if (sensitive && !rolledBack)
                        ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName,
                            "The failed deletion could not be rolled back safely; the value contents were excluded from the activity log.");
                    if (!rolledBack)
                        ActivityLogService.MarkNonRestorable("Registry delete rollback", keyPath + "\\" + valueName,
                            "The deletion failed verification and the previous registry value could not be restored safely.");
                    ActivityLogService.MarkFailure("Registry delete " + keyPath + "\\" + valueName,
                        ex.Message + (rolledBack ? " The previous value was restored." : " Rollback could not be verified."));
                }
                if (!rolledBack)
                    throw new InvalidOperationException(ex.Message + " The previous registry value could not be restored.", ex);
                throw;
            }
            finally
            {
                if (ActivityLogService.IsRecording && sensitive && deletionVerified)
                    ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName,
                        "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log.");
            }
        }

        internal static RegistryKey CreateSubKey(RegistryKey root, string subKey)
        {
            if (root == null) throw new ArgumentNullException("root");
            if (!ActivityLogService.IsRecording) return root.CreateSubKey(subKey);

            bool existed = false;
            try
            {
                using (RegistryKey existing = root.OpenSubKey(subKey, false)) existed = existing != null;
            }
            catch { }

            RegistryKey result = root.CreateSubKey(subKey);
            if (result == null)
                throw new InvalidOperationException("The registry key could not be created.");

            string keyPath = GetKeyPath(result);
            string view = GetEffectiveView(root, RegistryView.Default).ToString();
            ActivityValueSnapshot applied = CaptureKey(keyPath, view);
            if (applied == null || !applied.Exists)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Create registry key " + keyPath,
                        "The registry key was created, but its final state could not be verified.");
                throw new InvalidOperationException("The created registry key could not be verified.");
            }

            ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                view, applied);
            if (!existed)
                ActivityLogService.MarkNonRestorable("Registry key creation", GetKeyPath(result),
                    "The operation created a registry key. Its complete original subtree was not captured, so automatic restoration is disabled for this activity.");
            return result;
        }

        internal static RegistryKey CreateSubKey(RegistryKey root, string subKey, RegistryKeyPermissionCheck permissionCheck)
        {
            if (root == null) throw new ArgumentNullException("root");
            if (!ActivityLogService.IsRecording) return root.CreateSubKey(subKey, permissionCheck);

            bool existed = false;
            try
            {
                using (RegistryKey existing = root.OpenSubKey(subKey, false)) existed = existing != null;
            }
            catch { }

            RegistryKey result = root.CreateSubKey(subKey, permissionCheck);
            if (result == null)
                throw new InvalidOperationException("The registry key could not be created.");

            string keyPath = GetKeyPath(result);
            string view = GetEffectiveView(root, RegistryView.Default).ToString();
            ActivityValueSnapshot applied = CaptureKey(keyPath, view);
            if (applied == null || !applied.Exists)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Create registry key " + keyPath,
                        "The registry key was created, but its final state could not be verified.");
                throw new InvalidOperationException("The created registry key could not be verified.");
            }

            ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                view, applied);
            if (!existed)
                ActivityLogService.MarkNonRestorable("Registry key creation", GetKeyPath(result),
                    "The operation created a registry key. Its complete original subtree was not captured, so automatic restoration is disabled for this activity.");
            return result;
        }

        internal static RegistryKey CreateSubKey(RegistryKey root, string subKey, bool writable)
        {
            if (root == null) throw new ArgumentNullException("root");
            if (!ActivityLogService.IsRecording) return root.CreateSubKey(subKey, writable);

            bool existed = false;
            try
            {
                using (RegistryKey existing = root.OpenSubKey(subKey, false)) existed = existing != null;
            }
            catch { }

            RegistryKey result = root.CreateSubKey(subKey, writable);
            if (result == null)
                throw new InvalidOperationException("The registry key could not be created.");

            string keyPath = GetKeyPath(result);
            string view = GetEffectiveView(root, RegistryView.Default).ToString();
            ActivityValueSnapshot applied = CaptureKey(keyPath, view);
            if (applied == null || !applied.Exists)
            {
                if (ActivityLogService.IsRecording)
                    ActivityLogService.MarkFailure("Create registry key " + keyPath,
                        "The registry key was created, but its final state could not be verified.");
                throw new InvalidOperationException("The created registry key could not be verified.");
            }

            ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                view, applied);
            if (!existed)
                ActivityLogService.MarkNonRestorable("Registry key creation", GetKeyPath(result),
                    "The operation created a registry key. Its complete original subtree was not captured, so automatic restoration is disabled for this activity.");
            return result;
        }

        internal static void DeleteSubKey(RegistryKey root, string subKey, bool throwOnMissing)
        {
            if (root == null) throw new ArgumentNullException("root");
            if (ActivityLogService.IsRecording && SubKeyMayExist(root, subKey))
                ActivityLogService.MarkNonRestorable("Registry key deletion", root.Name + "\\" + subKey,
                    "The operation deletes a registry key. Its full original subtree is not snapshotted, so automatic restoration is disabled.");
            root.DeleteSubKey(subKey, throwOnMissing);
            if (ActivityLogService.IsRecording)
            {
                string keyPath = root.Name.TrimEnd('\\') + "\\" + subKey.Trim('\\');
                string view = GetEffectiveView(root, RegistryView.Default).ToString();
                ActivityValueSnapshot applied = CaptureKey(keyPath, view);
                if (applied == null || applied.Exists)
                {
                    ActivityLogService.MarkFailure("Delete registry key " + keyPath,
                        applied == null
                            ? "The registry key was deleted, but its final absence could not be verified."
                            : "The registry key still exists after deletion.");
                    throw new InvalidOperationException("The deleted registry key could not be verified as absent.");
                }

                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                    view, applied);
            }
        }

        internal static void DeleteSubKeyTree(RegistryKey root, string subKey, bool throwOnMissing)
        {
            if (root == null) throw new ArgumentNullException("root");
            if (ActivityLogService.IsRecording && SubKeyMayExist(root, subKey))
                ActivityLogService.MarkNonRestorable("Registry subtree deletion", root.Name + "\\" + subKey,
                    "The operation deletes a registry subtree. Its full original contents are not snapshotted, so automatic restoration is disabled.");
            root.DeleteSubKeyTree(subKey, throwOnMissing);
            if (ActivityLogService.IsRecording)
            {
                string keyPath = root.Name.TrimEnd('\\') + "\\" + subKey.Trim('\\');
                string view = GetEffectiveView(root, RegistryView.Default).ToString();
                ActivityValueSnapshot applied = CaptureKey(keyPath, view);
                if (applied == null || applied.Exists)
                {
                    ActivityLogService.MarkFailure("Delete registry subtree " + keyPath,
                        applied == null
                            ? "The registry subtree was deleted, but its final absence could not be verified."
                            : "The registry subtree still exists after deletion.");
                    throw new InvalidOperationException("The deleted registry subtree could not be verified as absent.");
                }

                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                    view, applied);
            }
        }

        static bool SubKeyMayExist(RegistryKey root, string subKey)
        {
            try
            {
                using (RegistryKey existing = root.OpenSubKey(subKey, false))
                    return existing != null;
            }
            catch
            {
                return true; // If existence cannot be inspected, remain conservative.
            }
        }

        internal static ActivityValueSnapshot CaptureKey(string fullKeyPath, string registryViewName)
        {
            RegistryHive hive;
            string subKey;
            RegistryView registryView;
            if (!TryResolveRoot(fullKeyPath, registryViewName, out hive, out subKey, out registryView)) return null;

            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, registryView))
                using (RegistryKey key = string.IsNullOrEmpty(subKey) ? null : root.OpenSubKey(subKey, false))
                {
                    bool exists = string.IsNullOrEmpty(subKey) || key != null;
                    return new ActivityValueSnapshot
                    {
                        KeyExists = exists,
                        Exists = exists,
                        Kind = "RegistryKey",
                        Data = string.Empty
                    };
                }
            }
            catch
            {
                return null;
            }
        }

        internal static ActivityValueSnapshot CaptureValue(string fullKeyPath, string valueName)
        {
            return CaptureValue(fullKeyPath, valueName, RegistryView.Default.ToString());
        }

        internal static ActivityValueSnapshot CaptureValue(string fullKeyPath, string valueName, string registryViewName)
        {
            RegistryHive hive;
            string subKey;
            RegistryView registryView;
            if (!TryResolveRoot(fullKeyPath, registryViewName, out hive, out subKey, out registryView)) return null;

            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, registryView))
                using (RegistryKey key = string.IsNullOrEmpty(subKey) ? null : root.OpenSubKey(subKey, false))
                {
                    if (string.IsNullOrEmpty(subKey)) return CaptureValue(root, valueName);
                    if (key == null) return new ActivityValueSnapshot { KeyExists = false, Exists = false, Kind = string.Empty, Data = string.Empty };
                    return CaptureValue(key, valueName);
                }
            }
            catch { return null; }
        }

        internal static ActivityValueSnapshot CaptureValue(RegistryKey key, string valueName)
        {
            if (key == null) return new ActivityValueSnapshot { KeyExists = false, Exists = false, Kind = string.Empty, Data = string.Empty };
            try
            {
                string normalizedName = valueName ?? string.Empty;
                string[] names = key.GetValueNames();
                bool exists = names.Any(name => string.Equals(name, normalizedName, StringComparison.OrdinalIgnoreCase));
                if (!exists) return new ActivityValueSnapshot { KeyExists = true, Exists = false, Kind = string.Empty, Data = string.Empty };

                RegistryValueKind kind = key.GetValueKind(normalizedName);
                object value = key.GetValue(normalizedName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                return new ActivityValueSnapshot
                {
                    KeyExists = true,
                    Exists = true,
                    Kind = kind.ToString(),
                    Data = SerializeValue(value, kind)
                };
            }
            catch { return null; }
        }

        internal static bool RestoreValue(string keyPath, string valueName, ActivityValueSnapshot previousState)
        {
            return RestoreValue(keyPath, valueName, previousState, RegistryView.Default.ToString(), null);
        }

        internal static bool RestoreValue(string keyPath, string valueName, ActivityValueSnapshot previousState, string registryViewName)
        {
            return RestoreValue(keyPath, valueName, previousState, registryViewName, null);
        }

        internal static bool RestoreValue(string keyPath, string valueName, ActivityValueSnapshot previousState,
            string registryViewName, ActivityValueSnapshot expectedAppliedState)
        {
            if (previousState == null) return false;

            RegistryHive hive;
            string subKey;
            RegistryView registryView;
            if (!TryResolveRoot(keyPath, registryViewName, out hive, out subKey, out registryView)) return false;

            ActivityValueSnapshot before = null;
            bool mutationAttempted = false;
            bool changeRecorded = false;
            try
            {
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, registryView))
                {
                    RegistryKey key = string.IsNullOrEmpty(subKey) ? root : root.OpenSubKey(subKey, true);
                    if (key == null) return false;
                    try
                    {
                        // Read, compare, mutate and verify through the same writable key handle to
                        // minimize the window in which an external writer could change this value.
                        before = CaptureValue(key, valueName);
                        if (before == null || (expectedAppliedState != null && !ActivityLogService.ValueEquals(before, expectedAppliedState)))
                            return false;

                        if (!previousState.Exists)
                        {
                            mutationAttempted = true;
                            key.DeleteValue(valueName, false);
                        }
                        else
                        {
                            RegistryValueKind kind;
                            if (!Enum.TryParse(previousState.Kind, true, out kind)) return false;
                            object value;
                            try { value = DeserializeValue(previousState.Data, kind); }
                            catch { return false; }
                            mutationAttempted = true;
                            key.SetValue(valueName, value, kind);
                        }

                        key.Flush();
                        ActivityValueSnapshot after = CaptureValue(key, valueName);
                        if (after == null)
                            throw new InvalidOperationException("The registry value could not be inspected after the restore write.");
                        ActivityLogService.RecordRegistryChange(keyPath, valueName, before, after, registryViewName);
                        changeRecorded = true;
                        return IsRestoredRegistryValue(after, previousState);
                    }
                    finally
                    {
                        if (!ReferenceEquals(key, root)) key.Dispose();
                    }
                }
            }
            catch
            {
                // Registry writes can take effect before Flush, handle disposal, or a later
                // verification step throws. Only accept success when a fresh read confirms the
                // exact captured target state; otherwise preserve the failure for the caller.
                if (!mutationAttempted) return false;

                ActivityValueSnapshot observed = CaptureValue(keyPath, valueName, registryViewName);
                if (observed == null || !IsRestoredRegistryValue(observed, previousState)) return false;

                if (!changeRecorded && before != null && !ActivityLogService.ValueEquals(before, observed))
                    ActivityLogService.RecordRegistryChange(keyPath, valueName, before, observed, registryViewName);

                return true;
            }
        }

        static bool IsSensitiveValueName(string valueName)
        {
            if (string.IsNullOrWhiteSpace(valueName)) return false;
            string name = valueName.Trim();
            string[] sensitiveTerms = { "password", "passwd", "credential", "token", "secret", "privatekey", "connectionstring", "apikey", "accesskey" };
            return sensitiveTerms.Any(term => name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static void RecordMutation(string keyPath, string valueName, ActivityValueSnapshot previous, ActivityValueSnapshot applied, RegistryView registryView)
        {
            if (previous == null || applied == null)
            {
                ActivityLogService.MarkNonRestorable("Registry mutation", keyPath + "\\" + valueName,
                    "The registry value could not be captured before and after the operation. Restoration is disabled for this activity.");
                return;
            }

            if (!previous.KeyExists && applied.KeyExists)
                ActivityLogService.MarkNonRestorable("Registry key creation", keyPath,
                    "The registry write created a key. Its complete original subtree was not captured, so automatic restoration is disabled.");

            ActivityLogService.RecordRegistryChange(keyPath, valueName, previous, applied, registryView.ToString());
        }

        static string SerializeValue(object value, RegistryValueKind kind)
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

        static object DeserializeValue(string data, RegistryValueKind kind)
        {
            switch (kind)
            {
                case RegistryValueKind.Binary:
                case RegistryValueKind.None:
                    return Convert.FromBase64String(data ?? string.Empty);
                case RegistryValueKind.MultiString:
                    return JsonConvert.DeserializeObject<string[]>(data ?? "[]") ?? new string[0];
                case RegistryValueKind.DWord:
                    return int.Parse(data, CultureInfo.InvariantCulture);
                case RegistryValueKind.QWord:
                    return long.Parse(data, CultureInfo.InvariantCulture);
                case RegistryValueKind.String:
                case RegistryValueKind.ExpandString:
                    return data ?? string.Empty;
                default:
                    throw new NotSupportedException("Unsupported registry value kind: " + kind);
            }
        }

        static bool TryResolveRoot(string fullKeyPath, string registryViewName, out RegistryHive hive, out string subKey, out RegistryView registryView)
        {
            hive = RegistryHive.LocalMachine;
            subKey = null;
            registryView = RegistryView.Default;
            if (string.IsNullOrWhiteSpace(fullKeyPath)) return false;

            if (!string.IsNullOrWhiteSpace(registryViewName) &&
                !Enum.TryParse(registryViewName, true, out registryView))
                return false;

            string path = fullKeyPath.Trim().Replace('/', '\\');
            int separator = path.IndexOf('\\');
            string hiveName = separator < 0 ? path : path.Substring(0, separator);
            subKey = separator < 0 ? string.Empty : path.Substring(separator + 1);

            switch (hiveName.ToUpperInvariant())
            {
                case "HKEY_LOCAL_MACHINE": hive = RegistryHive.LocalMachine; break;
                case "HKEY_CURRENT_USER": hive = RegistryHive.CurrentUser; break;
                case "HKEY_CLASSES_ROOT": hive = RegistryHive.ClassesRoot; break;
                case "HKEY_USERS": hive = RegistryHive.Users; break;
                case "HKEY_CURRENT_CONFIG": hive = RegistryHive.CurrentConfig; break;
                default: return false;
            }
            return true;
        }

        static string GetKeyPath(RegistryKey key)
        {
            try { return key == null ? string.Empty : key.Name; }
            catch { return string.Empty; }
        }
    }
}
