using System;
using System.Drawing;
using System.Windows.Interop;
using OpenCAD2D.DatabaseServices;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;

namespace OpenCAD2D.ApplicationServices
{
    namespace Core
    {
        public abstract partial class Application
        {
            /// <summary>Shows a message with an OK button; where there is no window its lines are written on the command line.</summary>
            /// <param name="message">The message.</param>
            /// <exception cref="InvalidOperationException">Thrown where no drawing is open.</exception>
            public static void ShowAlertDialog(string message)
            {
                Document document = DocumentManager.MdiActiveDocument
                    ?? throw new InvalidOperationException("No drawing is open.");
                document.OnOwner(() => document.Session.ShowAlert(message ?? string.Empty));
            }

            /// <summary>Shows a WPF window of a tool over the app's and waits until it is closed.</summary>
            /// <param name="formToShow">The window.</param>
            /// <returns>What it closed with.</returns>
            /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
            public static bool? ShowModalWindow(Wpf.Window formToShow) => Dialogs.Modal(IntPtr.Zero, formToShow, true);

            /// <summary>Shows a WPF window over another of the tool and waits until it is closed.</summary>
            /// <param name="owner">The window it belongs to.</param>
            /// <param name="formToShow">The window.</param>
            /// <returns>What it closed with.</returns>
            public static bool? ShowModalWindow(Wpf.Window owner, Wpf.Window formToShow) =>
                Dialogs.Modal(Dialogs.HandleOf(owner), formToShow, true);

            /// <summary>Shows a WPF window over another, its place kept or not.</summary>
            /// <param name="owner">The window it belongs to.</param>
            /// <param name="formToShow">The window.</param>
            /// <param name="persistSizeAndPosition">Whether it opens where it was closed last.</param>
            /// <returns>What it closed with.</returns>
            public static bool? ShowModalWindow(Wpf.Window owner, Wpf.Window formToShow, bool persistSizeAndPosition) =>
                Dialogs.Modal(Dialogs.HandleOf(owner), formToShow, persistSizeAndPosition);

            /// <summary>Shows a WPF window over a window of a handle and waits until it is closed.</summary>
            /// <param name="owner">The handle; 0 for the app's window.</param>
            /// <param name="formToShow">The window.</param>
            /// <returns>What it closed with.</returns>
            public static bool? ShowModalWindow(IntPtr owner, Wpf.Window formToShow) =>
                Dialogs.Modal(owner, formToShow, true);

            /// <summary>Shows a WPF window over a window of a handle, its place kept or not.</summary>
            /// <param name="owner">The handle; 0 for the app's window.</param>
            /// <param name="formToShow">The window.</param>
            /// <param name="persistSizeAndPosition">Whether it opens where it was closed last.</param>
            /// <returns>What it closed with.</returns>
            public static bool? ShowModalWindow(IntPtr owner, Wpf.Window formToShow, bool persistSizeAndPosition) =>
                Dialogs.Modal(owner, formToShow, persistSizeAndPosition);

            /// <summary>Shows a WPF window of a tool over the app's and returns at once.</summary>
            /// <param name="formToShow">The window.</param>
            public static void ShowModelessWindow(Wpf.Window formToShow) =>
                Dialogs.Modeless(IntPtr.Zero, formToShow, true);

            /// <summary>Shows a WPF window over another and returns at once.</summary>
            /// <param name="owner">The window it belongs to.</param>
            /// <param name="formToShow">The window.</param>
            public static void ShowModelessWindow(Wpf.Window owner, Wpf.Window formToShow) =>
                Dialogs.Modeless(Dialogs.HandleOf(owner), formToShow, true);

            /// <summary>Shows a WPF window over another, its place kept or not.</summary>
            /// <param name="owner">The window it belongs to.</param>
            /// <param name="formToShow">The window.</param>
            /// <param name="persistSizeAndPosition">Whether it opens where it was closed last.</param>
            public static void ShowModelessWindow(
                Wpf.Window owner,
                Wpf.Window formToShow,
                bool persistSizeAndPosition
            ) => Dialogs.Modeless(Dialogs.HandleOf(owner), formToShow, persistSizeAndPosition);

            /// <summary>Shows a WPF window over a window of a handle and returns at once.</summary>
            /// <param name="owner">The handle; 0 for the app's window.</param>
            /// <param name="formToShow">The window.</param>
            public static void ShowModelessWindow(IntPtr owner, Wpf.Window formToShow) =>
                Dialogs.Modeless(owner, formToShow, true);

            /// <summary>Shows a WPF window over a window of a handle, its place kept or not.</summary>
            /// <param name="owner">The handle; 0 for the app's window.</param>
            /// <param name="formToShow">The window.</param>
            /// <param name="persistSizeAndPosition">Whether it opens where it was closed last.</param>
            public static void ShowModelessWindow(IntPtr owner, Wpf.Window formToShow, bool persistSizeAndPosition) =>
                Dialogs.Modeless(owner, formToShow, persistSizeAndPosition);
        }
    }

    public abstract partial class Application
    {
        /// <summary>Shows a form of a tool over the app's window and waits until it is closed.</summary>
        /// <param name="formToShow">The form.</param>
        /// <returns>What it closed with.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
        public static Forms.DialogResult ShowModalDialog(Forms.Form formToShow) =>
            Dialogs.Modal(IntPtr.Zero, formToShow, true);

