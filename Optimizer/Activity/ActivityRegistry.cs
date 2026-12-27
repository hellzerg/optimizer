using Microsoft.Win32;
using Newtonsoft.Json;
using System;
using System.Globalization;
using System.Linq;

namespace Optimizer
{
    /// <summary>
    /// Registry mutation facade. Calls are transparent when no audit scope is active; during an
    /// audited operation the previous and applied values are captured for conflict-safe restoration.
    /// </summary>
    internal static class ActivityRegistry
    {
        internal static void SetValue(string keyName, string valueName, object value)
        {
            if (!ActivityLogService.IsRecording)
            {
                Registry.SetValue(keyName, valueName, value);
                return;
            }

            if (IsSensitiveValueName(valueName))
            {
                try { Registry.SetValue(keyName, valueName, value); }
                finally { ActivityLogService.MarkNonRestorable("Sensitive registry value", keyName + "\\" + valueName, "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log."); }
                return;
            }

            ActivityValueSnapshot previous = CaptureValue(keyName, valueName);
            try
            {
                Registry.SetValue(keyName, valueName, value);
                ActivityValueSnapshot applied = CaptureValue(keyName, valueName);
                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyName, valueName,
                    RegistryView.Default.ToString(), applied);
                RecordMutation(keyName, valueName, previous, applied, RegistryView.Default);
            }
            catch (Exception ex)
            {
                ActivityLogService.MarkFailure("Registry write " + keyName + "\\" + valueName, ex.Message);
                throw;
            }
        }

