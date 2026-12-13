using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Hidden Message Settings, as AutoCAD 2021's dialog of Options' System tab (Hidden Messages Settings): a search box, the messages
    /// of the app that can be hidden in a tree, each ticked while it is asked, the answer kept shown beside one that is hidden, and a
    /// preview of the message chosen. OK keeps what was chosen until Apply or OK of Options takes it; Cancel gives it back
    /// (<see cref="GlobalSettingsViewModel.EndSubDialog"/>).
    /// </summary>
    public partial class HiddenMessagesWindow : Window
    {
        private const string Guide =
            "https://nguyenthanguth.github.io/opencad2d/guides/presenter/app.html#hidden-message-settings";

        /// <summary>Makes the dialog over the view model of Options, which has begun it (<see cref="GlobalSettingsViewModel.BeginSubDialog"/>).</summary>
        /// <param name="model">The view model.</param>
        /// <exception cref="ArgumentNullException">Thrown when it is null, or when Hidden Message Settings was not begun.</exception>
        public HiddenMessagesWindow(GlobalSettingsViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            Messages = model.HiddenMessages
                ?? throw new ArgumentNullException(nameof(model), "Hidden Message Settings was not begun.");
            InitializeComponent();
            DataContext = Messages;
        }

        /// <summary>Gets the view model of Options.</summary>
        public GlobalSettingsViewModel Model { get; }

        /// <summary>Gets the logic of the dialog.</summary>
        public HiddenMessagesViewModel Messages { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnHelp(object sender, RoutedEventArgs e) => PlotHelp.Open(Guide);

        private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

        private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
