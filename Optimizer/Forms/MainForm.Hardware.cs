using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Optimizer
{
    public sealed partial class MainForm
    {
        Control _hardwareHost;
        ColumnsPanel _hardwareColumns;
        HardwareInfoCard _hardwareSystemCard;
        HardwareSnapshot _hardwareSnapshot;
        string _hardwareSelectedText;
        bool _layoutHardwareHost;

        void InitHardwareUi()
        {
            if (indiciumTab == null || panel12 == null) return;

            _hardwareHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            _hardwareColumns = new ColumnsPanel
            {
                Padding = new Padding(Draw.SI(12), Draw.SI(6), Draw.SI(12), Draw.SI(16)),
                Gap = 14,
                MinColumnWidth = 360,
                MaxColumns = 2,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            _hardwareSystemCard = new HardwareInfoCard("hardwareCard_system", T("subSystem", "System"), 0,
                SidebarNav.Glyph.OperatingSystem, value => _hardwareSelectedText = value, indiciumMenu)
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };

            _hardwareHost.Controls.Add(_hardwareColumns);
            _hardwareHost.Controls.Add(_hardwareSystemCard);
            _hardwareHost.Resize += (s, e) => LayoutHardwareHost();
            _hardwareSystemCard.SizeChanged += (s, e) => LayoutHardwareHost();

            panel12.Controls.Add(_hardwareHost);
            _hardwareHost.BringToFront();
            if (specsTree != null) specsTree.Visible = false;
            ThemeManager.Apply(_hardwareHost);
            LayoutHardwareHost();
            RenderHardwareCards(_hardwareSnapshot);
        }

        void LayoutHardwareHost()
        {
            if (_layoutHardwareHost || _hardwareHost == null || _hardwareSystemCard == null || _hardwareColumns == null) return;

            _layoutHardwareHost = true;
            try
            {
                int side = Draw.SI(12);
                int top = Draw.SI(8);
                int gap = Draw.SI(8);
                int width = Math.Max(0, _hardwareHost.ClientSize.Width - side * 2);

                LayoutUtil.Arrange(_hardwareSystemCard,
                    new Rectangle(side, top, width, _hardwareSystemCard.Height));

                int columnsTop = top + _hardwareSystemCard.Height + gap;
                LayoutUtil.Arrange(_hardwareColumns,
                    new Rectangle(0, columnsTop, _hardwareHost.ClientSize.Width,
                        Math.Max(0, _hardwareHost.ClientSize.Height - columnsTop)));
            }
            finally
            {
                _layoutHardwareHost = false;
            }
        }

        void RefreshHardwareStrings()
        {
            if (_hardwareHost == null) return;
            if (panel11 != null) panel11.Visible = true;
            if (_hardwareSystemCard != null) _hardwareSystemCard.SetTitle(T("subSystem", "System"));
            RenderHardwareCards(_hardwareSnapshot);
        }

        void BuildHardwareCards(HardwareSnapshot snapshot)
        {
            _hardwareSnapshot = snapshot;
            if (specsTree != null) specsTree.Visible = false;
            RenderHardwareCards(snapshot);
        }

        void RenderHardwareCards(HardwareSnapshot snapshot)
        {
            if (_hardwareColumns == null || _hardwareSystemCard == null) return;

            _hardwareColumns.SuspendLayout();
            try
            {
                while (_hardwareColumns.Controls.Count > 0)
                {
                    Control oldCard = _hardwareColumns.Controls[0];
                    _hardwareColumns.Controls.RemoveAt(0);
                    oldCard.Dispose();
                }

                _hardwareSystemCard.SuspendLayout();
                try
                {
                    _hardwareSystemCard.ClearContent();
                    _hardwareSystemCard.SetTitle(T("subSystem", "System"));
                    _hardwareSystemCard.SetCount(0);

                    if (snapshot == null)
                    {
                        _hardwareSystemCard.SetEmpty(T("taDetailsNotAvailable", "Not available"));
                        return;
                    }

                    Motherboard system = FirstOrDefault(snapshot.Motherboards,
                        x => !string.IsNullOrWhiteSpace(x.SystemManufacturer) || !string.IsNullOrWhiteSpace(x.SystemModel));
                    string systemType = GetHardwareSystemType();
                    _hardwareSystemCard.AddSummary(HardwareProperties(
                        T("hwComputerName", "Computer name"), Environment.MachineName,
                        T("os", "Operating System"), Utilities.GetOS(),
                        T("hwArchitecture", "Architecture"), Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit",
                        T("hwSystemType", "System type"), systemType,
                        T("hwOsVersion", "OS version"), Environment.OSVersion.Version.ToString(),
                        T("hwManufacturer", "Manufacturer"), system == null ? null : system.SystemManufacturer,
                        T("hwSystemModel", "System model"), system == null ? null : system.SystemModel));
                }
                finally
                {
                    _hardwareSystemCard.ResumeLayout(true);
                    // The system card is populated after the initial theme pass; apply the
                    // active palette to its newly-created labels as well.
                    ThemeManager.Apply(_hardwareSystemCard);
                }

                List<CPU> cpus = Items(snapshot.CPUs);
                AddHardwareCardSafely("hardwareCard_cpu", T("cpu", "Processors"), cpus.Count, SidebarNav.Glyph.Cpu, card =>
                {
                    foreach (CPU cpu in cpus)
                    {
                        string title = FirstValue(cpu.Name, T("taDetailsNotAvailable", "Not available"));
                        card.AddDevice(title, GetCpuProperties(cpu));
                    }
                });

                List<RAM> modules = Items(snapshot.RAM);
                AddHardwareCardSafely("hardwareCard_memory", T("ram", "Memory"), modules.Count, SidebarNav.Glyph.Memory, card =>
                {
                    ByteSize total = new ByteSize(0);
                    foreach (RAM module in modules) total += module.Capacity;

                    List<KeyValuePair<string, string>> summary = HardwareProperties(
                        T("hwInstalledCapacity", "Installed capacity"), total.Bytes > 0 ? total.ToString("GiB") : null,
                        T("hwMemoryModules", "Memory modules"), modules.Count > 0 ? modules.Count.ToString() : null);
                    if (summary.Count > 0) card.AddSummary(summary);

                    if (modules.Count > 0) card.AddGroup(T("hwMemoryModules", "Memory modules"));
                    for (int i = 0; i < modules.Count; i++)
                    {
                        RAM module = modules[i];
                        string title = FirstValue(module.BankLabel, T("hwModule", "Module") + " " + (i + 1));
                        card.AddDevice(title, GetRamProperties(module));
                    }

                    if (HasVirtualMemoryInformation(snapshot.VM))
                    {
                        card.AddGroup(T("vm", "Virtual Memory"));
                        card.AddSummary(GetVirtualMemoryProperties(snapshot.VM));
                    }
                });

                List<GPU> gpus = Items(snapshot.GPUs);
                AddHardwareCardSafely("hardwareCard_graphics", T("gpu", "Graphics"), gpus.Count, SidebarNav.Glyph.Graphics, card =>
                {
                    foreach (GPU gpu in gpus)
                        card.AddDevice(FirstValue(gpu.Name, T("taDetailsNotAvailable", "Not available")),
                            GetGpuProperties(gpu));
                });

                List<Motherboard> motherboards = Items(snapshot.Motherboards);
                List<Motherboard> boardDevices = motherboards.Where(HasMotherboardInformation).ToList();
                AddHardwareCardSafely("hardwareCard_motherboard", T("mobo", "Motherboards"), boardDevices.Count,
                    SidebarNav.Glyph.Motherboard, card =>
                    {
                        foreach (Motherboard motherboard in boardDevices)
                            card.AddDevice(FirstValue(motherboard.Model, motherboard.Product, motherboard.Manufacturer,
                                    motherboard.Chipset, T("taDetailsNotAvailable", "Not available")),
                                GetMotherboardProperties(motherboard));
                    });

                Motherboard bios = FirstOrDefault(motherboards, HasBiosInformation);
                AddHardwareCardSafely("hardwareCard_bios", T("hwBios", "BIOS"), bios == null ? 0 : 1, SidebarNav.Glyph.Bios, card =>
                {
                    if (bios != null)
                        card.AddDevice(FirstValue(bios.BIOSName, bios.BIOSManufacturer, "BIOS"),
                            GetBiosProperties(bios));
                });

                List<Disk> disks = Items(snapshot.Disks);
                List<Volume> volumes = Items(snapshot.Volumes);
                List<Volume> opticals = Items(snapshot.Opticals);
                List<Volume> removables = Items(snapshot.Removables);
                int storageCount = disks.Count + volumes.Count + opticals.Count + removables.Count;
                AddHardwareCardSafely("hardwareCard_storage", T("disk", "Storage"), storageCount,
                    SidebarNav.Glyph.HardDrive, card =>
                    {
                        AddVolumeGroup(card, T("drives", "Disk Drives"), disks,
                            x => FirstValue(x.Model, T("taDetailsNotAvailable", "Not available")),
                            x => GetDiskProperties(x));
                        AddVolumeGroup(card, T("volumes", "Partitions"), volumes,
                            GetVolumeTitle,
                            x => GetVolumeProperties(x));
                        AddVolumeGroup(card, T("opticals", "Optical Drives"), opticals,
                            GetVolumeTitle,
                            x => GetVolumeProperties(x));
                        AddVolumeGroup(card, T("removables", "Removable Drives"), removables,
                            GetVolumeTitle,
                            x => GetVolumeProperties(x));
                    });

                List<NetworkDevice> physicalAdapters = Items(snapshot.PhysicalAdapters);
                List<NetworkDevice> virtualAdapters = Items(snapshot.VirtualAdapters);
                AddHardwareCardSafely("hardwareCard_network", T("inet", "Network Adapters"),
                    physicalAdapters.Count + virtualAdapters.Count, SidebarNav.Glyph.NetworkAdapter, card =>
                    {
                        AddNetworkGroup(card, T("physicalAdapters", "Physical Adapters"), physicalAdapters);
                        AddNetworkGroup(card, T("virtualAdapters", "Virtual Adapters"), virtualAdapters);
                    });

                List<AudioDevice> audio = Items(snapshot.Audio);
                AddHardwareCardSafely("hardwareCard_audio", T("audio", "Audio"), audio.Count, SidebarNav.Glyph.Audio, card =>
                {
                    foreach (AudioDevice device in audio)
                        card.AddDevice(FirstValue(device.ProductName, device.Manufacturer,
                                T("taDetailsNotAvailable", "Not available")),
                            GetAudioProperties(device));
                });

                List<Keyboard> keyboards = Items(snapshot.Keyboards);
                List<PointingDevice> pointingDevices = Items(snapshot.PointingDevices);
                AddHardwareCardSafely("hardwareCard_peripherals", T("dev", "Peripherals"),
                    keyboards.Count + pointingDevices.Count, SidebarNav.Glyph.Devices, card =>
                    {
                        if (keyboards.Count > 0) card.AddGroup(T("keyboards", "Keyboards"));
                        foreach (Keyboard keyboard in keyboards)
                            card.AddDevice(FirstValue(keyboard.Name, T("taDetailsNotAvailable", "Not available")),
                                GetKeyboardProperties(keyboard));

                        if (pointingDevices.Count > 0) card.AddGroup(T("pointings", "Pointing Devices"));
                        foreach (PointingDevice device in pointingDevices)
                            card.AddDevice(FirstValue(device.Name, T("taDetailsNotAvailable", "Not available")),
                                GetPointingDeviceProperties(device));
                    });
            }
            finally
            {
                try { _hardwareColumns.ResumeLayout(true); }
                catch (Exception ex)
                {
                    Logger.LogError("MainForm.RenderHardwareCards.Layout", ex.ToString(), ex.StackTrace);
                }
                LayoutHardwareHost();
            }
        }

        void AddHardwareCardSafely(string name, string title, int count, SidebarNav.Glyph glyph,
            Action<HardwareInfoCard> build)
        {
            HardwareInfoCard card = null;
            try
            {
                card = new HardwareInfoCard(name, title, count, glyph,
                    value => _hardwareSelectedText = value, indiciumMenu);
                card.SuspendLayout();
                try
                {
                    build(card);
                    if (!card.HasData) card.SetEmpty(T("taDetailsNotAvailable", "Not available"));
                }
                finally
                {
                    card.ResumeLayout(true);
                }
                _hardwareColumns.Controls.Add(card);
                ThemeManager.Apply(card);
            }
            catch (Exception ex)
            {
                if (card != null) card.Dispose();
                Logger.LogError("MainForm.RenderHardwareCards | " + name, ex.ToString(), ex.StackTrace);
            }
        }

        void AddVolumeGroup(HardwareInfoCard card, string title, List<Disk> devices,
            Func<Disk, string> getTitle, Func<Disk, List<KeyValuePair<string, string>>> getProperties)
        {
            if (devices.Count == 0) return;
            card.AddGroup(title);
            foreach (Disk device in devices) card.AddDevice(getTitle(device), getProperties(device));
        }

        void AddVolumeGroup(HardwareInfoCard card, string title, List<Volume> devices,
            Func<Volume, string> getTitle, Func<Volume, List<KeyValuePair<string, string>>> getProperties)
        {
            if (devices.Count == 0) return;
            card.AddGroup(title);
            foreach (Volume device in devices) card.AddVolumeDevice(getTitle(device), getProperties(device), device);
        }

        void AddNetworkGroup(HardwareInfoCard card, string title, List<NetworkDevice> devices)
        {
            if (devices.Count == 0) return;
            card.AddGroup(title);
            foreach (NetworkDevice device in devices)
                card.AddDevice(FirstValue(device.ProductName, device.Manufacturer,
                        T("taDetailsNotAvailable", "Not available")),
                    GetNetworkProperties(device));
        }

        static string GetHardwareSystemType()
        {
            try
            {
                return SystemInformation.PowerStatus.BatteryChargeStatus == BatteryChargeStatus.NoSystemBattery
                    ? T("hwDesktop", "Desktop")
                    : T("hwLaptop", "Laptop");
            }
            catch
            {
                return string.Empty;
            }
        }

        static List<TItem> Items<TItem>(IEnumerable<TItem> items) where TItem : class
        {
            return items == null ? new List<TItem>() : items.Where(x => x != null).ToList();
        }

        static TItem FirstOrDefault<TItem>(IEnumerable<TItem> items, Func<TItem, bool> predicate) where TItem : class
        {
            return items == null ? null : items.FirstOrDefault(x => x != null && predicate(x));
        }

        static string FirstValue(params string[] values)
        {
            if (values == null) return string.Empty;
            return values.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;
        }

        static bool HasMotherboardInformation(Motherboard motherboard)
        {
            return motherboard != null && (!string.IsNullOrWhiteSpace(motherboard.Manufacturer) ||
                !string.IsNullOrWhiteSpace(motherboard.Model) || !string.IsNullOrWhiteSpace(motherboard.Product) ||
                !string.IsNullOrWhiteSpace(motherboard.Version) || !string.IsNullOrWhiteSpace(motherboard.Revision) ||
                !string.IsNullOrWhiteSpace(motherboard.Chipset));
        }

        static bool HasVirtualMemoryInformation(VirtualMemory memory)
        {
            return memory != null && (memory.TotalVirtualMemory.Bytes > 0 ||
                memory.AvailableVirtualMemory.Bytes > 0 || memory.UsedVirtualMemory.Bytes > 0);
        }

        static bool HasBiosInformation(Motherboard motherboard)
        {
            return motherboard != null && (!string.IsNullOrWhiteSpace(motherboard.BIOSName) ||
                !string.IsNullOrWhiteSpace(motherboard.BIOSManufacturer) ||
                !string.IsNullOrWhiteSpace(motherboard.BIOSVersion) ||
                !string.IsNullOrWhiteSpace(motherboard.BIOSBuildNumber));
        }

        static string GetVolumeTitle(Volume volume)
        {
            string drive = string.IsNullOrWhiteSpace(volume.DriveLetter) ? string.Empty : volume.DriveLetter.Trim();
            string label = string.IsNullOrWhiteSpace(volume.Label) ? string.Empty : volume.Label.Trim();
            string title = FirstValue(label, volume.DriveType, "Volume");
            return string.IsNullOrWhiteSpace(drive) ? title : drive + (string.IsNullOrWhiteSpace(label) ? string.Empty : "  ·  " + label);
        }

        static List<KeyValuePair<string, string>> HardwareProperties(params string[] pairs)
        {
            List<KeyValuePair<string, string>> result = new List<KeyValuePair<string, string>>();
            if (pairs == null) return result;

            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                string key = pairs[i];
                string value = pairs[i + 1];
                if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(value) || value.Trim() == "-") continue;
                result.Add(new KeyValuePair<string, string>(key, value.Trim()));
            }

            return result;
        }

        static string HardwareNumber(uint value)
        {
            return value == 0 ? string.Empty : value.ToString();
        }

        static string HardwareNumber(ushort value)
        {
            return value == 0 ? string.Empty : value.ToString();
        }

        static string HardwareSize(ByteSize size)
        {
            return size.Bytes <= 0 ? string.Empty : size.ToString();
        }

        static string HardwareCapacity(ByteSize size)
        {
            return size.Bytes <= 0 ? string.Empty : size.ToString("GiB");
        }

        static List<KeyValuePair<string, string>> GetCpuProperties(CPU cpu)
        {
            if (cpu == null) return HardwareProperties();
            return HardwareProperties(
                "Cores", HardwareNumber(cpu.Cores),
                "Threads", HardwareNumber(cpu.Threads > 0 ? cpu.Threads : cpu.LogicalCpus),
                "Logical CPUs", HardwareNumber(cpu.LogicalCpus),
                "Virtualization", cpu.Virtualization,
                "Data Execution Prevention", cpu.DataExecutionPrevention,
                "L2 Cache", HardwareSize(cpu.L2CacheSize),
                "L3 Cache", HardwareSize(cpu.L3CacheSize),
                "Stepping", cpu.Stepping,
                "Revision", cpu.Revision);
        }

        static List<KeyValuePair<string, string>> GetRamProperties(RAM module)
        {
            if (module == null) return HardwareProperties();
            return HardwareProperties(
                "Capacity", HardwareCapacity(module.Capacity),
                "Memory type", module.MemoryType,
                "Speed", module.Speed > 0 ? module.Speed + " MHz" : string.Empty,
                "Manufacturer", module.Manufacturer,
                "Bank label", module.BankLabel,
                "Form factor", module.FormFactor);
        }

        static List<KeyValuePair<string, string>> GetVirtualMemoryProperties(VirtualMemory memory)
        {
            if (memory == null) return HardwareProperties();
            return HardwareProperties(
                "Total", HardwareCapacity(memory.TotalVirtualMemory),
                "Used", HardwareCapacity(memory.UsedVirtualMemory),
                "Available", HardwareCapacity(memory.AvailableVirtualMemory));
        }

        static List<KeyValuePair<string, string>> GetGpuProperties(GPU gpu)
        {
            if (gpu == null) return HardwareProperties();
            return HardwareProperties(
                "Video memory", HardwareCapacity(gpu.Memory),
                "Resolution", gpu.ResolutionX > 0 && gpu.ResolutionY > 0 ? gpu.ResolutionX + " × " + gpu.ResolutionY : string.Empty,
                "Refresh rate", gpu.RefreshRate > 0 ? gpu.RefreshRate + " Hz" : string.Empty,
                "Video memory type", gpu.VideoMemoryType,
                "DAC type", gpu.DACType);
        }

        static List<KeyValuePair<string, string>> GetMotherboardProperties(Motherboard motherboard)
        {
            if (motherboard == null) return HardwareProperties();
            return HardwareProperties(
                "Manufacturer", motherboard.Manufacturer,
                "Model", motherboard.Model,
                "System model", motherboard.SystemModel,
                "Chipset", motherboard.Chipset,
                "Product", motherboard.Product,
                "Version", motherboard.Version,
                "Revision", motherboard.Revision);
        }

        static List<KeyValuePair<string, string>> GetBiosProperties(Motherboard motherboard)
        {
            if (motherboard == null) return HardwareProperties();
            return HardwareProperties(
                "Manufacturer", motherboard.BIOSManufacturer,
                "Name", motherboard.BIOSName,
                "Version", motherboard.BIOSVersion,
                "Build number", motherboard.BIOSBuildNumber);
        }

        static List<KeyValuePair<string, string>> GetDiskProperties(Disk disk)
        {
            if (disk == null) return HardwareProperties();
            return HardwareProperties(
                "Capacity", HardwareCapacity(disk.Capacity),
                "Media type", disk.MediaType,
                "Firmware revision", disk.FirmwareRevision,
                "Bytes per sector", HardwareNumber(disk.BytesPerSector));
        }

        static List<KeyValuePair<string, string>> GetVolumeProperties(Volume volume)
        {
            if (volume == null) return HardwareProperties();
            return HardwareProperties(
                "Drive letter", volume.DriveLetter,
                "File system", volume.FileSystem,
                "Capacity", HardwareCapacity(volume.Capacity),
                "Used space", HardwareCapacity(volume.UsedSpace),
                "Free space", HardwareCapacity(volume.FreeSpace),
                "Indexing", volume.Indexing,
                "Compressed", volume.Compressed,
                "Drive type", volume.DriveType,
                "Block size", volume.BlockSize > 0 ? volume.BlockSize + " bytes" : string.Empty,
                "Label", volume.Label);
        }

        static List<KeyValuePair<string, string>> GetNetworkProperties(NetworkDevice device)
        {
            if (device == null) return HardwareProperties();
            return HardwareProperties(
                "Manufacturer", device.Manufacturer,
                "Adapter type", device.AdapterType,
                "MAC address", device.MacAddress,
                "Physical adapter", device.PhysicalAdapter,
                "Service name", device.ServiceName);
        }

        static List<KeyValuePair<string, string>> GetAudioProperties(AudioDevice device)
        {
            if (device == null) return HardwareProperties();
            return HardwareProperties(
                "Product", device.ProductName,
                "Manufacturer", device.Manufacturer,
                "Status", device.Status);
        }

        static List<KeyValuePair<string, string>> GetKeyboardProperties(Keyboard keyboard)
        {
            if (keyboard == null) return HardwareProperties();
            return HardwareProperties(
                "Layout", keyboard.Layout,
                "Status", keyboard.Status,
                "Function keys", HardwareNumber(keyboard.FunctionKeys),
                "Locked", keyboard.Locked);
        }

        static List<KeyValuePair<string, string>> GetPointingDeviceProperties(PointingDevice device)
        {
            if (device == null) return HardwareProperties();
            return HardwareProperties(
                "Manufacturer", device.Manufacturer,
                "Status", device.Status,
                "Buttons", HardwareNumber(device.Buttons),
                "Locked", device.Locked,
                "Hardware type", device.HardwareType,
                "Pointing type", device.PointingType,
                "Device interface", device.DeviceInterface);
        }

        string GetHardwareReport(HardwareSnapshot snapshot)
        {
            if (snapshot == null) return string.Empty;
            StringBuilder report = new StringBuilder();

            Motherboard system = FirstOrDefault(snapshot.Motherboards,
                x => !string.IsNullOrWhiteSpace(x.SystemManufacturer) || !string.IsNullOrWhiteSpace(x.SystemModel));
            string systemType = GetHardwareSystemType();

            AppendReportCategory(report, T("subSystem", "System"));
            AppendReportDevice(report, Environment.MachineName, HardwareProperties(
                T("os", "Operating System"), Utilities.GetOS(),
                T("hwArchitecture", "Architecture"), Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit",
                T("hwSystemType", "System type"), systemType,
                T("hwOsVersion", "OS version"), Environment.OSVersion.Version.ToString(),
                T("hwManufacturer", "Manufacturer"), system == null ? string.Empty : system.SystemManufacturer,
                T("hwSystemModel", "System model"), system == null ? string.Empty : system.SystemModel));

            AppendReportCategory(report, T("cpu", "Processors"));
            foreach (CPU cpu in Items(snapshot.CPUs)) AppendReportDevice(report, cpu.Name, GetCpuProperties(cpu));

            AppendReportCategory(report, T("ram", "Memory"));
            ByteSize totalMemory = new ByteSize(0);
            foreach (RAM module in Items(snapshot.RAM))
            {
                totalMemory += module.Capacity;
                AppendReportDevice(report, FirstValue(module.BankLabel, T("hwModule", "Module")), GetRamProperties(module));
            }
            if (totalMemory.Bytes > 0)
                AppendReportDevice(report, T("hwInstalledCapacity", "Installed capacity"),
                    HardwareProperties(T("hwInstalledCapacity", "Installed capacity"), HardwareCapacity(totalMemory)));
            if (HasVirtualMemoryInformation(snapshot.VM)) AppendReportDevice(report, T("vm", "Virtual Memory"), GetVirtualMemoryProperties(snapshot.VM));

            AppendReportCategory(report, T("gpu", "Graphics"));
            foreach (GPU gpu in Items(snapshot.GPUs)) AppendReportDevice(report, gpu.Name, GetGpuProperties(gpu));

            AppendReportCategory(report, T("mobo", "Motherboards"));
            foreach (Motherboard motherboard in Items(snapshot.Motherboards).Where(HasMotherboardInformation))
                AppendReportDevice(report, FirstValue(motherboard.Model, motherboard.Product, motherboard.Manufacturer), GetMotherboardProperties(motherboard));

            AppendReportCategory(report, T("hwBios", "BIOS"));
            Motherboard bios = FirstOrDefault(snapshot.Motherboards, HasBiosInformation);
            if (bios != null) AppendReportDevice(report, FirstValue(bios.BIOSName, "BIOS"), GetBiosProperties(bios));

            List<Disk> disks = Items(snapshot.Disks);
            List<Volume> volumes = Items(snapshot.Volumes);
            List<Volume> opticals = Items(snapshot.Opticals);
            List<Volume> removables = Items(snapshot.Removables);
            if (disks.Count + volumes.Count + opticals.Count + removables.Count > 0)
            {
                AppendReportCategory(report, T("disk", "Storage"));
                if (disks.Count > 0)
                {
                    AppendReportGroup(report, T("drives", "Disk Drives"));
                    foreach (Disk disk in disks) AppendReportDevice(report, disk.Model, GetDiskProperties(disk));
                }
                if (volumes.Count > 0)
                {
                    AppendReportGroup(report, T("volumes", "Partitions"));
                    foreach (Volume volume in volumes) AppendReportDevice(report, GetVolumeTitle(volume), GetVolumeProperties(volume));
                }
                if (opticals.Count > 0)
                {
                    AppendReportGroup(report, T("opticals", "Optical Drives"));
                    foreach (Volume volume in opticals) AppendReportDevice(report, GetVolumeTitle(volume), GetVolumeProperties(volume));
                }
                if (removables.Count > 0)
                {
                    AppendReportGroup(report, T("removables", "Removable Drives"));
                    foreach (Volume volume in removables) AppendReportDevice(report, GetVolumeTitle(volume), GetVolumeProperties(volume));
                }
            }

            List<NetworkDevice> physicalAdapters = Items(snapshot.PhysicalAdapters);
            List<NetworkDevice> virtualAdapters = Items(snapshot.VirtualAdapters);
            if (physicalAdapters.Count + virtualAdapters.Count > 0)
            {
                AppendReportCategory(report, T("inet", "Network Adapters"));
                if (physicalAdapters.Count > 0)
                {
                    AppendReportGroup(report, T("physicalAdapters", "Physical Adapters"));
                    foreach (NetworkDevice device in physicalAdapters)
                        AppendReportDevice(report, FirstValue(device.ProductName, device.Manufacturer), GetNetworkProperties(device));
                }
                if (virtualAdapters.Count > 0)
                {
                    AppendReportGroup(report, T("virtualAdapters", "Virtual Adapters"));
                    foreach (NetworkDevice device in virtualAdapters)
                        AppendReportDevice(report, FirstValue(device.ProductName, device.Manufacturer), GetNetworkProperties(device));
                }
            }

            AppendReportCategory(report, T("audio", "Audio"));
            foreach (AudioDevice device in Items(snapshot.Audio))
                AppendReportDevice(report, FirstValue(device.ProductName, device.Manufacturer), GetAudioProperties(device));

            List<Keyboard> keyboards = Items(snapshot.Keyboards);
            List<PointingDevice> pointingDevices = Items(snapshot.PointingDevices);
            if (keyboards.Count + pointingDevices.Count > 0)
            {
                AppendReportCategory(report, T("dev", "Peripherals"));
                if (keyboards.Count > 0)
                {
                    AppendReportGroup(report, T("keyboards", "Keyboards"));
                    foreach (Keyboard keyboard in keyboards)
                        AppendReportDevice(report, keyboard.Name, GetKeyboardProperties(keyboard));
                }
                if (pointingDevices.Count > 0)
                {
                    AppendReportGroup(report, T("pointings", "Pointing Devices"));
                    foreach (PointingDevice device in pointingDevices)
                        AppendReportDevice(report, device.Name, GetPointingDeviceProperties(device));
                }
            }

            return report.ToString().TrimEnd();
        }

        static void AppendReportCategory(StringBuilder report, string title)
        {
            if (report.Length > 0) report.AppendLine();
            report.AppendLine(title);
            report.AppendLine(new string('=', Math.Max(3, title.Length)));
        }

        static void AppendReportGroup(StringBuilder report, string title)
        {
            report.AppendLine("  " + title);
        }

        static void AppendReportDevice(StringBuilder report, string title, List<KeyValuePair<string, string>> properties)
        {
            if (string.IsNullOrWhiteSpace(title)) title = T("taDetailsNotAvailable", "Not available");
            report.AppendLine("  " + title);
            if (properties == null || properties.Count == 0)
            {
                report.AppendLine("    " + T("taDetailsNotAvailable", "Not available"));
                return;
            }

            foreach (KeyValuePair<string, string> property in properties)
                report.AppendLine("    " + property.Key + ": " + property.Value);
        }

        sealed class HardwareInfoCard : Panel, IThemeable, IThemeContainer
        {
            sealed class Block
            {
                internal bool IsGroup;
                internal FluentLabel Title;
                internal HardwarePropertyGrid Grid;
                internal HardwareUsageBar Footer;
            }

            readonly FluentLabel _title;
            readonly FluentLabel _count;
            readonly FluentLabel _empty;
            readonly HardwareGlyph _glyph;
            readonly Action<string> _selected;
            readonly ContextMenuStrip _menu;
            readonly List<Block> _blocks = new List<Block>();
            readonly List<int> _separators = new List<int>();
            readonly int _padding = Draw.SI(16);
            Rectangle _countBounds;
            bool _layingOut;
            bool _initialized;
            bool _hasData;
            bool _showCount;

            internal bool HasData { get { return _hasData; } }
            public Color ChildSurface { get { return ThemeManager.Current.Layer1; } }

            bool IsRightToLeft
            {
                get
                {
                    for (Control current = this; current != null; current = current.Parent)
                        if (current.RightToLeft != RightToLeft.Inherit) return current.RightToLeft == RightToLeft.Yes;
                    return false;
                }
            }

            internal HardwareInfoCard(string name, string title, int count, SidebarNav.Glyph glyph,
                Action<string> selected, ContextMenuStrip menu)
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

                Name = name;
                Margin = new Padding(0, 0, 0, Draw.SI(4));
                Padding = Padding.Empty;
                Height = Draw.SI(150);
                BackColor = ThemeManager.Current.Layer1;
                AccessibleRole = AccessibleRole.Grouping;
                AccessibleName = title;
                _selected = selected;
                _menu = menu;

                _glyph = new HardwareGlyph(glyph, title);
                Controls.Add(_glyph);

                _title = NewLabel(this, 11.5f, Typography.Weight.Semibold, LabelTone.Primary);
                _title.Text = title;
                _title.AccessibleRole = AccessibleRole.StaticText;
                _title.AccessibleName = title;
                _title.ContextMenuStrip = menu;
                _title.MouseDown += (s, e) =>
                {
                    string value = null;
                    foreach (Block block in _blocks)
                    {
                        if (block.Grid == null || string.IsNullOrWhiteSpace(block.Grid.FirstValue)) continue;
                        value = block.Grid.FirstValue;
                        break;
                    }
                    _selected?.Invoke(FirstValue(value, _title.Text));
                };

                _count = NewLabel(this, 8.5f, Typography.Weight.Semibold, LabelTone.Accent);
                _count.TextAlign = ContentAlignment.MiddleCenter;
                _count.AccessibleRole = AccessibleRole.StaticText;

                _empty = NewLabel(this, 9.5f, Typography.Weight.Regular, LabelTone.Secondary);
                _empty.Text = T("taDetailsNotAvailable", "Not available");
                _empty.AccessibleRole = AccessibleRole.StaticText;
                _empty.AccessibleName = _empty.Text;

                // WinForms can raise Layout while Controls.Add, Height, or PerformLayout
                // runs inside the constructor. Do not arrange the card until all required
                // header controls have been created.
                _initialized = true;
                SetCount(count);
            }

            public void ApplyTheme(Palette palette)
            {
                BackColor = palette.Layer1;
                ForeColor = palette.TextPrimary;
                Invalidate();
            }

            protected override void OnParentBackColorChanged(EventArgs e)
            {
                Invalidate();
                base.OnParentBackColorChanged(e);
            }

            internal void SetTitle(string title)
            {
                _title.Text = title ?? string.Empty;
                _title.AccessibleName = _title.Text;
                AccessibleName = _title.Text;
                _glyph.SetDescription(_title.Text);
                PerformLayout();
            }

            internal void SetCount(int count)
            {
                _showCount = count > 0;
                _count.Text = _showCount ? count.ToString() : string.Empty;
                _count.Visible = _showCount;
                _count.AccessibleName = _showCount
                    ? string.Format(T("hwDevicesDetected", "{0} detected"), count)
                    : string.Empty;
                PerformLayout();
                Invalidate();
            }

            internal void ClearContent()
            {
                foreach (Block block in _blocks)
                {
                    if (block.Title != null)
                    {
                        Controls.Remove(block.Title);
                        block.Title.Dispose();
                    }
                    if (block.Grid != null)
                    {
                        Controls.Remove(block.Grid);
                        block.Grid.Dispose();
                    }
                    if (block.Footer != null)
                    {
                        Controls.Remove(block.Footer);
                        block.Footer.Dispose();
                    }
                }

                _blocks.Clear();
                _separators.Clear();
                _hasData = false;
                _empty.Visible = false;
                PerformLayout();
            }

            internal void AddGroup(string title)
            {
                FluentLabel label = NewLabel(this, 9.5f, Typography.Weight.Semibold, LabelTone.Accent);
                label.Text = title;
                label.AccessibleRole = AccessibleRole.StaticText;
                label.AccessibleName = title;
                _blocks.Add(new Block { IsGroup = true, Title = label });
                _hasData = true;
            }

            internal void AddSummary(List<KeyValuePair<string, string>> properties)
            {
                AddProperties(null, properties, null);
            }

            internal void AddDevice(string title, List<KeyValuePair<string, string>> properties)
            {
                AddProperties(title, properties, null);
            }

            internal void AddVolumeDevice(string title, List<KeyValuePair<string, string>> properties, Volume volume)
            {
                HardwareUsageBar usage = null;
                if (volume != null && volume.Capacity.Bytes > 0 && volume.UsedSpace.Bytes >= 0)
                    usage = new HardwareUsageBar(volume.UsedSpace.Bytes / volume.Capacity.Bytes);
                AddProperties(title, properties, usage);
            }

            void AddProperties(string title, List<KeyValuePair<string, string>> properties, HardwareUsageBar footer)
            {
                if (!string.IsNullOrWhiteSpace(title))
                {
                    FluentLabel deviceTitle = NewLabel(this, 10f, Typography.Weight.Semibold, LabelTone.Primary);
                    deviceTitle.Text = title;
                    deviceTitle.AccessibleRole = AccessibleRole.StaticText;
                    deviceTitle.AccessibleName = title;
                    deviceTitle.ContextMenuStrip = _menu;
                    deviceTitle.MouseDown += (s, e) => _selected?.Invoke(deviceTitle.Text);
                    _blocks.Add(new Block { Title = deviceTitle });
                }

                if (properties == null || properties.Count == 0)
                    properties = HardwareProperties("Details", T("taDetailsNotAvailable", "Not available"));

                HardwarePropertyGrid grid = new HardwarePropertyGrid(properties, _selected, _menu);
                Controls.Add(grid);
                if (footer != null) Controls.Add(footer);
                _blocks.Add(new Block { Grid = grid, Footer = footer });
                _hasData = true;
                _empty.Visible = false;
            }

            internal void SetEmpty(string message)
            {
                _empty.Text = message;
                _empty.AccessibleName = message;
                _empty.Visible = true;
                _hasData = false;
                PerformLayout();
            }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                if (!_initialized)
                {
                    base.OnLayout(levent);
                    return;
                }

                if (_layingOut)
                {
                    base.OnLayout(levent);
                    return;
                }

                _layingOut = true;
                try
                {
                    base.OnLayout(levent);
                    LayoutContents();
                }
                finally
                {
                    _layingOut = false;
                }
            }

            void LayoutContents()
            {
                int width = ClientSize.Width - _padding * 2;
                if (width <= 0) return;

                bool rtl = IsRightToLeft;
                int headerHeight = Draw.SI(32);
                int glyphSize = Draw.SI(32);
                int countWidth = _showCount ? Draw.SI(32) : 0;
                int gap = Draw.SI(10);
                int glyphX = rtl ? ClientSize.Width - _padding - glyphSize : _padding;
                int titleX = rtl ? _padding + countWidth + (_showCount ? gap : 0) : _padding + glyphSize + gap;
                int titleRight = rtl ? ClientSize.Width - _padding - glyphSize - gap : ClientSize.Width - _padding - countWidth - (_showCount ? gap : 0);
                int titleWidth = Math.Max(1, titleRight - titleX);
                int countX = rtl ? _padding : ClientSize.Width - _padding - countWidth;
                int headerY = _padding;

                Place(_glyph, glyphX, headerY, glyphSize, glyphSize);
                Place(_title, titleX, headerY, titleWidth, headerHeight);
                _title.TextAlign = rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
                _count.TextAlign = ContentAlignment.MiddleCenter;
                _countBounds = _showCount
                    ? new Rectangle(countX, headerY + Draw.SI(4), countWidth, Draw.SI(24))
                    : Rectangle.Empty;
                if (_showCount) Place(_count, _countBounds.X, _countBounds.Y, _countBounds.Width, _countBounds.Height);

                int y = _padding + headerHeight + Draw.SI(8);
                _separators.Clear();
                bool hasContent = false;
                bool hasDevice = false;

                if (!_hasData)
                {
                    _empty.Visible = true;
                    _empty.TextAlign = rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
                    Place(_empty, _padding, y, width, Draw.SI(24));
                    y += Draw.SI(24);
                }
                else
                {
                    _empty.Visible = false;
                    foreach (Block block in _blocks)
                    {
                        if (block.IsGroup)
                        {
                            if (hasContent)
                            {
                                y += Draw.SI(7);
                                _separators.Add(y);
                                y += Draw.SI(12);
                            }

                            int groupHeight = MeasureLabel(block.Title, width, rtl);
                            block.Title.TextAlign = rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
                            Place(block.Title, _padding, y, width, groupHeight);
                            y += groupHeight + Draw.SI(7);
                            hasContent = true;
                            hasDevice = false;
                            continue;
                        }

                        if (block.Title != null)
                        {
                            if (hasDevice)
                            {
                                y += Draw.SI(7);
                                _separators.Add(y);
                                y += Draw.SI(10);
                            }

                            int titleHeight = MeasureLabel(block.Title, width, rtl);
                            block.Title.TextAlign = rtl ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft;
                            Place(block.Title, _padding, y, width, titleHeight);
                            y += titleHeight + Draw.SI(5);
                            hasDevice = true;
                        }

                        if (block.Grid != null)
                        {
                            int gridHeight = block.Grid.GetContentHeight(width);
                            block.Grid.ArrangeAt(_padding, y, width);
                            y += gridHeight + Draw.SI(4);
                            hasContent = true;
                        }

                        if (block.Footer != null)
                        {
                            int footerHeight = Draw.SI(18);
                            Place(block.Footer, _padding, y, width, footerHeight);
                            y += footerHeight + Draw.SI(5);
                        }
                    }
                }

                int desiredHeight = Math.Max(Draw.SI(104), y + _padding);
                if (Height != desiredHeight) Height = desiredHeight;
                Invalidate();
            }

            static int MeasureLabel(FluentLabel label, int width, bool rtl)
            {
                if (label == null || string.IsNullOrEmpty(label.Text)) return Draw.SI(20);
                TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
                if (rtl) flags |= TextFormatFlags.RightToLeft;
                return Math.Max(Draw.SI(20), TextRenderer.MeasureText(label.Text, label.Font,
                    new Size(Math.Max(1, width), 4096), flags).Height + Draw.SI(2));
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                Palette palette = ThemeManager.Current;
                e.Graphics.Clear(Parent != null ? Parent.BackColor : palette.WindowBg);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Palette palette = ThemeManager.Current;
                Graphics graphics = e.Graphics;
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                using (System.Drawing.Drawing2D.GraphicsPath path = Draw.RoundedRect(bounds, Draw.S(7)))
                using (SolidBrush fill = new SolidBrush(palette.Layer1))
                using (Pen border = new Pen(Color.FromArgb(90, palette.Stroke), 1f))
                {
                    graphics.FillPath(fill, path);
                    graphics.DrawPath(border, path);
                }

                if (!_countBounds.IsEmpty)
                {
                    using (System.Drawing.Drawing2D.GraphicsPath badge = Draw.RoundedRect(_countBounds, _countBounds.Height / 2f))
                    using (SolidBrush fill = new SolidBrush(ColorMath.Blend(palette.Layer1, palette.Accent, palette.IsDark ? 0.24 : 0.12)))
                    {
                        graphics.FillPath(fill, badge);
                    }
                }

                using (Pen separator = new Pen(Color.FromArgb(75, palette.Stroke), 1f))
                {
                    int left = _padding;
                    int right = Width - _padding;
                    foreach (int y in _separators)
                        graphics.DrawLine(separator, left, y, right, y);
                }

                base.OnPaint(e);
            }
        }

        sealed class HardwareGlyph : Control, IThemeable
        {
            readonly SidebarNav.Glyph _glyph;

            internal HardwareGlyph(SidebarNav.Glyph glyph, string description)
            {
                _glyph = glyph;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                    ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
                Size = new Size(Draw.SI(32), Draw.SI(32));
                AccessibleRole = AccessibleRole.Graphic;
                SetDescription(description);
            }

            internal void SetDescription(string description)
            {
                AccessibleName = string.IsNullOrWhiteSpace(description) ? "Hardware category" : description;
                AccessibleDescription = AccessibleName;
            }

            public void ApplyTheme(Palette palette) { Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Palette palette = ThemeManager.Current;
                Graphics graphics = e.Graphics;
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                RectangleF bounds = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
                using (System.Drawing.Drawing2D.GraphicsPath path = Draw.RoundedRect(bounds, Draw.S(7)))
                using (SolidBrush fill = new SolidBrush(ColorMath.Blend(palette.Layer1, palette.Accent, palette.IsDark ? 0.3 : 0.16)))
                {
                    graphics.FillPath(fill, path);
                }

                int glyphSize = Draw.SI(18);
                Rectangle glyphBounds = new Rectangle((Width - glyphSize) / 2, (Height - glyphSize) / 2, glyphSize, glyphSize);
                SidebarNav.PaintGlyph(graphics, _glyph, glyphBounds, palette.AccentText);
                base.OnPaint(e);
            }
        }

        sealed class HardwareUsageBar : Control, IThemeable
        {
            readonly int _percent;
            readonly double _ratio;

            bool IsRightToLeft
            {
                get
                {
                    for (Control current = this; current != null; current = current.Parent)
                        if (current.RightToLeft != RightToLeft.Inherit) return current.RightToLeft == RightToLeft.Yes;
                    return false;
                }
            }

            internal HardwareUsageBar(double ratio)
            {
                _ratio = Math.Max(0d, Math.Min(1d, ratio));
                _percent = (int)Math.Round(_ratio * 100d);
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                Margin = Padding.Empty;
                BackColor = ThemeManager.Current.Layer1;
                ForeColor = ThemeManager.Current.TextSecondary;
                AccessibleRole = AccessibleRole.ProgressBar;
                AccessibleName = _percent + "%";
                AccessibleDescription = AccessibleName;
            }

            public void ApplyTheme(Palette palette)
            {
                BackColor = palette.Layer1;
                ForeColor = palette.TextSecondary;
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(Parent != null ? Parent.BackColor : ThemeManager.Current.Layer1);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Palette palette = ThemeManager.Current;
                Graphics graphics = e.Graphics;
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

                int labelWidth = Draw.SI(38);
                int gap = Draw.SI(8);
                int barHeight = Math.Max(Draw.SI(5), Height / 3);
                bool rtl = IsRightToLeft;
                int barX = rtl ? 0 : labelWidth + gap;
                int barWidth = Math.Max(1, Width - labelWidth - gap);
                RectangleF track = new RectangleF(barX, (Height - barHeight) / 2f, barWidth, barHeight);
                using (System.Drawing.Drawing2D.GraphicsPath trackPath = Draw.RoundedRect(track, barHeight / 2f))
                using (SolidBrush trackBrush = new SolidBrush(palette.ControlFill))
                {
                    graphics.FillPath(trackBrush, trackPath);
                }

                float fillWidth = (float)(barWidth * _ratio);
                if (fillWidth > 0)
                {
                    RectangleF fill = new RectangleF(rtl ? track.Right - fillWidth : track.Left,
                        track.Top, fillWidth, track.Height);
                    using (System.Drawing.Drawing2D.GraphicsPath fillPath = Draw.RoundedRect(fill, barHeight / 2f))
                    using (SolidBrush fillBrush = new SolidBrush(palette.Accent))
                    {
                        graphics.FillPath(fillBrush, fillPath);
                    }
                }

                Rectangle label = rtl
                    ? new Rectangle(Width - labelWidth, 0, labelWidth, Height)
                    : new Rectangle(0, 0, labelWidth, Height);
                TextRenderer.DrawText(graphics, _percent + "%", Font, label, palette.TextSecondary,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                    (rtl ? TextFormatFlags.RightToLeft | TextFormatFlags.Right : TextFormatFlags.Left));
                base.OnPaint(e);
            }
        }

        sealed class HardwarePropertyGrid : Panel
        {
            sealed class PropertyView
            {
                internal FluentLabel Key;
                internal FluentLabel Value;
            }

            readonly List<PropertyView> _properties = new List<PropertyView>();
            readonly Action<string> _selected;

            internal string FirstValue { get { return _properties.Count == 0 ? null : _properties[0].Value.Text; } }

            bool IsRightToLeft
            {
                get
                {
                    for (Control current = this; current != null; current = current.Parent)
                        if (current.RightToLeft != RightToLeft.Inherit) return current.RightToLeft == RightToLeft.Yes;
                    return false;
                }
            }

            internal HardwarePropertyGrid(List<KeyValuePair<string, string>> properties, Action<string> selected, ContextMenuStrip menu)
            {
                _selected = selected;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Color.Transparent;
                Margin = Padding.Empty;
                TabStop = false;

                if (properties == null) return;
                foreach (KeyValuePair<string, string> property in properties)
                {
                    PropertyView view = new PropertyView
                    {
                        Key = NewLabel(this, 8f, Typography.Weight.Regular, LabelTone.Secondary),
                        Value = NewLabel(this, 9f, Typography.Weight.Semibold, LabelTone.Primary)
                    };
                    view.Key.Text = property.Key;
                    view.Value.Text = property.Value;
                    view.Key.AccessibleRole = AccessibleRole.StaticText;
                    view.Value.AccessibleRole = AccessibleRole.StaticText;
                    view.Key.AccessibleName = property.Key;
                    view.Value.AccessibleName = property.Key + ": " + property.Value;
                    view.Key.ContextMenuStrip = menu;
                    view.Value.ContextMenuStrip = menu;
                    view.Key.MouseDown += (s, e) => _selected?.Invoke(view.Value.Text);
                    view.Value.MouseDown += (s, e) => _selected?.Invoke(view.Value.Text);
                    _properties.Add(view);
                }
            }

            internal int GetContentHeight(int width)
            {
                if (_properties.Count == 0 || width <= 0) return 0;
                int columns = width >= Draw.SI(440) ? 2 : 1;
                int gap = Draw.SI(18);
                int tileWidth = Math.Max(1, (width - gap * (columns - 1)) / columns);
                int total = 0;

                for (int i = 0; i < _properties.Count; i += columns)
                {
                    int rowHeight = 0;
                    for (int col = 0; col < columns && i + col < _properties.Count; col++)
                        rowHeight = Math.Max(rowHeight, GetTileHeight(_properties[i + col], tileWidth));
                    total += rowHeight;
                    if (i + columns < _properties.Count) total += Draw.SI(10);
                }

                return total;
            }

            internal void ArrangeAt(int x, int y, int width)
            {
                int height = GetContentHeight(width);
                LayoutUtil.Arrange(this, new Rectangle(x, y, width, height));
                LayoutProperties(width);
            }

            int GetTileHeight(PropertyView property, int width)
            {
                int keyHeight = Measure(property.Key.Text, property.Key.Font, width);
                int valueHeight = Measure(property.Value.Text, property.Value.Font, width);
                return keyHeight + Draw.SI(2) + valueHeight;
            }

            int Measure(string text, Font font, int width)
            {
                TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
                if (IsRightToLeft) flags |= TextFormatFlags.RightToLeft;
                return Math.Max(font.Height, TextRenderer.MeasureText(text ?? string.Empty, font,
                    new Size(Math.Max(1, width), 4096), flags).Height);
            }

            void LayoutProperties(int width)
            {
                int columns = width >= Draw.SI(440) ? 2 : 1;
                int gap = Draw.SI(18);
                int tileWidth = Math.Max(1, (width - gap * (columns - 1)) / columns);
                int y = 0;

                for (int i = 0; i < _properties.Count; i += columns)
                {
                    int rowHeight = 0;
                    int[] keyHeights = new int[columns];
                    int[] valueHeights = new int[columns];

                    for (int col = 0; col < columns && i + col < _properties.Count; col++)
                    {
                        PropertyView property = _properties[i + col];
                        keyHeights[col] = Measure(property.Key.Text, property.Key.Font, tileWidth);
                        valueHeights[col] = Measure(property.Value.Text, property.Value.Font, tileWidth);
                        rowHeight = Math.Max(rowHeight, keyHeights[col] + Draw.SI(2) + valueHeights[col]);
                    }

                    for (int col = 0; col < columns && i + col < _properties.Count; col++)
                    {
                        int x = col * (tileWidth + gap);
                        if (IsRightToLeft && columns == 2) x = width - tileWidth - x;
                        PropertyView property = _properties[i + col];
                        property.Key.TextAlign = IsRightToLeft ? ContentAlignment.TopRight : ContentAlignment.TopLeft;
                        property.Value.TextAlign = IsRightToLeft ? ContentAlignment.TopRight : ContentAlignment.TopLeft;
                        Place(property.Key, x, y, tileWidth, keyHeights[col]);
                        Place(property.Value, x, y + keyHeights[col] + Draw.SI(2), tileWidth, valueHeights[col]);
                    }

                    y += rowHeight + Draw.SI(10);
                }
            }
        }
    }
}
