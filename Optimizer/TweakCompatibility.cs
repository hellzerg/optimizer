using System;
using System.Collections.Generic;

namespace Optimizer {
    internal enum TweakCompatibilityReason {
        None,
        WindowsVersion,
        Windows10Only,
        Windows10Or11,
        Windows11,
        MinimumBuild,
        Hardware,
        Component,
        GraphicsDriver,
        WindowsEdition,
        InsufficientMemory
    }

    internal sealed class TweakCompatibilityResult {
        internal CompatibilityState State { get; private set; }
        internal TweakCompatibilityReason Reason { get; private set; }
        internal int? MinimumBuild { get; private set; }
        internal string ComponentName { get; private set; }

        internal TweakCompatibilityResult(CompatibilityState state, TweakCompatibilityReason reason = TweakCompatibilityReason.None,
            int? minimumBuild = null, string componentName = null)
        {
            State = state;
            Reason = reason;
            MinimumBuild = minimumBuild;
            ComponentName = componentName;
        }
    }

    /// <summary>
    /// Per-setting compatibility rules. This class only describes applicability; it never
    /// changes toggle state and never applies or resets a Windows setting.
    /// </summary>
    internal static class TweakCompatibility {
        static readonly HashSet<string> GeneralSettings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "performanceSw", "allTrayIconsSw", "noMenuDelaySw", "networkSw", "reportingSw", "compatSw",
            "printSw", "faxSw", "stickySw", "smartScreenSw", "enableUtcSw", "mouseWheelSw",
            "officeTelemetrySw", "ffTelemetrySw", "chromeTelemetrySw", "nvidiaTelemetrySw", "vsSw",
            "telemetryTasksSw", "mediaSharingSw", "homegroupSw", "smb1Sw", "smb2Sw", "disableOneDriveSw",
            "defenderTelemetrySw", "systemRestoreSw", "superfetchSw", "hibernateSw", "ntfsStampSw", "winSearchSw",
            // These controls are available across Optimizer-supported Windows versions and have
            // no additional OS, component, or hardware prerequisite.
            "hpetSw", "loginVerboseSw", "regBackupSw"
        };

