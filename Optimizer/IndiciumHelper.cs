using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Management;

namespace Optimizer {
    public static class IndiciumHelper {
        public static List<Volume> Volumes = new List<Volume>();
        public static List<Volume> Opticals = new List<Volume>();
        public static List<Volume> Removables = new List<Volume>();

        public static List<NetworkDevice> PhysicalAdapters = new List<NetworkDevice>();
        public static List<NetworkDevice> VirtualAdapters = new List<NetworkDevice>();

        public static List<Keyboard> Keyboards = new List<Keyboard>();
        public static List<PointingDevice> PointingDevices = new List<PointingDevice>();

        public static List<CPU> GetCPUs()
        {
            List<CPU> CPUs = new List<CPU>();
            string dep = "-";
            bool? hypervisorPresent = GetHypervisorPresent();

            try
            {
                using (ManagementObjectSearcher osSearcher = new ManagementObjectSearcher(
                    "SELECT DataExecutionPrevention_Available FROM Win32_OperatingSystem"))
                using (ManagementObjectCollection osResults = osSearcher.Get())
                {
                    foreach (ManagementObject mo in osResults)
                    {
                        using (mo)
                        {
                            dep = GetBoolean(mo, "DataExecutionPrevention_Available") ? "Yes" : "No";
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetCPUs.OS", ex.Message, ex.StackTrace);
            }

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Name, L2CacheSize, L3CacheSize, NumberOfCores, NumberOfLogicalProcessors, ThreadCount, " +
                    "VirtualizationFirmwareEnabled, Stepping, Revision FROM Win32_Processor"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            CPU cpu = new CPU();
                            cpu.Name = GetHardwareString(mo, "Name");
                            cpu.L2CacheSize = ByteSize.FromKiloBytes(GetHardwareDouble(mo, "L2CacheSize"));
                            cpu.L3CacheSize = ByteSize.FromKiloBytes(GetHardwareDouble(mo, "L3CacheSize"));
                            cpu.Cores = GetHardwareUInt32(mo, "NumberOfCores");
                            cpu.LogicalCpus = GetHardwareUInt32(mo, "NumberOfLogicalProcessors");

                            uint threads = GetHardwareUInt32(mo, "ThreadCount");
                            cpu.Threads = threads > 0 ? threads : cpu.LogicalCpus;

                            if (Utilities.CurrentWindowsVersion != WindowsVersion.Windows7)
                            {
                                bool? firmwareEnabled = GetNullableBoolean(mo, "VirtualizationFirmwareEnabled");

                                // Windows can mask the firmware virtualization flags when a hypervisor is running.
                                // In that case, HypervisorPresent is the authoritative signal that virtualization is active.
                                if (hypervisorPresent == true || firmwareEnabled == true)
                                {
                                    cpu.Virtualization = "Yes";
                                }
                                else if (hypervisorPresent == false && firmwareEnabled == false)
                                {
                                    cpu.Virtualization = "No";
                                }
                                else
                                {
                                    cpu.Virtualization = "-";
                                }
                            }
                            else
                            {
                                cpu.Virtualization = "-";
                            }

                            cpu.DataExecutionPrevention = dep;
                            cpu.Stepping = GetHardwareString(mo, "Stepping");
                            cpu.Revision = GetHardwareString(mo, "Revision");

                            if (string.IsNullOrEmpty(cpu.Name)) cpu.Name = GetCPUNameAlternative();
                            CPUs.Add(cpu);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetCPUs", ex.Message, ex.StackTrace);
            }

            return CPUs;
        }

        private static string GetCPUNameAlternative()
        {
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", false))
            {
                return key.GetValue("ProcessorNameString").ToString();
            }
        }

        public static VirtualMemory GetVM()
        {
            VirtualMemory vm = new VirtualMemory();

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT TotalVirtualMemorySize, FreeVirtualMemory FROM Win32_OperatingSystem"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            vm.TotalVirtualMemory = ByteSize.FromKiloBytes(GetHardwareUInt64(mo, "TotalVirtualMemorySize"));
                            vm.AvailableVirtualMemory = ByteSize.FromKiloBytes(GetHardwareUInt64(mo, "FreeVirtualMemory"));
                            vm.UsedVirtualMemory = vm.TotalVirtualMemory.Subtract(vm.AvailableVirtualMemory);
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetVM", ex.Message, ex.StackTrace);
            }

            return vm;
        }

        public static List<RAM> GetRAM()
        {
            List<RAM> modules = new List<RAM>();

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT BankLabel, Capacity, Manufacturer, Speed, ConfiguredClockSpeed, MemoryType, SMBIOSMemoryType, FormFactor FROM Win32_PhysicalMemory"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            RAM module = new RAM();
                            module.BankLabel = GetHardwareString(mo, "BankLabel");
                            module.Capacity = ByteSize.FromBytes(GetHardwareDouble(mo, "Capacity"));
                            module.Manufacturer = GetHardwareString(mo, "Manufacturer");

                            uint configuredSpeed = GetHardwareUInt32(mo, "ConfiguredClockSpeed");
                            uint reportedSpeed = GetHardwareUInt32(mo, "Speed");
                            module.Speed = configuredSpeed > 0 ? configuredSpeed : reportedSpeed;

                            uint smbiosType = GetHardwareUInt32(mo, "SMBIOSMemoryType");
                            module.MemoryType = smbiosType > 0
                                ? SanitizeSmbiosMemoryType(smbiosType)
                                : SanitizeMemoryType(GetHardwareUInt16(mo, "MemoryType"));
                            module.FormFactor = SanitizeFormFactor(GetHardwareUInt16(mo, "FormFactor"));

                            modules.Add(module);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetRAM", ex.Message, ex.StackTrace);
            }

            return modules;
        }

