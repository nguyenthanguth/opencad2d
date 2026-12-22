using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>Transmittal Setups; its logic is <see cref="EtransmitSetupsViewModel"/>.</summary>
    public partial class EtransmitSetupsWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public EtransmitSetupsWindow(EtransmitSetupsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;

            if (model.AskName == null)
            {
                model.AskName = ask => StyleNameWindow.Ask(this, ask);
            }

            if (model.ConfirmDelete == null)
            {
                model.ConfirmDelete = name => CadQuestionWindow.AskEtransmitDelete(this, name);
            }

            if (model.ShowModify == null)
            {
                model.ShowModify = modify => EtransmitSetupWindow.Show(this, modify);
            }
        }

        /// <summary>Gets the view model.</summary>
        public EtransmitSetupsViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        /// <returns>True when it was closed by OK.</returns>
        public static bool Show(Window owner, EtransmitSetupsViewModel model) =>
            new EtransmitSetupsWindow(model) { Owner = owner }.ShowDialog() == true;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

        private void OnNew(object sender, RoutedEventArgs e) => Model.New();

        private void OnRename(object sender, RoutedEventArgs e) => Model.Rename();

        private void OnModify(object sender, RoutedEventArgs e) => Model.Modify();

        private void OnDelete(object sender, RoutedEventArgs e) => Model.Delete();
    }
}
