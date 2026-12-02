using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AirstrikeStudio
{
    /// <summary>
    /// Modern Windows Explorer-style folder picker using the native COM
    /// <c>IFileOpenDialog</c> with <c>FOS_PICKFOLDERS</c> (address bar,
    /// Quick Access, search, and Windows 11 Dark Mode), with automatic
    /// fallback to <see cref="FolderBrowserDialog"/>.
    /// </summary>
    public static class FolderPicker
    {
        public static bool ShowDialog(IWin32Window owner, string title, string initialDirectory, out string selectedPath)
        {
            selectedPath = null;
            try
            {
                if (TryShowVistaDialog(owner, title, initialDirectory, out selectedPath))
                    return true;
                return false;
            }
            catch
            {
                using (var fallback = new FolderBrowserDialog
                {
                    Description = title ?? "Select Folder",
                    SelectedPath = Directory.Exists(initialDirectory) ? initialDirectory : "",
                })
                {
                    if (fallback.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrWhiteSpace(fallback.SelectedPath))
                    {
                        selectedPath = fallback.SelectedPath;
                        return true;
                    }
                    return false;
                }
            }
        }

        private static bool TryShowVistaDialog(IWin32Window owner, string title, string initialDirectory, out string selectedPath)
        {
            selectedPath = null;
            var dialog = (IFileOpenDialog)new FileOpenDialogCom();
            try
            {
                dialog.GetOptions(out uint options);
                options |= FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST;
                dialog.SetOptions(options);

                if (!string.IsNullOrWhiteSpace(title))
                    dialog.SetTitle(title);

                if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
                {
                    Guid shellItemGuid = typeof(IShellItem).GUID;
                    if (SHCreateItemFromParsingName(initialDirectory, IntPtr.Zero, ref shellItemGuid, out IShellItem folderItem) == 0 && folderItem != null)
                    {
                        dialog.SetFolder(folderItem);
                        Marshal.ReleaseComObject(folderItem);
                    }
                }

                IntPtr hwnd = owner != null ? owner.Handle : IntPtr.Zero;
                int hr = dialog.Show(hwnd);
                if (hr == ERROR_CANCELLED)
                    return false;
                if (hr != 0)
                    Marshal.ThrowExceptionForHR(hr);

                dialog.GetResult(out IShellItem result);
                if (result == null) return false;
                try
                {
                    result.GetDisplayName(SIGDN_FILESYSPATH, out string path);
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        selectedPath = path;
                        return true;
                    }
                    return false;
                }
                finally
                {
                    Marshal.ReleaseComObject(result);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }

        private const uint FOS_PICKFOLDERS     = 0x00000020;
        private const uint FOS_FORCEFILESYSTEM = 0x00000040;
        private const uint FOS_PATHMUSTEXIST   = 0x00000800;
        private const uint SIGDN_FILESYSPATH   = 0x80058000;
        private const int  ERROR_CANCELLED     = unchecked((int)0x800704C7);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem ppv);

        [ComImport]
        [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogCom { }

        [ComImport]
        [Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint cFileTypes, IntPtr rgFilterSpec);
            void SetFileTypeIndex(uint iFileType);
            void GetFileTypeIndex(out uint piFileType);
            void Advise(IntPtr pfde, out uint pdwCookie);
            void Unadvise(uint dwCookie);
            void SetOptions(uint fos);
            void GetOptions(out uint pfos);
            void SetDefaultFolder(IShellItem psi);
            void SetFolder(IShellItem psi);
            void GetFolder(out IShellItem ppsi);
            void GetCurrentSelection(out IShellItem ppsi);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string pszName);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string pszTitle);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string pszText);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string pszLabel);
            void GetResult(out IShellItem ppsi);
            void AddPlace(IShellItem psi, int alignment);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr pFilter);
        }

        [ComImport]
        [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }
    }
}
