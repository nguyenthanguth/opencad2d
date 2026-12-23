using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Select File as AutoCAD 2021's: the Windows dialog with its Open button split, Open and Open Read-Only, which
    /// <see cref="OpenFileDialog"/> cannot ask for.
    /// </summary>
    internal static class CadOpenDialog
    {
        private const int DropDown = 1;
        private const int OpenItem = 1;
        private const int ReadOnlyItem = 2;

        private const uint NoChangeDir = 0x8;
        private const uint ForceFileSystem = 0x40;
        private const uint AllowMultiSelect = 0x200;
        private const uint PathMustExist = 0x800;
        private const uint FileMustExist = 0x1000;

        // The name of the item's path in the file system.
        private const uint FileSystemPath = 0x80058000;

        /// <summary>Shows the dialog with the title, types, folder and choice of several files of <paramref name="settings"/>.</summary>
        /// <param name="settings">What the dialog is to show.</param>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="files">The files chosen.</param>
        /// <param name="readOnly">Whether Open Read-Only was chosen.</param>
        /// <param name="show">What shows the dialog made over the owner's handle; null shows it (a test gives its own).</param>
        /// <returns>False where it was cancelled.</returns>
        internal static bool Show(
            OpenFileDialog settings,
            Window owner,
            out string[] files,
            out bool readOnly,
            Func<IFileOpenDialog, IntPtr, int> show = null
        )
        {
            files = Array.Empty<string>();
            readOnly = false;
            IFileOpenDialog dialog = Create(settings);

            try
            {
                IntPtr handle = owner == null ? IntPtr.Zero : new WindowInteropHelper(owner).Handle;

                // Windows' dialog runs a message loop of its own: WPF is told it is modal, as ShowDialog tells it, so that
                // work sent by another program or left for an idle window waits.
                int result;
                ComponentDispatcher.PushModal();

                try
                {
                    result = show == null ? dialog.Show(handle) : show(dialog, handle);
                }
                finally
                {
                    ComponentDispatcher.PopModal();
                }

                if (result != 0)
                {
                    return false;
                }

                ((IFileDialogCustomize)dialog).GetSelectedControlItem(DropDown, out int item);
                readOnly = item == ReadOnlyItem;
                dialog.GetResults(out IShellItemArray chosen);
                chosen.GetCount(out uint count);
                files = new string[count];

                for (uint i = 0; i < count; i++)
                {
                    chosen.GetItemAt(i, out IShellItem one);
                    one.GetDisplayName(FileSystemPath, out string path);
                    files[i] = path;
                }

                return true;
            }
            finally
            {
                Marshal.ReleaseComObject(dialog);
            }
        }

        /// <summary>The dialog <see cref="Show"/> shows, not shown.</summary>
        internal static IFileOpenDialog Create(OpenFileDialog settings)
        {
            var dialog = (IFileOpenDialog)new FileOpenDialog();
            dialog.GetOptions(out uint options);
            dialog.SetOptions(
                options
                    | NoChangeDir
                    | ForceFileSystem
                    | PathMustExist
                    | FileMustExist
                    | (settings.Multiselect ? AllowMultiSelect : 0)
            );
            dialog.SetTitle(settings.Title);

            string[] parts = settings.Filter.Split('|');
            var types = new FileType[parts.Length / 2];

            for (int i = 0; i < types.Length; i++)
            {
                types[i] = new FileType { Name = parts[2 * i], Pattern = parts[2 * i + 1] };
            }

            dialog.SetFileTypes((uint)types.Length, types);

            if (!string.IsNullOrEmpty(settings.InitialDirectory))
            {
                Guid iid = typeof(IShellItem).GUID;

                if (
                    SHCreateItemFromParsingName(settings.InitialDirectory, IntPtr.Zero, ref iid, out IShellItem folder)
                    == 0
                )
                {
                    dialog.SetFolder(folder);
                }
            }

            var custom = (IFileDialogCustomize)dialog;
            custom.EnableOpenDropDown(DropDown);
            custom.AddControlItem(DropDown, OpenItem, "&Open");
            custom.AddControlItem(DropDown, ReadOnlyItem, "Open &Read-Only");
            return dialog;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(
            string path,
            IntPtr context,
            ref Guid iid,
            out IShellItem item
        );

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct FileType
        {
            [MarshalAs(UnmanagedType.LPWStr)]
            public string Name;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Pattern;
        }

        [ComImport]
        [Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialog { }

        // The methods of the Windows interfaces in the order of their tables; those not called here stand for their places.
        [ComImport]
        [Guid("d57c7288-d4ad-4768-be02-9d969532d960")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IFileOpenDialog
        {
            [PreserveSig]
            int Show(IntPtr owner);
            void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] FileType[] types);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetResult(out IShellItem item);
            void AddPlace(IShellItem item, int place);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            void Close(int result);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr filter);
            void GetResults(out IShellItemArray items);
            void GetSelectedItems(out IShellItemArray items);
        }

        [ComImport]
        [Guid("e6fdd21a-163f-4975-9c8c-a69f1ba37034")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IFileDialogCustomize
        {
            void EnableOpenDropDown(int control);
            void AddMenu(int control, [MarshalAs(UnmanagedType.LPWStr)] string label);
            void AddPushButton(int control, [MarshalAs(UnmanagedType.LPWStr)] string label);
            void AddComboBox(int control);
            void AddRadioButtonList(int control);
            void AddCheckButton(int control, [MarshalAs(UnmanagedType.LPWStr)] string label, bool on);
            void AddEditBox(int control, [MarshalAs(UnmanagedType.LPWStr)] string text);
            void AddSeparator(int control);
            void AddText(int control, [MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetControlLabel(int control, [MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetControlState(int control, out int state);
            void SetControlState(int control, int state);
            void GetEditBoxText(int control, out IntPtr text);
            void SetEditBoxText(int control, [MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetCheckButtonState(int control, out bool on);
            void SetCheckButtonState(int control, bool on);
            void AddControlItem(int control, int item, [MarshalAs(UnmanagedType.LPWStr)] string label);
            void RemoveControlItem(int control, int item);
            void RemoveAllControlItems(int control);
            void GetControlItemState(int control, int item, out int state);
            void SetControlItemState(int control, int item, int state);
            void GetSelectedControlItem(int control, out int item);
        }

        [ComImport]
        [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [ComImport]
        [Guid("b63ea76d-1f85-456f-a19c-48159efa858b")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IShellItemArray
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            void GetPropertyStore(int flags, ref Guid iid, out IntPtr store);
            void GetPropertyDescriptionList(IntPtr key, ref Guid iid, out IntPtr list);
            void GetAttributes(int flags, uint mask, out uint attributes);
            void GetCount(out uint count);
            void GetItemAt(uint index, out IShellItem item);
        }
    }
}
