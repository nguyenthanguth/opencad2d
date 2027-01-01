using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The ribbon's split buttons: a command button and an arrow beside it, whose menu's item picked last the button keeps.
    /// The body of a tab is made again each time the tab is shown, so the pick is noted against the tab's view model, which
    /// stays, and put back on the button of the new body: kept until the app closes.
    /// </summary>
    internal static class CadSplitButtons
    {
        /// <summary>The label a menu item puts on the button, where it is not the item's header: "Edit\nAttribute".</summary>
        public static readonly DependencyProperty TopLabelProperty = DependencyProperty.RegisterAttached(
            "TopLabel",
            typeof(string),
            typeof(CadSplitButtons)
        );

        /// <summary>Set by the styles of the arrows: the split of the arrow gets its last pick back as it is shown.</summary>
        public static readonly DependencyProperty KeepsChoiceProperty = DependencyProperty.RegisterAttached(
            "KeepsChoice",
            typeof(bool),
            typeof(CadSplitButtons),
            new PropertyMetadata(false, OnKeepsChoiceChanged)
        );

        // By the view model of the tab, then by the commands of the split's menu: the item's place in it.
        private static readonly ConditionalWeakTable<object, Dictionary<string, int>> Choices =
            new ConditionalWeakTable<object, Dictionary<string, int>>();

        /// <summary>Gets <see cref="TopLabelProperty"/>.</summary>
        public static string GetTopLabel(DependencyObject item) => (string)item.GetValue(TopLabelProperty);

        /// <summary>Sets <see cref="TopLabelProperty"/>.</summary>
        public static void SetTopLabel(DependencyObject item, string value) => item.SetValue(TopLabelProperty, value);

        /// <summary>Gets <see cref="KeepsChoiceProperty"/>.</summary>
        public static bool GetKeepsChoice(DependencyObject arrow) => (bool)arrow.GetValue(KeepsChoiceProperty);

        /// <summary>Sets <see cref="KeepsChoiceProperty"/>.</summary>
        public static void SetKeepsChoice(DependencyObject arrow, bool value) =>
            arrow.SetValue(KeepsChoiceProperty, value);

        /// <summary>A split menu's item picked: put on the button beside its arrow and noted.</summary>
        internal static void Choose(MenuItem item)
        {
            if (item.Parent is ContextMenu menu && menu.PlacementTarget is Button arrow && Main(arrow) is Button main)
            {
                Show(main, item);

                if (arrow.DataContext != null)
                {
                    Choices.GetOrCreateValue(arrow.DataContext)[Key(menu)] = menu.Items.IndexOf(item);
                }
            }
        }

        private static Button Main(Button arrow) =>
            arrow.Parent is Panel split && split.Children.Count > 0 ? split.Children[0] as Button : null;

        private static string Key(ContextMenu menu) =>
            string.Join(" ", menu.Items.OfType<MenuItem>().Select(i => i.CommandParameter as string));

        private static void Show(Button main, MenuItem item)
        {
            string label = GetTopLabel(item);
            main.SetBinding(
                ContentControl.ContentProperty,
                new Binding
                {
                    Source = item,
                    Path = new PropertyPath(
                        string.IsNullOrEmpty(label) ? HeaderedItemsControl.HeaderProperty : TopLabelProperty
                    ),
                }
            );
            main.Tag = item.Tag;
            main.CommandParameter = item.CommandParameter;
            main.SetBinding(
                FrameworkElement.ToolTipProperty,
                new Binding { Source = item, Path = new PropertyPath(FrameworkElement.ToolTipProperty) }
            );
        }

        private static void OnKeepsChoiceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is Button arrow && (bool)e.NewValue)
            {
                arrow.DataContextChanged += (s, args) => Restore(arrow);
                arrow.Loaded += (s, args) => Restore(arrow);
                Restore(arrow);
            }
        }

        private static void Restore(Button arrow)
        {
            ContextMenu menu = arrow.ContextMenu;

            if (
                menu != null
                && arrow.DataContext != null
                && Main(arrow) is Button main
                && Choices.TryGetValue(arrow.DataContext, out Dictionary<string, int> kept)
                && kept.TryGetValue(Key(menu), out int at)
                && menu.Items[at] is MenuItem item
            )
            {
                Show(main, item);
            }
        }
    }
}
