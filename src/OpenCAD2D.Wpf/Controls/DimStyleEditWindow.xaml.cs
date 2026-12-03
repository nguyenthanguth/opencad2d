using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// AutoCAD's New, Modify and Override dialogs of a dimension style: seven tabs of fields in group boxes, each field one
    /// dimension variable, and the preview. Its logic is <see cref="DimStyleEditViewModel"/>.
    /// </summary>
    public partial class DimStyleEditWindow : Window
    {
        /// <summary>Makes the dialog over its view model.</summary>
        /// <param name="model">The view model.</param>
        public DimStyleEditWindow(DimStyleEditViewModel model)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            InitializeComponent();
            DataContext = model;
            StyleFieldLinks.Attach<DimFieldViewModel>(TabBody, model.SetHovered, model.SetFocused, f =>
                f.Kind != DimFieldKind.Header
            );
            SelectArrowBlockWindow.ShowWhenAsked(this, Root, model.ArrowChooser);
            model.FocusRequested += (s, field) => StyleFieldLinks.FocusField(TabBody, field);
            model.CloseRequested += (s, ok) =>
            {
                if (IsLoaded)
                {
                    DialogResult = ok;
                }
            };
        }

        /// <summary>Gets the view model.</summary>
        public DimStyleEditViewModel Model { get; }

        /// <summary>Gets the dialog's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }

        private void OnOk(object sender, RoutedEventArgs e)
        {
            (Keyboard.FocusedElement as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            Model.Ok();
        }
    }
}
