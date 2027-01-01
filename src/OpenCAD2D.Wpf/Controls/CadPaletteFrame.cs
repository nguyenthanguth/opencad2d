using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The title around a palette's content: docked, a title row over it with the menu button and the close cross; floating,
    /// an upright strip 22 wide at its left or right with the cross, the menu button and the name. The content is the same
    /// element in both, so what it holds (rows open, scroll, a box half typed) stays as it moves.
    /// </summary>
    [ContentProperty(nameof(Body))]
    internal sealed class CadPaletteFrame : DockPanel
    {
        private readonly Border _title = new Border();
        private readonly TextBlock _name = new TextBlock();
        private readonly Button _close = new Button();
        private readonly Button _menu = new Button();
        private string _english;
        private readonly Border _body = new Border();

        public CadPaletteFrame()
        {
            _name.FontSize = 11.0;
            _name.FontWeight = FontWeights.Medium;
            _name.VerticalAlignment = VerticalAlignment.Center;
            _name.HorizontalAlignment = HorizontalAlignment.Left;
            _name.TextTrimming = TextTrimming.CharacterEllipsis;
            _name.SetResourceReference(TextBlock.ForegroundProperty, "GhTextMuted");
            _close.Width = 20.0;
            _close.Height = 18.0;
            _close.Focusable = false;
            _close.SetResourceReference(StyleProperty, "GhTitleCloseButton");
            string close = CadTexts.Get("ui.workspace.tip.close");
            CadUiLanguage.Say(_close, ToolTipProperty, close);
            CadUiLanguage.Say(_close, System.Windows.Automation.AutomationProperties.NameProperty, close);
            _close.Click += (s, e) => CloseRequested?.Invoke();
            _menu.Width = 20.0;
            _menu.Height = 18.0;
            _menu.Padding = new Thickness(0);
            _menu.Content = "\u2261";
            _menu.FontSize = 13.0;
            _menu.Focusable = false;
            _menu.SetResourceReference(StyleProperty, "GhFlatButton");
            _menu.SetResourceReference(Control.ForegroundProperty, "GhTextMuted");
            string palette = CadTexts.Get("ui.workspace.tip.palette-menu");
            CadUiLanguage.Say(_menu, ToolTipProperty, palette);
            CadUiLanguage.Say(_menu, System.Windows.Automation.AutomationProperties.NameProperty, palette);
            _menu.Click += (s, e) => MenuRequested?.Invoke(_menu);
            _title.SetResourceReference(Border.BackgroundProperty, "GhHeader");
            _title.SetResourceReference(Border.BorderBrushProperty, "GhBorder");
            CadUiLanguage.Say(_title, ToolTipProperty, CadTexts.Get("ui.workspace.tip.drag-to-move-or-dock"));
            _title.MouseRightButtonUp += (s, e) =>
            {
                MenuRequested?.Invoke(_title);
                e.Handled = true;
            };
            SetResourceReference(TextElement.ForegroundProperty, "GhText");
            SetResourceReference(TextElement.FontFamilyProperty, "GhFont");
            SetResourceReference(BackgroundProperty, "GhPanel");
            Children.Add(_title);
            Children.Add(_body);
            Show(floating: false, CadPaletteState.Left);
        }

        /// <summary>Gets or sets the palette's content.</summary>
        public UIElement Body
        {
            get => _body.Child;
            set => _body.Child = value;
        }

        /// <summary>Gets the title row or strip, which is dragged and double-clicked.</summary>
        internal Border TitleArea => _title;

        /// <summary>Gets the name shown in the title.</summary>
        internal string Title
        {
            get => _english;
            set
            {
                _english = value;
                CadUiLanguage.Say(_name, TextBlock.TextProperty, value);
            }
        }

        /// <summary>Gets whether the title is the floating palette's upright strip.</summary>
        internal bool IsStrip { get; private set; }

        /// <summary>Gets the side the strip stands on, Left or Right.</summary>
        internal string StripSide { get; private set; }

        /// <summary>Raised by the close cross.</summary>
        internal event Action CloseRequested;

        /// <summary>Raised by the menu button and a right click on the title, with what the menu drops from.</summary>
        internal event Action<FrameworkElement> MenuRequested;

        /// <summary>Gets or sets what gives the keyboard back to the drawing after a click in the palette ran a command.</summary>
        internal Action ReturnKeyboard { get; set; }

        /// <summary>Gives the content the resources and the data context it had where it was made.</summary>
        internal void Adopt(FrameworkElement source, ResourceDictionary resources)
        {
            _body.Resources.MergedDictionaries.Add(resources);
            _body.SetBinding(DataContextProperty, new Binding(nameof(DataContext)) { Source = source });
        }

        /// <summary>Lays the title out as the docked row or the floating strip.</summary>
        internal void Show(bool floating, string stripSide)
        {
            // The buttons and the name leave the row they were in.
            (_title.Child as Panel)?.Children.Clear();
            IsStrip = floating;
            StripSide = stripSide;
            var row = new DockPanel();
            SetDock(_close, floating ? Dock.Top : Dock.Right);
            SetDock(_menu, floating ? Dock.Top : Dock.Right);
            row.Children.Add(_close);
            row.Children.Add(_menu);
            row.Children.Add(_name);
            _title.Child = row;

            if (floating)
            {
                _close.Margin = new Thickness(0, 2, 0, 0);
                _menu.Margin = new Thickness(0, 2, 0, 4);
                _name.LayoutTransform = new RotateTransform(-90);
                _name.HorizontalAlignment = HorizontalAlignment.Center;
                _title.Width = 22.0;
                _title.Padding = new Thickness(0);
                bool right = stripSide == CadPaletteState.Right;
                _title.BorderThickness = right ? new Thickness(1, 0, 0, 0) : new Thickness(0, 0, 1, 0);
                SetDock(_title, right ? Dock.Right : Dock.Left);
            }
            else
            {
                _close.Margin = new Thickness(2, 0, 0, 0);
                _menu.Margin = new Thickness(0);
                _name.LayoutTransform = Transform.Identity;
                _name.HorizontalAlignment = HorizontalAlignment.Left;
                _title.Width = double.NaN;
                _title.Padding = new Thickness(12, 6, 6, 6);
                _title.BorderThickness = new Thickness(0);
                SetDock(_title, Dock.Top);
            }
        }

        /// <summary>Gets the frame an element of a palette is in, or null.</summary>
        internal static CadPaletteFrame Of(DependencyObject element)
        {
            while (element != null)
            {
                if (element is CadPaletteFrame frame)
                {
                    return frame;
                }

                element =
                    element is Visual || element is System.Windows.Media.Media3D.Visual3D
                        ? VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element)
                        : LogicalTreeHelper.GetParent(element);
            }

            return null;
        }

        /// <summary>
        /// Gives the window a dialog of a palette is shown over: the one its content is in, which is the palette's own while it
        /// floats and the main window while it is docked.
        /// </summary>
        internal static Window HostOf(FrameworkElement content, Window palette) => Window.GetWindow(content) ?? palette;
    }
}
