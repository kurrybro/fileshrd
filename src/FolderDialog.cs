using System;
using System.Windows;
using System.Runtime.InteropServices;

namespace Wavekeep {
    // Native Windows folder picker, using the IFileDialog methods in COM vtable order.
    static class FolderDialog {
        [ComImport,Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")] class FileOpen { }
        [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog {
            [PreserveSig] int Show(IntPtr hwnd);
            void SetFileTypes(); void SetFileTypeIndex(); void GetFileTypeIndex(); void Advise(); void Unadvise();
            void SetOptions(uint options); void GetOptions(out uint options);
            void SetDefaultFolder(IItem folder); void SetFolder(IItem folder);
            void GetFolder(); void GetCurrentSelection(); void SetFileName(); void GetFileName();
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text); void SetFileNameLabel();
            void GetResult(out IItem item);
        }
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItem {
            void BindToHandler(); void GetParent();
            void GetDisplayName(uint kind,[MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        static extern int SHCreateItemFromParsingName(string name,IntPtr bind,ref Guid guid,out IItem item);
        public static string Pick(Window owner,string folder) {
            IFileDialog dialog=(IFileDialog)new FileOpen();
            IItem start=null, end=null;
            try {
                uint options;
                dialog.GetOptions(out options);
                dialog.SetOptions(options|0x20|0x40|0x800|0x2000000);
                dialog.SetTitle("Choose where to save audio");
                dialog.SetOkButtonLabel("Use this folder");
                var guid=typeof(IItem).GUID;
                if (SHCreateItemFromParsingName(folder,IntPtr.Zero,ref guid,out start)==0) dialog.SetFolder(start);
                int hr=dialog.Show(new System.Windows.Interop.WindowInteropHelper(owner).Handle);
                if(hr==unchecked((int)0x800704C7)) return null;
                Marshal.ThrowExceptionForHR(hr);
                dialog.GetResult(out end);
                string path; end.GetDisplayName(0x80058000,out path); return path;
            } finally {
                if (start!=null) Marshal.ReleaseComObject(start);
                if (end!=null) Marshal.ReleaseComObject(end);
                Marshal.ReleaseComObject(dialog);
            }
        }
    }
}
