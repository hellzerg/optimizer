using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Optimizer {
    internal sealed class OptimizerProfile {
        [JsonProperty("Format")]
        public string Format { get; set; }

        [JsonProperty("Version")]
        public int Version { get; set; }

        [JsonProperty("Name")]
        public string Name { get; set; }

        [JsonProperty("CreatedUtc")]
        public DateTime CreatedUtc { get; set; }

        [JsonProperty("SourceWindowsVersion")]
        public int SourceWindowsVersion { get; set; }

        [JsonProperty("Tweaks")]
        public Tweaks Tweaks { get; set; }

        [JsonProperty("AdvancedTweaks", NullValueHandling = NullValueHandling.Ignore)]
        public AdvancedTweaks AdvancedTweaks { get; set; }
    }

    internal enum ProfilePreviewStatus {
        Enable,
        Disable,
        Unchanged,
        Preserved,
        Action,
        Skipped
    }

    internal enum ProfileImportMode {
        Synchronize,
        EnableOnly
    }

    internal sealed class ProfilePreviewItem {
        internal string PropertyName { get; set; }
        internal string LabelKey { get; set; }
        internal string FallbackLabel { get; set; }
        internal ProfilePreviewStatus Status { get; set; }
        internal bool? CurrentValue { get; set; }
        internal bool? TargetValue { get; set; }
        internal string ReasonKey { get; set; }
        internal string FallbackReason { get; set; }
        internal string ActionDescriptionKey { get; set; }
        internal string FallbackActionDescription { get; set; }
        internal object[] ActionDescriptionArguments { get; set; }
        internal bool IsAdvanced { get; set; }
    }

    internal sealed class ProfileApplyPlan {
        internal string ProfileName { get; set; }
        internal WindowsVersion SourceWindowsVersion { get; set; }
        internal WindowsVersion TargetWindowsVersion { get; set; }
        internal Tweaks TargetTweaks { get; set; }
        internal AdvancedTweaks TargetAdvancedTweaks { get; set; }
        internal bool IncludeAdvanced { get; set; }
        internal ProfileImportMode ImportMode { get; set; }
        internal List<ProfilePreviewItem> Items { get; private set; }

        internal ProfileApplyPlan()
        {
            Items = new List<ProfilePreviewItem>();
        }

        internal int EnableCount { get; private set; }
        internal int DisableCount { get; private set; }
        internal int UnchangedCount { get; private set; }
        internal int PreservedCount { get; private set; }
        internal int NoChangeCount { get { return UnchangedCount + PreservedCount; } }
        internal int ActionCount { get; private set; }
        internal int SkippedCount { get; private set; }
        internal int ApplicableCount { get { return EnableCount + DisableCount + UnchangedCount + ActionCount; } }

        // The plan is fully populated before it is exposed to the preview UI; its counts stay stable afterwards.
        internal void RefreshCounts()
        {
            int enable = 0;
            int disable = 0;
            int unchanged = 0;
            int preserved = 0;
            int action = 0;
            int skipped = 0;

            foreach (ProfilePreviewItem item in Items)
            {
                switch (item.Status)
                {
                    case ProfilePreviewStatus.Enable: enable++; break;
                    case ProfilePreviewStatus.Disable: disable++; break;
                    case ProfilePreviewStatus.Unchanged: unchanged++; break;
                    case ProfilePreviewStatus.Preserved: preserved++; break;
                    case ProfilePreviewStatus.Action: action++; break;
                    case ProfilePreviewStatus.Skipped: skipped++; break;
                }
            }

            EnableCount = enable;
            DisableCount = disable;
            UnchangedCount = unchanged;
            PreservedCount = preserved;
            ActionCount = action;
            SkippedCount = skipped;
        }
    }

    internal static class ProfileHelper {
        private const string ProfileFormat = "Optimizer.Profile";
        private const int ProfileVersion = 1;
        private const long MaximumProfileSize = 512 * 1024;

        private static readonly Dictionary<string, string> TweakLabelKeys = new Dictionary<string, string>(StringComparer.Ordinal) {
            { "EnablePerformanceTweaks", "performanceSw" },
            { "DisableNetworkThrottling", "networkSw" },
            { "DisableSystemRestore", "systemRestoreSw" },
            { "DisablePrintService", "printSw" },
            { "DisableMediaPlayerSharing", "mediaSharingSw" },
            { "DisableErrorReporting", "reportingSw" },
            { "DisableHomeGroup", "homegroupSw" },
            { "DisableSuperfetch", "superfetchSw" },
            { "DisableTelemetryTasks", "telemetryTasksSw" },
            { "DisableDefenderTelemetry", "defenderTelemetrySw" },
            { "DisableCompatibilityAssistant", "compatSw" },
            { "DisableFaxService", "faxSw" },
            { "DisableSmartScreen", "smartScreenSw" },
            { "DisableCloudClipboard", "ccSw" },
            { "DisableStickyKeys", "stickySw" },
            { "DisableHibernation", "hibernateSw" },
            { "DisableSMB1", "smb1Sw" },
            { "DisableSMB2", "smb2Sw" },
            { "DisableNTFSTimeStamp", "ntfsStampSw" },
            { "DisableSearch", "winSearchSw" },
            { "EnableUtcTime", "enableUtcSw" },
            { "ShowAllTrayIcons", "allTrayIconsSw" },
            { "RemoveMenusDelay", "noMenuDelaySw" },
            { "DisableOffice2016Telemetry", "officeTelemetrySw" },
            { "DisableVisualStudioTelemetry", "vsSW" },
            { "DisableFirefoxTemeletry", "ffTelemetrySw" },
            { "DisableChromeTelemetry", "chromeTelemetrySw" },
            { "DisableNVIDIATelemetry", "nvidiaTelemetrySw" },
            { "DisableEdgeDiscoverBar", "edgeAiSw" },
            { "DisableEdgeTelemetry", "edgeTelemetrySw" },
            { "EnableLegacyVolumeSlider", "oldMixerSw" },
            { "DisableQuickAccessHistory", "oldExplorerSw" },
            { "DisableStartMenuAds", "adsSw" },
            { "UninstallOneDrive", "uODSw" },
            { "DisableMyPeople", "peopleSw" },
            { "DisableAutomaticUpdates", "autoUpdatesSw" },
            { "ExcludeDrivers", "driversSw" },
            { "DisableTelemetryServices", "telemetryServicesSw" },
            { "DisablePrivacyOptions", "privacySw" },
            { "DisableBiometrics", "biometricsSw" },
            { "DisableLocationServices", "disableLocationServices" },
            { "DisableCortana", "cortanaSw" },
            { "DisableSensorServices", "sensorSw" },
            { "DisableWindowsInk", "inkSw" },
            { "DisableSpellingTyping", "spellSw" },
            { "DisableXboxLive", "xboxSw" },
            { "DisableGameBar", "gameBarSw" },
            { "DisableInsiderService", "insiderSw" },
            { "DisableStoreUpdates", "storeUpdatesSw" },
            { "EnableLongPaths", "longPathsSw" },
            { "RemoveCastToDevice", "castSw" },
            { "EnableGamingMode", "gameModeSw" },
            { "EnableHAGS", "hagsSw" },
            { "ReverseMouseWheel", "mouseWheelSw" },
            { "RestoreClassicPhotoViewer", "classicPhotoViewerSw" },
            { "DisableModernStandby", "modernStandbySw" },
            { "HideTaskbarWeather", "hideWeatherSw" },
            { "HideTaskbarSearch", "hideSearchSw" },
            { "DisableNewsInterests", "newsInterestsSw" },
            { "DisableOneDrive", "disableOneDriveSw" },
            { "TaskbarToLeft", "leftTaskbarSw" },
            { "DisableSnapAssist", "snapAssistSw" },
            { "DisableWidgets", "widgetsSw" },
            { "DisableChat", "chatSw" },
            { "ClassicMenu", "classicContextSw" },
            { "DisableTPMCheck", "tpmSw" },
            { "CompactMode", "compactModeSw" },
            { "DisableStickers", "stickersSw" },
            { "DisableVirtualizationBasedTechnology", "vbsSw" },
            { "DisableCoPilotAI", "copilotSw" }
        };

        private static readonly string[] Windows10Tweaks = {
            "EnableGamingMode", "EnableHAGS", "EnableLegacyVolumeSlider",
            "DisableQuickAccessHistory", "DisableStartMenuAds", "UninstallOneDrive", "DisableMyPeople",
            "EnableLongPaths", "DisableAutomaticUpdates", "ExcludeDrivers", "DisableTelemetryServices",
            "DisablePrivacyOptions", "DisableLocationServices", "DisableBiometrics", "DisableCortana",
            "DisableSensorServices", "DisableWindowsInk", "DisableSpellingTyping", "DisableXboxLive",
            "DisableGameBar", "DisableInsiderService", "DisableStoreUpdates", "DisableCloudClipboard",
            "RemoveCastToDevice", "RestoreClassicPhotoViewer", "DisableNewsInterests", "HideTaskbarSearch",
            "HideTaskbarWeather", "DisableModernStandby"
        };

        private static readonly string[] Windows11Tweaks = {
            "TaskbarToLeft", "DisableStickers", "CompactMode", "DisableSnapAssist", "DisableChat",
            "DisableVirtualizationBasedTechnology", "ClassicMenu", "DisableTPMCheck", "DisableCoPilotAI"
        };

        internal static OptimizerProfile CreateCurrent(string name)
        {
            if (Utilities.CurrentWindowsVersion == WindowsVersion.Unsupported)
                throw new InvalidOperationException("Profiles are not available on this Windows version.");

            Tweaks tweaks = new Tweaks();
            CopyOptionsToTweaks(OptionsHelper.CurrentOptions, tweaks);
            FilterForSourceVersion(tweaks, (int)Utilities.CurrentWindowsVersion);

            AdvancedTweaks advanced = null;
            if (Program.UNSAFE_MODE)
            {
                advanced = new AdvancedTweaks
                {
                    DisableHPET = OptionsHelper.CurrentOptions.DisableHPET,
                    EnableLoginVerbose = OptionsHelper.CurrentOptions.EnableLoginVerbose,
                    EnableRegistryBackups = OptionsHelper.CurrentOptions.EnableRegistryBackups
                };
            }

            return new OptimizerProfile
            {
                Format = ProfileFormat,
                Version = ProfileVersion,
                Name = NormalizeName(name),
                CreatedUtc = DateTime.UtcNow,
                SourceWindowsVersion = (int)Utilities.CurrentWindowsVersion,
                Tweaks = tweaks,
                AdvancedTweaks = advanced
            };
        }

        internal static OptimizerProfile Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A profile file path is required.", "path");

            FileInfo file = new FileInfo(path);
            if (!file.Exists)
                throw new FileNotFoundException("The selected profile file was not found.", path);
            if (file.Length <= 0 || file.Length > MaximumProfileSize)
                throw new InvalidDataException("The selected profile file has an invalid size.");

            string json = File.ReadAllText(path, Encoding.UTF8);
            OptimizerProfile profile = JsonConvert.DeserializeObject<OptimizerProfile>(json, new JsonSerializerSettings
            {
                TypeNameHandling = TypeNameHandling.None,
                MissingMemberHandling = MissingMemberHandling.Ignore,
                DateParseHandling = DateParseHandling.DateTime,
                MaxDepth = 16
            });

            if (profile == null || !string.Equals(profile.Format, ProfileFormat, StringComparison.Ordinal) ||
                profile.Version != ProfileVersion || profile.Tweaks == null)
            {
                throw new InvalidDataException("The selected file is not a supported Optimizer profile.");
            }

            if (profile.SourceWindowsVersion != (int)WindowsVersion.Windows7 &&
                profile.SourceWindowsVersion != (int)WindowsVersion.Windows8 &&
                profile.SourceWindowsVersion != (int)WindowsVersion.Windows10 &&
                profile.SourceWindowsVersion != (int)WindowsVersion.Windows11)
            {
                throw new InvalidDataException("The profile contains an unsupported source Windows version.");
            }

            profile.Name = NormalizeName(profile.Name);
            return profile;
        }

        internal static void Save(string path, OptimizerProfile profile)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("A profile file path is required.", "path");
            if (profile == null || profile.Tweaks == null)
                throw new ArgumentException("The profile is incomplete.", "profile");

            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(directory))
                throw new InvalidOperationException("The profile destination folder is unavailable.");
            Directory.CreateDirectory(directory);

            string temporaryFile = Path.Combine(directory, Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                string json = JsonConvert.SerializeObject(profile, Formatting.Indented, new JsonSerializerSettings
                {
                    NullValueHandling = NullValueHandling.Ignore
                });
                byte[] contents = new UTF8Encoding(false).GetBytes(json);
                using (FileStream stream = new FileStream(temporaryFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    stream.Write(contents, 0, contents.Length);
                    stream.Flush(true);
                }

                if (File.Exists(fullPath))
                    File.Replace(temporaryFile, fullPath, null);
                else
                    File.Move(temporaryFile, fullPath);
            }
            finally
            {
                if (File.Exists(temporaryFile)) File.Delete(temporaryFile);
            }
        }

        internal static string BackupCurrentProfile()
        {
            string backupDirectory = Path.Combine(CoreHelper.CoreFolder, "Profiles", "Backups");
            Directory.CreateDirectory(backupDirectory);

            string fileName = "BeforeImport-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".optimizer-profile.json";
            string backupPath = Path.Combine(backupDirectory, fileName);
            Save(backupPath, CreateCurrent("Before profile import"));
            return backupPath;
        }

        internal static int CountSettings(OptimizerProfile profile, WindowsVersion targetVersion, bool includeAdvanced)
        {
            if (profile == null || profile.Tweaks == null) return 0;

            Tweaks compatibleTweaks = CloneTweaks(profile.Tweaks);
            FilterForSourceVersion(compatibleTweaks, profile.SourceWindowsVersion);
            FilterForTargetVersion(compatibleTweaks, targetVersion);

            int count = CountBooleanSettings(compatibleTweaks);
            if (includeAdvanced && profile.AdvancedTweaks != null)
                count += CountBooleanSettings(profile.AdvancedTweaks);
            return count;
        }

        internal static string GetTweakLabelKey(string propertyName)
        {
            string key;
            return TweakLabelKeys.TryGetValue(propertyName, out key) ? key : propertyName;
        }

        internal static ProfileApplyPlan CreateApplyPlan(OptimizerProfile profile, WindowsVersion targetVersion, bool includeAdvanced,
            ProfileImportMode importMode = ProfileImportMode.Synchronize)
        {
            if (profile == null || profile.Tweaks == null)
                throw new ArgumentException("The profile is incomplete.", "profile");
            if (targetVersion == WindowsVersion.Unsupported)
                throw new InvalidOperationException("Profiles cannot be applied to this Windows version.");

            Tweaks sourceCompatible = CloneTweaks(profile.Tweaks);
            FilterForSourceVersion(sourceCompatible, profile.SourceWindowsVersion);

            Tweaks targetTweaks = CloneTweaks(sourceCompatible);
            FilterForTargetVersion(targetTweaks, targetVersion);

            ProfileApplyPlan plan = new ProfileApplyPlan
            {
                ProfileName = profile.Name,
                SourceWindowsVersion = (WindowsVersion)profile.SourceWindowsVersion,
                TargetWindowsVersion = targetVersion,
                TargetTweaks = targetTweaks,
                TargetAdvancedTweaks = new AdvancedTweaks { SvchostProcessSplitting = new SvchostProcessSplitting() },
                IncludeAdvanced = includeAdvanced,
                ImportMode = importMode
            };

            PropertyInfo[] tweakProperties = typeof(Tweaks).GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.PropertyType == typeof(bool?))
                .OrderBy(property => property.MetadataToken)
                .ToArray();

            foreach (PropertyInfo property in tweakProperties)
            {
                bool? rawValue = GetNullableBoolean(profile.Tweaks, property);
                if (!rawValue.HasValue) continue;

                bool? sourceValue = GetNullableBoolean(sourceCompatible, property);
                bool? targetValue = GetNullableBoolean(targetTweaks, property);
                string optionName = property.Name == "DisableVirtualizationBasedTechnology"
                    ? nameof(Options.DisableVBS)
                    : property.Name;
                bool? currentValue = GetOptionValue(optionName);

                if (property.Name == "DisableWidgets")
                {
                    plan.Items.Add(CreateSkippedItem(property.Name, currentValue, rawValue,
                        "profilesPreviewUnavailableInOptimizer", "This setting is no longer supported by the current Optimizer version."));
                }
                else if (!sourceValue.HasValue)
                {
                    plan.Items.Add(CreateSkippedItem(property.Name, currentValue, rawValue,
                        "profilesPreviewSourceUnsupported", "Not supported by the Windows version this profile was created for."));
                }
                else if (!targetValue.HasValue)
                {
                    plan.Items.Add(CreateSkippedItem(property.Name, currentValue, rawValue,
                        "profilesPreviewUnsupported", "Not supported on this Windows version."));
                }
                else if (importMode == ProfileImportMode.EnableOnly && !targetValue.Value)
                {
                    // A false profile value is intentionally omitted from the apply config.
                    // SilentOps only processes non-null values, so the current PC state is preserved.
                    property.SetValue(targetTweaks, null, null);
                    plan.Items.Add(CreatePreservedItem(property.Name, currentValue, targetValue));
                }
                else
                {
                    plan.Items.Add(CreatePlannedItem(property.Name, currentValue, targetValue, false));
                }
            }

            BuildAdvancedPlan(profile.AdvancedTweaks, includeAdvanced, plan);
            plan.RefreshCounts();
            return plan;
        }

        private static void AddAdvancedBoolean(bool? targetValue, string propertyName, string labelKey, string fallbackLabel,
            bool includeAdvanced, ProfileApplyPlan plan, Action<bool> setTarget)
        {
            if (!targetValue.HasValue) return;

            bool? currentValue = GetOptionValue(propertyName);
            if (!includeAdvanced)
            {
                ProfilePreviewItem skipped = CreateSkippedItem(propertyName, currentValue, targetValue,
                    "profilesPreviewUnsafeMode", "Requires Unsafe Mode.");
                skipped.LabelKey = labelKey;
                skipped.FallbackLabel = fallbackLabel;
                skipped.IsAdvanced = true;
                plan.Items.Add(skipped);
                return;
            }

            if (plan.ImportMode == ProfileImportMode.EnableOnly && !targetValue.Value)
            {
                plan.Items.Add(CreatePreservedItem(propertyName, currentValue, targetValue, labelKey, fallbackLabel, true));
                return;
            }

            setTarget(targetValue.Value);
            plan.Items.Add(CreatePlannedItem(propertyName, currentValue, targetValue, true, labelKey, fallbackLabel));
        }

        private static void BuildAdvancedPlan(AdvancedTweaks source, bool includeAdvanced, ProfileApplyPlan plan)
        {
            if (source == null) return;

            AddAdvancedBoolean(source.DisableHPET, nameof(AdvancedTweaks.DisableHPET), "hpetSw", "Disable HPET", includeAdvanced, plan,
                value => plan.TargetAdvancedTweaks.DisableHPET = value);
            AddAdvancedBoolean(source.EnableLoginVerbose, nameof(AdvancedTweaks.EnableLoginVerbose), "loginVerboseSw", "Enable detailed login screen", includeAdvanced, plan,
                value => plan.TargetAdvancedTweaks.EnableLoginVerbose = value);
            AddAdvancedBoolean(source.EnableRegistryBackups, nameof(AdvancedTweaks.EnableRegistryBackups), "regBackupSw", "Enable registry backups", includeAdvanced, plan,
                value => plan.TargetAdvancedTweaks.EnableRegistryBackups = value);

            if (source.UnlockAllCores.HasValue)
            {
                if (!includeAdvanced)
                {
                    ProfilePreviewItem skipped = CreateSkippedItem("UnlockAllCores", null, source.UnlockAllCores,
                        "profilesPreviewUnsafeMode", "Requires Unsafe Mode.");
                    skipped.LabelKey = "profilesAdvancedUnlockAllCores";
                    skipped.FallbackLabel = "Unlock all CPU cores";
                    skipped.IsAdvanced = true;
                    plan.Items.Add(skipped);
                }
                else if (source.UnlockAllCores.Value)
                {
                    plan.TargetAdvancedTweaks.UnlockAllCores = true;
                    plan.Items.Add(CreateActionItem("UnlockAllCores", "profilesAdvancedUnlockAllCores", "Unlock all CPU cores",
                        "profilesPreviewRunAction", "One-time action; it will be executed.", true));
                }
                else
                {
                    ProfilePreviewItem skipped = CreateSkippedItem("UnlockAllCores", null, false,
                        "profilesPreviewUnlockNotRequested", "Unlocking CPU cores is a one-time action; this profile does not request it.");
                    skipped.LabelKey = "profilesAdvancedUnlockAllCores";
                    skipped.FallbackLabel = "Unlock all CPU cores";
                    skipped.IsAdvanced = true;
                    plan.Items.Add(skipped);
                }
            }

            if (source.SvchostProcessSplitting != null)
            {
                SvchostProcessSplitting split = source.SvchostProcessSplitting;
                if (split.Disable.HasValue)
                {
                    if (!includeAdvanced)
                    {
                        ProfilePreviewItem skipped = CreateSkippedItem("SvchostProcessSplitting", null, split.Disable,
                            "profilesPreviewUnsafeMode", "Requires Unsafe Mode.");
                        skipped.LabelKey = "profilesAdvancedSvchostSplitting";
                        skipped.FallbackLabel = "Service host process splitting";
                        skipped.IsAdvanced = true;
                        plan.Items.Add(skipped);
                    }
                    else if (split.Disable.Value && (!split.Ram.HasValue || split.Ram.Value <= 0))
                    {
                        ProfilePreviewItem skipped = CreateSkippedItem("SvchostProcessSplitting", null, split.Disable,
                            "profilesPreviewIncompleteSvchost", "A positive RAM threshold is required to disable service host process splitting.");
                        skipped.LabelKey = "profilesAdvancedSvchostSplitting";
                        skipped.FallbackLabel = "Service host process splitting";
                        skipped.IsAdvanced = true;
                        plan.Items.Add(skipped);
                    }
                    else if (plan.ImportMode == ProfileImportMode.EnableOnly && !split.Disable.Value)
                    {
                        plan.Items.Add(CreatePreservedItem("SvchostProcessSplitting", null, false,
                            "profilesAdvancedSvchostSplitting", "Service host process splitting", true));
                    }
                    else
                    {
                        plan.TargetAdvancedTweaks.SvchostProcessSplitting = new SvchostProcessSplitting
                        {
                            Disable = split.Disable,
                            Ram = split.Ram
                        };

                        bool disable = split.Disable.Value;
                        plan.Items.Add(CreateActionItem("SvchostProcessSplitting", "profilesAdvancedSvchostSplitting", "Service host process splitting",
                            disable ? "profilesPreviewSvchostDisable" : "profilesPreviewSvchostEnable",
                            disable ? "Disable service host process splitting (RAM threshold: {0} GB)." : "Enable service host process splitting.",
                            true, disable && split.Ram.HasValue ? new object[] { split.Ram.Value } : null));
                    }
                }
                else if (split.Ram.HasValue)
                {
                    ProfilePreviewItem skipped = CreateSkippedItem("SvchostProcessSplitting", null, null,
                        "profilesPreviewIncompleteSvchost", "The profile does not specify whether to enable or disable this setting.");
                    skipped.LabelKey = "profilesAdvancedSvchostSplitting";
                    skipped.FallbackLabel = "Service host process splitting";
                    skipped.IsAdvanced = true;
                    plan.Items.Add(skipped);
                }
            }
        }

        private static ProfilePreviewItem CreatePreservedItem(string propertyName, bool? currentValue, bool? targetValue,
            string labelKey = null, string fallbackLabel = null, bool advanced = false)
        {
            return new ProfilePreviewItem
            {
                PropertyName = propertyName,
                LabelKey = labelKey ?? GetTweakLabelKey(propertyName),
                FallbackLabel = fallbackLabel ?? HumanizePropertyName(propertyName),
                Status = ProfilePreviewStatus.Preserved,
                CurrentValue = currentValue,
                TargetValue = targetValue,
                ReasonKey = "profilesPreviewPreservedReason",
                FallbackReason = "Disabled in the profile; this import mode leaves the current setting unchanged.",
                IsAdvanced = advanced
            };
        }

        private static ProfilePreviewItem CreateActionItem(string propertyName, string labelKey, string fallbackLabel,
            string descriptionKey, string fallbackDescription, bool advanced, object[] arguments = null)
        {
            return new ProfilePreviewItem
            {
                PropertyName = propertyName,
                LabelKey = labelKey,
                FallbackLabel = fallbackLabel,
                Status = ProfilePreviewStatus.Action,
                ActionDescriptionKey = descriptionKey,
                FallbackActionDescription = fallbackDescription,
                ActionDescriptionArguments = arguments,
                IsAdvanced = advanced
            };
        }

        private static ProfilePreviewItem CreatePlannedItem(string propertyName, bool? currentValue, bool? targetValue,
            bool advanced, string labelKey = null, string fallbackLabel = null)
        {
            ProfilePreviewStatus status = !currentValue.HasValue || currentValue.Value == targetValue.Value
                ? ProfilePreviewStatus.Unchanged
                : (targetValue.Value ? ProfilePreviewStatus.Enable : ProfilePreviewStatus.Disable);

            return new ProfilePreviewItem
            {
                PropertyName = propertyName,
                LabelKey = labelKey ?? GetTweakLabelKey(propertyName),
                FallbackLabel = fallbackLabel ?? HumanizePropertyName(propertyName),
                Status = status,
                CurrentValue = currentValue,
                TargetValue = targetValue,
                IsAdvanced = advanced
            };
        }

        private static ProfilePreviewItem CreateSkippedItem(string propertyName, bool? currentValue, bool? targetValue,
            string reasonKey, string fallbackReason)
        {
            return new ProfilePreviewItem
            {
                PropertyName = propertyName,
                LabelKey = GetTweakLabelKey(propertyName),
                FallbackLabel = HumanizePropertyName(propertyName),
                Status = ProfilePreviewStatus.Skipped,
                CurrentValue = currentValue,
                TargetValue = targetValue,
                ReasonKey = reasonKey,
                FallbackReason = fallbackReason
            };
        }

        private static bool? GetNullableBoolean(object source, PropertyInfo property)
        {
            return property == null ? null : (bool?)property.GetValue(source, null);
        }

        private static bool? GetOptionValue(string optionName)
        {
            PropertyInfo property = typeof(Options).GetProperty(optionName, BindingFlags.Instance | BindingFlags.Public);
            if (property == null || property.PropertyType != typeof(bool)) return null;
            return (bool)property.GetValue(OptionsHelper.CurrentOptions, null);
        }

        private static string HumanizePropertyName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Setting";
            System.Text.StringBuilder result = new System.Text.StringBuilder(name.Length + 8);
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1])))
                    result.Append(' ');
                result.Append(name[i]);
            }
            return result.ToString();
        }

        internal static void Apply(ProfileApplyPlan plan)
        {
            if (plan == null || plan.TargetTweaks == null)
                throw new ArgumentException("The profile apply plan is incomplete.", "plan");
            if (Utilities.CurrentWindowsVersion == WindowsVersion.Unsupported ||
                Utilities.CurrentWindowsVersion != plan.TargetWindowsVersion)
                throw new InvalidOperationException("The Windows version changed after the profile preview was created. Preview the profile again.");

            ActivityLogScope activityScope = ActivityLogService.BeginGroup(
                "profiles.import",
                "Import profile: " + plan.ProfileName,
                "Applies the selected profile as a grouped operation. Individual registry and service mutations are recorded below this entry.",
                "Profiles",
                "Profile import");
            Exception activityFailure = null;
            ActivityLogService.MarkNonRestorable("Profile settings", "Optimizer profile configuration",
                "Profile import also updates Optimizer's saved configuration. Its complete options snapshot is not part of this activity record, so automatic restoration is disabled.");

            SilentConfig previousConfig = SilentOps.CurrentSilentConfig;
            SilentOps.CurrentSilentConfig = new SilentConfig
            {
                WindowsVersion = (int)plan.TargetWindowsVersion,
                Tweaks = plan.TargetTweaks,
                AdvancedTweaks = plan.TargetAdvancedTweaks ?? new AdvancedTweaks { SvchostProcessSplitting = new SvchostProcessSplitting() }
            };

            try
            {
                switch (plan.TargetWindowsVersion)
                {
                    case WindowsVersion.Windows7:
                        SilentOps.ProcessTweaksGeneral();
                        break;
                    case WindowsVersion.Windows8:
                        SilentOps.ProcessTweaksGeneral();
                        SilentOps.ProcessTweaksWindows8();
                        break;
                    case WindowsVersion.Windows10:
                        SilentOps.ProcessTweaksGeneral();
                        SilentOps.ProcessTweaksWindows10();
                        break;
                    case WindowsVersion.Windows11:
                        SilentOps.ProcessTweaksGeneral();
                        SilentOps.ProcessTweaksWindows10();
                        SilentOps.ProcessTweaksWindows11();
                        break;
                }

                if (plan.IncludeAdvanced)
                {
                    SilentOps.ProcessAdvancedTweaks();
                    if (plan.TargetAdvancedTweaks != null && plan.TargetAdvancedTweaks.EnableRegistryBackups.HasValue)
                        OptionsHelper.CurrentOptions.EnableRegistryBackups = plan.TargetAdvancedTweaks.EnableRegistryBackups.Value;
                }

                OptionsHelper.SaveSettings();
            }
            catch (Exception ex)
            {
                activityFailure = ex;
                ActivityLogService.MarkFailure("Profile import", ex.Message);
                // The existing processors update CurrentOptions as each operation succeeds.
                // Preserve that partial state so the UI stays consistent after an error.
                try { OptionsHelper.SaveSettings(); }
                catch (Exception saveException)
                {
                    Logger.LogError("ProfileHelper.Apply.SavePartialSettings", saveException.Message, saveException.StackTrace);
                }
                throw;
            }
            finally
            {
                SilentOps.CurrentSilentConfig = previousConfig;
                if (activityScope != null) activityScope.Complete(activityFailure);
            }
        }

        private static void CopyOptionsToTweaks(Options source, Tweaks target)
        {
            PropertyInfo[] targetProperties = typeof(Tweaks).GetProperties(BindingFlags.Instance | BindingFlags.Public);
            foreach (PropertyInfo targetProperty in targetProperties)
            {
                if (targetProperty.PropertyType != typeof(bool?)) continue;

                string sourceName = targetProperty.Name == "DisableVirtualizationBasedTechnology"
                    ? nameof(Options.DisableVBS)
                    : targetProperty.Name;
                PropertyInfo sourceProperty = typeof(Options).GetProperty(sourceName, BindingFlags.Instance | BindingFlags.Public);
                if (sourceProperty == null || sourceProperty.PropertyType != typeof(bool)) continue;

                bool value = (bool)sourceProperty.GetValue(source, null);
                targetProperty.SetValue(target, (bool?)value, null);
            }
        }

        private static void FilterForSourceVersion(Tweaks tweaks, int sourceVersion)
        {
            if (sourceVersion != (int)WindowsVersion.Windows8)
                ClearProperties(tweaks, "DisableOneDrive");
            if (sourceVersion < (int)WindowsVersion.Windows10)
                ClearProperties(tweaks, Windows10Tweaks);
            if (sourceVersion < (int)WindowsVersion.Windows11)
                ClearProperties(tweaks, Windows11Tweaks);

            // These settings are no longer configurable through the current Windows 11 UI.
            ClearProperties(tweaks, "DisableWidgets");
            if (sourceVersion != (int)WindowsVersion.Windows10)
                ClearProperties(tweaks, "DisableNewsInterests", "HideTaskbarWeather");
        }

        private static void FilterForTargetVersion(Tweaks tweaks, WindowsVersion targetVersion)
        {
            int targetVersionNumber = (int)targetVersion;
            if (targetVersion != WindowsVersion.Windows8)
                ClearProperties(tweaks, "DisableOneDrive");
            if (targetVersionNumber < (int)WindowsVersion.Windows10)
                ClearProperties(tweaks, Windows10Tweaks, Windows11Tweaks);
            else if (targetVersionNumber < (int)WindowsVersion.Windows11)
                ClearProperties(tweaks, Windows11Tweaks);

            if (targetVersion != WindowsVersion.Windows10)
                ClearProperties(tweaks, "DisableNewsInterests", "HideTaskbarWeather");

            ClearProperties(tweaks, "DisableWidgets");
        }

        private static void ClearProperties(Tweaks tweaks, params string[] names)
        {
            foreach (string name in names)
            {
                PropertyInfo property = typeof(Tweaks).GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
                if (property != null && property.PropertyType == typeof(bool?))
                    property.SetValue(tweaks, null, null);
            }
        }

        private static void ClearProperties(Tweaks tweaks, params string[][] groups)
        {
            foreach (string[] group in groups)
                ClearProperties(tweaks, group);
        }

        private static Tweaks CloneTweaks(Tweaks source)
        {
            string json = JsonConvert.SerializeObject(source);
            return JsonConvert.DeserializeObject<Tweaks>(json);
        }

        private static int CountBooleanSettings(object source)
        {
            return source.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.PropertyType == typeof(bool?) && property.GetValue(source, null) != null)
                .Count();
        }

        private static string NormalizeName(string name)
        {
            string normalized = new string((name ?? string.Empty)
                .Where(character => !char.IsControl(character))
                .ToArray()).Trim();
            if (normalized.Length == 0) normalized = "Optimizer profile";
            if (normalized.Length > 128) normalized = normalized.Substring(0, 128);
            return normalized;
        }
    }
}
