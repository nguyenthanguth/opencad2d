using System;
using System.Windows;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The question turning the current layer off asks, as AutoCAD 2021's Layer - Current Layer Off: "The current layer will
    /// be turned off. What do you want to do?", Turn the current layer off, or Keep the current layer on (the default, and
    /// what Esc and the close button do), and Always perform my current choice.
    /// </summary>
    public partial class LayerCurrentOffWindow : Window
    {
        /// <summary>Makes the question.</summary>
        /// <param name="model">The question's state: whether Always perform my current choice is ticked.</param>
        public LayerCurrentOffWindow(LayerCurrentOffViewModel model)
        {
            InitializeComponent();
            Model = model ?? throw new ArgumentNullException(nameof(model));
            DataContext = model;
            FocusManager.SetFocusedElement(this, KeepButton);
        }

        /// <summary>Gets the question's state.</summary>
        public LayerCurrentOffViewModel Model { get; }

        /// <summary>Gets the question's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Gets the answer: true to turn the layer off, false to keep it on, null for the window closed, which keeps it on and is not remembered.</summary>
        public bool? Answer { get; private set; }

        /// <summary>Asks the question over a window.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="model">The question's state, its <see cref="LayerCurrentOffViewModel.AlwaysPerform"/> set as ticked.</param>
        /// <returns>True to turn the layer off, false to keep it on, null for the window closed.</returns>
        public static bool? Ask(Window owner, LayerCurrentOffViewModel model)
        {
            var question = new LayerCurrentOffWindow(model);

            if (owner != null && owner.IsVisible)
            {
                question.Owner = owner;
            }
            else
            {
                question.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            question.ShowDialog();
            return question.Answer;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnAlwaysText(object sender, MouseButtonEventArgs e) =>
            AlwaysBox.IsChecked = AlwaysBox.IsChecked != true;

        private void OnOff(object sender, RoutedEventArgs e)
        {
            Answer = true;
            DialogResult = true;
        }

        private void OnKeep(object sender, RoutedEventArgs e)
        {
            Answer = false;
            DialogResult = true;
        }

        private void OnClose(object sender, RoutedEventArgs e)
        {
            Answer = null;
            DialogResult = false;
        }
    }
}
