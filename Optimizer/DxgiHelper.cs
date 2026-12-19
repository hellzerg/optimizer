using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Optimizer {
    internal sealed class DxgiAdapterInfo {
        public string Name { get; set; }
        public ulong DedicatedVideoMemory { get; set; }
    }

    internal static class DxgiHelper {
        private const int S_OK = 0;
        private const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);
        private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 0x2;
        private const uint DXGI_ADAPTER_FLAG_REMOTE = 0x1;

        private static readonly Guid IDXGIFactory1Guid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");

        [DllImport("dxgi.dll", ExactSpelling = true)]
        private static extern int CreateDXGIFactory1(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory1 factory);

        internal static List<DxgiAdapterInfo> GetAdapters()
        {
            List<DxgiAdapterInfo> adapters = new List<DxgiAdapterInfo>();
            IDXGIFactory1 factory = null;

            try
            {
                // P/Invoke requires ref, but a static readonly Guid cannot be passed by reference.
                Guid factoryIid = IDXGIFactory1Guid;
                int hr = CreateDXGIFactory1(ref factoryIid, out factory);
                if (hr != S_OK || factory == null) return adapters;

                for (uint index = 0; ; index++)
                {
                    IDXGIAdapter1 adapter = null;
                    try
                    {
                        int enumHr = factory.EnumAdapters1(index, out adapter);
                        if (enumHr == DXGI_ERROR_NOT_FOUND) break;
                        if (enumHr != S_OK || adapter == null)
                        {
                            if (enumHr != S_OK) continue;
                            break;
                        }

                        DXGI_ADAPTER_DESC1 desc;
                        int descHr = adapter.GetDesc1(out desc);
                        if (descHr != S_OK) continue;
                        if ((desc.Flags & (DXGI_ADAPTER_FLAG_SOFTWARE | DXGI_ADAPTER_FLAG_REMOTE)) != 0) continue;

                        string name = (desc.Description ?? string.Empty).TrimEnd('\0', ' ').Trim();
                        ulong memory = desc.DedicatedVideoMemory.ToUInt64();
                        if (name.Length == 0 || memory == 0) continue;

                        adapters.Add(new DxgiAdapterInfo
                        {
                            Name = name,
                            DedicatedVideoMemory = memory
                        });
                    }
                    finally
                    {
                        if (adapter != null)
                        {
                            try { Marshal.ReleaseComObject(adapter); }
                            catch { }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError("DxgiHelper.GetAdapters", ex.Message, ex.StackTrace);
            }
            finally
            {
                if (factory != null)
                {
                    try { Marshal.ReleaseComObject(factory); }
                    catch { }
                }
            }

            return adapters;
        }

        // The CLR supplies IUnknown's three vtable slots. Do not redeclare QueryInterface/AddRef/Release here.
        // Methods inherited from IDXGIObject and IDXGIFactory must remain in native vtable order.
        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIFactory1 {
            [PreserveSig] int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            [PreserveSig] int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            [PreserveSig] int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            [PreserveSig] int GetParent(ref Guid riid, out IntPtr parent);
            [PreserveSig] int EnumAdapters(uint adapter, out IntPtr ppAdapter);
            [PreserveSig] int MakeWindowAssociation(IntPtr windowHandle, uint flags);
            [PreserveSig] int GetWindowAssociation(out IntPtr windowHandle);
            [PreserveSig] int CreateSwapChain(IntPtr device, IntPtr description, out IntPtr swapChain);
            [PreserveSig] int CreateSoftwareAdapter(IntPtr moduleHandle, out IntPtr adapter);
            [PreserveSig] int EnumAdapters1(uint adapter, out IDXGIAdapter1 ppAdapter);
            [PreserveSig] bool IsCurrent();
        }

        // The CLR supplies IUnknown's three vtable slots. Do not redeclare QueryInterface/AddRef/Release here.
        // Methods inherited from IDXGIObject and IDXGIAdapter must remain in native vtable order.
        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIAdapter1 {
            [PreserveSig] int SetPrivateData(ref Guid name, uint dataSize, IntPtr data);
            [PreserveSig] int SetPrivateDataInterface(ref Guid name, IntPtr unknown);
            [PreserveSig] int GetPrivateData(ref Guid name, ref uint dataSize, IntPtr data);
            [PreserveSig] int GetParent(ref Guid riid, out IntPtr parent);
            [PreserveSig] int EnumOutputs(uint output, out IntPtr ppOutput);
            [PreserveSig] int GetDesc(out DXGI_ADAPTER_DESC desc);
            [PreserveSig] int CheckInterfaceSupport(ref Guid interfaceName, out long userModeVersion);
            [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1 {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string Description;
            public uint VendorId;
            public uint DeviceId;
            public uint SubSysId;
            public uint Revision;
            public UIntPtr DedicatedVideoMemory;
            public UIntPtr DedicatedSystemMemory;
            public UIntPtr SharedSystemMemory;
            public long AdapterLuid;
            public uint Flags;
        }
    }
}
