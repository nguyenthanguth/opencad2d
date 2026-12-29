using System.Windows;
using System.Windows.Controls;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The template of an item of a tool's ribbon by its kind, taken as the item's row is made, so that no item carries a
    /// control only to choose it. An item whose kind changes gets a row made anew.
    /// </summary>
    public sealed class ToolRibbonTemplateSelector : DataTemplateSelector
    {
        /// <inheritdoc/>
        public override DataTemplate SelectTemplate(object item, DependencyObject container) =>
            item is ToolRibbonItemViewModel view && container is FrameworkElement element
                ? (DataTemplate)element.FindResource(Key(view.Kind))
                : null;

        private static string Key(CadToolItemKind kind) =>
            "Tool" + (kind == CadToolItemKind.Button ? "Button" : kind.ToString());
    }
}
