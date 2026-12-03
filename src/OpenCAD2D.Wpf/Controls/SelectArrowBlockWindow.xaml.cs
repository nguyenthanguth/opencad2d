using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's Select Custom Arrow Block, which "User Arrow..." at the end of an arrowhead list opens (in Leader Settings, the
    /// Dimension Style dialog and the Multileader Style dialog), as board SelectArrowBlock draws it: the drawing's blocks in an
    /// editable list, the block in use chosen; OK makes the block named the arrow and closes, or says the drawing has none of
    /// the name and stays open; Cancel, Esc and the close button leave the arrow as it was. Its logic is
    /// <see cref="UserArrowChooser"/>.
    /// </summary>
    public partial class SelectArrowBlockWindow : Window
    {
        /// <summary>Makes the dialog over the dialog it is opened from.</summary>
        /// <param name="chooser">The chooser of the dialog.</param>
        /// <exception cref="ArgumentNullException">Thrown when the chooser is null.</exception>
        public SelectArrowBlockWindow(UserArrowChooser chooser)
        {
            Chooser = chooser ?? throw new ArgumentNullException(nameof(chooser));
            InitializeComponent();
            DataContext = chooser;
            Loaded += (sender, e) =>
            {
                Typed.Focus();
                Typed.SelectAll();
            };
        }

        /// <summary>Makes the dialog over Leader Settings, as <see cref="SelectArrowBlockWindow(UserArrowChooser)"/> does over its chooser.</summary>
        /// <param name="model">The view model of Leader Settings.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public SelectArrowBlockWindow(LeaderSettingsViewModel model)
            : this((model ?? throw new ArgumentNullException(nameof(model))).ArrowChooser)
        {
            Model = model;
        }

        /// <summary>Gets the view model of Leader Settings where the dialog was made over it; null where it was made over another dialog's chooser.</summary>
        public LeaderSettingsViewModel Model { get; }

        /// <summary>Gets the chooser of the dialog it is opened from.</summary>
        public UserArrowChooser Chooser { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over Leader Settings, centred on it, until a block is kept or it is cancelled.</summary>
        /// <param name="owner">The Leader Settings window.</param>
        /// <param name="model">Its view model.</param>
        /// <returns>Whether a block was kept as the arrow.</returns>
        public static bool Show(Window owner, LeaderSettingsViewModel model) =>
            new SelectArrowBlockWindow(model) { Owner = owner }.ShowDialog() == true;

        /// <summary>Shows the dialog over the dialog that asked, centred on it, until a block is kept or it is cancelled.</summary>
        /// <param name="owner">The window that asked.</param>
        /// <param name="chooser">Its chooser.</param>
        /// <returns>Whether a block was kept as the arrow.</returns>
        public static bool Show(Window owner, UserArrowChooser chooser) =>
            new SelectArrowBlockWindow(chooser) { Owner = owner }.ShowDialog() == true;

        /// <summary>
        /// Has the dialog shown over a window whenever "User Arrow..." is picked in it: once the list has closed, the window
        /// dimmed and blocked under it, until it closes with the window.
        /// </summary>
        /// <param name="owner">The window with the arrowhead lists.</param>
        /// <param name="dimmed">The content of the window that is dimmed under the dialog.</param>
        /// <param name="chooser">The chooser of the window.</param>
        internal static void ShowWhenAsked(Window owner, FrameworkElement dimmed, UserArrowChooser chooser)
        {
            PropertyChangedEventHandler asked = (sender, e) =>
            {
                if (e.PropertyName != nameof(UserArrowChooser.IsChoosingUserArrow) || !chooser.IsChoosingUserArrow)
                {
                    return;
                }

                owner.Dispatcher.BeginInvoke(
                    DispatcherPriority.Input,
                    new Action(() =>
                    {
                        if (!chooser.IsChoosingUserArrow || !owner.IsVisible)
                        {
                            return;
                        }

                        using (DialogDim.Over(dimmed))
                        {
                            Show(owner, chooser);
                        }
                    })
                );
            };
            chooser.PropertyChanged += asked;
            owner.Closed += (sender, e) => chooser.PropertyChanged -= asked;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        /// <summary>A block of the list picked: its name in the box, the list closed.</summary>
        private void OnBlockPicked(object sender, MouseButtonEventArgs e)
        {
            if ((sender as ListBox)?.SelectedItem is string name)
            {
                Chooser.UserArrowBlock = name;
                Open.IsChecked = false;
                Typed.Focus();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            if (Chooser.KeepUserArrow())
            {
                DialogResult = true;
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e)
        {
            Chooser.DropUserArrow();
            DialogResult = false;
        }

        /// <inheritdoc/>
        protected override void OnClosed(EventArgs e)
        {
            // Closed any other way, as by Alt+F4, the arrow stays as it was.
            if (Chooser.IsChoosingUserArrow)
            {
                Chooser.DropUserArrow();
            }

            base.OnClosed(e);
        }
    }
}
