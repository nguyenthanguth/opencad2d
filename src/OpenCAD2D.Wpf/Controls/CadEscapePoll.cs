using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Tells whether the user pressed Esc while the window's thread was busy and cannot take the key as a message: what an
    /// evaluation of AutoLISP waits on (<c>(while T 1)</c>). It reads the keyboard itself, so it needs no message loop, and it
    /// counts a press only while one of this program's windows is the active one, so that an Esc typed in another program does
    /// not cancel a routine.
    /// </summary>
    internal sealed class CadEscapePoll
    {
        private const int VirtualEscape = 0x1B;
        private static readonly int OwnProcessId = Process.GetCurrentProcess().Id;

        private readonly Func<bool> _isDown;
        private bool _wasDown;

        /// <summary>Starts a poll that reads the real keyboard and the window in front.</summary>
        internal CadEscapePoll()
            : this(KeyboardEscapeIsDown) { }

        /// <summary>Starts a poll that reads Esc through <paramref name="isDown"/>, which is how a test drives it.</summary>
        /// <param name="isDown">True while Esc is held down and one of this program's windows is in front.</param>
        internal CadEscapePoll(Func<bool> isDown)
        {
            _isDown = isDown ?? throw new ArgumentNullException(nameof(isDown));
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
            return pressed;
        }

        private static bool KeyboardEscapeIsDown()
        {
            // The high bit of the state: down right now. The low bit ("pressed since last asked") is shared with every program
            // that asks, so it is not used.
            if ((GetAsyncKeyState(VirtualEscape) & 0x8000) == 0)
            {
                return false;
            }

            GetWindowThreadProcessId(GetForegroundWindow(), out int processId);
            return processId == OwnProcessId;
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern int GetWindowThreadProcessId(IntPtr window, out int processId);
    }
}
