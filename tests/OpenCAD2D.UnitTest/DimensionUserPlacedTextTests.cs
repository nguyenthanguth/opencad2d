using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIMUPT when a dimension is made, against AutoCAD 2021's (probe c8 u1 in accoreconsole): the point that places the
    /// dimension line places the words too, DIMSCALE 1, words and arrowheads 2.5, DIMTAD 1.
    /// </summary>
    public class DimensionUserPlacedTextTests
    {
        private static CadDocument Placed(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMSCALE", "1"),
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMGAP", "0.625"),
                    ("DIMEXO", "0.625"),
                    ("DIMEXE", "1.25"),
                    ("DIMTAD", "1"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMATFIT", "3"),
                    ("DIMTMOVE", "0"),
                    ("DIMUPT", "1"),
                }
            )
            {
                Run(session, name, value);
            }

            return document;
        }

        private static void Check(CadDocument document, double arcX, double arcY, double x, double y)
        {
            DxfDimension made = Assert.Single(All<DxfDimension>(document.ModelSpace));
            GeoPoint3 line = made switch
            {
                DxfRotatedDimension rotated => rotated.DimLinePoint,
                DxfAlignedDimension aligned => aligned.DimLinePoint,
                DxfPoint3AngularDimension three => three.ArcPoint,
                DxfArcDimension length => length.ArcPoint,
                _ => default,
            };
            Assert.False(made.UsingDefaultTextPosition);
            Assert.Equal(x, made.TextPosition.X, 3);
            Assert.Equal(y, made.TextPosition.Y, 3);
            Assert.Equal(arcX, line.X, 3);
            Assert.Equal(arcY, line.Y, 3);
        }

        [Theory]
        [InlineData(8.0, 15.0, 16.875)]
        [InlineData(55.0, 15.0, 16.875)]
        [InlineData(-30.0, -10.0, -8.125)]
        public void ALinearDimensionsWordsStandWhereItsLineWasPlaced(double x, double y, double words)
        {
            CadDocument document = Placed(out CadCommandSession session);
            Run(session, "DIMLINEAR", P(0, 0), P(40, 0), P(x, y));

            Check(document, 40, y, x, y);
            DxfMText drawn = Assert.Single(
                Assert.Single(All<DxfDimension>(document.ModelSpace)).DimBlock.OfType<DxfMText>()
            );
            Assert.Equal(x, drawn.Location.X, 3);
            Assert.Equal(words, drawn.Location.Y, 3);
        }

        [Fact]
        public void AnAlignedDimensionsWordsStandAtThePoint()
        {
            CadDocument document = Placed(out CadCommandSession session);
            Run(session, "DIMALIGNED", P(0, 0), P(40, 30), P(0, 15));

            Check(document, 32.8, 39.6, 0, 15);
        }

        [Theory]
        [InlineData(45.0, 5.0, 37.772, 24.966)]
        [InlineData(40.0, -15.0, -38.219, 19.086)]
        public void AnAnglesWordsStandAtThePoint_ItsArcPointTwoThirdsOrAThirdRound(
            double x,
            double y,
            double arcX,
            double arcY
        )
        {
            CadDocument document = Placed(out CadCommandSession session);
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(40, 0), P(25, 30), P(x, y));

            Check(document, arcX, arcY, x, y);
        }

        [Theory]
        [InlineData(40.0, 8.0, 20.396, 35.327)]
        [InlineData(28.0, 28.0, 34.293, 19.799)]
        public void AnArcLengthsWordsStandAtThePoint(double x, double y, double arcX, double arcY)
        {
            CadDocument document = Placed(out CadCommandSession session);
            Run(session, "ARC", "C", P(0, 0), P(30, 0), "A", "90");
            Run(session, "DIMARC", new[] { All<DxfArc>(document.ModelSpace).Single().Handle }, P(x, y));

            Check(document, arcX, arcY, x, y);
        }
    }
}
