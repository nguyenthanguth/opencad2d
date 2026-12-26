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
        [InlineData("DIMLINEAR")]
        [InlineData("DIMALIGNED")]
        [InlineData("DIMANGULAR")]
        [InlineData("DIMARC")]
        public void TheWordsPutAtThePointAreWrittenAsTheStyleWritesThem(string command)
        {
            string[] words = new[] { "0", "1" }
                .Select(upt =>
                {
                    CadDocument document = Placed(out CadCommandSession session);
                    Run(session, "DIMUPT", upt);
                    Run(session, "DIMDEC", "1", "DIMADEC", "1", "DIMZIN", "0", "DIMLFAC", "2", "DIMPOST", "<> mm");

                    if (command == "DIMARC")
                    {
                        Run(session, "ARC", "C", P(0, 0), P(30, 0), "A", "90");
                        Run(session, command, new[] { All<DxfArc>(document.ModelSpace).Single().Handle }, P(28, 28));
                    }
                    else if (command == "DIMANGULAR")
                    {
                        Run(session, command, Enter, P(0, 0), P(40, 0), P(25, 30), P(45, 5));
                    }
                    else
                    {
                        Run(session, command, P(0, 0), P(40, 30), P(0, 45));
                    }

                    DxfDimension made = Assert.Single(All<DxfDimension>(document.ModelSpace));
                    return Assert.Single(made.DimBlock.OfType<DxfMText>()).Contents;
                })
                .ToArray();

            Assert.Equal(words[0], words[1]);
        }

        [Theory]
        [InlineData("90", 40.0, 8.0, 20.396, 35.327)]
        [InlineData("90", 45.0, -10.0, -46.098, 0.0)]
        [InlineData("90", -10.0, 45.0, 0.0, -46.098)]
        [InlineData("60", 42.0, 10.0, 34.581, 25.848)]
        public void AnArcLengthsArcPointByWords_IsTwoThirdsOrAThirdAlongTheArcMeasured_MadeOrEdited(
            string angle,
            double x,
            double y,
            double arcX,
            double arcY
        )
        {
            foreach (string upt in new[] { "1", "0" })
            {
                CadDocument document = Placed(out CadCommandSession session);
                Run(session, "DIMUPT", upt);
                Run(session, "ARC", "C", P(0, 0), P(30, 0), "A", angle);
                Run(session, "DIMARC", new[] { All<DxfArc>(document.ModelSpace).Single().Handle }, P(x, y));

                if (upt == "0")
                {
                    DxfDimension made = Assert.Single(All<DxfDimension>(document.ModelSpace));
                    Run(session, "DIMTEDIT", new[] { made.Handle }, P(x, y));
                }

                Check(document, arcX, arcY, x, y);
            }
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
