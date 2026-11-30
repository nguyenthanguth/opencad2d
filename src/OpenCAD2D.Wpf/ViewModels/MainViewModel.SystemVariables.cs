using System;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// SYSVDLG, the System Variables window: every system variable of the drawing shown with its value, what it holds and where
    /// it is kept, which can be searched and set. The command asks the window for it; the window is modeless, one at a time.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private Action<SystemVariablesViewModel> _showSystemVariables;

        /// <summary>
        /// Gets or sets how the window shows the System Variables window, over the view model it is given, which the window
        /// disposes when it closes. The window stays open beside the drawing, and showing it again brings the one open to the
        /// front. Null where no window does, when SYSVDLG says that it needs the app.
        /// </summary>
        internal Action<SystemVariablesViewModel> ShowSystemVariables
        {
            get => _showSystemVariables;
            set => Set(ref _showSystemVariables, value);
        }

        /// <summary>SYSVDLG: shows the System Variables window of the drawing shown, where the window can.</summary>
        /// <param name="e">The request of the command, handled where a window shows it.</param>
        private void OnSystemVariablesRequested(CadUiRequestEventArgs e)
        {
            if (ShowSystemVariables != null)
            {
                ShowSystemVariables(new SystemVariablesViewModel(this));
                e.Handled = true;
            }
        }
    }
}
