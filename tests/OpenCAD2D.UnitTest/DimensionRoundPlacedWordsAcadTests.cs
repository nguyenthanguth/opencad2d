using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The lines of a radius and a jogged radius whose words DIMTEDIT put somewhere, as AutoCAD 2021 draws them; the circle has
    /// radius 20 about the origin, the words "40.00" are 2.5 high with a gap of 0.625 and arrowheads of 2.5.
    /// </summary>
    public class DimensionRoundPlacedWordsAcadTests
    {
        private static DxfDimension Placed(string command, double x, double y, int atfit, double mark)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtmove = 0;
            style.Dimatfit = atfit;
            style.Dimcen = mark;
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 20);
            document.ModelSpace.Block.AppendEntity(circle);

            if (command == "DIMJOGGED")
            {
                Run(
                    session,
                    command,
                    new[] { circle.Handle },
                    new GeoPoint2(-20, -30),
                    "Text",
                    "40.00",
                    new GeoPoint2(30, 30),
                    new GeoPoint2(5, 5)
                );
            }
            else
            {
                Run(session, command, new[] { circle.Handle }, "Text", "40.00", new GeoPoint2(30, 30));
            }

            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Run(session, "DIMTEDIT", new[] { dimension.Handle }, new GeoPoint2(x, y));
            return dimension;
        }

        private static void HasLine(DxfDimension dimension, double x1, double y1, double x2, double y2)
        {
            Assert.Contains(dimension.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                Near(l.StartPoint, x1, y1) && Near(l.EndPoint, x2, y2)
                || Near(l.StartPoint, x2, y2) && Near(l.EndPoint, x1, y1)
            );
        }

        private static bool Near(GeoPoint3 point, double x, double y) =>
            System.Math.Abs(point.X - x) < 0.01 && System.Math.Abs(point.Y - y) < 0.01;

        [Fact]
        public void WordsPutPastTheRimUnderDimatfit2KeepTheLineInsideFromTheCentreWithNoCentreMark()
        {
            DxfDimension radius = Placed("DIMRADIUS", 30, 40, 2, 2.5);
            HasLine(radius, 0, 0, 10.5, 14);
            Assert.DoesNotContain(radius.DimBlock.OfType<DxfLine>().Where(l => !l.IsErased), l =>
                Near(l.StartPoint, -2.5, 0) || Near(l.StartPoint, 0, -2.5)
            );
        }

        [Fact]
        public void DimteditTurnsAJoggedRadiusToThePointAndKeepsTheWordsInsideTheArc()
        {
            var jogged = (DxfRadialDimensionLarge)Placed("DIMJOGGED", 30, 40, 3, 0.0);
            Assert.Equal(12.0, jogged.ChordPoint.X, 3);
            Assert.Equal(16.0, jogged.ChordPoint.Y, 3);
            Assert.Equal(7.5, jogged.TextPosition.X, 3);
            Assert.Equal(10.0, jogged.TextPosition.Y, 3);
            HasLine(jogged, -20, -30, 26.0044, -1.2556);
            HasLine(jogged, -4.1752, -5.567, 26.0044, -1.2556);
            HasLine(jogged, -4.1752, -5.567, 10.5, 14);
        }

        [Fact]
        public void DimteditOfAJoggedRadiusLeavesWordsAlreadyInsideWhereTheyArePut()
        {
            var jogged = (DxfRadialDimensionLarge)Placed("DIMJOGGED", 6, 3, 3, 0.0);
            Assert.Equal(6.0, jogged.TextPosition.X, 3);
            Assert.Equal(3.0, jogged.TextPosition.Y, 3);
            Assert.Equal(17.8885, jogged.ChordPoint.X, 0.001);
        }
    }
}
