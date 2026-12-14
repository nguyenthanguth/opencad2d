using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Tells whether the user pressed Esc while the window's thread was busy and cannot take the key as a message: what an
    /// evaluation of AutoLISP waits on (<c>(while T 1)</c>). It reads the keyboard itself, so it needs no message loop, and it
    /// counts a press only while one of this program's windows is the active one, so that an Esc typed in another program does
    /// not cancel a routine. The window Windows puts over a program that has not answered for 5 seconds ("(Not Responding)", a
    /// window of class <c>Ghost</c> owned by the desktop manager) counts as the program's own while the program's window hangs.
    /// The Esc it saw is still in the window's queue, and is told from the ones that come later by <see cref="IsQueuedPress"/>.
    /// </summary>
    internal sealed class CadEscapePoll
    {
        private const int VirtualEscape = 0x1B;
        private const string GhostClass = "Ghost";
        private static readonly int OwnProcessId = Process.GetCurrentProcess().Id;

        private readonly Func<bool> _isDown;
        private readonly Func<int> _tick;
        private bool _wasDown;
        private bool _sawDown;
        private bool _hasMark;
        private int _mark;

        /// <summary>Starts a poll that reads the real keyboard and the window in front.</summary>
        internal CadEscapePoll()
            : this(KeyboardEscapeIsDown, () => Environment.TickCount) { }

        /// <summary>Starts a poll that reads Esc through <paramref name="isDown"/> and the time through <paramref name="tick"/>, which is how a test drives it.</summary>
        /// <param name="isDown">True while Esc is held down and one of this program's windows is in front.</param>
        /// <param name="tick">The milliseconds since Windows started, the clock of the time stamps of key messages.</param>
        internal CadEscapePoll(Func<bool> isDown, Func<int> tick)
        {
            _isDown = isDown ?? throw new ArgumentNullException(nameof(isDown));
            _tick = tick ?? throw new ArgumentNullException(nameof(tick));
        }

        /// <summary>
        /// Asks whether Esc went down since the last time this was asked. A key that was already down then and is still down is
        /// not a new press, so that the Esc which ended the last question of a routine does not cancel what follows it.
        /// </summary>
        /// <returns>True when Esc was up and is down now.</returns>
        internal bool Pressed()
        {
            bool down = _isDown();
            bool pressed = down && !_wasDown;
            _wasDown = down;
            _sawDown |= down;
            return pressed;
        }

        /// <summary>
        /// Says that the evaluation stopped being waited for (it ended, or it asks the user). Where Esc was down meanwhile, its
        /// key messages are in the window's queue and the window takes them next; the time is kept so that
        /// <see cref="IsQueuedPress"/> knows them.
        /// </summary>
        internal void Ended()
        {
            if (_sawDown)
            {
                _sawDown = false;
                _hasMark = true;
                _mark = _tick();
            }
        }

        /// <summary>
        /// Tells whether an Esc key message was posted before the last evaluation that saw Esc was left: the press (and the key
        /// repeats) the routine was stopped with, which must not stop the next question or clear the selection as well.
        /// </summary>
        /// <param name="timestamp">The time stamp of the key message, in the milliseconds since Windows started.</param>
        /// <returns>True when the message is one of those.</returns>
        /// <remarks>
        /// The queue keeps the time order, so the first Esc stamped after the mark ends it: an old mark would otherwise, once the
        /// clock had moved on by half its range (24.8 days), take every later Esc for a queued one.
        /// </remarks>
        internal bool IsQueuedPress(int timestamp)
        {
            if (!_hasMark)
            {
                return false;
            }

            if (unchecked(timestamp - _mark) <= 0)
            {
                return true;
            }

            _hasMark = false;
            return false;
        }

        /// <summary>
        /// Tells whether the window in front is this program's: of its process, or the ghost Windows shows over its window while
        /// it does not answer.
        /// </summary>
        /// <param name="processId">The process of the window in front.</param>
        /// <param name="windowClass">The class of the window in front.</param>
        /// <param name="ownProcessId">The process of this program.</param>
        /// <param name="ownWindowHangs">Asked when the window in front is a ghost: whether one of this program's windows does not answer.</param>
        /// <returns>True when it is.</returns>
        internal static bool IsOwnForeground(
            int processId,
            string windowClass,
            int ownProcessId,
            Func<bool> ownWindowHangs
        ) =>
            processId == ownProcessId
            || (string.Equals(windowClass, GhostClass, StringComparison.Ordinal) && ownWindowHangs());

        private static bool KeyboardEscapeIsDown()
        {
            // The high bit of the state: down right now. The low bit ("pressed since last asked") is shared with every program
            // that asks, so it is not used.
            if ((GetAsyncKeyState(VirtualEscape) & 0x8000) == 0)
            {
                return false;
            }

            IntPtr front = GetForegroundWindow();
            GetWindowThreadProcessId(front, out int processId);
            var name = new StringBuilder(32);
            GetClassName(front, name, name.Capacity);
            return IsOwnForeground(processId, name.ToString(), OwnProcessId, OwnWindowHangs);
        }

        // The poll runs on the window's thread, so the top-level windows of the thread are the program's own.
        private static bool OwnWindowHangs()
        {
            bool hangs = false;
            EnumThreadWindows(
                GetCurrentThreadId(),
                (window, _) =>
                {
                    hangs |= IsHungAppWindow(window);
                    return !hangs;
                },
                IntPtr.Zero
            );
            return hangs;
        }

        private delegate bool WindowProc(IntPtr window, IntPtr data);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern int GetWindowThreadProcessId(IntPtr window, out int processId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumThreadWindows(int thread, WindowProc callback, IntPtr data);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsHungAppWindow(IntPtr window);

        [DllImport("kernel32.dll")]
        private static extern int GetCurrentThreadId();
    }
}
