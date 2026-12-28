using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The window's message loop as a command of plain code waits in it (<see cref="ICadCodeLoop"/>): a frame of the
    /// dispatcher run inside the call. A modal dialog of the tool's own that is up when it asks steps aside until the answer
    /// is given, as AutoCAD hides it: its window is hidden without ending it, and the main window takes input again.
    /// </summary>
    internal sealed class CadDispatcherLoop : ICadCodeLoop
    {
        private readonly Dispatcher _dispatcher;
        private readonly Func<IntPtr> _main;
        private readonly Func<IEnumerable<IntPtr>> _windows;
        private readonly IWindowCalls _calls;

        /// <summary>Makes the loop of the thread it is made on.</summary>
        /// <param name="main">The app's main window.</param>
        internal CadDispatcherLoop(Window main)
            : this(() => new WindowInteropHelper(main).Handle, ThreadWindows, new WindowCalls()) { }

        /// <summary>Makes a loop whose windows are given, which a test does with none shown.</summary>
        internal CadDispatcherLoop(Func<IntPtr> main, Func<IEnumerable<IntPtr>> windows, IWindowCalls calls)
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            _main = main;
            _windows = windows;
            _calls = calls;
        }

        /// <summary>
        /// The top windows of this thread, a Windows Forms dialog of a tool among them, which WPF's list of windows lacks.
        /// </summary>
        internal static IEnumerable<IntPtr> ThreadWindows()
        {
            var windows = new List<IntPtr>();
            EnumThreadWindows(
                GetCurrentThreadId(),
                (window, _) =>
                {
                    windows.Add(window);
                    return true;
                },
                IntPtr.Zero
            );
            return windows;
        }

        private delegate bool WindowFound(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumThreadWindows(uint thread, WindowFound found, IntPtr parameter);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        /// <summary>The three calls of Windows that set a modal dialog aside.</summary>
        internal interface IWindowCalls
        {
            bool IsEnabled(IntPtr window);

            bool IsVisible(IntPtr window);

            void Enable(IntPtr window, bool enabled);

            void Show(IntPtr window, bool shown);
        }

        /// <inheritdoc/>
        public bool CanRun => _dispatcher.CheckAccess() && !_dispatcher.HasShutdownStarted;

        /// <inheritdoc/>
        public void Post(Action action) => _dispatcher.BeginInvoke(DispatcherPriority.Normal, action);

        /// <inheritdoc/>
        public ICadCodeWait BeginWait() => new Wait(this);

        // Hides the tool's modal dialogs, where the main window takes no input for them, and gives it its input; the value
        // returned puts them back.
        private Action SetAside()
        {
            IntPtr main = _main();

            if (main == IntPtr.Zero || _calls.IsEnabled(main))
            {
                return null;
            }

            List<IntPtr> aside = _windows()
                .Where(w => w != IntPtr.Zero && w != main && _calls.IsVisible(w) && _calls.IsEnabled(w))
                .ToList();

            if (aside.Count == 0)
            {
                return null;
            }

            _calls.Enable(main, true);
            aside.ForEach(w => _calls.Show(w, false));
            return () =>
            {
                _calls.Enable(main, false);
                aside.ForEach(w => _calls.Show(w, true));
            };
        }

        private sealed class Wait : ICadCodeWait
        {
            private readonly CadDispatcherLoop _loop;
            private readonly DispatcherFrame _frame = new DispatcherFrame();

            internal Wait(CadDispatcherLoop loop) => _loop = loop;

            void ICadCodeWait.Wait()
            {
                if (!_frame.Continue || _loop._dispatcher.HasShutdownStarted)
                {
                    return;
                }

                Action putBack = _loop.SetAside();

                try
                {
                    Dispatcher.PushFrame(_frame);
                }
                finally
                {
                    putBack?.Invoke();
                }
            }

            public void End() => _frame.Continue = false;
        }

        private sealed class WindowCalls : IWindowCalls
        {
            public bool IsEnabled(IntPtr window) => IsWindowEnabled(window);

            public bool IsVisible(IntPtr window) => IsWindowVisible(window);

            public void Enable(IntPtr window, bool enabled) => EnableWindow(window, enabled);

            // SW_HIDE and SW_SHOW: a dialog hidden so stays modal, where Window.Hide would end it.
            public void Show(IntPtr window, bool shown) => ShowWindow(window, shown ? 5 : 0);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool IsWindowEnabled(IntPtr window);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool IsWindowVisible(IntPtr window);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool EnableWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool enable);

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool ShowWindow(IntPtr window, int command);
        }
    }
}
