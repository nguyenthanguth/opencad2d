using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using OpenCAD2D.ApplicationServices;
using Forms = System.Windows.Forms;

namespace OpenCAD2D.UI
{
    /// <summary>A button of a task dialog: its number, which <see cref="TaskDialog.Show()"/> gives, and its words.</summary>
    public struct TaskDialogButton
    {
        /// <summary>Makes a button.</summary>
        /// <param name="id">Its number.</param>
        /// <param name="text">Its words; of a command link, what follows a line break is the smaller line.</param>
        public TaskDialogButton(int id, string text)
        {
            ButtonId = id;
            ButtonText = text;
        }

        /// <summary>Gets or sets the number.</summary>
        public int ButtonId { get; set; }

        /// <summary>Gets or sets the words.</summary>
        public string ButtonText { get; set; }

        /// <summary>Gets whether two buttons have the same number and words.</summary>
        /// <param name="button1">One.</param>
        /// <param name="button2">The other.</param>
        /// <returns>True when they have.</returns>
        public static bool operator ==(TaskDialogButton button1, TaskDialogButton button2) =>
            button1.ButtonId == button2.ButtonId && button1.ButtonText == button2.ButtonText;

        /// <summary>Gets whether two buttons differ.</summary>
        /// <param name="button1">One.</param>
        /// <param name="button2">The other.</param>
        /// <returns>True when they do.</returns>
        public static bool operator !=(TaskDialogButton button1, TaskDialogButton button2) => !(button1 == button2);

        /// <inheritdoc/>
        public override bool Equals(object obj) => obj is TaskDialogButton button && this == button;

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(ButtonId, ButtonText);
    }

    /// <summary>The buttons of a task dialog, in order.</summary>
    public class TaskDialogButtonCollection : Collection<TaskDialogButton>
    {
        /// <summary>Makes an empty list.</summary>
        public TaskDialogButtonCollection() { }

        /// <summary>Adds buttons at the end.</summary>
        /// <param name="buttons">The buttons.</param>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public void AddRange(ICollection<TaskDialogButton> buttons)
        {
            if (buttons == null)
            {
                throw new ArgumentNullException(nameof(buttons));
            }

            foreach (TaskDialogButton button in buttons)
            {
                Add(button);
            }
        }
    }

    /// <summary>What a task dialog tells its <see cref="TaskDialogCallback"/>.</summary>
    public class TaskDialogCallbackArgs
    {
        internal TaskDialogCallbackArgs() { }

        /// <summary>Gets what happened.</summary>
        public TaskDialogNotification Notification { get; internal set; }

        /// <summary>Gets the button or radio button clicked.</summary>
        public int ButtonId { get; internal set; }

        /// <summary>Gets the link clicked.</summary>
        public string Hyperlink { get; internal set; }

        /// <summary>Gets the milliseconds since the dialog opened or the count was set back.</summary>
        public uint TimerTickCount { get; internal set; }

        /// <summary>Gets whether the check box is ticked.</summary>
        public bool VerificationFlagChecked { get; internal set; }

        /// <summary>Gets whether the hidden words are shown.</summary>
        public bool Expanded { get; internal set; }
    }

    /// <summary>
    /// Told what happens in an open task dialog. For a button click true keeps the dialog open; for the timer true starts
    /// the count again.
    /// </summary>
    /// <param name="taskDialog">The open dialog.</param>
    /// <param name="args">What happened.</param>
    /// <param name="mpCallbackData">The dialog's <see cref="TaskDialog.CallbackData"/>.</param>
    /// <returns>As above.</returns>
    public delegate bool TaskDialogCallback(
        ActiveTaskDialog taskDialog,
        TaskDialogCallbackArgs args,
        object mpCallbackData
    );

    /// <summary>
    /// The task dialog of Windows, as AutoCAD's: a heading, words, buttons, radio buttons, a check box, hidden words, a
    /// footer and a progress bar. <c>var ask = new TaskDialog { MainInstruction = "Erase 3 blocks?", CommonButtons =
    /// TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No }; if (ask.Show() == (int)TaskDialogResult.Yes) ...</c>.
    /// </summary>
    public class TaskDialog
    {
        /// <summary>Makes a dialog with nothing in it.</summary>
        public TaskDialog() { }

