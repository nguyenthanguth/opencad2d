using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The tracking of an MTEXT (<c>\T</c>) as AutoCAD 2021 sets it (its group 42, the width of the words, asked in the
    /// console): in a TrueType font every letter gains the factor's part above 1 of the font's average character width, the
    /// last one too; in an SHX font the advance is times the factor.
    /// </summary>
    public sealed class MTextTrackingTests
    {
        [Theory]
        [InlineData("arial.ttf", "\\T2;AA", 30.989086)]
        [InlineData("arial.ttf", "\\T3;AA", 43.321965)]
        [InlineData("arial.ttf", "\\T0.75;AA", 15.572988)]
        [InlineData("arial.ttf", "\\T2;A A", 41.036835)]
        [InlineData("arial.ttf", "{\\T2;AB}CD", 50.402456)]
        [InlineData("times.ttf", "\\T2;AA", 32.883922)]
        public void ATrackedRun_GainsTheAverageWidthOfItsFont(string font, string words, double autoCad)
        {
            double plain = Words(font, words.StartsWith("{") ? "ABCD" : words.Substring(words.IndexOf(';') + 1));
            double plainAutoCad =
                words == "{\\T2;AB}CD" ? 38.069577
                : words.EndsWith("A A") ? 22.537517
                : font == "arial.ttf" ? 18.656207
                : 21.045422;

            // The widening alone is compared: group 42 of AutoCAD ends at the ink, the display's box at the advance.
            double widened = Words(font, words) - plain;
            Assert.True(
                Math.Abs(widened - (autoCad - plainAutoCad)) < 0.03,
                widened + " for " + (autoCad - plainAutoCad)
            );
        }

        // Every letter of a stack's halves is tracked, the last one too: a stack of one over the other is widened once, a
        // diagonal one, whose halves stand side by side, twice. AutoCAD's widening of B and the stack together.
        [Theory]
        [InlineData("arial.ttf", "\\T2;", "\\S1/2;B", 12.333)]
        [InlineData("arial.ttf", "\\T0.75;", "\\S1^2;B", -3.083)]
        [InlineData("arial.ttf", "\\T2;", "\\S1#2;B", 18.499)]
        [InlineData("times.ttf", "\\T4;", "\\S12#34;B", 88.789)]
        // Alone: the stack's own width, its halves centred with their added room.
        [InlineData("arial.ttf", "\\T2;", "\\S1/2;", 6.167)]
        public void ATrackedStack_GainsTheAverageWidthInEachHalf(
            string font,
            string track,
            string words,
            double autoCad
        )
        {
            double widened = Words(font, track + words) - Words(font, words);

            Assert.True(Math.Abs(widened - autoCad) < 0.03, widened + " for " + autoCad);
        }

        // How far right of its point the display of an MTEXT of 10 high reaches.
        private static double Words(string font, string words)
        {
            var database = CadTemplate.CreateMetric();
            database.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = font });
            CadDocument document = CadDocument.From(database);
            var session = new CadCommandSession(document);
            session.Feed(
                "!(entmake (list '(0 . \"MTEXT\") '(100 . \"AcDbEntity\") '(100 . \"AcDbMText\") (cons 1 \""
                    + words.Replace("\\", "\\\\")
                    + "\") '(7 . \"Face\") '(40 . 10.0) '(10 100.0 100.0 0.0) '(71 . 1)))"
            );
            DxfMText text = database.ModelSpace.OfType<DxfMText>().Single();
            return document
                    .GetDisplay(document.ModelSpace)
                    .Items.Where(i => i.Handle == text.Handle)
                    .Aggregate(DisplayBox.Empty, (all, item) => all.Union(CadTextExtents.Of(item)))
                    .MaxX - 100;
        }
    }
}
