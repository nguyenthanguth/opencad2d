using System.Windows;
using System.Windows.Controls;

namespace OpenCAD2D.Wpf
{
    // The tooltip of an item of a tool's ribbon, made as it first opens: a tab of sixty items else makes sixty of them for
    // its first show, which the user may never see.
    internal static class ToolItemTip
    {
        // What the tooltip says; null for no tooltip.
        public static readonly DependencyProperty InfoProperty = DependencyProperty.RegisterAttached(
            "Info",
            typeof(object),
            typeof(ToolItemTip),
            new PropertyMetadata(null, OnInfoChanged)
        );

        public static object GetInfo(DependencyObject element) => element.GetValue(InfoProperty);

        public static void SetInfo(DependencyObject element, object value) => element.SetValue(InfoProperty, value);

        // The tooltip in the window's dark look, made where it is not yet.
        internal static ToolTip Make(FrameworkElement element)
        {
            if (element.ToolTip is ToolTip made)
            {
                return made;
            }

            made = new ToolTip { Style = (Style)element.FindResource("ToolItemToolTip"), Content = GetInfo(element) };
            element.ToolTip = made;
            return made;
        }

        // Until it opens the element holds what the tooltip will say, so that WPF asks it to open.
        private static void OnInfoChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var element = (FrameworkElement)sender;
            element.ToolTipOpening -= OnOpening;

            if (e.NewValue == null)
            {
                element.ClearValue(FrameworkElement.ToolTipProperty);
                return;
            }

            element.ToolTip = e.NewValue;
            element.ToolTipOpening += OnOpening;
        }

        private static void OnOpening(object sender, ToolTipEventArgs e) => Make((FrameworkElement)sender);
    }
}
