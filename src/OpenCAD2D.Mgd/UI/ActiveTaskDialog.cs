using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace OpenCAD2D.UI
{
    /// <summary>An open task dialog, as its callback changes it. Once it has closed the members do nothing.</summary>
    public class ActiveTaskDialog : System.Windows.Interop.IWin32Window
    {
        private const int User = 0x400;
        private const int ClickButtonMessage = User + 102;
        private const int SetMarquee = User + 103;
        private const int SetState = User + 104;
        private const int SetRange = User + 105;
        private const int SetPosition = User + 106;
        private const int RunMarquee = User + 107;
        private const int SetElement = User + 108;
        private const int ClickRadio = User + 110;
        private const int EnableOne = User + 111;
        private const int EnableRadio = User + 112;
        private const int ClickCheck = User + 113;
        private const int UpdateElement = User + 114;
        private const int Elevation = User + 115;
        private const int UpdateIcon = User + 116;

        private const int Content = 0;
        private const int Expanded = 1;
        private const int Footer = 2;
        private const int Instruction = 3;

        internal ActiveTaskDialog() { }

        // What sends a message to the dialog; a test puts its own.
        internal static Func<IntPtr, int, IntPtr, IntPtr, IntPtr> Send { get; set; } = SendMessage;

        /// <summary>Gets the dialog's window.</summary>
        public IntPtr Handle { get; internal set; }

        /// <summary>Presses a button.</summary>
        /// <param name="buttonId">Its number.</param>
        /// <returns>Whether there is a dialog to press it in.</returns>
        public bool ClickButton(int buttonId) => Tell(ClickButtonMessage, buttonId, 0);

        /// <summary>Ticks a radio button.</summary>
        /// <param name="buttonId">Its number.</param>
        public void ClickRadioButton(int buttonId) => Tell(ClickRadio, buttonId, 0);

        /// <summary>Ticks or clears the check box.</summary>
        /// <param name="checkedState">Whether it is ticked.</param>
        /// <param name="setKeyboardFocusToCheckBox">Whether the keyboard goes to it.</param>
        public void ClickVerification(bool checkedState, bool setKeyboardFocusToCheckBox) =>
            Tell(ClickCheck, checkedState ? 1 : 0, setKeyboardFocusToCheckBox ? 1 : 0);

        /// <summary>Greys a button or lets it be pressed.</summary>
        /// <param name="buttonId">Its number.</param>
        /// <param name="enable">Whether it can be pressed.</param>
        public void EnableButton(int buttonId, bool enable) => Tell(EnableOne, buttonId, enable ? 1 : 0);

        /// <summary>Greys a radio button or lets it be ticked.</summary>
        /// <param name="buttonId">Its number.</param>
        /// <param name="enable">Whether it can be ticked.</param>
        public void EnableRadioButton(int buttonId, bool enable) => Tell(EnableRadio, buttonId, enable ? 1 : 0);

        /// <summary>Puts the shield of the administrator on a button.</summary>
        /// <param name="buttonId">Its number.</param>
        /// <param name="elevationRequired">Whether it shows it.</param>
        public void SetButtonElevationRequiredState(int buttonId, bool elevationRequired) =>
            Tell(Elevation, buttonId, elevationRequired ? 1 : 0);

        /// <summary>Sets the words under the heading, the dialog sized to them.</summary>
        /// <param name="content">The words.</param>
        /// <returns>Whether there is a dialog.</returns>
        public bool SetContentText(string content) => Text(SetElement, Content, content);

        /// <summary>Sets the hidden words, the dialog sized to them.</summary>
        /// <param name="text">The words.</param>
        /// <returns>Whether there is a dialog.</returns>
        public bool SetExpandedText(string text) => Text(SetElement, Expanded, text);

        /// <summary>Sets the words at the foot, the dialog sized to them.</summary>
        /// <param name="footer">The words.</param>
        /// <returns>Whether there is a dialog.</returns>
        public bool SetFooterText(string footer) => Text(SetElement, Footer, footer);

        /// <summary>Sets the heading, the dialog sized to it.</summary>
        /// <param name="mainInstruction">The words.</param>
        /// <returns>Whether there is a dialog.</returns>
        public bool SetMainInstruction(string mainInstruction) => Text(SetElement, Instruction, mainInstruction);

        /// <summary>Changes the words under the heading, the size kept.</summary>
        /// <param name="content">The words.</param>
        public void UpdateContentText(string content) => Text(UpdateElement, Content, content);

        /// <summary>Changes the hidden words, the size kept.</summary>
        /// <param name="text">The words.</param>
        public void UpdateExpandedText(string text) => Text(UpdateElement, Expanded, text);

        /// <summary>Changes the words at the foot, the size kept.</summary>
        /// <param name="footer">The words.</param>
        public void UpdateFooterText(string footer) => Text(UpdateElement, Footer, footer);

        /// <summary>Changes the heading, the size kept.</summary>
        /// <param name="mainInstruction">The words.</param>
        public void UpdateMainInstruction(string mainInstruction) => Text(UpdateElement, Instruction, mainInstruction);

        /// <summary>Changes the sign beside the heading, of a dialog that started with a standard one.</summary>
        /// <param name="icon">The sign.</param>
        public void UpdateMainIcon(TaskDialogIcon icon) => Sign(0, (IntPtr)(int)icon);

        /// <summary>Changes the picture beside the heading, of a dialog that started with a picture.</summary>
        /// <param name="icon">The picture.</param>
        public void UpdateMainIcon(Icon icon) => Sign(0, icon?.Handle ?? IntPtr.Zero);

        /// <summary>Changes the sign at the foot, of a dialog that started with a standard one.</summary>
        /// <param name="icon">The sign.</param>
        public void UpdateFooterIcon(TaskDialogIcon icon) => Sign(1, (IntPtr)(int)icon);

        /// <summary>Changes the picture at the foot, of a dialog that started with a picture.</summary>
        /// <param name="icon">The picture.</param>
        public void UpdateFooterIcon(Icon icon) => Sign(1, icon?.Handle ?? IntPtr.Zero);

        /// <summary>Turns the progress bar into one that runs to and fro, or back.</summary>
        /// <param name="marquee">Whether it runs to and fro.</param>
        /// <returns>Whether there is a dialog.</returns>
        public bool SetMarqueeProgressBar(bool marquee) => Tell(SetMarquee, marquee ? 1 : 0, 0);

        /// <summary>Starts or stops the running to and fro.</summary>
        /// <param name="startMarquee">Whether it runs.</param>
        /// <param name="speed">The milliseconds between its steps; 0 for Windows' own.</param>
        public void SetProgressBarMarquee(bool startMarquee, uint speed) =>
            Tell(RunMarquee, startMarquee ? 1 : 0, unchecked((int)speed));

        /// <summary>Sets how far the progress bar has come.</summary>
        /// <param name="newPosition">The place in its range.</param>
        /// <returns>The place before.</returns>
        public int SetProgressBarPosition(int newPosition) =>
            Handle == IntPtr.Zero ? 0 : (int)Send(Handle, SetPosition, (IntPtr)newPosition, IntPtr.Zero);

        /// <summary>Sets the progress bar's ends, 0 and 100 at the start.</summary>
        /// <param name="minRange">The least.</param>
        /// <param name="maxRange">The greatest.</param>
        /// <returns>Whether there is a dialog.</returns>
        public bool SetProgressBarRange(short minRange, short maxRange) =>
            Tell(SetRange, 0, unchecked((ushort)minRange | ((ushort)maxRange << 16)));

        /// <summary>Sets the progress bar's colour: normal, error (red) or paused (yellow).</summary>
        /// <param name="newState">The state.</param>
        /// <returns>Whether there is a dialog.</returns>
        public bool SetProgressBarState(ProgressBarState newState) => Tell(SetState, (int)newState, 0);

        private bool Tell(int message, int w, int l)
        {
            if (Handle == IntPtr.Zero)
            {
                return false;
            }

            Send(Handle, message, (IntPtr)w, (IntPtr)l);
            return true;
        }

        private bool Text(int message, int element, string text)
        {
            if (Handle == IntPtr.Zero)
            {
                return false;
            }

            IntPtr words = Marshal.StringToHGlobalUni(text ?? string.Empty);

            try
            {
                Send(Handle, message, (IntPtr)element, words);
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(words);
            }
        }

        private void Sign(int which, IntPtr icon)
        {
            if (Handle != IntPtr.Zero)
            {
                Send(Handle, UpdateIcon, (IntPtr)which, icon);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    }
}