        /// <summary>Shows a form over another window and waits until it is closed.</summary>
        /// <param name="owner">The window it belongs to; null for the app's.</param>
        /// <param name="formToShow">The form.</param>
        /// <returns>What it closed with.</returns>
        public static Forms.DialogResult ShowModalDialog(Forms.IWin32Window owner, Forms.Form formToShow) =>
            Dialogs.Modal(owner?.Handle ?? IntPtr.Zero, formToShow, true);

        /// <summary>Shows a form over another window, its place kept or not.</summary>
        /// <param name="owner">The window it belongs to; null for the app's.</param>
        /// <param name="formToShow">The form.</param>
        /// <param name="persistSizeAndPosition">Whether it opens where it was closed last.</param>
        /// <returns>What it closed with.</returns>
        public static Forms.DialogResult ShowModalDialog(
            Forms.IWin32Window owner,
            Forms.Form formToShow,
            bool persistSizeAndPosition
        ) => Dialogs.Modal(owner?.Handle ?? IntPtr.Zero, formToShow, persistSizeAndPosition);

        /// <summary>Shows a form over a window of a handle and waits until it is closed.</summary>
        /// <param name="owner">The handle; 0 for the app's window.</param>
        /// <param name="formToShow">The form.</param>
        /// <returns>What it closed with.</returns>
        public static Forms.DialogResult ShowModalDialog(IntPtr owner, Forms.Form formToShow) =>
            Dialogs.Modal(owner, formToShow, true);

        /// <summary>Shows a form over a window of a handle, its place kept or not.</summary>
        /// <param name="owner">The handle; 0 for the app's window.</param>
        /// <param name="formToShow">The form.</param>
        /// <param name="persistSizeAndPosition">Whether it opens where it was closed last.</param>
        /// <returns>What it closed with.</returns>
        public static Forms.DialogResult ShowModalDialog(
            IntPtr owner,
            Forms.Form formToShow,
            bool persistSizeAndPosition
        ) => Dialogs.Modal(owner, formToShow, persistSizeAndPosition);

        /// <summary>Shows a form of a tool over the app's window and returns at once.</summary>
        /// <param name="formToShow">The form.</param>
        public static void ShowModelessDialog(Forms.Form formToShow) => Dialogs.Modeless(IntPtr.Zero, formToShow, true);

        /// <summary>Shows a form over another window and returns at once.</summary>
        /// <param name="owner">The window it belongs to; null for the app's.</param>
        /// <param name="formToShow">The form.</param>
        public static void ShowModelessDialog(Forms.IWin32Window owner, Forms.Form formToShow) =>
            Dialogs.Modeless(owner?.Handle ?? IntPtr.Zero, formToShow, true);

        /// <summary>Shows a form over another window, its place kept or not.</summary>
        /// <param name="owner">The window it belongs to; null for the app's.</param>
        /// <param name="formToShow">The form.</param>
        /// <param name="persistSizeAndPosition">Whether it opens where it was closed last.</param>
        public static void ShowModelessDialog(
            Forms.IWin32Window owner,
            Forms.Form formToShow,
            bool persistSizeAndPosition
        ) => Dialogs.Modeless(owner?.Handle ?? IntPtr.Zero, formToShow, persistSizeAndPosition);

        /// <summary>Shows a form over a window of a handle and returns at once.</summary>
        /// <param name="owner">The handle; 0 for the app's window.</param>
        /// <param name="formToShow">The form.</param>
        public static void ShowModelessDialog(IntPtr owner, Forms.Form formToShow) =>
            Dialogs.Modeless(owner, formToShow, true);

        /// <summary>Shows a form over a window of a handle, its place kept or not.</summary>
        /// <param name="owner">The handle; 0 for the app's window.</param>
        /// <param name="formToShow">The form.</param>
        /// <param name="persistSizeAndPosition">Whether it opens where it was closed last.</param>
        public static void ShowModelessDialog(IntPtr owner, Forms.Form formToShow, bool persistSizeAndPosition) =>
            Dialogs.Modeless(owner, formToShow, persistSizeAndPosition);

        /// <summary>Gives a point of WPF as one of Windows Forms, rounded.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The point.</returns>
        public static Point ToSystemDrawingPoint(Wpf.Point point) =>
            new Point((int)Math.Round(point.X), (int)Math.Round(point.Y));

        /// <summary>Gives a size of WPF as one of Windows Forms, rounded.</summary>
        /// <param name="point">The size.</param>
        /// <returns>The size.</returns>
        public static Size ToSystemDrawingSize(Wpf.Size point) =>
            new Size((int)Math.Round(point.Width), (int)Math.Round(point.Height));

        /// <summary>Gives a point of Windows Forms as one of WPF.</summary>
        /// <param name="point">The point.</param>
        /// <returns>The point.</returns>
        public static Wpf.Point ToSystemWindowsPoint(Point point) => new Wpf.Point(point.X, point.Y);

        /// <summary>Gives a size of Windows Forms as one of WPF.</summary>
        /// <param name="point">The size.</param>
        /// <returns>The size.</returns>
        public static Wpf.Size ToSystemWindowsSize(Size point) => new Wpf.Size(point.Width, point.Height);
    }
}