        public static List<Motherboard> GetMotherboards()
        {
            List<Motherboard> mobos = new List<Motherboard>();
            string systemManufacturer = string.Empty;
            string systemModel = string.Empty;
            string chipset = string.Empty;
            string biosName = string.Empty;
            string biosManufacturer = string.Empty;
            string biosVersion = string.Empty;
            string biosBuildNumber = string.Empty;

            // Keep each query independent so one unavailable WMI class does not suppress other data.
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Model, Manufacturer, Product, Version FROM Win32_BaseBoard"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            mobos.Add(new Motherboard
                            {
                                Model = GetHardwareString(mo, "Model"),
                                Manufacturer = GetHardwareString(mo, "Manufacturer"),
                                Product = GetHardwareString(mo, "Product"),
                                Version = GetHardwareString(mo, "Version")
                            });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetMotherboards.BaseBoard", ex.Message, ex.StackTrace);
            }

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            systemManufacturer = GetHardwareString(mo, "Manufacturer");
                            systemModel = GetHardwareString(mo, "Model");
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetMotherboards.ComputerSystem", ex.Message, ex.StackTrace);
            }

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Name, Manufacturer FROM Win32_IDEController"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            string name = GetHardwareString(mo, "Name");
                            string manufacturer = GetHardwareString(mo, "Manufacturer");
                            if (!string.IsNullOrEmpty(name)) chipset = name;
                            else if (!string.IsNullOrEmpty(manufacturer)) chipset = manufacturer;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetMotherboards.IDEController", ex.Message, ex.StackTrace);
            }

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Name, Manufacturer, Version, BuildNumber FROM Win32_BIOS"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            biosName = GetHardwareString(mo, "Name");
                            biosManufacturer = GetHardwareString(mo, "Manufacturer");
                            biosVersion = GetHardwareString(mo, "Version");
                            biosBuildNumber = GetHardwareString(mo, "BuildNumber");
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetMotherboards.BIOS", ex.Message, ex.StackTrace);
            }

            if (mobos.Count == 0 && (!string.IsNullOrWhiteSpace(systemManufacturer) ||
                !string.IsNullOrWhiteSpace(systemModel) || !string.IsNullOrWhiteSpace(chipset) ||
                !string.IsNullOrWhiteSpace(biosName) || !string.IsNullOrWhiteSpace(biosManufacturer) ||
                !string.IsNullOrWhiteSpace(biosVersion) || !string.IsNullOrWhiteSpace(biosBuildNumber)))
            {
                mobos.Add(new Motherboard());
            }

            foreach (Motherboard motherboard in mobos)
            {
                motherboard.SystemManufacturer = systemManufacturer;
                motherboard.SystemModel = systemModel;
                motherboard.Chipset = chipset;
                motherboard.BIOSName = biosName;
                motherboard.BIOSManufacturer = biosManufacturer;
                motherboard.BIOSVersion = biosVersion;
                motherboard.BIOSBuildNumber = biosBuildNumber;
            }

            return mobos;
        }

        public static List<Disk> GetDisks()
        {
            List<Disk> disks = new List<Disk>();

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Model, BytesPerSector, FirmwareRevision, MediaType, Size FROM Win32_DiskDrive"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            Disk disk = new Disk();
                            disk.Model = GetHardwareString(mo, "Model");
                            disk.BytesPerSector = GetHardwareUInt32(mo, "BytesPerSector");
                            disk.FirmwareRevision = GetHardwareString(mo, "FirmwareRevision");
                            disk.MediaType = GetHardwareString(mo, "MediaType");
                            double size = GetHardwareDouble(mo, "Size");
                            if (size > 0) disk.Capacity = ByteSize.FromBytes(size);
                            disks.Add(disk);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetDisks", ex.Message, ex.StackTrace);
            }

            return disks;
        }

        public static void GetVolumes()
        {
            Volumes.Clear();
            Opticals.Clear();
            Removables.Clear();

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT BlockSize, Capacity, Compressed, DriveLetter, DriveType, FileSystem, FreeSpace, IndexingEnabled, Label FROM Win32_Volume"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            Volume volume = new Volume();
                            volume.BlockSize = GetHardwareUInt64(mo, "BlockSize");
                            volume.Capacity = ByteSize.FromBytes(GetHardwareDouble(mo, "Capacity"));
                            volume.Compressed = GetBoolean(mo, "Compressed") ? "Yes" : "No";
                            volume.DriveLetter = GetHardwareString(mo, "DriveLetter");
                            uint driveType = GetHardwareUInt32(mo, "DriveType");
                            volume.DriveType = SanitizeDriveType(driveType);
                            volume.FileSystem = GetHardwareString(mo, "FileSystem");
                            volume.FreeSpace = ByteSize.FromBytes(GetHardwareDouble(mo, "FreeSpace"));
                            volume.UsedSpace = volume.Capacity.Subtract(volume.FreeSpace);
                            volume.Indexing = GetBoolean(mo, "IndexingEnabled") ? "Yes" : "No";
                            volume.Label = GetHardwareString(mo, "Label");

                            if (driveType == 2) Removables.Add(volume);
                            else if (driveType == 5) Opticals.Add(volume);
                            else Volumes.Add(volume);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetVolumes", ex.Message, ex.StackTrace);
            }
        }

        public static void GetPeripherals()
        {
            Keyboards.Clear();
            PointingDevices.Clear();

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Description, Layout, Status, NumberOfFunctionKeys, IsLocked FROM Win32_Keyboard"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            Keyboard keyboard = new Keyboard();
                            keyboard.Name = GetHardwareString(mo, "Description");
                            keyboard.Layout = GetHardwareString(mo, "Layout");
                            keyboard.Status = GetHardwareString(mo, "Status");
                            keyboard.FunctionKeys = GetHardwareUInt16(mo, "NumberOfFunctionKeys");
                            keyboard.Locked = GetBoolean(mo, "IsLocked") ? "Yes" : "No";
                            Keyboards.Add(keyboard);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetKeyboards", ex.Message, ex.StackTrace);
            }

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Description, Manufacturer, Status, NumberOfButtons, IsLocked, HardwareType, PointingType, DeviceInterface FROM Win32_PointingDevice"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            PointingDevice pointingDevice = new PointingDevice();
                            pointingDevice.Name = GetHardwareString(mo, "Description");
                            pointingDevice.Manufacturer = GetHardwareString(mo, "Manufacturer");
                            pointingDevice.Status = GetHardwareString(mo, "Status");
                            pointingDevice.Buttons = GetHardwareUInt16(mo, "NumberOfButtons");
                            pointingDevice.Locked = GetBoolean(mo, "IsLocked") ? "Yes" : "No";
                            pointingDevice.HardwareType = GetHardwareString(mo, "HardwareType");
                            pointingDevice.PointingType = SanitizePointingType(GetHardwareUInt16(mo, "PointingType"));
                            pointingDevice.DeviceInterface = SanitizeDeviceInterface(GetHardwareUInt16(mo, "DeviceInterface"));
                            PointingDevices.Add(pointingDevice);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetPointingDevices", ex.Message, ex.StackTrace);
            }
        }

        public static List<GPU> GetGPUs()
        {
            List<GPU> GPUs = new List<GPU>();
            List<DxgiAdapterInfo> dxgiAdapters = DxgiHelper.GetAdapters();
            HashSet<int> usedDxgiAdapters = new HashSet<int>();

            try
            {
                ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Name, AdapterRAM, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, AdapterDACType, VideoMemoryType FROM Win32_VideoController");
                using (searcher)
                {
                    using (ManagementObjectCollection results = searcher.Get())
                    {
                        foreach (ManagementObject mo in results)
                        {
                            using (mo)
                            {
                                GPU gpu = new GPU();
                                gpu.Name = GetHardwareString(mo, "Name");
                                gpu.Memory = ByteSize.FromBytes(GetHardwareDouble(mo, "AdapterRAM"));
                                gpu.ResolutionX = GetHardwareUInt32(mo, "CurrentHorizontalResolution");
                                gpu.ResolutionY = GetHardwareUInt32(mo, "CurrentVerticalResolution");
                                gpu.RefreshRate = GetHardwareUInt32(mo, "CurrentRefreshRate");
                                gpu.DACType = GetHardwareString(mo, "AdapterDACType");
                                gpu.VideoMemoryType = SanitizeVideoMemoryType(GetHardwareUInt16(mo, "VideoMemoryType"));

                                int dxgiIndex = FindDxgiAdapter(dxgiAdapters, usedDxgiAdapters, gpu.Name);
                                if (dxgiIndex >= 0)
                                {
                                    gpu.Memory = ByteSize.FromBytes(dxgiAdapters[dxgiIndex].DedicatedVideoMemory);
                                    usedDxgiAdapters.Add(dxgiIndex);
                                }

                                if (!string.IsNullOrEmpty(gpu.Name)) GPUs.Add(gpu);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetGPUs", ex.Message, ex.StackTrace);
            }

            // DXGI can see local display adapters that WMI does not expose.
            for (int i = 0; i < dxgiAdapters.Count; i++)
            {
                if (usedDxgiAdapters.Contains(i)) continue;
                if (dxgiAdapters[i].DedicatedVideoMemory == 0 || string.IsNullOrEmpty(dxgiAdapters[i].Name)) continue;

                GPUs.Add(new GPU
                {
                    Name = dxgiAdapters[i].Name,
                    Memory = ByteSize.FromBytes(dxgiAdapters[i].DedicatedVideoMemory),
                    VideoMemoryType = "VRAM"
                });
                usedDxgiAdapters.Add(i);
            }

            return GPUs;
        }

        private static int FindDxgiAdapter(List<DxgiAdapterInfo> adapters, HashSet<int> used, string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;

            string normalized = NormalizeAdapterName(name);
            for (int i = 0; i < adapters.Count; i++)
            {
                if (used.Contains(i)) continue;
                if (string.Equals(normalized, NormalizeAdapterName(adapters[i].Name), StringComparison.OrdinalIgnoreCase)) return i;
            }

            for (int i = 0; i < adapters.Count; i++)
            {
                if (used.Contains(i)) continue;
                string candidate = NormalizeAdapterName(adapters[i].Name);
                if (candidate.Contains(normalized) || normalized.Contains(candidate)) return i;
            }

            if (adapters.Count == 1 && used.Count == 0) return 0;
            return -1;
        }

        private static string NormalizeAdapterName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            string normalized = name.Trim();
            while (normalized.Contains("  ")) normalized = normalized.Replace("  ", " ");
            return normalized.TrimEnd('.');
        }

        private static object GetHardwareValue(ManagementBaseObject mo, string propertyName)
        {
            try
            {
                PropertyData property = mo.Properties[propertyName];
                return property == null ? null : property.Value;
            }
            catch
            {
                return null;
            }
        }

        private static string GetHardwareString(ManagementBaseObject mo, string propertyName)
        {
            object value = GetHardwareValue(mo, propertyName);
            if (value == null) return string.Empty;

            try
            {
                return Convert.ToString(value);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool GetBoolean(ManagementBaseObject mo, string propertyName)
        {
            object value = GetHardwareValue(mo, propertyName);
            if (value == null) return false;

            try
            {
                return Convert.ToBoolean(value);
            }
            catch
            {
                return false;
            }
        }

        private static bool? GetNullableBoolean(ManagementBaseObject mo, string propertyName)
        {
            object value = GetHardwareValue(mo, propertyName);
            if (value == null || value == DBNull.Value) return null;

            try
            {
                return Convert.ToBoolean(value);
            }
            catch
            {
                return null;
            }
        }

        private static bool? GetHypervisorPresent()
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT HypervisorPresent FROM Win32_ComputerSystem"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            return GetNullableBoolean(mo, "HypervisorPresent");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetHypervisorPresent", ex.Message, ex.StackTrace);
            }

            return null;
        }

        private static ushort GetHardwareUInt16(ManagementBaseObject mo, string propertyName)
        {
            object value = GetHardwareValue(mo, propertyName);
            if (value == null) return 0;

            try
            {
                return Convert.ToUInt16(value);
            }
            catch
            {
                return 0;
            }
        }

        private static uint GetHardwareUInt32(ManagementBaseObject mo, string propertyName)
        {
            object value = GetHardwareValue(mo, propertyName);
            if (value == null) return 0u;

            try
            {
                return Convert.ToUInt32(value);
            }
            catch
            {
                return 0u;
            }
        }

        private static ulong GetHardwareUInt64(ManagementBaseObject mo, string propertyName)
        {
            object value = GetHardwareValue(mo, propertyName);
            if (value == null) return 0UL;

            try
            {
                return Convert.ToUInt64(value);
            }
            catch
            {
                return 0UL;
            }
        }

        private static double GetHardwareDouble(ManagementBaseObject mo, string propertyName)
        {
            object value = GetHardwareValue(mo, propertyName);
            if (value == null) return 0d;

            try
            {
                return Convert.ToDouble(value);
            }
            catch
            {
                return 0d;
            }
        }

        public static void GetNetworkAdapters()
        {
            PhysicalAdapters.Clear();
            VirtualAdapters.Clear();

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT AdapterType, Manufacturer, ProductName, PhysicalAdapter, MacAddress, ServiceName FROM Win32_NetworkAdapter"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            NetworkDevice adapter = new NetworkDevice();
                            adapter.AdapterType = GetHardwareString(mo, "AdapterType");
                            adapter.Manufacturer = GetHardwareString(mo, "Manufacturer");
                            adapter.ProductName = GetHardwareString(mo, "ProductName");
                            bool physical = GetBoolean(mo, "PhysicalAdapter");
                            adapter.PhysicalAdapter = physical ? "Yes" : "No";
                            adapter.MacAddress = GetHardwareString(mo, "MacAddress");
                            adapter.ServiceName = GetHardwareString(mo, "ServiceName");

                            if (physical) PhysicalAdapters.Add(adapter);
                            else VirtualAdapters.Add(adapter);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetNetworkAdapters", ex.Message, ex.StackTrace);
            }
        }

        public static List<AudioDevice> GetAudioDevices()
        {
            List<AudioDevice> audioDevices = new List<AudioDevice>();

            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT ProductName, Manufacturer, Status FROM Win32_SoundDevice"))
                using (ManagementObjectCollection results = searcher.Get())
                {
                    foreach (ManagementObject mo in results)
                    {
                        using (mo)
                        {
                            AudioDevice device = new AudioDevice();
                            device.ProductName = GetHardwareString(mo, "ProductName");
                            device.Manufacturer = GetHardwareString(mo, "Manufacturer");
                            device.Status = GetHardwareString(mo, "Status");
                            audioDevices.Add(device);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("IndiciumHelper.GetAudioDevices", ex.Message, ex.StackTrace);
            }

            return audioDevices;
        }

        private static string SanitizeDriveType(UInt32 i)
        {
            string result = string.Empty;

            switch (i)
            {
                case 0:
                    result = "Unknown";
                    break;
                case 1:
                    result = "No Root Directory";
                    break;
                case 2:
                    result = "Removable Disk";
                    break;
                case 3:
                    result = "Local Disk";
                    break;
                case 4:
                    result = "Network Drive";
                    break;
                case 5:
                    result = "Compact Disk";
                    break;
                case 6:
                    result = "RAM Disk";
                    break;
            }

            return result;
        }

        private static string SanitizeVideoMemoryType(UInt16 i)
        {
            string result = string.Empty;

            switch (i)
            {
                case 1:
                    result = "Other";
                    break;
                case 2:
                    result = "Unknown";
                    break;
                case 3:
                    result = "VRAM";
                    break;
                case 4:
                    result = "DRAM";
                    break;
                case 5:
                    result = "SRAM";
                    break;
                case 6:
                    result = "WRAM";
                    break;
                case 7:
                    result = "EDO RAM";
                    break;
                case 8:
                    result = "Burst Synchronous DRAM";
                    break;
                case 9:
                    result = "Pipelined Burst SRAM";
                    break;
                case 10:
                    result = "CDRAM";
                    break;
                case 11:
                    result = "3DRAM";
                    break;
                case 12:
                    result = "SDRAM";
                    break;
                case 13:
                    result = "SGRAM";
                    break;
            }

            return result;
        }

        private static string SanitizeFormFactor(UInt16 i)
        {
            string result = string.Empty;

            switch (i)
            {
                case 0:
                    result = "Unknown";
                    break;
                case 1:
                    result = "Other";
                    break;
                case 2:
                    result = "SIP";
                    break;
                case 3:
                    result = "DIP";
                    break;
                case 4:
                    result = "ZIP";
                    break;
                case 5:
                    result = "SOJ";
                    break;
                case 6:
                    result = "Proprietary";
                    break;
                case 7:
                    result = "SIMM";
                    break;
                case 8:
                    result = "DIMM";
                    break;
                case 9:
                    result = "TSOP";
                    break;
                case 10:
                    result = "PGA";
                    break;
                case 11:
                    result = "RIMM";
                    break;
                case 12:
                    result = "SODIMM";
                    break;
                case 13:
                    result = "SRIMM";
                    break;
                case 14:
                    result = "SMD";
                    break;
                case 15:
                    result = "SSMP";
                    break;
                case 16:
                    result = "QFP";
                    break;
                case 17:
                    result = "TQFP";
                    break;
                case 18:
                    result = "SOIC";
                    break;
                case 19:
                    result = "LCC";
                    break;
                case 20:
                    result = "PLCC";
                    break;
                case 21:
                    result = "BGA";
                    break;
                case 22:
                    result = "FPBGA";
                    break;
                case 23:
                    result = "LGA";
                    break;
            }

            return result;
        }

        private static string SanitizeSmbiosMemoryType(UInt32 i)
        {
            switch (i)
            {
                case 0: return "Unknown";
                case 1: return "Other";
                case 2: return "DRAM";
                case 3: return "Synchronous DRAM";
                case 4: return "Cache DRAM";
                case 5: return "EDO";
                case 6: return "EDRAM";
                case 7: return "VRAM";
                case 8: return "SRAM";
                case 9: return "RAM";
                case 10: return "ROM";
                case 11: return "Flash";
                case 12: return "EEPROM";
                case 13: return "FEPROM";
                case 14: return "EPROM";
                case 15: return "CDRAM";
                case 16: return "3DRAM";
                case 17: return "SDRAM";
                case 18: return "SGRAM";
                case 19: return "RDRAM";
                case 20: return "DDR";
                case 21: return "DDR2";
                case 22: return "DDR2 FB-DIMM";
                case 24: return "DDR3";
                case 25: return "FBD2";
                case 26: return "DDR4";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 31: return "Unknown";
                case 32: return "HBM";
                case 33: return "HBM2";
                case 34: return "DDR5";
                case 35: return "LPDDR5";
                case 36: return "HBM3";
                default: return "Unknown";
            }
        }

        private static string SanitizeMemoryType(UInt16 i)
        {
            string result = string.Empty;

            switch (i)
            {
                case 0:
                    result = "Unknown";
                    break;
                case 1:
                    result = "Other";
                    break;
                case 2:
                    result = "DRAM";
                    break;
                case 3:
                    result = "Synchonous DRAM";
                    break;
                case 4:
                    result = "Cache DRAM";
                    break;
                case 5:
                    result = "EDO";
                    break;
                case 6:
                    result = "EDRAM";
                    break;
                case 7:
                    result = "VRAM";
                    break;
                case 8:
                    result = "SRAM";
                    break;
                case 9:
                    result = "RAM";
                    break;
                case 10:
                    result = "ROM";
                    break;
                case 11:
                    result = "Flash";
                    break;
                case 12:
                    result = "EEPROM";
                    break;
                case 13:
                    result = "FEPROM";
                    break;
                case 14:
                    result = "EPROM";
                    break;
                case 15:
                    result = "CDRAM";
                    break;
                case 16:
                    result = "3DRAM";
                    break;
                case 17:
                    result = "SDRAM";
                    break;
                case 18:
                    result = "SGRAM";
                    break;
                case 19:
                    result = "RDRAM";
                    break;
                case 20:
                    result = "DDR";
                    break;
                case 21:
                    result = "DDR2";
                    break;
                case 22:
                    result = "DDR2 FB-DIMM";
                    break;
                case 24:
                    result = "DDR3";
                    break;
                case 25:
                    result = "FBD2";
                    break;
            }

            return result;
        }

        private static string SanitizeDeviceInterface(UInt16 i)
        {
            string result = string.Empty;

            switch (i)
            {
                case 1:
                    result = "Other";
                    break;
                case 2:
                    result = "Unknown";
                    break;
                case 3:
                    result = "Serial";
                    break;
                case 4:
                    result = "PS/2";
                    break;
                case 5:
                    result = "Infrared";
                    break;
                case 6:
                    result = "HP-HIL";
                    break;
                case 7:
                    result = "Bus mouse";
                    break;
                case 8:
                    result = "ADB (Apple Desktop Bus)";
                    break;
                case 160:
                    result = "Bus mouse DB-9";
                    break;
                case 161:
                    result = "Bus mouse micro-DIN";
                    break;
                case 162:
                    result = "USB";
                    break;
            }

            return result;
        }

        private static string SanitizePointingType(UInt16 i)
        {
            string result = string.Empty;

            switch (i)
            {
                case 1:
                    result = "Other";
                    break;
                case 2:
                    result = "Unknown";
                    break;
                case 3:
                    result = "Mouse";
                    break;
                case 4:
                    result = "Track Ball";
                    break;
                case 5:
                    result = "Track Point";
                    break;
                case 6:
                    result = "Glide Point";
                    break;
                case 7:
                    result = "Touch Pad";
                    break;
                case 8:
                    result = "Touch Screen";
                    break;
                case 9:
                    result = "Mouse - Optical Sensor";
                    break;
            }

            return result;
        }
    }
}