        /// <summary>Gets or sets the icon of the title bar of dialogs that set none.</summary>
        public static Icon DefaultWindowIcon { get; set; }

        /// <summary>Gets or sets the title of dialogs that set none; "OpenCAD2D" where this is none too.</summary>
        public static string DefaultWindowTitle { get; set; }

        /// <summary>Gets or sets the title.</summary>
        public string WindowTitle { get; set; }

        /// <summary>Gets or sets the icon of the title bar, shown where the dialog can be minimized.</summary>
        public Icon WindowIcon { get; set; }

        /// <summary>Gets or sets the heading.</summary>
        public string MainInstruction { get; set; }

        /// <summary>Gets or sets the words under the heading.</summary>
        public string ContentText { get; set; }

        /// <summary>Gets or sets the sign beside the heading.</summary>
        public TaskDialogIcon MainIcon { get; set; }

        /// <summary>Gets or sets a picture for the sign beside the heading, over <see cref="MainIcon"/>.</summary>
        public Icon CustomMainIcon { get; set; }

        /// <summary>Gets or sets the words at the foot.</summary>
        public string FooterText { get; set; }

        /// <summary>Gets or sets the sign beside the foot.</summary>
        public TaskDialogIcon FooterIcon { get; set; }

        /// <summary>Gets or sets a picture for the sign beside the foot, over <see cref="FooterIcon"/>.</summary>
        public Icon CustomFooterIcon { get; set; }

        /// <summary>Gets or sets the standard buttons.</summary>
        public TaskDialogCommonButtons CommonButtons { get; set; }

        /// <summary>Gets the buttons of the dialog's own.</summary>
        public TaskDialogButtonCollection Buttons { get; private set; } = new TaskDialogButtonCollection();

        /// <summary>Gets the radio buttons.</summary>
        public TaskDialogButtonCollection RadioButtons { get; private set; } = new TaskDialogButtonCollection();

        /// <summary>Gets or sets the number of the button Enter presses; 0 for the first.</summary>
        public int DefaultButton { get; set; }

        /// <summary>Gets or sets the number of the radio button ticked at the start; 0 for the first.</summary>
        public int DefaultRadioButton { get; set; }

        /// <summary>Gets or sets whether no radio button is ticked at the start.</summary>
        public bool NoDefaultRadioButton { get; set; }

        /// <summary>Gets or sets whether the dialog's own buttons are large command links.</summary>
        public bool UseCommandLinks { get; set; }

        /// <summary>Gets or sets whether they are command links without the arrow.</summary>
        public bool UseCommandLinksNoIcon { get; set; }

        /// <summary>Gets or sets the words of the check box; none for no box.</summary>
        public string VerificationText { get; set; }

        /// <summary>Gets or sets whether the check box starts ticked; after <see cref="Show()"/>, whether it was left so.</summary>
        public bool VerificationFlagChecked { get; set; }

        /// <summary>Gets or sets the words hidden until asked for.</summary>
        public string ExpandedText { get; set; }

        /// <summary>Gets or sets the words of the button that hides them again.</summary>
        public string ExpandedControlText { get; set; }

        /// <summary>Gets or sets the words of the button that shows them.</summary>
        public string CollapsedControlText { get; set; }

        /// <summary>Gets or sets whether they are shown at the start.</summary>
        public bool ExpandedByDefault { get; set; }

        /// <summary>Gets or sets whether they open at the foot.</summary>
        public bool ExpandFooterArea { get; set; }

        /// <summary>Gets or sets whether Esc and the cross close the dialog, with no Cancel button.</summary>
        public bool AllowDialogCancellation { get; set; }

        /// <summary>Gets or sets whether the dialog can be minimized.</summary>
        public bool CanBeMinimized { get; set; }

        /// <summary>Gets or sets whether <c>&lt;a href="x"&gt;words&lt;/a&gt;</c> in the words are links the callback is told of.</summary>
        public bool EnableHyperlinks { get; set; }

