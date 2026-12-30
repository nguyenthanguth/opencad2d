using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms.Integration;
using System.Windows.Interop;
using GeometryHelper;
using OpenCAD2D.DatabaseServices;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;

namespace OpenCAD2D.ApplicationServices
{
    // The dialogs of a tool: whether there is a window for them, whom they belong to, where they open. What shows a window
    // is behind a delegate, so that a test sees what would be shown and shows nothing.
    internal static class Dialogs
    {
        internal static Func<Forms.Form, Forms.IWin32Window, Forms.DialogResult> ShowForm { get; set; } =
            (form, owner) => form.ShowDialog(owner);

        internal static Action<Forms.Form, Forms.IWin32Window> ShowModelessForm { get; set; } =
            (form, owner) =>
            {
                // Without it the Tab, Enter and Esc of a modeless form never reach it in a WPF app.
                WindowsFormsHost.EnableWindowsFormsInterop();

                if (owner == null)
                {
                    form.Show();
                }
                else
                {
                    form.Show(owner);
                }
            };

        internal static Func<Wpf.Window, bool?> ShowWindow { get; set; } = window => window.ShowDialog();

        internal static Action<Wpf.Window> ShowModelessWindow { get; set; } = window => window.Show();

        // Windows Forms keeps the handler of each thread apart: a thread of the tool that showed the first dialog guards
        // its own only.
        [ThreadStatic]
        private static bool _guarded;

        private sealed class Owner : Forms.IWin32Window
        {
            internal Owner(IntPtr handle) => Handle = handle;

            public IntPtr Handle { get; }
        }

        // The dialogs left open whose places are kept: a window destroyed with the app's is told nothing. Held weakly, so that
        // none holds a plugin's assemblies.
        private static readonly List<WeakReference<object>> Left = new List<WeakReference<object>>();

        private static void Leave(object dialog)
        {
            Forget(dialog);
            Left.Add(new WeakReference<object>(dialog));
        }

        private static void Forget(object dialog) =>
            Left.RemoveAll(r => !r.TryGetTarget(out object held) || ReferenceEquals(held, dialog));

        // As the app ends, before its window goes.
        internal static void KeepLeft()
        {
            foreach (WeakReference<object> reference in Left.ToArray())
            {
                if (!reference.TryGetTarget(out object dialog))
                {
                    continue;
                }

                if (dialog is Forms.Form form && !form.IsDisposed)
                {
                    Keep(form);
                }
                // One of a command's own thread, which has ended, is not to be asked from this one.
                else if (dialog is Wpf.Window window && window.CheckAccess())
                {
                    Keep(window);
                }
            }

            Left.Clear();
        }

        internal static IntPtr HandleOf(Wpf.Window window) =>
            window == null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;

        // A script in the window shows its dialogs, as AutoCAD; a program that drives the app (Remote, MCP) cannot answer one.
        internal static IntPtr Require(IntPtr owner)
        {
            CadCommandSession session = HostApplicationServices.Here();

            if (CadCodeHost.MainWindow == IntPtr.Zero || session?.IsProgramFeeding == true)
            {
                throw new InvalidOperationException(
                    "A tool's dialog needs the window of OpenCAD2D and a user to answer it: there is neither here."
                );
            }

            if (owner == IntPtr.Zero)
            {
                // On a thread of its own the command's code cannot own a window of the app, which waits for it.
                CadCodeRun run = CadCodeRun.Current;
                owner = run != null && !run.IsInLoop ? IntPtr.Zero : CadCodeHost.MainWindow;
            }

            // A window of another thread is no owner: the dialog would not open before that thread had time for it, and a thread
            // that waits for this one never has (the app's window, from a thread the tool started).
            uint thread = owner == IntPtr.Zero ? 0 : GetWindowThreadProcessId(owner, IntPtr.Zero);
            return thread != 0 && thread != GetCurrentThreadId() ? IntPtr.Zero : owner;
        }

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        // A handler of a form that throws would open Windows Forms' own box, which offers to quit the app.
        internal static void Guard()
        {
            if (!_guarded)
            {
                _guarded = true;
                Forms.Application.ThreadException += (s, e) =>
                    HostApplicationServices.Here()?.WriteCode("\n; error: " + e.Exception.Message + "\n");
            }
        }

