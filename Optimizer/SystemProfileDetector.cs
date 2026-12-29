using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace Optimizer {
    /// <summary>
    /// Collects a small, read-only system profile. Registry and native memory queries are cheap;
    /// WMI reads for CPU, device, sensor, graphics, and service capabilities are bounded and must
    /// run on a worker thread. Missing or inaccessible capabilities remain unknown.
    /// </summary>
    internal static class SystemProfileDetector {
        const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        static readonly TimeSpan WmiTimeout = TimeSpan.FromSeconds(5);
        const int PowerCapabilitiesBufferSize = 256;
        const int SystemS4Offset = 6;
        const int AlwaysOnAlwaysConnectedOffset = 25;
        static readonly object WindowsIdentitySync = new object();
        static WindowsIdentityInfo _windowsIdentityCache;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        struct MemoryStatusEx {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx memoryStatus);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("powrprof.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool GetPwrCapabilities(IntPtr systemPowerCapabilities);

        [DllImport("kernel32.dll")]
        static extern void GetNativeSystemInfo(out NativeSystemInfo systemInfo);

        [StructLayout(LayoutKind.Sequential)]
        struct NativeSystemInfo {
            public ushort ProcessorArchitecture;
            public ushort Reserved;
            public uint PageSize;
            public IntPtr MinimumApplicationAddress;
            public IntPtr MaximumApplicationAddress;
            public UIntPtr ActiveProcessorMask;
            public uint NumberOfProcessors;
            public uint ProcessorType;
            public uint AllocationGranularity;
            public ushort ProcessorLevel;
            public ushort ProcessorRevision;
        }

        internal static SystemProfile Detect()
        {
            SystemProfile profile = new SystemProfile
            {
                Windows = ReadWindowsIdentity(),
                DeviceType = DeviceFormFactor.Unknown,
                ServiceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                CapturedAtLocal = DateTime.Now
            };

            ReadMemory(profile);
            ReadComputerSystem(profile);
            ReadProcessor(profile);
            ReadPowerCapabilities(profile);
            ReadMouseWheelCapability(profile);
            ReadGraphicsAdapters(profile);
            ReadSensorDevices(profile);
            ReadServiceInventory(profile);
            return profile;
        }

        /// <summary>Reads version information synchronously so existing startup tab gating and the profile use the same OS identity.</summary>
        internal static WindowsIdentityInfo ReadWindowsIdentity()
        {
            lock (WindowsIdentitySync)
            {
                if (_windowsIdentityCache == null)
                    _windowsIdentityCache = ReadWindowsIdentityCore();
                return _windowsIdentityCache;
            }
        }

        static WindowsIdentityInfo ReadWindowsIdentityCore()
        {
            WindowsIdentityInfo info = new WindowsIdentityInfo
            {
                ProductName = string.Empty,
                Edition = string.Empty,
                DisplayVersion = string.Empty,
                Architecture = GetArchitecture(),
                InstallationType = string.Empty,
                OptimizerVersion = WindowsVersion.Unsupported
            };

            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(CurrentVersionKey, false))
                {
                    if (key == null) return info;

                    info.ProductName = ReadRegistryString(key, "ProductName");
                    info.Edition = GetFriendlyEdition(ReadRegistryString(key, "EditionID"));
                    info.DisplayVersion = ReadRegistryString(key, "DisplayVersion");
                    if (string.IsNullOrWhiteSpace(info.DisplayVersion))
                        info.DisplayVersion = ReadRegistryString(key, "ReleaseId");
                    info.InstallationType = ReadRegistryString(key, "InstallationType");
                    info.Build = ReadRegistryInt(key, "CurrentBuildNumber");
                    if (!info.Build.HasValue) info.Build = ReadRegistryInt(key, "CurrentBuild");
                    info.Revision = ReadRegistryInt(key, "UBR");
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.ReadWindowsIdentity", ex.Message, ex.StackTrace);
            }

            info.IsServer = Contains(info.ProductName, "Server") || Contains(info.InstallationType, "Server");
            info.IsKnown = !string.IsNullOrWhiteSpace(info.ProductName) || info.Build.HasValue;
            info.OptimizerVersion = ClassifyWindowsVersion(info);
            info.ProductName = NormalizeProductName(info.ProductName, info.Build, info.IsServer);
            if (!string.IsNullOrWhiteSpace(info.Edition) && !Contains(info.ProductName, info.Edition))
                info.ProductName = (info.ProductName + " " + info.Edition).Trim();
            return info;
        }

        static WindowsVersion ClassifyWindowsVersion(WindowsIdentityInfo info)
        {
            if (!info.IsKnown && string.IsNullOrWhiteSpace(info.ProductName)) return WindowsVersion.Unsupported;

            if (info.IsServer)
            {
                // Identify the Server generation independently of /unsafe. The OS identity is
                // cached before Program parses command-line switches, so policy must not affect detection.
                if (info.Build.HasValue)
                {
                    if (info.Build.Value >= 14393) return WindowsVersion.Windows10;
                    if (info.Build.Value >= 9200) return WindowsVersion.Windows8;
                    if (info.Build.Value >= 6001) return WindowsVersion.Windows7;
                }
                if (Contains(info.ProductName, "Server 2008")) return WindowsVersion.Windows7;
                if (Contains(info.ProductName, "Server 2012")) return WindowsVersion.Windows8;
                if (Contains(info.ProductName, "Server 2016") || Contains(info.ProductName, "Server 2019") ||
                    Contains(info.ProductName, "Server 2022") || Contains(info.ProductName, "Server 2025"))
                    return WindowsVersion.Windows10;
                return WindowsVersion.Unsupported;
            }

            if (info.Build.HasValue)
            {
                if (info.Build.Value >= 22000) return WindowsVersion.Windows11;
                if (info.Build.Value >= 10240) return WindowsVersion.Windows10;
                if (info.Build.Value >= 9600) return WindowsVersion.Windows8;
                if (info.Build.Value >= 7600) return WindowsVersion.Windows7;
            }

            if (Contains(info.ProductName, "Windows 11")) return WindowsVersion.Windows11;
            if (Contains(info.ProductName, "Windows 10")) return WindowsVersion.Windows10;
            if (Contains(info.ProductName, "Windows 8")) return WindowsVersion.Windows8;
            if (Contains(info.ProductName, "Windows 7")) return WindowsVersion.Windows7;
            return WindowsVersion.Unsupported;
        }

        static string NormalizeProductName(string productName, int? build, bool isServer)
        {
            if (string.IsNullOrWhiteSpace(productName)) return productName ?? string.Empty;
            if (!isServer && build.HasValue && build.Value >= 22000 && productName.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase))
                return "Windows 11" + productName.Substring("Windows 10".Length);
            return productName.Trim();
        }

        static string GetFriendlyEdition(string editionId)
        {
            if (string.IsNullOrWhiteSpace(editionId)) return string.Empty;
            switch (editionId.Trim())
            {
                case "Core": return "Home";
                case "CoreN": return "Home N";
                case "CoreSingleLanguage": return "Home Single Language";
                case "CoreCountrySpecific": return "Home China";
                case "CoreConnected": return "Home";
                case "CoreConnectedN": return "Home N";
                case "Professional": return "Pro";
                case "ProfessionalN": return "Pro N";
                case "ProfessionalWorkstation": return "Pro for Workstations";
                case "ProfessionalWorkstationN": return "Pro for Workstations N";
                case "ProfessionalEducation": return "Pro Education";
                case "ProfessionalEducationN": return "Pro Education N";
                case "EnterpriseS": return "Enterprise LTSC";
                case "EnterpriseSN": return "Enterprise N LTSC";
                case "EnterpriseN": return "Enterprise N";
                case "EnterpriseG": return "Enterprise G";
                case "EnterpriseGN": return "Enterprise G N";
                case "EnterpriseEval": return "Enterprise Evaluation";
                case "IoTEnterprise": return "IoT Enterprise";
                case "IoTEnterpriseS": return "IoT Enterprise LTSC";
                case "IoTEnterpriseK": return "IoT Enterprise K";
                case "ServerRdsh":
                case "EnterpriseMultiSession": return "Enterprise multi-session";
                case "ServerStandard":
                case "ServerStandardACor": return "Standard";
                case "ServerDatacenter":
                case "ServerDatacenterACor": return "Datacenter";
                case "ServerEssentials": return "Essentials";
                case "ServerSolution":
                case "ServerCloudStorage": return "Storage Server";
                case "ServerAzureStackHCICor": return "Azure Stack HCI";
                case "Cloud": return "S";
                case "CloudN": return "S N";
                case "CloudEdition": return "SE";
                case "CloudEditionN": return "SE N";
                case "Education": return "Education";
                case "EducationN": return "Education N";
                case "Enterprise": return "Enterprise";
                default: return editionId.Trim();
            }
        }

        static string GetArchitecture()
        {
            // IsWow64Process2 reports the native machine even when this AnyCPU application
            // is running under x86/x64 emulation (notably on ARM64 Windows).
            try
            {
                ushort processMachine;
                ushort nativeMachine;
                if (IsWow64Process2(GetCurrentProcess(), out processMachine, out nativeMachine))
                {
                    string architecture = MapMachineArchitecture(nativeMachine);
                    if (!string.IsNullOrEmpty(architecture)) return architecture;
                }
            }
            catch (EntryPointNotFoundException)
            {
                // Windows versions predating IsWow64Process2 use the native system-info fallback.
            }
            catch (DllNotFoundException)
            {
                // Kernel32 is always present on supported Windows; retain a safe fallback regardless.
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.GetArchitecture.IsWow64Process2", ex.Message, ex.StackTrace);
            }

            try
            {
                NativeSystemInfo systemInfo;
                GetNativeSystemInfo(out systemInfo);
                string architecture = MapProcessorArchitecture(systemInfo.ProcessorArchitecture);
                if (!string.IsNullOrEmpty(architecture)) return architecture;
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.GetArchitecture.GetNativeSystemInfo", ex.Message, ex.StackTrace);
            }

            // The machine environment key is not affected by the process bitness.
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", false))
                {
                    string architecture = key == null ? null : key.GetValue("PROCESSOR_ARCHITECTURE") as string;
                    architecture = MapEnvironmentArchitecture(architecture);
                    if (!string.IsNullOrEmpty(architecture)) return architecture;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.GetArchitecture.Registry", ex.Message, ex.StackTrace);
            }

            return Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit";
        }

        static string MapMachineArchitecture(ushort machine)
        {
            switch (machine)
            {
                case 0x014c: return "x86";   // IMAGE_FILE_MACHINE_I386
                case 0x01c0:
                case 0x01c2:
                case 0x01c4: return "ARM";
                case 0x0200: return "Itanium";
                case 0x8664: return "x64";   // IMAGE_FILE_MACHINE_AMD64
                case 0xAA64: return "ARM64"; // IMAGE_FILE_MACHINE_ARM64
                default: return null;        // IMAGE_FILE_MACHINE_UNKNOWN or future architecture
            }
        }

        static string MapProcessorArchitecture(ushort architecture)
        {
            switch (architecture)
            {
                case 0: return "x86";
                case 5: return "ARM";
                case 6: return "Itanium";
                case 9: return "x64";
                case 12: return "ARM64";
                default: return null;
            }
        }

        static string MapEnvironmentArchitecture(string architecture)
        {
            if (string.IsNullOrWhiteSpace(architecture)) return null;
            switch (architecture.Trim().ToUpperInvariant())
            {
                case "X86":
                case "I386": return "x86";
                case "AMD64": return "x64";
                case "IA64": return "Itanium";
                case "ARM":
                case "ARMNT": return "ARM";
                case "ARM64": return "ARM64";
                default: return null;
            }
        }

        static void ReadMemory(SystemProfile profile)
        {
            try
            {
                ulong installedKb;
                if (GetPhysicallyInstalledSystemMemory(out installedKb) && installedKb > 0 && installedKb <= ulong.MaxValue / 1024UL)
                    profile.InstalledMemoryBytes = installedKb * 1024UL;
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.ReadInstalledMemory", ex.Message, ex.StackTrace);
            }

            try
            {
                MemoryStatusEx status = new MemoryStatusEx();
                status.Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx));
                if (GlobalMemoryStatusEx(ref status))
                {
                    if (status.TotalPhys > 0) profile.UsableMemoryBytes = status.TotalPhys;
                    profile.AvailableMemoryBytes = status.AvailPhys;
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.ReadUsableMemory", ex.Message, ex.StackTrace);
            }
        }

        static void ReadComputerSystem(SystemProfile profile)
        {
            bool supportsExtendedSystemType = profile.Windows != null &&
                profile.Windows.Build.HasValue && profile.Windows.Build.Value >= 9600;

            try
            {
                string query = supportsExtendedSystemType
                    ? "SELECT Manufacturer, Model, PCSystemType, PCSystemTypeEx FROM Win32_ComputerSystem"
                    : "SELECT Manufacturer, Model, PCSystemType FROM Win32_ComputerSystem";
                using (ManagementObjectSearcher searcher = CreateSearcher(query))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    {
                        using (item)
                        {
                            profile.DeviceManufacturer = CleanHardwareValue(ReadString(item, "Manufacturer"));
                            profile.DeviceModel = CleanHardwareValue(ReadString(item, "Model"));
                            ushort? pcType = ReadUInt16(item, "PCSystemType");
                            ushort? pcTypeEx = supportsExtendedSystemType ? ReadUInt16(item, "PCSystemTypeEx") : null;
                            profile.DeviceType = ClassifyDevice(pcType, pcTypeEx, DeviceFormFactor.Unknown);
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.ReadComputerSystem", ex.Message, ex.StackTrace);
                if (supportsExtendedSystemType)
                {
                    // Older or customized WMI providers can omit PCSystemTypeEx despite the OS build.
                    // Retry the portable PCSystemType query before falling back to chassis data.
                    try
                    {
                        using (ManagementObjectSearcher searcher = CreateSearcher(
                            "SELECT Manufacturer, Model, PCSystemType FROM Win32_ComputerSystem"))
                        using (ManagementObjectCollection results = searcher.Get())
                        {
                            foreach (ManagementObject item in results)
                            {
                                using (item)
                                {
                                    if (string.IsNullOrWhiteSpace(profile.DeviceManufacturer))
                                        profile.DeviceManufacturer = CleanHardwareValue(ReadString(item, "Manufacturer"));
                                    if (string.IsNullOrWhiteSpace(profile.DeviceModel))
                                        profile.DeviceModel = CleanHardwareValue(ReadString(item, "Model"));
                                    profile.DeviceType = ClassifyDevice(ReadUInt16(item, "PCSystemType"), null, profile.DeviceType);
                                    break;
                                }
                            }
                        }
                    }
                    catch (Exception fallbackException)
                    {
                        Logger.LogError("SystemProfileDetector.ReadComputerSystemFallback", fallbackException.Message, fallbackException.StackTrace);
                    }
                }
            }

            if (IsVirtualMachine(profile.DeviceManufacturer, profile.DeviceModel))
            {
                profile.DeviceType = DeviceFormFactor.VirtualMachine;
                return;
            }

            // PCSystemTypeEx reports only a broad Mobile category. Refine it using the SMBIOS
            // chassis type so laptops can be distinguished from handheld/mobile devices.
            // Chassis information is also a fallback when WMI does not report a system type.
            if (profile.DeviceType == DeviceFormFactor.Unknown || profile.DeviceType == DeviceFormFactor.Mobile)
            {
                DeviceFormFactor chassisType = ReadChassisType();
                if (profile.DeviceType == DeviceFormFactor.Unknown ||
                    chassisType == DeviceFormFactor.Laptop || chassisType == DeviceFormFactor.Tablet ||
                    chassisType == DeviceFormFactor.Mobile)
                {
                    if (chassisType != DeviceFormFactor.Unknown)
                        profile.DeviceType = chassisType;
                }
            }
        }

        static DeviceFormFactor ReadChassisType()
        {
            try
            {
                List<ushort> chassisTypes = new List<ushort>();
                using (ManagementObjectSearcher searcher = CreateSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    {
                        using (item)
                        {
                            Array values = ReadValue(item, "ChassisTypes") as Array;
                            if (values == null) continue;
                            foreach (object chassis in values)
                            {
                                ushort parsed;
                                if (chassis != null && ushort.TryParse(Convert.ToString(chassis, CultureInfo.InvariantCulture),
                                    NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                                    chassisTypes.Add(parsed);
                            }
                        }
                    }
                }
                return ClassifyChassis(chassisTypes);
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.ReadChassis", ex.Message, ex.StackTrace);
                return DeviceFormFactor.Unknown;
            }
        }

        static bool IsVirtualMachine(string manufacturer, string model)
        {
            string identity = ((manufacturer ?? string.Empty) + " " + (model ?? string.Empty)).Trim();
            string[] indicators = {
                "Virtual Machine", "VMware", "VirtualBox", "innotek", "QEMU", "KVM",
                "HVM domU", "Xen", "Parallels", "Bochs", "Amazon EC2", "Google Compute Engine"
            };
            foreach (string indicator in indicators)
                if (Contains(identity, indicator)) return true;
            return false;
        }

        static void ReadProcessor(SystemProfile profile)
        {
            try
            {
                List<string> names = new List<string>();
                List<string> manufacturers = new List<string>();
                int cores = 0;
                int threads = 0;
                bool hasCores = false;
                bool hasThreads = false;

                using (ManagementObjectSearcher searcher = CreateSearcher(
                    "SELECT Name, Manufacturer, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    {
                        using (item)
                        {
                            string name = CleanHardwareValue(ReadString(item, "Name"));
                            string manufacturer = CleanHardwareValue(ReadString(item, "Manufacturer"));
                            if (!string.IsNullOrWhiteSpace(name) && !names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
                            if (!string.IsNullOrWhiteSpace(manufacturer) && !manufacturers.Contains(manufacturer, StringComparer.OrdinalIgnoreCase)) manufacturers.Add(manufacturer);

                            uint? itemCores = ReadUInt32(item, "NumberOfCores");
                            uint? itemThreads = ReadUInt32(item, "NumberOfLogicalProcessors");
                            if (itemCores.HasValue) { cores += (int)itemCores.Value; hasCores = true; }
                            if (itemThreads.HasValue) { threads += (int)itemThreads.Value; hasThreads = true; }
                        }
                    }
                }

                profile.CpuName = names.Count > 0 ? string.Join(" + ", names.ToArray()) : null;
                profile.CpuManufacturer = manufacturers.Count > 0 ? string.Join(" / ", manufacturers.ToArray()) : null;
                profile.CpuCores = hasCores && cores > 0 ? (int?)cores : null;
                profile.CpuThreads = hasThreads && threads > 0 ? (int?)threads : null;
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.ReadProcessor", ex.Message, ex.StackTrace);
            }
        }


        static void ReadPowerCapabilities(SystemProfile profile)
        {
            IntPtr capabilities = IntPtr.Zero;
            try
            {
                // SYSTEM_POWER_CAPABILITIES is a native Win32 structure. Allocate a generously
                // sized buffer and use the public winnt.h layout: SystemS4 is byte 6; AoAc is
                // byte 25 after ProcessorMinThrottle, ProcessorThrottleScale, spare2[4],
                // ProcessorMaxThrottle, FastSystemS4, Hiberboot and WakeAlarmPresent.
                capabilities = Marshal.AllocHGlobal(PowerCapabilitiesBufferSize);
                byte[] zeroed = new byte[PowerCapabilitiesBufferSize];
                Marshal.Copy(zeroed, 0, capabilities, zeroed.Length);
                if (!GetPwrCapabilities(capabilities)) return;

                profile.SupportsHibernate = Marshal.ReadByte(capabilities, SystemS4Offset) != 0;
                profile.SupportsModernStandby = Marshal.ReadByte(capabilities, AlwaysOnAlwaysConnectedOffset) != 0;
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.ReadPowerCapabilities", ex.Message, ex.StackTrace);
            }
            finally
            {
                if (capabilities != IntPtr.Zero) Marshal.FreeHGlobal(capabilities);
            }
        }

        /// <summary>
        /// Reads the platform's Modern Standby capability without running the full hardware
        /// inventory. A null result means the native capability query could not be completed.
        /// </summary>
        internal static bool? ReadModernStandbySupport()
        {
            SystemProfile profile = new SystemProfile();
            ReadPowerCapabilities(profile);
            return profile.SupportsModernStandby;
        }

        static void ReadMouseWheelCapability(SystemProfile profile)
        {
            try
            {
                profile.HasWheelMouseDevice = System.Windows.Forms.SystemInformation.MouseWheelPresent;
            }
            catch (Exception ex)
            {
                Logger.LogError("SystemProfileDetector.ReadMouseWheelCapability", ex.Message, ex.StackTrace);
            }
        }

        static void ReadGraphicsAdapters(SystemProfile profile)
        {
            bool hasAdapter = false;
            bool hasNvidia = false;
            bool allAdaptersIdentified = true;

            try
            {
                using (ManagementObjectSearcher searcher = CreateSearcher(
                    "SELECT Name, AdapterCompatibility, PNPDeviceID FROM Win32_VideoController"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    {
                        using (item)
                        {
                            hasAdapter = true;
                            string name = ReadString(item, "Name");
                            string manufacturer = ReadString(item, "AdapterCompatibility");
                            string deviceId = ReadString(item, "PNPDeviceID");
                            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(manufacturer) &&
                                string.IsNullOrWhiteSpace(deviceId))
                                allAdaptersIdentified = false;

                            if (Contains(name, "NVIDIA") || Contains(manufacturer, "NVIDIA") ||
                                Contains(deviceId, "VEN_10DE"))
                                hasNvidia = true;
                        }
                    }
                }

                profile.HasGraphicsAdapter = hasAdapter;
                if (hasNvidia)
                    profile.HasNvidiaGpu = true;
                else if (!hasAdapter || allAdaptersIdentified)
                    profile.HasNvidiaGpu = false;
                else
                    profile.HasNvidiaGpu = null;
            }
            catch (Exception ex)
            {
                // A failed WMI query is not evidence that the machine has no graphics hardware.
                Logger.LogError("SystemProfileDetector.ReadGraphicsAdapters", ex.Message, ex.StackTrace);
            }
        }

        static void ReadSensorDevices(SystemProfile profile)
        {
            try
            {
                bool hasSensors = false;
                using (ManagementObjectSearcher searcher = CreateSearcher(
                    "SELECT PNPClass FROM Win32_PnPEntity WHERE PNPClass = 'Sensor'"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    {
                        using (item)
                        {
                            hasSensors = true;
                            break;
                        }
                    }
                }

                profile.HasSensorDevices = hasSensors;
            }
            catch (Exception ex)
            {
                // Older providers, virtual machines, or restrictive WMI configurations may not
                // expose the PnP class. Leave this capability unknown in that case.
                Logger.LogError("SystemProfileDetector.ReadSensorDevices", ex.Message, ex.StackTrace);
            }
        }

        static void ReadServiceInventory(SystemProfile profile)
        {
            HashSet<string> serviceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher searcher = CreateSearcher("SELECT Name FROM Win32_Service"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject item in results)
                    {
                        using (item)
                        {
                            string name = ReadString(item, "Name");
                            if (!string.IsNullOrWhiteSpace(name)) serviceNames.Add(name);
                        }
                    }
                }

                // Publish only the complete snapshot; partial inventory must remain unknown.
                profile.ServiceNames = serviceNames;
                profile.ServiceInventoryAvailable = true;
            }
            catch (Exception ex)
            {
                profile.ServiceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                profile.ServiceInventoryAvailable = false;
                Logger.LogError("SystemProfileDetector.ReadServiceInventory", ex.Message, ex.StackTrace);
            }
        }

        static ManagementObjectSearcher CreateSearcher(string query)
        {
            EnumerationOptions options = new EnumerationOptions
            {
                ReturnImmediately = true,
                Rewindable = false,
                Timeout = WmiTimeout
            };
            return new ManagementObjectSearcher("root\\CIMV2", query, options);
        }

        static DeviceFormFactor ClassifyDevice(ushort? pcType, ushort? pcTypeEx, DeviceFormFactor current)
        {
            ushort? type = pcTypeEx.HasValue && pcTypeEx.Value >= 1 && pcTypeEx.Value <= 8
                ? pcTypeEx : pcType;
            if (!type.HasValue || type.Value == 0) return current;
            switch (type.Value)
            {
                case 1: return DeviceFormFactor.Desktop;
                case 2: return DeviceFormFactor.Mobile;
                case 3: return DeviceFormFactor.Workstation;
                case 4:
                case 5:
                case 7: return DeviceFormFactor.Server;
                case 6: return DeviceFormFactor.Appliance;
                case 8: return DeviceFormFactor.Tablet;
                default: return current;
            }
        }

        static DeviceFormFactor ClassifyChassis(List<ushort> chassisTypes)
        {
            if (chassisTypes == null || chassisTypes.Count == 0) return DeviceFormFactor.Unknown;
            if (chassisTypes.Contains((ushort)30)) return DeviceFormFactor.Tablet;
            if (chassisTypes.Contains((ushort)31) || chassisTypes.Contains((ushort)32)) return DeviceFormFactor.Tablet;
            if (chassisTypes.Contains((ushort)9) || chassisTypes.Contains((ushort)10) || chassisTypes.Contains((ushort)14) ||
                chassisTypes.Contains((ushort)8)) return DeviceFormFactor.Laptop;
            if (chassisTypes.Contains((ushort)11)) return DeviceFormFactor.Mobile;
            if (chassisTypes.Contains((ushort)23) || chassisTypes.Contains((ushort)28) || chassisTypes.Contains((ushort)29))
                return DeviceFormFactor.Server;
            if (chassisTypes.Contains((ushort)33) || chassisTypes.Contains((ushort)34)) return DeviceFormFactor.Appliance;
            if (chassisTypes.Contains((ushort)3) || chassisTypes.Contains((ushort)4) || chassisTypes.Contains((ushort)5) ||
                chassisTypes.Contains((ushort)6) || chassisTypes.Contains((ushort)7) || chassisTypes.Contains((ushort)13) ||
                chassisTypes.Contains((ushort)15) || chassisTypes.Contains((ushort)16) || chassisTypes.Contains((ushort)17) ||
                chassisTypes.Contains((ushort)24) || chassisTypes.Contains((ushort)35) || chassisTypes.Contains((ushort)36))
                return DeviceFormFactor.Desktop;
            return DeviceFormFactor.Unknown;
        }

        static string ReadRegistryString(RegistryKey key, string name)
        {
            object value = key.GetValue(name, null);
            return value == null ? string.Empty : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }

        static int? ReadRegistryInt(RegistryKey key, string name)
        {
            object value = key.GetValue(name, null);
            int parsed;
            return value != null && int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out parsed) ? (int?)parsed : null;
        }

        static object ReadValue(ManagementBaseObject item, string name)
        {
            try { return item.Properties[name] == null ? null : item[name]; }
            catch { return null; }
        }

        static string ReadString(ManagementBaseObject item, string name)
        {
            object value = ReadValue(item, name);
            return value == null ? null : Convert.ToString(value, CultureInfo.InvariantCulture).Trim();
        }

        static ushort? ReadUInt16(ManagementBaseObject item, string name)
        {
            object value = ReadValue(item, name);
            ushort parsed;
            return value != null && ushort.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out parsed) ? (ushort?)parsed : null;
        }

        static uint? ReadUInt32(ManagementBaseObject item, string name)
        {
            object value = ReadValue(item, name);
            uint parsed;
            return value != null && uint.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out parsed) ? (uint?)parsed : null;
        }

        static string CleanHardwareValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            string normalized = value.Trim();
            string[] placeholders = { "To Be Filled By O.E.M.", "Default string", "System Manufacturer", "System Product Name", "Unknown" };
            foreach (string placeholder in placeholders)
                if (string.Equals(normalized, placeholder, StringComparison.OrdinalIgnoreCase)) return null;
            return normalized;
        }

        static bool Contains(string value, string search)
        {
            return !string.IsNullOrEmpty(value) && value.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
