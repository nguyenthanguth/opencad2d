using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where the wrapped lines of a paragraph with a first-line indent and a right indent start: the pieces EXPLODE leaves of
    /// an MTEXT 2 high in Arial, as AutoCAD 2021 left them (accoreconsole).
    /// </summary>
    public class MTextIndentWrapTests
    {
        private static readonly string Letters = string.Join(" ", Enumerable.Repeat("x", 30));

        private const string Words =
            "aa bbbbbb c dddd ee ffffffff g hh iiiii jj k llllll mmm n oooo p qqqqqqq rr sss t";

        // Each line as the x of its first piece, to the whole unit, a colon and its words.
        private static string[] Lines(string codes, double width, string words)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.Database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "A", FileName = "arial.ttf" });
            var text = new DxfMText
            {
                TextHeight = 2.0,
                Width = width,
                Location = new GeoPoint3(0, 0, 0),
                Contents = "\\pxi" + codes + ";" + words,
            };
            document.Database.ModelSpace.AppendEntity(text);
            text.TextStyleName = "A";
            Run(session, "EXPLODE", new[] { text.Handle }, Enter);
            return All<DxfDBText>(document.ModelSpace)
                .Select(t => System.Math.Round(t.Position.X) + 0.0 + ":" + t.TextString.Trim())
                .ToArray();
        }

        private static string X(int count) => string.Join(" ", Enumerable.Repeat("x", count));

        [Fact]
        public void AfterTheFirstLineEachChunkStartsAtTheFirstLineIndentAndItsRestAtTheLeft() =>
            Assert.Equal(
                new[] { "6:" + X(7), "6:" + X(7), "0:" + X(3), "6:" + X(7), "0:" + X(3), "6:" + X(3) },
                Lines("3,r3", 28.0, Letters)
            );

        [Fact]
        public void TheChunksAreOfWholeWords() =>
            Assert.Equal(
                new[]
                {
                    "6:aa bbbbbb c",
                    "6:dddd ee ffffffff",
                    "0:g hh",
                    "6:iiiii jj k llllll",
                    "0:mmm n",
                    "6:oooo p",
                    "0:qqqqqqq rr",
                    "6:sss t",
                },
                Lines("3,r3", 30.0, Words)
            );

        [Fact]
        public void TheLeftIndentShiftsBoth() =>
            Assert.Equal(
                new[] { "10:" + X(7), "10:" + X(7), "4:" + X(3), "10:" + X(7), "4:" + X(3), "10:" + X(3) },
                Lines("3,l2,r3", 32.0, Letters)
            );

        [Fact]
        public void UnderAHangingIndentEveryLineStartsWhereTheFirstDoes() =>
            Assert.Equal(
                new[] { "0:" + X(10), "0:" + X(7), "0:" + X(7), "0:" + X(6) },
                Lines("-3,l3,r3", 28.0, Letters)
            );

        [Fact]
        public void WithNoRightIndentTheLinesAfterTheFirstStayAtTheLeft() =>
            Assert.Equal(new[] { "6:" + X(10), "0:" + X(13), "0:" + X(7) }, Lines("3,r0", 28.0, Letters));

        /// <summary>No line starts left of the box: a first-line indent or a left indent that would put it there puts it at 0.</summary>
        [Fact]
        public void ALineThatWouldStartLeftOfTheBoxStartsAtIt()
        {
            Assert.Equal(new[] { "0:" + X(9), "4:" + X(7), "4:" + X(7), "4:" + X(7) }, Lines("-3,l2", 20.0, Letters));
            Assert.Equal(new[] { "0:" + X(12), "0:" + X(10), "0:" + X(8) }, Lines("-3,l2,r1", 28.0, Letters));
            Assert.Equal(new[] { "2:" + X(10), "2:" + X(10), "0:x", "2:" + X(9) }, Lines("2,l-1,r2", 28.0, Letters));
        }

        /// <summary>A right indent below 0 gives the line no more room, and with a first-line indent the words still go in chunks.</summary>
        [Fact]
        public void ARightIndentBelowZeroIsZero()
        {
            Assert.Equal(new[] { "0:" + X(11), "0:" + X(11), "0:" + X(8) }, Lines("0,r-3", 24.0, Letters));
            Assert.Equal(
                new[] { "6:" + X(8), "6:" + X(8), "0:" + X(3), "6:" + X(8), "0:" + X(3) },
                Lines("3,r-2", 24.0, Letters)
            );
        }
    }
}
