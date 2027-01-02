using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// How wide a text is in the command line and the text window, in columns of their font: a Latin letter is one, a Chinese
    /// sign 1.7 (12 pixels for 7), a Japanese kana 1.3 to 1.4, as the font WPF takes for each language draws them.
    /// </summary>
    internal static class CadTextColumns
    {
        // The font of GhMonoFont (Themes/Dark.xaml), at the size the two boxes show it.
        private static readonly Typeface Face = new Typeface(
            new FontFamily("JetBrains Mono, Cascadia Mono, Consolas"), // not translated: a font
            FontStyles.Normal,
            FontWeights.Normal,
            FontStretches.Normal
        );

        private static readonly ConcurrentDictionary<KeyValuePair<string, string>, double> Measured =
            new ConcurrentDictionary<KeyValuePair<string, string>, double>();

        /// <summary>The columns of a text in a language.</summary>
        public static double Of(string text, CadLanguage language) =>
            text.Length == 0
                ? 0.0
                : Measured.GetOrAdd(new KeyValuePair<string, string>(text, language.Tag), asked =>
                    Pixels(asked.Key, asked.Value) / Pixels("0", asked.Value)
                );

        private static double Pixels(string text, string tag) =>
            new FormattedText(
                text,
                CultureInfo.GetCultureInfo(tag),
                FlowDirection.LeftToRight,
                Face,
                12.0,
                Brushes.Black,
                null,
                TextFormattingMode.Display,
                1.0
            ).WidthIncludingTrailingWhitespace;
    }
}
