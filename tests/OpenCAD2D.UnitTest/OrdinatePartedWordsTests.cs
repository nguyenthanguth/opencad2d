using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of an ordinate dimension parted at \X, as AutoCAD 2021 writes them: two texts, one each side of the leader,
    /// the middle of the two on it, as of a linear dimension. Measured in accoreconsole with words 0.18 high and a gap of
    /// 0.09: the texts 0.18 above and below a level leader.
    /// </summary>
    public class OrdinatePartedWordsTests
    {
        private static CadDocument Standard(double gap)
        {
            CadDocument document = Blank();
            Set(document, "DIMTXT", "0.18", "DIMASZ", "0.18", "DIMEXO", "0.0625", "DIMDEC", "4", "DIMTAD", "1");
            Set(document, "DIMTIH", "0", "DIMTOH", "0", "DIMGAP", gap.ToString(CultureInfo.InvariantCulture));
            return document;
        }

        private static void Set(CadDocument document, params object[] variables) => Run(Session(document), variables);

        private static DxfMText[] Texts(DxfDimension dimension) =>
            dimension.DimBlock.OfType<DxfMText>().Where(m => !m.IsErased).ToArray();

        private static (DxfDimension Dimension, DxfMText[] Words) Made(
            CadDocument document,
            string words,
            object feature,
            object end
        )
        {
            Run(Session(document), "DIMORDINATE", feature, "T", words, end);
            DxfDimension dimension = document.Database.ModelSpace.OfType<DxfDimension>().Single();
            return (dimension, Texts(dimension));
        }

        private static void EachSide(DxfDimension dimension, DxfMText[] words, double over, double under)
        {
            Assert.Equal(2, words.Length);
            Assert.Equal(words[0].Location.X, words[1].Location.X, 9);
            Assert.Equal(over, words[0].Location.Y, 3);
            Assert.Equal(under, words[1].Location.Y, 3);
            Assert.Equal(words[0].Location.X, dimension.TextPosition.X, 9);
            Assert.Equal(50.0, dimension.TextPosition.Y, 9);
        }

        [Fact]
        public void ALevelLeaderHasOneTextAboveItAndOneBelow()
        {
            (DxfDimension dimension, DxfMText[] words) = Made(Standard(0.09), "<>\\Xbelow", P(100, 50), P(130, 50));

            EachSide(dimension, words, 50.18, 49.82);
            Assert.EndsWith("below", words[1].Contents, System.StringComparison.Ordinal);
            Assert.DoesNotContain("\\P", words[0].Contents);
        }

        [Fact]
        public void AnUprightLeaderHasOneTextEachSideOfIt()
        {
            (_, DxfMText[] words) = Made(Standard(0.09), "<>\\Xbelow", P(100, 80), P(100, 120));

            Assert.Equal(2, words.Length);
            Assert.Equal(99.82, words[0].Location.X, 3);
            Assert.Equal(100.18, words[1].Location.X, 3);
            Assert.Equal(words[0].Location.Y, words[1].Location.Y, 9);
        }

        [Fact]
        public void ASecondBackslashXIsKeptAsItIsTyped()
        {
            (_, DxfMText[] words) = Made(Standard(0.09), "<>\\Xa\\Xb", P(100, 50), P(130, 50));

            Assert.Equal(2, words.Length);
            Assert.EndsWith("a\\Xb", words[1].Contents, System.StringComparison.Ordinal);
        }

        [Fact]
        public void TheAlternateUnitsStandBelowTheLeader()
        {
            CadDocument document = Standard(0.09);
            Set(document, "DIMALT", "1", "DIMALTF", "25.4", "DIMALTD", "2");

            (DxfDimension dimension, DxfMText[] words) = Made(document, "<>\\X[]", P(100, 50), P(130, 50));

            EachSide(dimension, words, 50.18, 49.82);
            Assert.Contains("[1270", words[1].Contents);
            Assert.DoesNotContain("[", words[0].Contents);
        }

        // DIMGAP -0.09: AutoCAD 2021 draws one box round the two, from 149.64 to 150.36 about a leader at 150.
        [Fact]
        public void ABoxStandsRoundBothTexts()
        {
            (DxfDimension dimension, DxfMText[] words) = Made(Standard(-0.09), "<>\\Xbelow", P(100, 50), P(130, 50));

            EachSide(dimension, words, 50.18, 49.82);
            double[] heights = dimension
                .DimBlock.OfType<DxfLine>()
                .Where(l => l.StartPoint.X > 129.0)
                .SelectMany(l => new[] { l.StartPoint.Y, l.EndPoint.Y })
                .ToArray();
            Assert.Equal(49.64, heights.Min(), 3);
            Assert.Equal(50.36, heights.Max(), 3);
        }

        [Fact]
        public void WordsMovedByDimtedit_StayOneTextEachSideOfTheLeader()
        {
            CadDocument document = Standard(0.09);
            (DxfDimension dimension, _) = Made(document, "<>\\Xbelow", P(100, 250), P(130, 250));

            Run(Session(document), "DIMTEDIT", new[] { dimension.Handle }, P(160, 260));

            DxfMText[] words = Texts(dimension);
            Assert.Equal(2, words.Length);
            Assert.Equal(260.18, words[0].Location.Y, 3);
            Assert.Equal(259.82, words[1].Location.Y, 3);
            Assert.Equal(160.0, dimension.TextPosition.X, 6);
            Assert.Equal(260.0, dimension.TextPosition.Y, 6);

            // Drawn again from what is stored, the same.
            CadCommands.Redraw(dimension);
            words = Texts(dimension);
            Assert.Equal(2, words.Length);
            Assert.Equal(260.18, words[0].Location.Y, 3);
            Assert.Equal(160.0, words[0].Location.X, 6);
        }

        // DIMTEDIT Angle 30: AutoCAD 2021 writes "50.0000\\Pbelow", one text, as of a linear dimension.
        [Fact]
        public void WordsTurnedToAnAngleAreOneTextOfTwoLines()
        {
            CadDocument document = Standard(0.09);
            (DxfDimension dimension, _) = Made(document, "<>\\Xbelow", P(100, 50), P(130, 50));

            Run(Session(document), "DIMTEDIT", new[] { dimension.Handle }, "A", "30");

            DxfMText words = Assert.Single(Texts(dimension));
            Assert.Contains("\\Pbelow", words.Contents);
            Assert.Equal(System.Math.PI / 6.0, words.Rotation, 9);
        }

        // DIMTMOVE 2, the words put at (160, 110), and DIMGAP -0.09: AutoCAD 2021 writes the two at 110.18 and 109.82 with
        // their box about them, and the leader stays.
        [Fact]
        public void FreeWordsAndTheirBoxMoveTogether()
        {
            CadDocument document = Standard(-0.09);
            Set(document, "DIMTMOVE", "2");
            (DxfDimension dimension, _) = Made(document, "<>\\Xbelow", P(100, 100), P(130, 100));

            Run(Session(document), "DIMTEDIT", new[] { dimension.Handle }, P(160, 110));

            DxfMText[] words = Texts(dimension);
            Assert.Equal(2, words.Length);
            Assert.Equal(110.18, words[0].Location.Y, 3);
            Assert.Equal(109.82, words[1].Location.Y, 3);
            double[] box = dimension
                .DimBlock.OfType<DxfLine>()
                .Where(l => l.StartPoint.X > 150.0)
                .SelectMany(l => new[] { l.StartPoint.Y, l.EndPoint.Y })
                .ToArray();
            Assert.Equal(109.64, box.Min(), 3);
            Assert.Equal(110.36, box.Max(), 3);
        }

        [Fact]
        public void ExplodeGivesTheTwoTexts_AndOneUndoTakesTheDimensionBack()
        {
            CadDocument document = Standard(0.09);
            CadCommandSession session = Session(document);
            Run(session, "DIMORDINATE", P(100, 50), "T", "<>\\Xbelow", P(130, 50));
            DxfDimension dimension = document.Database.ModelSpace.OfType<DxfDimension>().Single();

            Run(session, "EXPLODE", new[] { dimension.Handle }, Enter);

            Assert.Equal(2, document.Database.ModelSpace.OfType<DxfMText>().Count(m => !m.IsErased));
            Run(session, "UNDO", "1");
            Assert.DoesNotContain(document.Database.ModelSpace.OfType<DxfMText>(), m => !m.IsErased);
            Assert.Equal(2, Texts(document.Database.ModelSpace.OfType<DxfDimension>().Single(d => !d.IsErased)).Length);
        }
    }
}