        internal static Forms.DialogResult Modal(IntPtr owner, Forms.Form form, bool persist)
        {
            if (form == null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            owner = Require(owner);
            Guard();

            if (persist)
            {
                Place(form);
            }

            Core.Application.Modal(true);

            // A form tells WPF nothing: without this a program could run a command in the form's message loop.
            ComponentDispatcher.PushModal();

            try
            {
                Forms.DialogResult result = ShowForm(form, owner == IntPtr.Zero ? null : new Owner(owner));

                // One that failed to open has no place to keep.
                if (persist)
                {
                    Keep(form);
                }

                return result;
            }
            finally
            {
                ComponentDispatcher.PopModal();
                Core.Application.Modal(false);
            }
        }

        internal static void Modeless(IntPtr owner, Forms.Form form, bool persist)
        {
            if (form == null)
            {
                throw new ArgumentNullException(nameof(form));
            }

            owner = Require(owner);
            Guard();

            if (persist)
            {
                Place(form);
                form.FormClosing += (s, e) =>
                {
                    Keep(form);
                    Forget(form);
                };
            }

            ShowModelessForm(form, owner == IntPtr.Zero ? null : new Owner(owner));

            if (persist)
            {
                Leave(form);
            }
        }

        internal static bool? Modal(IntPtr owner, Wpf.Window window, bool persist)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            owner = Require(owner);

            if (persist)
            {
                Place(window);
                window.Closing += (s, e) => Keep(window);
            }

            Own(owner, window);
            Core.Application.Modal(true);

            try
            {
                return ShowWindow(window);
            }
            finally
            {
                Core.Application.Modal(false);
            }
        }

        internal static void Modeless(IntPtr owner, Wpf.Window window, bool persist)
        {
            if (window == null)
            {
                throw new ArgumentNullException(nameof(window));
            }

            owner = Require(owner);

            if (persist)
            {
                Place(window);
                window.Closing += (s, e) =>
                {
                    Keep(window);
                    Forget(window);
                };
            }

            Own(owner, window);
            ShowModelessWindow(window);

            if (persist)
            {
                Leave(window);
            }
        }

        private static void Own(IntPtr owner, Wpf.Window window)
        {
            if (owner != IntPtr.Zero)
            {
                new WindowInteropHelper(window).Owner = owner;
            }
        }

        // ---- Where a dialog was closed last, by the class of the form, in the app's own folder.

        private static string KeyOf(object dialog) => dialog.GetType().FullName;

        private static double[] Kept(object dialog)
        {
            string text = ToolSettings.Read(new[] { "Dialogs" }, KeyOf(dialog)) as string;
            string[] parts = text?.Split(',');

            if (parts == null || parts.Length != 4)
            {
                return null;
            }

            var numbers = new double[4];

            for (int i = 0; i < 4; i++)
            {
                if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]))
                {
                    return null;
                }
            }

            return numbers[2] > 0 && numbers[3] > 0 ? numbers : null;
        }

        private static void Keep(object dialog, double x, double y, double width, double height)
        {
            try
            {
                ToolSettings.Write(
                    new[] { "Dialogs" },
                    KeyOf(dialog),
                    string.Join(
                        ",",
                        new[] { x, y, width, height }.Select(n => n.ToString("0.##", CultureInfo.InvariantCulture))
                    )
                );
            }
            catch (Runtime.Exception refused)
            {
                // A place that cannot be kept is no reason to fail a dialog.
                GeometryHelperLog.Warn("OpenCAD2D.Mgd: the place of a dialog was not kept.", refused);
            }
        }

        private static void Place(Forms.Form form)
        {
            double[] kept = Kept(form);

            if (kept == null)
            {
                return;
            }

            var bounds = new Rectangle((int)kept[0], (int)kept[1], (int)kept[2], (int)kept[3]);

            // A place on a screen that is gone would leave the dialog out of reach.
            if (!Forms.Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(bounds)))
            {
                return;
            }

            form.StartPosition = Forms.FormStartPosition.Manual;
            form.Location = bounds.Location;

            if (
                form.FormBorderStyle == Forms.FormBorderStyle.Sizable
                || form.FormBorderStyle == Forms.FormBorderStyle.SizableToolWindow
            )
            {
                form.Size = bounds.Size;
            }
        }

        private static void Keep(Forms.Form form)
        {
            Rectangle bounds = form.WindowState == Forms.FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
            Keep(form, bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }

        private static void Place(Wpf.Window window)
        {
            double[] kept = Kept(window);

            if (kept == null)
            {
                return;
            }

            var screens = new Wpf.Rect(
                Wpf.SystemParameters.VirtualScreenLeft,
                Wpf.SystemParameters.VirtualScreenTop,
                Wpf.SystemParameters.VirtualScreenWidth,
                Wpf.SystemParameters.VirtualScreenHeight
            );

            if (!screens.IntersectsWith(new Wpf.Rect(kept[0], kept[1], kept[2], kept[3])))
            {
                return;
            }

            window.WindowStartupLocation = Wpf.WindowStartupLocation.Manual;
            window.Left = kept[0];
            window.Top = kept[1];

            if (window.ResizeMode == Wpf.ResizeMode.CanResize || window.ResizeMode == Wpf.ResizeMode.CanResizeWithGrip)
            {
                window.SizeToContent = Wpf.SizeToContent.Manual;
                window.Width = kept[2];
                window.Height = kept[3];
            }
        }

        private static void Keep(Wpf.Window window)
        {
            Wpf.Rect bounds = window.RestoreBounds;

            if (!bounds.IsEmpty)
            {
                Keep(window, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
        }
    }
}