        static readonly HashSet<string> Windows10And11Settings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "oldExplorerSw", "hideWeatherSw", "hideSearchSw", "peopleSw", "longPathsSw", "tpmSw", "sensorSw",
            "castSw", "oldMixerSw", "vbsSw", "classicPhotoViewerSw", "modernStandbySw",
            "telemetryServicesSw", "cortanaSw", "privacySw", "biometricsSw", "locationServicesSw", "newsInterestsSw",
            "adsSw", "edgeTelemetrySw", "edgeAiSw", "gameModeSw", "hagsSw", "xboxSw", "gameBarSw",
            "inkSw", "spellSw", "ccSw", "autoUpdatesSw", "storeUpdatesSw", "insiderSw", "driversSw",
            // OneDrive removal is a Windows 10/11 client feature. Service-host splitting has
            // additional build, Server, and physical-memory requirements evaluated below.
            "uODSw", "svcHostSplittingToggle"
        };

        static readonly HashSet<string> Windows11Settings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "leftTaskbarSw", "chatSw", "stickersSw", "snapAssistSw", "classicContextSw", "compactModeSw", "copilotSw"
        };

        // These explicit baseline lists are a review decision: their OS group membership is
        // sufficient and they have no additional build, optional-component, or hardware gate.
        // A newly added setting must either get a dedicated case below or be deliberately
        // added to one of these lists. Unknown names fail closed as CompatibilityState.Unknown.
        static readonly HashSet<string> GeneralBaselineSettings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "hpetSw", "loginVerboseSw", "regBackupSw", "performanceSw", "noMenuDelaySw", "networkSw",
            "reportingSw", "compatSw", "stickySw", "smartScreenSw", "enableUtcSw", "officeTelemetrySw",
            "ffTelemetrySw", "chromeTelemetrySw", "vsSw", "telemetryTasksSw", "smb1Sw", "smb2Sw",
            "defenderTelemetrySw", "systemRestoreSw", "ntfsStampSw"
        };

        static readonly HashSet<string> Windows10And11BaselineSettings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "oldExplorerSw", "hideSearchSw", "tpmSw", "castSw", "classicPhotoViewerSw", "cortanaSw",
            "privacySw", "adsSw", "edgeTelemetrySw", "edgeAiSw", "inkSw", "spellSw", "autoUpdatesSw",
            "storeUpdatesSw", "insiderSw", "driversSw"
        };

        static readonly HashSet<string> Windows11BaselineSettings = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "leftTaskbarSw", "snapAssistSw", "classicContextSw", "compactModeSw"
        };

        internal static IEnumerable<string> GetSettingNames()
        {
            foreach (string name in GeneralSettings) yield return name;
            foreach (string name in Windows10And11Settings) yield return name;
            foreach (string name in Windows11Settings) yield return name;
        }

        internal static TweakCompatibilityResult Evaluate(string settingName, SystemProfile profile)
        {
            if (string.IsNullOrWhiteSpace(settingName))
                return new TweakCompatibilityResult(CompatibilityState.Unknown);

            if (profile == null || profile.Windows == null || !profile.Windows.IsKnown)
                return new TweakCompatibilityResult(CompatibilityState.Unknown);

            WindowsIdentityInfo windows = profile.Windows;
            if (!SystemCompatibility.IsOptimizerSupported(windows))
                return new TweakCompatibilityResult(CompatibilityState.NotApplicable, TweakCompatibilityReason.WindowsVersion);

            bool isWindows10 = SystemCompatibility.IsWindows10(windows);
            bool isWindows11 = SystemCompatibility.IsWindows11(windows);

            if (GeneralSettings.Contains(settingName))
                return EvaluateGeneral(settingName, profile, windows, isWindows10, isWindows11);

            if (Windows10And11Settings.Contains(settingName))
            {
                if (!isWindows10 && !isWindows11)
                    return new TweakCompatibilityResult(CompatibilityState.NotApplicable, TweakCompatibilityReason.Windows10Or11);
                return EvaluateWindows10And11(settingName, profile, windows, isWindows10, isWindows11);
            }

            if (Windows11Settings.Contains(settingName))
            {
                if (!isWindows11)
                    return new TweakCompatibilityResult(CompatibilityState.NotApplicable, TweakCompatibilityReason.Windows11);
                return EvaluateWindows11(settingName, windows);
            }

            return new TweakCompatibilityResult(CompatibilityState.Unknown);
        }

        static TweakCompatibilityResult EvaluateGeneral(string name, SystemProfile profile, WindowsIdentityInfo windows,
            bool isWindows10, bool isWindows11)
        {
            switch (name)
            {
                case "allTrayIconsSw":
                    return isWindows10 ? Supported() : NotApplicable(TweakCompatibilityReason.Windows10Only);

                case "homegroupSw":
                    if (windows.OptimizerVersion == WindowsVersion.Windows7 || windows.OptimizerVersion == WindowsVersion.Windows8)
                        return Supported();
                    if (isWindows10)
                    {
                        if (!windows.Build.HasValue) return Unknown();
                        return windows.Build.Value >= 17134 ? NotApplicable(TweakCompatibilityReason.WindowsVersion) : Supported();
                    }
                    return NotApplicable(TweakCompatibilityReason.WindowsVersion);

                case "disableOneDriveSw":
                    return windows.OptimizerVersion == WindowsVersion.Windows8
                        ? Supported() : NotApplicable(TweakCompatibilityReason.WindowsVersion);

                case "faxSw":
                    return RequireService(profile, "Fax");
                case "printSw":
                    return RequireService(profile, "Spooler");
                case "mouseWheelSw":
                    return EvaluateCapability(profile.HasWheelMouseDevice, TweakCompatibilityReason.Hardware);
                case "mediaSharingSw":
                    return RequireService(profile, "WMPNetworkSvc");
                case "superfetchSw":
                    return RequireService(profile, "SysMain");
                case "winSearchSw":
                    return RequireService(profile, "WSearch");
                case "hibernateSw":
                    return EvaluateCapability(profile.SupportsHibernate, TweakCompatibilityReason.Hardware);
                case "nvidiaTelemetrySw":
                    return EvaluateCapability(profile.HasNvidiaGpu, TweakCompatibilityReason.Hardware);
                default:
                    return GeneralBaselineSettings.Contains(name) ? Supported() : Unknown();
            }
        }

        static TweakCompatibilityResult EvaluateWindows10And11(string name, SystemProfile profile,
            WindowsIdentityInfo windows, bool isWindows10, bool isWindows11)
        {
            switch (name)
            {
                case "uODSw":
                    return windows.IsServer
                        ? NotApplicable(TweakCompatibilityReason.WindowsVersion)
                        : Supported();

                case "svcHostSplittingToggle":
                    return EvaluateServiceHostSplitting(profile, windows, isWindows10, isWindows11);

                case "hideWeatherSw":
                    return RequireWindows10Build(windows, isWindows10, 19043);

                case "newsInterestsSw":
                    if (!isWindows10) return NotApplicable(TweakCompatibilityReason.WindowsVersion);
                    if (!windows.Build.HasValue) return Unknown();
                    if (windows.Build.Value < 19043) return NotApplicable(TweakCompatibilityReason.MinimumBuild, 19043);
                    if (string.IsNullOrWhiteSpace(windows.Edition)) return Unknown();
                    return IsNewsInterestsEdition(windows.Edition)
                        ? Supported() : NotApplicable(TweakCompatibilityReason.WindowsEdition);

                case "peopleSw":
                    return RequireWindows10Build(windows, isWindows10, 16299);

                case "oldMixerSw":
                    return isWindows10 ? Supported() : NotApplicable(TweakCompatibilityReason.WindowsVersion);

                case "longPathsSw":
                    return isWindows11 ? Supported() : RequireWindows10Build(windows, isWindows10, 14393);

                case "vbsSw":
                    // The current UI exposes this control on Windows 11 only; keep the
                    // compatibility result aligned with that supported workflow.
                    return isWindows11 ? Supported() : NotApplicable(TweakCompatibilityReason.WindowsVersion);

                case "gameModeSw":
                    return isWindows11 ? Supported() : RequireWindows10Build(windows, isWindows10, 15063);

                case "hagsSw":
                    TweakCompatibilityResult hagsOs = isWindows11 ? Supported() : RequireWindows10Build(windows, isWindows10, 19041);
                    if (hagsOs.State != CompatibilityState.Supported) return hagsOs;
                    if (!profile.HasGraphicsAdapter.HasValue) return Unknown();
                    if (!profile.HasGraphicsAdapter.Value) return NotApplicable(TweakCompatibilityReason.Hardware);
                    // GPU WDDM version is not queried reliably by the current detector. Do not
                    // claim full support merely because the OS build and a GPU are present.
                    return new TweakCompatibilityResult(CompatibilityState.Warning, TweakCompatibilityReason.GraphicsDriver);

                case "modernStandbySw":
                    return EvaluateCapability(profile.SupportsModernStandby, TweakCompatibilityReason.Hardware);

                case "sensorSw":
                    return EvaluateCapability(profile.HasSensorDevices, TweakCompatibilityReason.Hardware);

                case "biometricsSw":
                    return RequireService(profile, "WbioSrvc");

                case "locationServicesSw":
                    return RequireService(profile, "lfsvc");

                case "telemetryServicesSw":
                    return RequireAnyService(profile, "DiagTrack", "dmwappushservice");

                case "xboxSw":
                    return RequireAnyService(profile, "XblAuthManager", "XblGameSave", "XboxNetApiSvc", "XboxGipSvc");

                case "gameBarSw":
                    return isWindows11 ? Supported() : RequireWindows10Build(windows, isWindows10, 15063);

                case "ccSw":
                    return isWindows11 ? Supported() : RequireWindows10Build(windows, isWindows10, 17763);

                default:
                    return Windows10And11BaselineSettings.Contains(name) ? Supported() : Unknown();
            }
        }

        static TweakCompatibilityResult EvaluateServiceHostSplitting(SystemProfile profile,
            WindowsIdentityInfo windows, bool isWindows10, bool isWindows11)
        {
            // The registry implementation intentionally does not expose this operation on Server,
            // even when /unsafe is enabled.
            if (windows.IsServer)
                return NotApplicable(TweakCompatibilityReason.WindowsVersion);

            if (isWindows11)
            {
                if (!windows.Build.HasValue) return Unknown();
                if (windows.Build.Value < 22000)
                    return NotApplicable(TweakCompatibilityReason.MinimumBuild, 22000);
            }
            else
            {
                TweakCompatibilityResult osResult = RequireWindows10Build(windows, isWindows10, 15063);
                if (osResult.State != CompatibilityState.Supported) return osResult;
            }

            // Match Utilities.TrySetSvcHostProcessSplitting: Windows only enables the standard
            // service-host split behavior above the 3.5 GiB physical-memory threshold.
            if (!profile.UsableMemoryBytes.HasValue)
                return Unknown();

            ulong thresholdBytes = Utilities.DefaultSvcHostSplitThresholdInKb * 1024UL;
            return profile.UsableMemoryBytes.Value > thresholdBytes
                ? Supported()
                : NotApplicable(TweakCompatibilityReason.InsufficientMemory);
        }

        static TweakCompatibilityResult EvaluateWindows11(string name, WindowsIdentityInfo windows)
        {
            if (!windows.Build.HasValue) return Unknown();
            if (windows.Build.Value < 22000)
                return NotApplicable(TweakCompatibilityReason.MinimumBuild, 22000);

            switch (name)
            {
                case "stickersSw":
                case "copilotSw":
                    return RequireWindows11Build(windows, 22621);
                case "chatSw":
                    return windows.Build.Value >= 22631
                        ? NotApplicable(TweakCompatibilityReason.WindowsVersion)
                        : Supported();
                default:
                    return Windows11BaselineSettings.Contains(name) ? Supported() : Unknown();
            }
        }

        static bool IsNewsInterestsEdition(string edition)
        {
            return edition.StartsWith("Pro", StringComparison.OrdinalIgnoreCase) ||
                edition.StartsWith("Professional", StringComparison.OrdinalIgnoreCase) ||
                edition.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase) ||
                edition.StartsWith("Education", StringComparison.OrdinalIgnoreCase);
        }

        static TweakCompatibilityResult RequireService(SystemProfile profile, string serviceName)
        {
            if (profile == null || !profile.ServiceInventoryAvailable || profile.ServiceNames == null)
                return Unknown();
            return profile.ServiceNames.Contains(serviceName)
                ? Supported() : NotApplicable(TweakCompatibilityReason.Component, null, serviceName);
        }

        static TweakCompatibilityResult RequireAnyService(SystemProfile profile, params string[] serviceNames)
        {
            if (profile == null || !profile.ServiceInventoryAvailable || profile.ServiceNames == null)
                return Unknown();

            for (int i = 0; i < serviceNames.Length; i++)
            {
                if (profile.ServiceNames.Contains(serviceNames[i]))
                    return Supported();
            }

            return NotApplicable(TweakCompatibilityReason.Component, null, string.Join(" / ", serviceNames));
        }

        static TweakCompatibilityResult EvaluateCapability(bool? capability, TweakCompatibilityReason reason)
        {
            if (!capability.HasValue) return Unknown();
            return capability.Value ? Supported() : NotApplicable(reason);
        }

        static TweakCompatibilityResult RequireWindows10Build(WindowsIdentityInfo windows, bool isWindows10, int minimumBuild)
        {
            if (!isWindows10) return NotApplicable(TweakCompatibilityReason.WindowsVersion);
            if (!windows.Build.HasValue) return Unknown();
            return windows.Build.Value >= minimumBuild
                ? Supported() : NotApplicable(TweakCompatibilityReason.MinimumBuild, minimumBuild);
        }

        static TweakCompatibilityResult RequireWindows11Build(WindowsIdentityInfo windows, int minimumBuild)
        {
            if (!windows.Build.HasValue) return Unknown();
            return windows.Build.Value >= minimumBuild
                ? Supported() : NotApplicable(TweakCompatibilityReason.MinimumBuild, minimumBuild);
        }

        static TweakCompatibilityResult Supported()
        {
            return new TweakCompatibilityResult(CompatibilityState.Supported);
        }

        static TweakCompatibilityResult Unknown()
        {
            return new TweakCompatibilityResult(CompatibilityState.Unknown);
        }

        static TweakCompatibilityResult NotApplicable(TweakCompatibilityReason reason, int? minimumBuild = null,
            string componentName = null)
        {
            return new TweakCompatibilityResult(CompatibilityState.NotApplicable, reason, minimumBuild, componentName);
        }
    }
}
