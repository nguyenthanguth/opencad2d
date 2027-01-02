using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The columns of STATUS and TIME as the command line's font draws them: measured in pixels, with the window's own
    /// measure of a text given to the engine. Half a column is 3.5 pixels at the size of the text window.
    /// </summary>
    public class LanguageColumnsWpfTests
    {
        private static double Pixels(string text, string tag) =>
            new FormattedText(
                text,
                CultureInfo.GetCultureInfo(tag),
                FlowDirection.LeftToRight,
                new Typeface("JetBrains Mono, Cascadia Mono, Consolas"),
                12.0,
                Brushes.Black,
                null,
                TextFormattingMode.Display,
                1.0
            ).WidthIncludingTrailingWhitespace;

        [Theory]
        [InlineData("de")]
        [InlineData("ru")]
        [InlineData("zh-CN")]
        [InlineData("ja")]
        [InlineData("ko")]
        public void TheCornersOfStatusStandUnderOneAnotherInPixels(string tag)
        {
            // The window's measure is set when the language of the screen is first asked for.
            Assert.NotNull(CadUiLanguage.Current);
            var database = new DxfDatabase("AC1027");
            var session = new CadCommandSession(CadDocument.From(database, "columns.dxf"));
            session.Feed("STATUS");
            CadLanguage language = CadLanguage.Find(tag);

            double[] corners = session
                .History.Select(line => CadTexts.In(line, language))
                .Where(line => line.Contains("X:"))
                .Select(line => Pixels(line.Substring(0, line.IndexOf("X:", StringComparison.Ordinal)), tag))
                .ToArray();

            Assert.True(corners.Length >= 7);
            Assert.True(
                corners.Max() - corners.Min() <= 7.0,
                string.Join(" ", corners.Select(c => c.ToString(CultureInfo.InvariantCulture)))
            );
        }
    }
}
