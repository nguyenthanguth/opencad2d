using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using GeometryHelper;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Hosting;
using Path = System.IO.Path;

namespace OpenCAD2D.UI
{
    // Windows' TASKDIALOGCONFIG, packed to the byte as commctrl.h has it.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct TaskDialogConfig
    {
        public uint Size;
        public IntPtr Parent;
        public IntPtr Instance;
        public int Flags;
        public int CommonButtons;
        public IntPtr WindowTitle;
        public IntPtr MainIcon;
        public IntPtr MainInstruction;
        public IntPtr Content;
        public uint ButtonCount;
        public IntPtr Buttons;
        public int DefaultButton;
        public uint RadioButtonCount;
        public IntPtr RadioButtons;
        public int DefaultRadioButton;
        public IntPtr VerificationText;
        public IntPtr ExpandedInformation;
        public IntPtr ExpandedControlText;
        public IntPtr CollapsedControlText;
        public IntPtr FooterIcon;
        public IntPtr Footer;
        public IntPtr Callback;
        public IntPtr CallbackData;
        public uint Width;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct TaskDialogButtonRow
    {
        public int Id;
        public IntPtr Text;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate int TaskDialogNativeCallback(IntPtr window, int message, IntPtr w, IntPtr l, IntPtr data);

    // What shows a TaskDialog: the configuration Windows reads, its strings and the callback, all let go once it closes.
    internal static class TaskDialogRun
    {
        private const int Hyperlinks = 0x1;
        private const int MainPicture = 0x2;
        private const int FooterPicture = 0x4;
        private const int Cancellation = 0x8;
        private const int CommandLinks = 0x10;
        private const int CommandLinksNoIcon = 0x20;
        private const int ExpandFooter = 0x40;
        private const int ExpandedByDefault = 0x80;
        private const int Verification = 0x100;
        private const int ProgressBar = 0x200;
        private const int Marquee = 0x400;
        private const int Timer = 0x800;
        private const int Relative = 0x1000;
        private const int RightToLeft = 0x2000;
        private const int NoDefaultRadio = 0x4000;
        private const int Minimized = 0x8000;

        private const int KeepOpen = 1;

        // What gives the dialog to Windows: the button pressed, the radio button and the check box. A test puts its own.
        internal static Func<TaskDialogConfig, (int Button, int Radio, bool Verified)> Native { get; set; } = Windows;

        internal static int Run(TaskDialog dialog, IntPtr owner, out bool verified, out int radio)
        {
            var held = new List<IntPtr>();
            TaskDialogNativeCallback callback = null;
            var open = new ActiveTaskDialog();
            var args = new TaskDialogCallbackArgs { VerificationFlagChecked = dialog.VerificationFlagChecked };
            args.Expanded = dialog.ExpandedByDefault;

            IntPtr Words(string text)
            {
                if (string.IsNullOrEmpty(text))
                {
                    return IntPtr.Zero;
                }

                IntPtr words = Marshal.StringToHGlobalUni(text);
                held.Add(words);
                return words;
            }

            IntPtr Rows(TaskDialogButtonCollection buttons)
            {
                if (buttons.Count == 0)
                {
                    return IntPtr.Zero;
                }

                int size = Marshal.SizeOf<TaskDialogButtonRow>();
                IntPtr rows = Marshal.AllocHGlobal(size * buttons.Count);
                held.Add(rows);

                for (int i = 0; i < buttons.Count; i++)
                {
                    var row = new TaskDialogButtonRow
                    {
                        Id = buttons[i].ButtonId,
                        Text = Words(buttons[i].ButtonText ?? string.Empty),
                    };
                    Marshal.StructureToPtr(row, IntPtr.Add(rows, i * size), false);
                }

                return rows;
            }

            try
            {
                int flags =
                    dialog.Flags
                    | (dialog.EnableHyperlinks ? Hyperlinks : 0)
                    | (dialog.CustomMainIcon != null ? MainPicture : 0)
                    | (dialog.CustomFooterIcon != null ? FooterPicture : 0)
                    | (dialog.AllowDialogCancellation ? Cancellation : 0)
                    | (dialog.UseCommandLinks && dialog.Buttons.Count > 0 ? CommandLinks : 0)
                    | (dialog.UseCommandLinksNoIcon && dialog.Buttons.Count > 0 ? CommandLinksNoIcon : 0)
                    | (dialog.ExpandFooterArea ? ExpandFooter : 0)
                    | (dialog.ExpandedByDefault ? ExpandedByDefault : 0)
                    | (dialog.VerificationFlagChecked ? Verification : 0)
                    | (dialog.ShowProgressBar ? ProgressBar : 0)
                    | (dialog.ShowMarqueeProgressBar ? Marquee : 0)
                    | (dialog.CallbackTimer ? Timer : 0)
                    | (dialog.PositionRelativeToWindow ? Relative : 0)
                    | (dialog.RightToLeftLayout ? RightToLeft : 0)
                    | (dialog.NoDefaultRadioButton ? NoDefaultRadio : 0)
                    | (dialog.CanBeMinimized ? Minimized : 0);

                callback = (window, message, w, l, data) =>
                    Told(dialog, open, args, window, (TaskDialogNotification)message, w, l);

                var config = new TaskDialogConfig
                {
                    Size = (uint)Marshal.SizeOf<TaskDialogConfig>(),
                    Parent = owner,
                    Flags = flags,
                    CommonButtons = (int)dialog.CommonButtons,
                    WindowTitle = Words(dialog.WindowTitle ?? TaskDialog.DefaultWindowTitle ?? "OpenCAD2D"),
                    MainIcon = dialog.CustomMainIcon?.Handle ?? (IntPtr)(int)dialog.MainIcon,
                    MainInstruction = Words(dialog.MainInstruction),
                    Content = Words(dialog.ContentText),
                    ButtonCount = (uint)dialog.Buttons.Count,
                    Buttons = Rows(dialog.Buttons),
                    DefaultButton = dialog.DefaultButton,
                    RadioButtonCount = (uint)dialog.RadioButtons.Count,
                    RadioButtons = Rows(dialog.RadioButtons),
                    DefaultRadioButton = dialog.DefaultRadioButton,
                    VerificationText = Words(dialog.VerificationText),
                    ExpandedInformation = Words(dialog.ExpandedText),
                    ExpandedControlText = Words(dialog.ExpandedControlText),
                    CollapsedControlText = Words(dialog.CollapsedControlText),
                    FooterIcon = dialog.CustomFooterIcon?.Handle ?? (IntPtr)(int)dialog.FooterIcon,
                    Footer = Words(dialog.FooterText),
                    Callback = Marshal.GetFunctionPointerForDelegate(callback),
                    Width = dialog.Width,
                };

                // Windows' dialog says nothing to WPF, which the app asks whether work from another program may run.
                ComponentDispatcher.PushModal();

                try
                {
                    (int button, int chosen, bool ticked) = Native(config);
                    radio = chosen;
                    verified = ticked;
                    return button;
                }
                finally
                {
                    ComponentDispatcher.PopModal();
                }
            }
            finally
            {
                open.Handle = IntPtr.Zero;
                GC.KeepAlive(callback);
                held.ForEach(Marshal.FreeHGlobal);
            }
        }

        // Nothing a tool throws goes back into Windows.
        private static int Told(
            TaskDialog dialog,
            ActiveTaskDialog open,
            TaskDialogCallbackArgs args,
            IntPtr window,
            TaskDialogNotification notification,
            IntPtr w,
            IntPtr l
        )
        {
            try
            {
                if (notification == TaskDialogNotification.Destroyed)
                {
                    open.Handle = IntPtr.Zero;
                }
                else
                {
                    open.Handle = window;

                    // The title bar's picture is set on the window, which Windows' dialog has no field for.
                    Icon(window, notification, dialog);
                }

                args.Notification = notification;
                args.ButtonId = 0;
                args.Hyperlink = null;
                args.TimerTickCount = 0;

                switch (notification)
                {
                    case TaskDialogNotification.ButtonClicked:
                    case TaskDialogNotification.RadioButtonClicked:
                        args.ButtonId = (int)w;
                        break;
                    case TaskDialogNotification.HyperlinkClicked:
                        args.Hyperlink = Marshal.PtrToStringUni(l);
                        break;
                    case TaskDialogNotification.Timer:
                        args.TimerTickCount = unchecked((uint)(long)w);
                        break;
                    case TaskDialogNotification.VerificationClicked:
                        args.VerificationFlagChecked = w != IntPtr.Zero;
                        break;
                    case TaskDialogNotification.ExpandoButtonClicked:
                        args.Expanded = w != IntPtr.Zero;
                        break;
                }

                TaskDialogCallback told = dialog.Callback;
                bool answer = false;

                if (told != null)
                {
                    ToolOwner.Run(told.Method.Module.Assembly, () => answer = told(open, args, dialog.CallbackData));
                }

                return
                    answer
                    && (
                        notification == TaskDialogNotification.ButtonClicked
                        || notification == TaskDialogNotification.Timer
                    )
                    ? KeepOpen
                    : 0;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                EventList.Report(exception, dialog.Callback?.Method.Module.Assembly);
                return 0;
            }
        }

        private static void Icon(IntPtr window, TaskDialogNotification notification, TaskDialog dialog)
        {
            System.Drawing.Icon icon = dialog.WindowIcon ?? TaskDialog.DefaultWindowIcon;

            if (notification == TaskDialogNotification.Created && icon != null)
            {
                ActiveTaskDialog.Send(window, 0x80, IntPtr.Zero, icon.Handle);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ActivationContext
        {
            public int Size;
            public uint Flags;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Source;
            public ushort Architecture;
            public ushort Language;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Directory;
            public IntPtr Resource;

            [MarshalAs(UnmanagedType.LPWStr)]
            public string Application;
            public IntPtr Module;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateActCtxW")]
        private static extern IntPtr CreateActCtx(ref ActivationContext context);

        [DllImport("kernel32.dll")]
        private static extern bool ActivateActCtx(IntPtr context, out IntPtr cookie);

        [DllImport("kernel32.dll")]
        private static extern bool DeactivateActCtx(int flags, IntPtr cookie);

        [DllImport("comctl32.dll", EntryPoint = "TaskDialogIndirect", PreserveSig = true)]
        private static extern int TaskDialogIndirect(
            ref TaskDialogConfig config,
            out int button,
            out int radio,
            out int verified
        );

        private static IntPtr _themed;

        // The task dialog is in the sixth version of the common controls, which a program asks for by its manifest. Where
        // the app's does not, the one shell32 carries (resource 124) asks for it, as Windows Forms does.
        private static (int, int, bool) Windows(TaskDialogConfig config)
        {
            if (_themed == IntPtr.Zero)
            {
                var context = new ActivationContext
                {
                    Size = Marshal.SizeOf<ActivationContext>(),
                    Flags = 0x008, // ACTCTX_FLAG_RESOURCE_NAME_VALID
                    Source = Path.Combine(Environment.SystemDirectory, "shell32.dll"),
                    Resource = (IntPtr)124,
                };
                _themed = CreateActCtx(ref context);
            }

            IntPtr cookie = IntPtr.Zero;
            bool themed = _themed != (IntPtr)(-1) && ActivateActCtx(_themed, out cookie);

            try
            {
                Marshal.ThrowExceptionForHR(
                    TaskDialogIndirect(ref config, out int button, out int radio, out int verified)
                );
                return (button, radio, verified != 0);
            }
            catch (Exception exception) when (exception is EntryPointNotFoundException)
            {
                GeometryHelperLog.Warn("OpenCAD2D.Mgd: Windows has no task dialog here.", exception);
                throw new InvalidOperationException("Windows gives no task dialog here.", exception);
            }
            finally
            {
                if (themed)
                {
                    DeactivateActCtx(0, cookie);
                }
            }
        }
    }
}
