namespace Optimizer {
    /// <summary>Central Windows-version checks used by existing platform-specific features.</summary>
    internal static class SystemCompatibility {
        internal static bool IsOptimizerSupported(WindowsIdentityInfo windows)
        {
            return windows != null && windows.IsKnown && windows.OptimizerVersion != WindowsVersion.Unsupported &&
                (!windows.IsServer || Program.UNSAFE_MODE);
        }

        internal static bool IsWindowsVersion(WindowsIdentityInfo windows, WindowsVersion version)
        {
            return windows != null && windows.IsKnown && windows.OptimizerVersion == version &&
                (!windows.IsServer || Program.UNSAFE_MODE);
        }

        internal static WindowsVersion GetEffectiveWindowsVersion(WindowsIdentityInfo windows)
        {
            return IsOptimizerSupported(windows) ? windows.OptimizerVersion : WindowsVersion.Unsupported;
        }

        internal static bool IsWindows10(WindowsIdentityInfo windows)
        {
            return IsWindowsVersion(windows, WindowsVersion.Windows10);
        }

        internal static bool IsWindows11(WindowsIdentityInfo windows)
        {
            return IsWindowsVersion(windows, WindowsVersion.Windows11) && !windows.IsServer;
        }

        internal static string GetStateText(CompatibilityState state, string supported, string notApplicable, string unknown, string warning)
        {
            switch (state)
            {
                case CompatibilityState.Supported: return supported;
                case CompatibilityState.NotApplicable: return notApplicable;
                case CompatibilityState.Warning: return warning;
                default: return unknown;
            }
        }

        internal static bool SupportsServiceHostSplitting(WindowsIdentityInfo windows)
        {
            if (windows == null || !windows.IsKnown || windows.IsServer) return false;
            if (IsWindows11(windows)) return true;
            return IsWindows10(windows) && windows.Build.HasValue && windows.Build.Value >= 15063;
        }
    }
}
