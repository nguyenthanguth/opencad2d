using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The label under the icon of a large button of the ribbon: 66 wide, as wide as its longest word where that is more,
    /// and wider still where it would take a third line, which the button, 72 high, has no room for.
    /// </summary>
    internal sealed class RibbonButtonLabel : Decorator
    {
        private static readonly Regex Breaks = new Regex("[ \\n]|([\\u2E80-\\uD7FF\\uF900-\\uFAFF\\uFF00-\\uFFEF])");

        /// <summary>Identifies <see cref="Text"/>.</summary>
        public static readonly DependencyProperty TextProperty = TextBlock.TextProperty.AddOwner(
            typeof(RibbonButtonLabel),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure)
        );

        private const string Arrow = " ▾";

        private readonly TextBlock _words = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
        };

        /// <summary>Makes a label with no words.</summary>
        public RibbonButtonLabel()
        {
            _words.SetBinding(TextBlock.TextProperty, new Binding(nameof(Text)) { Source = this });
            Child = _words;
        }

        /// <summary>Gets or sets the width of a label that needs no more: 66, and 60 on a collapsed panel.</summary>
        public double Usual { get; set; } = 66;

        /// <summary>Gets or sets whether a grey ▾ follows the last word, as on a button that drops a list.</summary>
        public bool Drops
        {
            get => _words.Inlines.Count == 2;
            set
            {
                if (value && !Drops)
                {
                    var words = new Run();
                    var arrow = new Run(Arrow);
                    words.SetBinding(Run.TextProperty, new Binding(nameof(Text)) { Source = this });
                    arrow.SetResourceReference(TextElement.ForegroundProperty, "GhTextMuted");
                    BindingOperations.ClearBinding(_words, TextBlock.TextProperty);
                    _words.Inlines.Clear();
                    _words.Inlines.Add(words);
                    _words.Inlines.Add(arrow);
                }
            }
        }

        /// <summary>Gets or sets the words, as "Display Boundary Objects".</summary>
        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        /// <inheritdoc/>
        protected override Size MeasureOverride(Size constraint)
        {
            _words.MaxWidth = Fitting();
            return base.MeasureOverride(constraint);
        }

        // The width at which the words stand on two lines and none is broken.
        private double Fitting()
        {
            string words = Text + (Drops ? Arrow : string.Empty);
            double longest = Unbroken(words)
                .Select(word => Laid(word, 0).WidthIncludingTrailingWhitespace)
                .DefaultIfEmpty(0)
                .Max();
            double width = Math.Max(Usual, Math.Ceiling(longest));

            // A line and a half more than one line is more than two.
            double two = Laid("A", 0).Height * 2.5;

            while (width < 4 * Usual && Laid(words, width).Height > two)
            {
                width += 2;
            }

            return width;
        }

        // The parts no line may be broken inside: the words between spaces; of Chinese, Japanese and Korean, whose lines
        // break between any two characters, one character each.
        private static IEnumerable<string> Unbroken(string words) => Breaks.Split(words).Where(word => word.Length > 0);

        private FormattedText Laid(string words, double width)
        {
            var text = new FormattedText(
                words,
                CultureInfo.GetCultureInfo(Language.IetfLanguageTag),
                FlowDirection,
                new Typeface(
                    TextElement.GetFontFamily(_words),
                    TextElement.GetFontStyle(_words),
                    TextElement.GetFontWeight(_words),
                    TextElement.GetFontStretch(_words)
                ),
                TextElement.GetFontSize(_words),
                Brushes.Black,
                null,
                TextOptions.GetTextFormattingMode(_words),
                1.0
            );

            if (width > 0)
            {
                text.MaxTextWidth = width;
            }

            return text;
        }
    }
}
