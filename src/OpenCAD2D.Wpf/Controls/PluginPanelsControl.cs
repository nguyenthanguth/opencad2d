using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The panels a plugin's ribbon tab or the Plugins tab shows, each a <see cref="RibbonPanel"/> in a
    /// <see cref="RibbonStrip"/>, so that they shrink as the built-in panels do: its items are
    /// <see cref="PluginPanelViewModel"/>s, and the container made for each has the panel's title, its columns as its body, its
    /// slide-out and the title that opens it, its launcher and the icon of its collapsed button.
    /// </summary>
    internal sealed class PluginPanelsControl : ItemsControl
    {
        static PluginPanelsControl()
        {
            FocusableProperty.OverrideMetadata(typeof(PluginPanelsControl), new FrameworkPropertyMetadata(false));
        }

        /// <inheritdoc/>
        protected override bool IsItemItsOwnContainerOverride(object item) => item is RibbonPanel;

        /// <inheritdoc/>
        protected override DependencyObject GetContainerForItemOverride() => new RibbonPanel();

        /// <inheritdoc/>
        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);

            if (element is RibbonPanel made && item is ToolRibbonPanelViewModel tool)
            {
                Prepare(made, tool, this);
                return;
            }

            if (!(element is RibbonPanel panel) || !(item is PluginPanelViewModel view))
            {
                return;
            }

            panel.Title = view.Title;
            panel.Icon = view.IconGeometry;
            panel.IconImage = view.IconImage;
            panel.Body = Columns(view.Columns);

            if (view.HasSlideOut)
            {
                panel.SlideOut = Columns(view.SlideOutColumns);
                panel.Header = new ToggleButton
                {
                    Style = TryFindResource("SlideOutTitle") as Style,
                    Content = view.Title + " ▾",
                };
                CadUiLanguage.Say(
                    (ToggleButton)panel.Header,
                    FrameworkElement.ToolTipProperty,
                    CadTexts.Format("ui.plugin-panels-control.tip.more-of", view.Title)
                );
            }

            if (view.Launcher != null)
            {
                panel.Launcher = view.Launcher.RunCommand;
                panel.LauncherToolTip = new ToolTip
                {
                    Style = TryFindResource("PluginToolTip") as Style,
                    Content = view.Launcher.ToolTipInfo,
                };
            }
        }

        // A panel of a tool's tab is bound, as the tool may change it at any time; styles come from where it stands.
        internal static void Prepare(RibbonPanel panel, ToolRibbonPanelViewModel view, FrameworkElement at)
        {
            Bind(panel, RibbonPanel.TitleProperty, view, nameof(ToolRibbonPanelViewModel.Title));
            Bind(panel, RibbonStrip.ContentRevisionProperty, view, nameof(ToolRibbonPanelViewModel.Revision));
            Bind(panel, IsEnabledProperty, view, nameof(ToolRibbonPanelViewModel.IsEnabled));
            Bind(panel, RibbonPanel.IconProperty, view, nameof(ToolRibbonPanelViewModel.IconGeometry));
            Bind(panel, RibbonPanel.IconImageProperty, view, nameof(ToolRibbonPanelViewModel.IconImage));
            panel.Body = Rows(view, nameof(ToolRibbonPanelViewModel.Rows));

            if (view.HasSlideOut)
            {
                panel.SlideOut = Rows(view, nameof(ToolRibbonPanelViewModel.SlideOutRows));
                var header = new ToggleButton { Style = at.TryFindResource("SlideOutTitle") as Style };
                CadUiLanguage.Say(
                    header,
                    FrameworkElement.ToolTipProperty,
                    CadTexts.Format("ui.plugin-panels-control.tip.more-of", view.Title)
                );
                Bind(header, ContentControl.ContentProperty, view, nameof(ToolRibbonPanelViewModel.SlideOutHeader));
                panel.Header = header;
            }

            if (view.Launcher != null)
            {
                panel.Launcher = view.Launcher.RunCommand;
                var tip = new ToolTip { Style = at.TryFindResource("ToolItemToolTip") as Style };
                Bind(tip, ContentControl.ContentProperty, view.Launcher, nameof(ToolRibbonItemViewModel.ToolTipInfo));
                panel.LauncherToolTip = tip;
            }
        }

        private static void Bind(FrameworkElement element, DependencyProperty property, object source, string path) =>
            element.SetBinding(property, new Binding(path) { Source = source });

        private static ItemsControl Rows(ToolRibbonPanelViewModel view, string path)
        {
            var rows = new ItemsControl { Focusable = false, Margin = new Thickness(0, 2, 0, 0) };
            Bind(rows, ItemsSourceProperty, view, path);
            return rows;
        }

        /// <inheritdoc/>
        protected override void ClearContainerForItemOverride(DependencyObject element, object item)
        {
            if (element is RibbonPanel panel)
            {
                if (item is ToolRibbonPanelViewModel)
                {
                    BindingOperations.ClearAllBindings(panel);
                }

                Empty(panel);
            }

            base.ClearContainerForItemOverride(element, item);
        }

        // Takes away what a panel was given, its drop-down shut.
        internal static void Empty(RibbonPanel panel)
        {
            panel.IsPinned = false;
            panel.IsDropDownOpen = false;
            panel.Body = null;
            panel.SlideOut = null;
            panel.Header = null;
            panel.Launcher = null;
            panel.LauncherToolTip = null;
        }

        /// <summary>The columns of a panel side by side, each as the window's template for a <see cref="PluginColumnViewModel"/> draws it.</summary>
        private static ItemsControl Columns(IReadOnlyList<PluginColumnViewModel> columns)
        {
            var row = new FrameworkElementFactory(typeof(StackPanel));
            row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            return new ItemsControl
            {
                ItemsSource = columns,
                Focusable = false,
                ItemsPanel = new ItemsPanelTemplate(row),
            };
        }
    }
}
