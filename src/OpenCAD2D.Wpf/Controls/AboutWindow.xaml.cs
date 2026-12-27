using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace OpenCAD2D.Wpf
{
    /// <summary>About OpenCAD2D, which ABOUT shows. Its words are <see cref="AboutViewModel"/>'s.</summary>
    public partial class AboutWindow : Window
    {
        private readonly DispatcherTimer _copied = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        /// <summary>Makes the window over its view model.</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when the model is null.</exception>
        public AboutWindow(AboutViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            _copied.Tick += (sender, e) =>
            {
                _copied.Stop();
                Model.ForgetCopied();
            };
            Closed += (sender, e) => _copied.Stop();
            Loaded += (sender, e) => Notices.Focus();
        }

        /// <summary>Gets the view model.</summary>
        public AboutViewModel Model { get; }

        /// <summary>Gets the window's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Shows the dialog over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The view model.</param>
        public static void ShowAbout(Window owner, AboutViewModel model) =>
            new AboutWindow(model) { Owner = owner }.ShowDialog();

        private void OnCopy(object sender, RoutedEventArgs e)
        {
            Model.Copy();

            if (Model.IsCopied)
            {
                _copied.Stop();
                _copied.Start();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e) => Close();

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
