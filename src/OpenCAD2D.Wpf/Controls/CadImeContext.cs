using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace OpenCAD2D.Wpf
{
    /// <summary>What an input method's messages are read from and answered on; a test gives its own.</summary>
    internal interface ICadImeContext
    {
        /// <summary>A string of the composition: GCS_COMPSTR or GCS_RESULTSTR.</summary>
        string Text(int which);

        /// <summary>The attribute of each letter being composed (GCS_COMPATTR).</summary>
        byte[] Attributes();

        /// <summary>Where the caret stands among them (GCS_CURSORPOS).</summary>
        int Caret();

        /// <summary>Puts the candidate list below a point, clear of the line's rectangle; in the window's pixels.</summary>
        void Place(Point below, Rect line);

        /// <summary>Drops what is being composed.</summary>
        void Cancel();
    }

    /// <summary>The input method of a window, through IMM32, as AvalonEdit's editor (MIT) places its composition window.</summary>
    internal sealed class CadImeContext : ICadImeContext, IDisposable
    {
        internal const int SetContext = 0x0281;
        internal const int StartComposition = 0x010D;
        internal const int EndComposition = 0x010E;
        internal const int Composition = 0x010F;
        internal const int CompositionString = 0x0008;
        internal const int CompositionAttributes = 0x0010;
        internal const int CursorPosition = 0x0080;
        internal const int ResultString = 0x0800;

        /// <summary>ISC_SHOWUICOMPOSITIONWINDOW: cleared, the letters composed are drawn by the editor alone.</summary>
        internal const long ShowCompositionWindow = 0x80000000L;

        private const int NotifyComposition = 0x0015;
        private const int CancelNotification = 0x0004;
        private const int AtPoint = 0x0002;
        private const int Excluding = 0x0080;

        private readonly IntPtr _window;
        private readonly IntPtr _context;

        internal CadImeContext(IntPtr window)
        {
            _window = window;
            _context = ImmGetContext(window);
        }

        public string Text(int which)
        {
            int bytes = ImmGetCompositionString(_context, which, null, 0);

            if (bytes <= 0)
            {
                return string.Empty;
            }

            var buffer = new byte[bytes];
            ImmGetCompositionString(_context, which, buffer, bytes);
            return Encoding.Unicode.GetString(buffer);
        }

        public byte[] Attributes()
        {
            int bytes = ImmGetCompositionString(_context, CompositionAttributes, null, 0);
            var buffer = new byte[Math.Max(0, bytes)];

            if (bytes > 0)
            {
                ImmGetCompositionString(_context, CompositionAttributes, buffer, bytes);
            }

            return buffer;
        }

        public int Caret() => ImmGetCompositionString(_context, CursorPosition, null, 0) & 0xFFFF;

        public void Place(Point below, Rect line)
        {
            var at = new NativePoint { X = (int)Math.Round(below.X), Y = (int)Math.Round(below.Y) };
            var area = new NativeRect
            {
                Left = (int)Math.Floor(line.Left),
                Top = (int)Math.Floor(line.Top),
                Right = (int)Math.Ceiling(line.Right),
                Bottom = (int)Math.Ceiling(line.Bottom),
            };
            var composition = new CompositionForm { Style = AtPoint, CurrentPos = at };
            ImmSetCompositionWindow(_context, ref composition);
            var candidate = new CandidateForm
            {
                Style = Excluding,
                CurrentPos = at,
                Area = area,
            };
            ImmSetCandidateWindow(_context, ref candidate);
        }

        public void Cancel() => ImmNotifyIME(_context, NotifyComposition, CancelNotification, 0);

        public void Dispose()
        {
            if (_context != IntPtr.Zero)
            {
                ImmReleaseContext(_window, _context);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CompositionForm
        {
            public int Style;
            public NativePoint CurrentPos;
            public NativeRect Area;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CandidateForm
        {
            public int Index;
            public int Style;
            public NativePoint CurrentPos;
            public NativeRect Area;
        }

        [DllImport("imm32.dll")]
        private static extern IntPtr ImmGetContext(IntPtr window);

        [DllImport("imm32.dll")]
        private static extern bool ImmReleaseContext(IntPtr window, IntPtr context);

        [DllImport("imm32.dll", CharSet = CharSet.Unicode, EntryPoint = "ImmGetCompositionStringW")]
        private static extern int ImmGetCompositionString(IntPtr context, int which, byte[] buffer, int length);

        [DllImport("imm32.dll")]
        private static extern bool ImmSetCompositionWindow(IntPtr context, ref CompositionForm form);

        [DllImport("imm32.dll")]
        private static extern bool ImmSetCandidateWindow(IntPtr context, ref CandidateForm form);

        [DllImport("imm32.dll")]
        private static extern bool ImmNotifyIME(IntPtr context, int action, int index, int value);

        [DllImport("user32.dll")]
        internal static extern IntPtr DefWindowProc(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