        /// <summary>Gets or sets whether there is a progress bar.</summary>
        public bool ShowProgressBar { get; set; }

        /// <summary>Gets or sets whether the progress bar runs to and fro.</summary>
        public bool ShowMarqueeProgressBar { get; set; }

        /// <summary>Gets or sets whether the callback is told of time passing, five times a second.</summary>
        public bool CallbackTimer { get; set; }

        /// <summary>Gets or sets whether the dialog stands over its owner rather than in the middle of the screen.</summary>
        public bool PositionRelativeToWindow { get; set; }

        /// <summary>Gets or sets whether it is laid out right to left.</summary>
        public bool RightToLeftLayout { get; set; }

        /// <summary>Gets or sets further flags of Windows' <c>TASKDIALOG_FLAGS</c>.</summary>
        public int Flags { get; set; }

        /// <summary>Gets or sets the width in dialog units; 0 for Windows' own.</summary>
        public uint Width { get; set; }

        /// <summary>Gets false: the dialog is Windows' own.</summary>
        public bool UseWPF => false;

        /// <summary>Gets or sets who is told what happens in the dialog.</summary>
        public TaskDialogCallback Callback { get; set; }

        /// <summary>Gets or sets what <see cref="Callback"/> is given.</summary>
        public object CallbackData { get; set; }

        /// <summary>Sets everything back to how a new dialog has it; the two static defaults stay.</summary>
        public void Reset()
        {
            WindowTitle = MainInstruction = ContentText = FooterText = null;
            VerificationText = ExpandedText = ExpandedControlText = CollapsedControlText = null;
            WindowIcon = CustomMainIcon = CustomFooterIcon = null;
            MainIcon = FooterIcon = TaskDialogIcon.None;
            CommonButtons = TaskDialogCommonButtons.None;
            Buttons = new TaskDialogButtonCollection();
            RadioButtons = new TaskDialogButtonCollection();
            DefaultButton = DefaultRadioButton = Flags = 0;
            NoDefaultRadioButton = UseCommandLinks = UseCommandLinksNoIcon = VerificationFlagChecked = false;
            ExpandedByDefault = ExpandFooterArea = AllowDialogCancellation = CanBeMinimized = false;
            EnableHyperlinks = ShowProgressBar = ShowMarqueeProgressBar = CallbackTimer = false;
            PositionRelativeToWindow = RightToLeftLayout = false;
            Width = 0;
            Callback = null;
            CallbackData = null;
        }

        /// <summary>Shows the dialog over the app's window and waits until it is closed.</summary>
        /// <returns>The number of the button pressed; a standard one's as <see cref="TaskDialogResult"/>.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
        public int Show() => Show(IntPtr.Zero);

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="window">The window's handle; 0 for the app's.</param>
        /// <returns>The number of the button pressed.</returns>
        public int Show(IntPtr window) => Show(window, out _, out _);

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window; null for the app's.</param>
        /// <returns>The number of the button pressed.</returns>
        public int Show(Forms.IWin32Window owner) => Show(owner?.Handle ?? IntPtr.Zero);

        /// <summary>Shows the dialog over a window, and says what was left ticked.</summary>
        /// <param name="window">The window's handle; 0 for the app's.</param>
        /// <param name="verificationMarkChecked">Whether the check box is ticked.</param>
        /// <param name="radioButtonResult">The number of the radio button ticked; 0 for none.</param>
        /// <returns>The number of the button pressed.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
        /// <exception cref="System.Runtime.InteropServices.COMException">Thrown when Windows refuses the dialog.</exception>
        public int Show(IntPtr window, out bool verificationMarkChecked, out int radioButtonResult)
        {
            IntPtr owner = Dialogs.Require(window);
            ApplicationServices.Core.Application.Modal(true);

            try
            {
                int button = TaskDialogRun.Run(this, owner, out verificationMarkChecked, out radioButtonResult);
                VerificationFlagChecked = verificationMarkChecked;
                return button;
            }
            finally
            {
                ApplicationServices.Core.Application.Modal(false);
            }
        }
    }
}