        internal static void SetValue(string keyName, string valueName, object value, RegistryValueKind valueKind)
        {
            if (!ActivityLogService.IsRecording)
            {
                Registry.SetValue(keyName, valueName, value, valueKind);
                return;
            }

            if (IsSensitiveValueName(valueName))
            {
                try { Registry.SetValue(keyName, valueName, value, valueKind); }
                finally { ActivityLogService.MarkNonRestorable("Sensitive registry value", keyName + "\\" + valueName, "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log."); }
                return;
            }

            ActivityValueSnapshot previous = CaptureValue(keyName, valueName);
            try
            {
                Registry.SetValue(keyName, valueName, value, valueKind);
                ActivityValueSnapshot applied = CaptureValue(keyName, valueName);
                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyName, valueName,
                    RegistryView.Default.ToString(), applied);
                RecordMutation(keyName, valueName, previous, applied, RegistryView.Default);
            }
            catch (Exception ex)
            {
                ActivityLogService.MarkFailure("Registry write " + keyName + "\\" + valueName, ex.Message);
                throw;
            }
        }

        internal static void SetValue(RegistryKey key, string valueName, object value)
        {
            SetValue(key, valueName, value, RegistryView.Default);
        }

        internal static void SetValue(RegistryKey key, string valueName, object value, RegistryView registryView)
        {
            if (!ActivityLogService.IsRecording)
            {
                key.SetValue(valueName, value);
                return;
            }

            string keyPath = GetKeyPath(key);
            RegistryView effectiveView = GetEffectiveView(key, registryView);
            if (IsSensitiveValueName(valueName))
            {
                try { key.SetValue(valueName, value); }
                finally { ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName, "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log."); }
                return;
            }
            ActivityValueSnapshot previous = CaptureValue(keyPath, valueName, effectiveView.ToString());
            try
            {
                key.SetValue(valueName, value);
                ActivityValueSnapshot applied = CaptureValue(keyPath, valueName, effectiveView.ToString());
                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyPath, valueName,
                    effectiveView.ToString(), applied);
                RecordMutation(keyPath, valueName, previous, applied, effectiveView);
            }
            catch (Exception ex)
            {
                ActivityLogService.MarkFailure("Registry write " + keyPath + "\\" + valueName, ex.Message);
                throw;
            }
        }

        internal static void SetValue(RegistryKey key, string valueName, object value, RegistryValueKind valueKind)
        {
            SetValue(key, valueName, value, valueKind, RegistryView.Default);
        }

        internal static void SetValue(RegistryKey key, string valueName, object value, RegistryValueKind valueKind, RegistryView registryView)
        {
            if (!ActivityLogService.IsRecording)
            {
                key.SetValue(valueName, value, valueKind);
                return;
            }

            string keyPath = GetKeyPath(key);
            RegistryView effectiveView = GetEffectiveView(key, registryView);
            if (IsSensitiveValueName(valueName))
            {
                try { key.SetValue(valueName, value, valueKind); }
                finally { ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName, "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log."); }
                return;
            }
            ActivityValueSnapshot previous = CaptureValue(keyPath, valueName, effectiveView.ToString());
            try
            {
                key.SetValue(valueName, value, valueKind);
                ActivityValueSnapshot applied = CaptureValue(keyPath, valueName, effectiveView.ToString());
                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyPath, valueName,
                    effectiveView.ToString(), applied);
                RecordMutation(keyPath, valueName, previous, applied, effectiveView);
            }
            catch (Exception ex)
            {
                ActivityLogService.MarkFailure("Registry write " + keyPath + "\\" + valueName, ex.Message);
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
            if (!ActivityLogService.IsRecording)
            {
                key.DeleteValue(valueName, throwOnMissing);
                return;
            }

            string keyPath = GetKeyPath(key);
            RegistryView effectiveView = GetEffectiveView(key, registryView);
            if (IsSensitiveValueName(valueName))
            {
                try { key.DeleteValue(valueName, throwOnMissing); }
                finally { ActivityLogService.MarkNonRestorable("Sensitive registry value", keyPath + "\\" + valueName, "The registry value name indicates potentially sensitive data. Its contents were excluded from the activity log."); }
                return;
            }
            ActivityValueSnapshot previous = CaptureValue(keyPath, valueName, effectiveView.ToString());
            try
            {
                key.DeleteValue(valueName, throwOnMissing);
                ActivityValueSnapshot applied = CaptureValue(keyPath, valueName, effectiveView.ToString());
                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryValue, keyPath, valueName,
                    effectiveView.ToString(), applied);
                RecordMutation(keyPath, valueName, previous, applied, effectiveView);
            }
            catch (Exception ex)
            {
                ActivityLogService.MarkFailure("Registry delete " + keyPath + "\\" + valueName, ex.Message);
                throw;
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
            string keyPath = GetKeyPath(result);
            string view = GetEffectiveView(root, RegistryView.Default).ToString();
            ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                view, CaptureKey(keyPath, view));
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
            string keyPath = GetKeyPath(result);
            string view = GetEffectiveView(root, RegistryView.Default).ToString();
            ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                view, CaptureKey(keyPath, view));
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
            string keyPath = GetKeyPath(result);
            string view = GetEffectiveView(root, RegistryView.Default).ToString();
            ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                view, CaptureKey(keyPath, view));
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
                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                    GetEffectiveView(root, RegistryView.Default).ToString(), CaptureKey(keyPath, GetEffectiveView(root, RegistryView.Default).ToString()));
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
                ActivityLogService.RecordAuditObservation(ActivityResourceType.RegistryKey, keyPath, string.Empty,
                    GetEffectiveView(root, RegistryView.Default).ToString(), CaptureKey(keyPath, GetEffectiveView(root, RegistryView.Default).ToString()));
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
                        ActivityValueSnapshot before = CaptureValue(key, valueName);
                        if (before == null || (expectedAppliedState != null && !ActivityLogService.ValueEquals(before, expectedAppliedState)))
                            return false;

                        if (!previousState.Exists)
                        {
                            key.DeleteValue(valueName, false);
                        }
                        else
                        {
                            RegistryValueKind kind;
                            if (!Enum.TryParse(previousState.Kind, true, out kind)) return false;
                            object value;
                            try { value = DeserializeValue(previousState.Data, kind); }
                            catch { return false; }
                            key.SetValue(valueName, value, kind);
                        }

                        key.Flush();
                        ActivityValueSnapshot after = CaptureValue(key, valueName);
                        if (after == null) return false;
                        ActivityLogService.RecordRegistryChange(keyPath, valueName, before, after, registryViewName);
                        return ActivityLogService.ValueEquals(after, previousState);
                    }
                    finally
                    {
                        if (!ReferenceEquals(key, root)) key.Dispose();
                    }
                }
            }
            catch { return false; }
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
