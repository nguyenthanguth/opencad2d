using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where AutoCAD 2021 puts the letters of words 2 high in arial.ttf (accoreconsole, each exploded, 2026-12-28): a line
    /// with a run of spaces alone, or one that drops the spaces of another run, stands with its pen on the left edge, not
    /// its ink (0.10 further right); and the pen goes past a slanted run by the lean of its tallest letter.
    /// </summary>
    public sealed class MTextPushAndObliqueAcadTests
    {
        private static (double X, double Y, string Words)[] Exploded(string contents, double width)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var mtext = new DxfMText
            {
                Contents = contents,
                TextHeight = 2.0,
                Width = width,
                Location = new GeoPoint3(0, 0, 0),
            };
            db.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(db);
            Run(Session(document), "EXPLODE", new[] { document.FindEntity(mtext.Handle).Handle }, Enter);
            return All<DxfDBText>(document.ModelSpace)
                .Select(t => (t.Position.X, t.Position.Y, t.TextString))
                .ToArray();
        }

        private static double XOf(string contents, double width, string words) =>
            Exploded(contents, width).First(t => t.Words == words).X;

        [Theory]
        // A run of spaces alone, between words, two of them, at the end of the line, wrapped or not.
        [InlineData(@"aaaa{\C1; }bbbb cccc dddd eeee ffff gggg hhhh", 22.0, "aaaa")]
        [InlineData(@"{\C1;aaaa} {\C2;bbbb} cccc dddd eeee ffff gggg hhhh", 22.0, "aaaa")]
        [InlineData(@"{\C1;aaaa} {\C2;bbbb} cccc dddd eeee ffff gggg hhhh", 0.0, "aaaa")]
        [InlineData(@"aaaa bbbb{\C1; }", 0.0, "aaaa bbbb")]
        // The space the wrap drops is of another run than the word before it.
        [InlineData(@"aaaa bbbb {\C1;cccc} dddd eeee ffff", 22.0, "aaaa bbbb ")]
        public void ALineWithARunOfSpacesAloneStandsWithItsPenOnTheEdge(string contents, double width, string first)
        {
            Assert.Equal(0.0, XOf(contents, width, first), 2);
        }

        [Theory]
        // Spaces inside a run of words change nothing: the first letter's ink stands on the edge.
        [InlineData(@"{\C1;aaaa }bbbb", 60.0, "aaaa ")]
        [InlineData(@"aaaa bbbb ", 60.0, "aaaa bbbb")]
        [InlineData(@"aaaa bbbb cccc dddd eeee ffff", 22.0, "aaaa bbbb cccc")]
        public void APlainLineStandsWithItsInkOnTheEdge(string contents, double width, string first)
        {
            Assert.Equal(-0.10, XOf(contents, width, first), 2);
        }

        [Theory]
        // "{\Q15;b}| m": the pen goes past the b by its 2 high times the tangent of 15 degrees; past an a by its 1.48.
        [InlineData(@"{\Q15;b}| m", 1.92)]
        [InlineData(@"{\Q15;a}| m", 1.86)]
        [InlineData(@"{\Q15;nna}| m", 4.87)]
        [InlineData(@"{\Q15;nnb.}| m", 5.79)]
        [InlineData(@"{\Q15;b nn}| m", 5.80)]
        public void ThePenGoesPastASlantedRunByTheLeanOfItsTallestLetter(string contents, double x)
        {
            // AutoCAD's places were written to two places.
            Assert.InRange(XOf(contents, 60.0, "| m"), x - 0.015, x + 0.015);
        }

        [Fact]
        public void ASlantedRunAtTheEndOfALineIsAsWideAsItsInk()
        {
            // AutoCAD 2021: "mm {\Q15;bbbb}" right justified to 60 writes "mm " at 47.93: nothing is added past the run.
            Assert.InRange(XOf(@"\pxqr;mm {\Q15;bbbb}", 60.0, "mm "), 47.915, 47.945);
        }

        [Fact]
        public void ADescenderDoesNotCountInTheLean()
        {
            // AutoCAD 2021: after "{\Q15;g}" as after an a (the descender does not count).
            Assert.Equal(XOf(@"{\Q15;nng}| m", 60.0, "| m"), XOf(@"{\Q15;nna}| m", 60.0, "| m"), 1);
        }
    }
}
