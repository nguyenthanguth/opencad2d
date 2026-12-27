using System.Collections.Generic;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What MTEXT draws while it asks the opposite corner: the frame, the sample letters "abc" at the current height held by
    /// the justification, and an arrow the way the lines will follow one another.
    /// </summary>
    public sealed class MTextFramePreviewTests
    {
        private static IReadOnlyList<DisplayItem2> Frame(string justify, out double height)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "TEXTSIZE", "2.5", "MTEXT", P(0, 0));

            if (justify != null)
            {
                Run(session, "J", justify);
            }

            height = 2.5;
            return session.Prompt.Preview.Items(P(40, -20));
        }

        [Theory]
        // The letters' insertion point by the justification, and the arrow's ends: the frame is 40 by 20 down from (0, 0).
        [InlineData("TL", 0.0, 0.0)]
        [InlineData("MC", 20.0, -10.0)]
        [InlineData("BR", 40.0, -20.0)]
        public void TheSampleLettersAreHeldWhereTheJustificationHoldsTheWords(string justify, double x, double y)
        {
            DisplayText2 words = Assert.Single(Frame(justify, out double height).OfType<DisplayText2>());

            Assert.Equal("abc", words.Text);
            Assert.Equal(height, words.Height, 6);
            Assert.InRange(words.X, x - 3 * height, x + 3 * height);
            Assert.InRange(words.Y, y - 3 * height, y + 3 * height);
        }

        [Theory]
        // The heads of the arrow: at the bottom of its shaft from a top justification, at the top from a bottom one, both
        // from a middle one.
        [InlineData("TL", true, false)]
        [InlineData("BL", false, true)]
        [InlineData("ML", true, true)]
        public void TheArrowPointsTheWayTheLinesFollow(string justify, bool down, bool up)
        {
            // The lines besides the frame: the shaft, upright in the middle, and two strokes for each head.
            List<DisplayPolyline2> strokes = Frame(justify, out _)
                .OfType<DisplayPolyline2>()
                .Where(p => p.Xy.Count == 4)
                .ToList();
            DisplayPolyline2 shaft = Assert.Single(strokes, p => System.Math.Abs(p.Xy[0] - p.Xy[2]) < 1E-9);
            Assert.Equal(20.0, shaft.Xy[0], 6);
            double low = System.Math.Min(shaft.Xy[1], shaft.Xy[3]);
            double high = System.Math.Max(shaft.Xy[1], shaft.Xy[3]);
            var tips = strokes.Where(p => p != shaft).Select(p => p.Xy[1]).ToList();

            Assert.Equal((down ? 2 : 0) + (up ? 2 : 0), tips.Count);
            Assert.Equal(down ? 2 : 0, tips.Count(t => System.Math.Abs(t - low) < 1E-9));
            Assert.Equal(up ? 2 : 0, tips.Count(t => System.Math.Abs(t - high) < 1E-9));
        }
    }
}
