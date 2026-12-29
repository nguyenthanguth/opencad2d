using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The preview of the style dialogs as they lay it out: a title row with the toolbar (Fit, the zoom in percent of Fit, the black
    /// and white grounds) over the framed <see cref="StylePreviewView"/> that fills the rest, so that the toolbar never covers the
    /// drawing.
    /// </summary>
    public partial class StylePreviewPanel : UserControl
    {
        /// <summary>The title over the preview: "Preview of ISO-25".</summary>
        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
            nameof(Title),
            typeof(string),
            typeof(StylePreviewPanel),
            new PropertyMetadata(string.Empty, (d, e) => ((StylePreviewPanel)d).TitleText.Text = (string)e.NewValue)
        );

        /// <summary>The view model drawn.</summary>
        public static readonly DependencyProperty ModelProperty = DependencyProperty.Register(
            nameof(Model),
            typeof(StylePreviewViewModel),
            typeof(StylePreviewPanel),
            new PropertyMetadata(null, (d, e) =>
                ((StylePreviewPanel)d).OnModelChanged((StylePreviewViewModel)e.NewValue)
            )
        );

        /// <summary>Whether the magnifier stands in a frame of its own under the line, not in a corner of the preview.</summary>
        public static readonly DependencyProperty MagnifierBelowProperty = DependencyProperty.Register(
            nameof(MagnifierBelow),
            typeof(bool),
            typeof(StylePreviewPanel),
            new PropertyMetadata(false, (d, e) => ((StylePreviewPanel)d).OnMagnifierBelowChanged((bool)e.NewValue))
        );

        private StylePreviewViewModel _model;

        /// <summary>Makes the panel.</summary>
        public StylePreviewPanel()
        {
            InitializeComponent();
            FitButton.Click += (s, e) => _model?.FitCommand.Execute(null);
            BlackGround.Click += (s, e) => StylePreviewViewModel.Ground = StylePreviewGround.Black;
            WhiteGround.Click += (s, e) => StylePreviewViewModel.Ground = StylePreviewGround.White;
            Loaded += (s, e) =>
            {
                StylePreviewViewModel.GroundChanged += OnGroundChanged;
                ShowGround();
            };
            Unloaded += (s, e) => StylePreviewViewModel.GroundChanged -= OnGroundChanged;
            LineText.SizeChanged += (s, e) => ShowLine();
            ShowGround();
            ShowZoom();
        }

        /// <summary>Gets or sets the title over the preview.</summary>
        public string Title
        {
            get => (string)GetValue(TitleProperty);
            set => SetValue(TitleProperty, value);
        }

        /// <summary>Gets or sets the view model drawn.</summary>
        public StylePreviewViewModel Model
        {
            get => (StylePreviewViewModel)GetValue(ModelProperty);
            set => SetValue(ModelProperty, value);
        }

        /// <summary>
        /// Gets or sets whether the magnifier stands in a frame of its own under the line of the field: for a window whose column
        /// has the room for it. Else it is drawn in a corner of the preview that holds no lit part.
        /// </summary>
        public bool MagnifierBelow
        {
            get => (bool)GetValue(MagnifierBelowProperty);
            set => SetValue(MagnifierBelowProperty, value);
        }

        /// <summary>Gets the view that draws the sample.</summary>
        public StylePreviewView PreviewView => View;

        private void OnModelChanged(StylePreviewViewModel model)
        {
            if (_model != null)
            {
                _model.PropertyChanged -= OnModelPropertyChanged;
            }

            _model = model;
            View.Model = model;

            if (_model != null)
            {
                _model.PropertyChanged += OnModelPropertyChanged;
            }

            ShowZoom();

            // A window with no fields has no line to say.
            LineText.Visibility = model?.CanEdit == true ? Visibility.Visible : Visibility.Collapsed;
            ShowLine();
        }

        private void OnMagnifierBelowChanged(bool below)
        {
            Inset.Visibility = below ? Visibility.Visible : Visibility.Collapsed;
            Inset.Owner = View;
            View.InsetHost = below ? Inset : null;
            View.Redraw();
        }

        // The line whole where it fits; else without the field's name, which its row shows lit; else the value alone, so that a
        // long one is not cut. The tooltip always says it whole.
        private void ShowLine()
        {
            string line = _model?.FieldLine ?? string.Empty;
            LineText.ToolTip = line.Length == 0 ? null : line;
            string shown = line;
            int words = shown.IndexOf("  ", StringComparison.Ordinal);

            if (words >= 0 && !Fits(shown))
            {
                shown = shown.Substring(words + 2);
            }

            int value = shown.IndexOf(" = ", StringComparison.Ordinal);

            if (value >= 0 && !Fits(shown))
            {
                shown = shown.Substring(value + 3);
            }

            LineText.Text = shown;
        }

        // Whether words fit the width of the line; true before it has one.
        private bool Fits(string words) =>
            LineText.ActualWidth <= 0.0
            || new FormattedText(
                words,
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                new Typeface(LineText.FontFamily, LineText.FontStyle, LineText.FontWeight, LineText.FontStretch),
                LineText.FontSize,
                Brushes.Black,
                null,
                TextOptions.GetTextFormattingMode(LineText),
                VisualTreeHelper.GetDpi(LineText).PixelsPerDip
            ).Width <= LineText.ActualWidth;

        private void OnModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(StylePreviewViewModel.ZoomPercent))
            {
                ShowZoom();
            }
            else if (e.PropertyName == nameof(StylePreviewViewModel.FieldLine))
            {
                ShowLine();
            }
        }

        private void OnGroundChanged(object sender, EventArgs e)
        {
            ShowGround();
            View.Redraw();
        }

        private void ShowZoom() =>
            ZoomText.Text = (_model?.ZoomPercent ?? 100.0).ToString("0", CultureInfo.InvariantCulture) + " %";

        private void ShowGround()
        {
            BlackGround.IsChecked = StylePreviewViewModel.Ground == StylePreviewGround.Black;
            WhiteGround.IsChecked = StylePreviewViewModel.Ground == StylePreviewGround.White;
        }
    }

    /// <summary>The frame of its own the magnifier of a style preview is drawn in, under the preview.</summary>
    internal sealed class StylePreviewInsetView : FrameworkElement
    {
        /// <summary>Gets or sets the preview whose magnifier this shows.</summary>
        internal StylePreviewView Owner { get; set; }

        /// <inheritdoc/>
        protected override void OnRender(DrawingContext drawingContext) => Owner?.DrawInset(drawingContext);
    }
}
