using System;
using System.Collections.Generic;

namespace Optimizer {
    internal enum DeviceFormFactor {
        Unknown,
        Desktop,
        Laptop,
        Mobile,
        Tablet,
        Workstation,
        Server,
        Appliance,
        VirtualMachine
    }
    internal enum CompatibilityState {
        Unknown,
        Supported,
        NotApplicable,
        Warning
    }

    internal sealed class WindowsIdentityInfo {
        internal string ProductName { get; set; }
        internal string Edition { get; set; }
        internal string DisplayVersion { get; set; }
        internal string Architecture { get; set; }
        internal string InstallationType { get; set; }
        internal int? Build { get; set; }
        internal int? Revision { get; set; }
        internal bool IsServer { get; set; }
        internal bool IsKnown { get; set; }
        internal WindowsVersion OptimizerVersion { get; set; }

        internal string BuildDisplay
        {
            get
            {
                if (!Build.HasValue) return string.Empty;
                return Revision.HasValue
                    ? Build.Value.ToString() + "." + Revision.Value.ToString()
                    : Build.Value.ToString();
            }
        }
    }

    internal sealed class SystemProfile {
        internal WindowsIdentityInfo Windows { get; set; }
        internal ulong? InstalledMemoryBytes { get; set; }
        internal ulong? UsableMemoryBytes { get; set; }
        internal ulong? AvailableMemoryBytes { get; set; }
        internal string CpuName { get; set; }
        internal string CpuManufacturer { get; set; }
        internal int? CpuCores { get; set; }
        internal int? CpuThreads { get; set; }
        internal string DeviceManufacturer { get; set; }
        internal string DeviceModel { get; set; }
        internal DeviceFormFactor DeviceType { get; set; }
        internal bool? SupportsHibernate { get; set; }
        internal bool? SupportsModernStandby { get; set; }
        internal bool? HasWheelMouseDevice { get; set; }
        internal bool? HasGraphicsAdapter { get; set; }
        internal bool? HasNvidiaGpu { get; set; }
        internal bool? HasSensorDevices { get; set; }
        internal HashSet<string> ServiceNames { get; set; }
        internal bool ServiceInventoryAvailable { get; set; }
        internal DateTime CapturedAtLocal { get; set; }
    }
}
