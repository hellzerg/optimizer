using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Optimizer {
    internal static class FolderPicker {
        const int ErrorCancelled = unchecked((int)0x800704C7);
        const int SigdnFileSystemPath = unchecked((int)0x80058000);

        [Flags]
        enum FileOpenOptions : uint {
            NoChangeDirectory = 0x00000008,
            PickFolders = 0x00000020,
            ForceFileSystem = 0x00000040,
            PathMustExist = 0x00000800
        }

        [ComImport]
        [Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        class FileOpenDialog { }

        [ComImport]
        [Guid("D57C7288-D4AD-4768-BE02-9D969532D960")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog : IFileDialog {
            void GetResults(out IntPtr results);
            void GetSelectedItems(out IntPtr selectedItems);
        }

        [ComImport]
        [Guid("42F85136-DB7E-439C-85F1-E4075D135FC8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog {
            [PreserveSig]
            int Show(IntPtr parent);
            void SetFileTypes(uint count, IntPtr filterSpec);
            void SetFileTypeIndex(uint fileType);
            void GetFileTypeIndex(out uint fileType);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(FileOpenOptions options);
            void GetOptions(out FileOpenOptions options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem selection);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string fileName);
            void GetFileName(out IntPtr fileName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
            void AddPlace(IShellItem item, int alignment);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            void Close(int hresult);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr filter);
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem {
            void BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid interfaceId, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(int displayNameType, out IntPtr name);
            void GetAttributes(uint attributeMask, out uint attributes);
            void Compare(IShellItem item, uint hint, out int order);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string path,
            IntPtr bindContext,
            [In] ref Guid interfaceId,
            [Out, MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        internal static string ShowDialog(IWin32Window owner, string title, string initialPath = null)
        {
            IFileOpenDialog dialog = null;
            IShellItem initialFolder = null;
            IShellItem selectedFolder = null;

            try
            {
                dialog = (IFileOpenDialog)new FileOpenDialog();

                FileOpenOptions options;
                dialog.GetOptions(out options);
                dialog.SetOptions(options | FileOpenOptions.PickFolders |
                    FileOpenOptions.ForceFileSystem | FileOpenOptions.PathMustExist |
                    FileOpenOptions.NoChangeDirectory);
                if (!string.IsNullOrWhiteSpace(title)) dialog.SetTitle(title);

                string path = string.IsNullOrWhiteSpace(initialPath) ? null : initialPath.Trim().Trim('"');
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    try
                    {
                        Guid shellItemId = typeof(IShellItem).GUID;
                        SHCreateItemFromParsingName(path, IntPtr.Zero, ref shellItemId, out initialFolder);
                        dialog.SetFolder(initialFolder);
                    }
                    catch (COMException)
                    {
                        // A stale or inaccessible initial path should not prevent folder selection.
                    }
                }

                IntPtr ownerHandle = owner == null ? IntPtr.Zero : owner.Handle;
                int result = dialog.Show(ownerHandle);
                if (result == ErrorCancelled) return null;
                Marshal.ThrowExceptionForHR(result);

                dialog.GetResult(out selectedFolder);
                IntPtr displayName = IntPtr.Zero;
                try
                {
                    selectedFolder.GetDisplayName(SigdnFileSystemPath, out displayName);
                    return Marshal.PtrToStringUni(displayName);
                }
                finally
                {
                    if (displayName != IntPtr.Zero) Marshal.FreeCoTaskMem(displayName);
                }
            }
            finally
            {
                if (selectedFolder != null && Marshal.IsComObject(selectedFolder)) Marshal.ReleaseComObject(selectedFolder);
                if (initialFolder != null && Marshal.IsComObject(initialFolder)) Marshal.ReleaseComObject(initialFolder);
                if (dialog != null && Marshal.IsComObject(dialog)) Marshal.ReleaseComObject(dialog);
            }
        }
    }
}
