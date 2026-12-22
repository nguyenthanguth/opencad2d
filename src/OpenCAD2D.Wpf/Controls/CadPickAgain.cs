using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Tells a property row's drop-down that the value it shows was picked again, by a click or Enter on it in the open
    /// list, which no binding hears since the selection does not change (<see cref="PropertyRowViewModel.PickAgain"/>).
    /// </summary>
    internal static class CadPickAgain
    {
        /// <summary>Whether a drop-down of a property row tells it of its value picked again.</summary>
        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(CadPickAgain),
            new PropertyMetadata(false, OnIsEnabledChanged)
        );

        /// <summary>Gets <see cref="IsEnabledProperty"/>.</summary>
        public static bool GetIsEnabled(ComboBox box) => (bool)box.GetValue(IsEnabledProperty);

        /// <summary>Sets <see cref="IsEnabledProperty"/>.</summary>
        public static void SetIsEnabled(ComboBox box, bool value) => box.SetValue(IsEnabledProperty, value);

        private static void OnIsEnabledChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(sender is ComboBox box))
            {
                return;
            }

            box.PreviewMouseLeftButtonUp -= OnMouseUp;
            box.PreviewKeyDown -= OnKeyDown;

            if ((bool)e.NewValue)
            {
                box.PreviewMouseLeftButtonUp += OnMouseUp;
                box.PreviewKeyDown += OnKeyDown;
            }
        }

        private static void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            var box = (ComboBox)sender;

            if (ItemOf(e.OriginalSource) is ComboBoxItem item)
            {
                e.Handled = Pick(box, item);
            }
        }

        private static void OnKeyDown(object sender, KeyEventArgs e)
        {
            var box = (ComboBox)sender;

            if (e.Key == Key.Enter && box.IsDropDownOpen && ItemOf(e.OriginalSource) is ComboBoxItem item)
            {
                e.Handled = Pick(box, item);
            }
        }

        // The item of the list an event came from: itself, or what is drawn inside it.
        private static ComboBoxItem ItemOf(object source)
        {
            var element = source as DependencyObject;

            while (element != null && !(element is ComboBoxItem))
            {
                element =
                    element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
            }

            return element as ComboBoxItem;
        }

        // Closed first: what the row then does draws the palette anew, this box with it.
        private static bool Pick(ComboBox box, ComboBoxItem item)
        {
            if (!(box.DataContext is PropertyRowViewModel row) || !item.IsSelected || !row.TakesPickAgain)
            {
                return false;
            }

            box.IsDropDownOpen = false;
            row.PickAgain();
            return true;
        }
    }
}
