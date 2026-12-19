// TcAgentBridge - the folder picker of all Browse buttons: the Explorer dialog (IFileOpenDialog with FOS_PICKFOLDERS)
// with an address bar to paste or type a path into, instead of the old folder tree of FolderBrowserDialog (TcAgent-internal#615).
// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TcAgentBridge
{
    // the Vista folder picker (IFileOpenDialog with FOS_PICKFOLDERS): unlike FolderBrowserDialog it has an address bar
    // and a folder field, so a copied path can be pasted
    static class FolderPicker
    {
        const uint FOS_NOCHANGEDIR = 0x8, FOS_PICKFOLDERS = 0x20, FOS_FORCEFILESYSTEM = 0x40, FOS_PATHMUSTEXIST = 0x800;
        const uint SIGDN_FILESYSPATH = 0x80058000;
        const int ERROR_CANCELLED = unchecked((int)0x800704C7);

        // the folder the user chose, or null when cancelled. owner: the window the picker belongs to (null = the active one);
        // start: the folder it opens at (the nearest existing folder above it when it does not exist);
        // okLabel: the text of the OK button (null = Windows' "Select folder"); fallbackTitle: the text of the old
        // folder tree, which is shown only when the picker cannot be created
        internal static string Choose(Window owner, string title, string start = null, string okLabel = null, string fallbackTitle = null)
        {
            owner = owner ?? Application.Current?.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive) ?? Application.Current?.MainWindow;
            var hwnd = owner != null ? new WindowInteropHelper(owner).Handle : IntPtr.Zero;
            start = ExistingFolder(start);
            try { return Pick(hwnd, title, start, okLabel, out var picked) ? picked : null; }
            catch (Exception) { }
            // the picker is not available: the old folder tree
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = fallbackTitle ?? title, ShowNewFolderButton = true })
            {
                if (start != null) dlg.SelectedPath = start;
                return dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath) ? dlg.SelectedPath : null;
            }
        }

        // the folder itself when it exists, else the nearest existing folder above it (a network path is checked only
        // itself, a folder above it is not searched); null for an empty or invalid path
        internal static string ExistingFolder(string path)
        {
            try
            {
                path = Environment.ExpandEnvironmentVariables((path ?? "").Trim().Trim('"'));
                if (path.Length == 0 || !Path.IsPathRooted(path)) return null;
                if (path.StartsWith(@"\\")) return Directory.Exists(path) ? path : null;
                for (var d = Path.GetFullPath(path); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
                    if (Directory.Exists(d)) return d;
            }
            catch { }
            return null;
        }

        // true = a folder was chosen; false = cancelled; throws when the picker cannot be used
        internal static bool Pick(IntPtr owner, string title, string start, string okLabel, out string folder)
        {
            folder = null;
            var dlg = (IFileOpenDialog)new FileOpenDialogCoClass();
            try
            {
                dlg.GetOptions(out var o);
                dlg.SetOptions(o | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST | FOS_NOCHANGEDIR);
                dlg.SetTitle(title);
                if (!string.IsNullOrEmpty(okLabel)) dlg.SetOkButtonLabel(okLabel);
                if (!string.IsNullOrEmpty(start))
                {
                    try
                    {
                        var iid = typeof(IShellItem).GUID;
                        SHCreateItemFromParsingName(start, IntPtr.Zero, ref iid, out var item);
                        dlg.SetFolder(item);
                        Marshal.ReleaseComObject(item);
                    }
                    catch { }   // the picker opens where it opened last time
                }
                var hr = dlg.Show(owner);
                if (hr == ERROR_CANCELLED) return false;
                Marshal.ThrowExceptionForHR(hr);
                dlg.GetResult(out var result);
                result.GetDisplayName(SIGDN_FILESYSPATH, out folder);
                Marshal.ReleaseComObject(result);
                return !string.IsNullOrEmpty(folder);
            }
            finally { Marshal.ReleaseComObject(dlg); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        class FileOpenDialogCoClass { }

        // IFileOpenDialog: IModalWindow.Show, the IFileDialog methods and its own two, in vtable order
        [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOpenDialog
        {
            [PreserveSig] int Show(IntPtr hwndOwner);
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
            void AddPlace(IShellItem psi, int fdap);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);
            void Close(int hr);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr pFilter);
            void GetResults(out IntPtr ppenum);
            void GetSelectedItems(out IntPtr ppsai);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdnName, [MarshalAs(UnmanagedType.LPWStr)] out string ppszName);
            void GetAttributes(uint sfgaoMask, out uint psfgaoAttribs);
            void Compare(IShellItem psi, uint hint, out int piOrder);
        }
    }
}
