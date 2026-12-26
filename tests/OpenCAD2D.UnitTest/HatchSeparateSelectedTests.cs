using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -HATCH Select objects with Create separate hatches on. The expected values are those of AutoCAD 2021's accoreconsole:
    /// an island that AutoCAD flags external (17) is a hatch of its own as well as not being cut from the loop round it. It
    /// does so where the island's first point lies on that loop, or is level with the first point of the circle or ellipse
    /// round it;
    /// concentric circles 15, 10 and 5 make two hatches, two squares one inside the other make one.
    /// </summary>
    public sealed class HatchSeparateSelectedTests
    {
        private static DxfCircle Circle(double x, double y, double r) =>
            new DxfCircle(new GeoPoint3(x, y, 0), new GeoVector3(0, 0, 1), r);

        private static DxfPolyline Square(double x, double y, double s)
        {
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(x, y), 0, 0, 0);
            square.AddVertexAt(1, new GeoPoint2(x + s, y), 0, 0, 0);
            square.AddVertexAt(2, new GeoPoint2(x + s, y + s), 0, 0, 0);
            square.AddVertexAt(3, new GeoPoint2(x, y + s), 0, 0, 0);
            return square;
        }

        // Each hatch as the flags of its loops, the external ones first; the hatches sorted.
        private static string Hatches(params DxfEntity[] objects) => Hatches(1, objects);

        private static string Hatches(int separate, params DxfEntity[] objects)
        {
            CadDocument document = Blank();

            foreach (DxfEntity entity in objects)
            {
                document.Database.ModelSpace.AppendEntity(entity);
            }

            CadCommandSession session = Session(document);
            session.Tolerance = GeometryHelper.Tolerance.Default;
            Run(session, "HPSEPARATE", separate.ToString(CultureInfo.InvariantCulture));
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", "S", "ALL", Enter, Enter);

            var found = new List<string>();

            foreach (DxfHatch hatch in All<DxfHatch>(document.ModelSpace))
            {
                found.Add(
                    string.Join(
                        " ",
                        Enumerable
                            .Range(0, hatch.NumberOfLoops)
                            .Select(i => (int)hatch.GetLoopAt(i).LoopType)
                            .OrderBy(flags => flags == 1 || flags == 17 ? 0 : 1)
                            .ThenBy(flags => flags)
                            .Select(flags => flags.ToString(CultureInfo.InvariantCulture))
                    )
                );
            }

            found.Sort(string.CompareOrdinal);
            return string.Join(" | ", found);
        }

        [Fact]
        public void ACircleLevelWithTheCentreOfTheOneRoundIt_IsAHatchOfItsOwn()
        {
            Assert.Equal("1 | 1 | 17", Hatches(Circle(10, 10, 8), Circle(10, 10, 3), Circle(40, 10, 5)));
            Assert.Equal("1 | 17 | 17", Hatches(Circle(20, 20, 15), Circle(15, 20, 3), Circle(25, 20, 3)));
            Assert.Equal("1 16 | 17 16", Hatches(Circle(20, 20, 15), Circle(20, 20, 10), Circle(20, 20, 5)));
        }

        [Fact]
        public void AnIslandOtherwiseInside_StaysInOneHatch()
        {
            Assert.Equal("1 16", Hatches(Circle(20, 20, 15), Circle(20, 30, 5)));
            Assert.Equal("1 16", Hatches(Square(0, 0, 20), Square(5, 5, 8)));
            Assert.Equal("1 16", Hatches(Square(0, 0, 20), Circle(5, 10, 5)));
        }

        [Fact]
        public void AnIslandStartingOnTheLoopRoundIt_IsExternal()
        {
            Assert.Equal("1 | 17", Hatches(Square(0, 0, 20), Square(0, 5, 8)));
            Assert.Equal("1 17", Hatches(0, Square(0, 0, 20), Square(0, 5, 8)));
            Assert.Equal("1 17", Hatches(0, Square(0, 0, 20), Circle(15, 10, 5)));
        }

        private static DxfEllipse Ellipse(double x, double y, double majorX, double majorY, double ratio) =>
            new DxfEllipse(
                new GeoPoint3(x, y, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(majorX, majorY, 0),
                ratio,
                0,
                2 * System.Math.PI
            );

        private static DxfPolyline Rectangle(double x0, double y0, double x1, double y1)
        {
            var rectangle = new DxfPolyline { Closed = true };
            rectangle.AddVertexAt(0, new GeoPoint2(x0, y0), 0, 0, 0);
            rectangle.AddVertexAt(1, new GeoPoint2(x1, y0), 0, 0, 0);
            rectangle.AddVertexAt(2, new GeoPoint2(x1, y1), 0, 0, 0);
            rectangle.AddVertexAt(3, new GeoPoint2(x0, y1), 0, 0, 0);
            return rectangle;
        }

        [Fact]
        public void EllipsesAreAskedLikeCircles()
        {
            Assert.Equal("1 | 17", Hatches(Circle(50, 50, 40), Ellipse(50, 50, 10, 0, 0.5)));
            Assert.Equal("1 | 17", Hatches(Circle(50, 50, 40), Ellipse(60, 50, 10, 0, 0.5)));
            Assert.Equal("1 | 17", Hatches(Ellipse(50, 50, 40, 0, 0.6), Circle(60, 50, 5)));
            Assert.Equal("1 | 17", Hatches(Ellipse(50, 50, 40, 0, 0.6), Circle(30, 50, 5)));
            // The top of an upright ellipse is where its loop starts: level with that, not with its centre.
            Assert.Equal("1 16", Hatches(Ellipse(50, 50, 0, 40, 0.6), Circle(55, 50, 5)));
            Assert.Equal("1 16", Hatches(Circle(50, 50, 40), Ellipse(50, 50, 0, 10, 0.5)));
        }

        [Fact]
        public void EveryLoopOfAHatchSplitButItsOuterOneIsOutermost()
        {
            Assert.Equal(
                "1 16 16 | 17 16 16",
                Hatches(Circle(50, 50, 40), Circle(50, 50, 20), Circle(50, 50, 10), Circle(50, 50, 5))
            );
        }

        [Theory]
        // A square inside a circle that touches it or crosses it from inside is a hatch of its own where its first
        // corner lies on the circle or is level with its right point; one that only touches it from outside is not.
        [InlineData(90, 50, 80, 40, "1 | 17")]
        [InlineData(80, 50, 90, 40, "1 | 17")]
        [InlineData(90, 50, 98, 58, "1 | 1")]
        public void ASquareTouchingTheCircleRoundIt(double x0, double y0, double x1, double y1, string hatches) =>
            Assert.Equal(hatches, Hatches(Circle(50, 50, 40), Rectangle(x0, y0, x1, y1)));

        // A closed spline through the right, top, left and bottom points of a circle, as SPLINE draws it.
        private static DxfEntity Round(double x, double y, double r)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = GeometryHelper.Tolerance.Default;
            Run(session, "SPLINE", P(x + r, y), P(x, y + r), P(x - r, y), P(x, y - r), "C", Enter);
            return (DxfEntity)Assert.Single(All<DxfSpline>(document.ModelSpace)).Clone();
        }

        // AutoCAD 2021 flags a spline that starts on the loop round it External alone, 1, and one inside it and level 17.
        [Fact]
        public void ASplineStartingOnTheLoopRoundIt_IsNotOutermost()
        {
            Assert.Equal("1 | 1", Hatches(Circle(50, 50, 40), Round(75, 50, 15)));
            Assert.Equal("1 | 1", Hatches(Rectangle(0, 0, 100, 100), Round(85, 50, 15)));
            Assert.Equal("1 | 17", Hatches(Circle(50, 50, 40), Round(35, 50, 15)));
        }

        // An ellipse is level with its first point only where its major axis runs to the right, where AutoCAD 2021 flags
        // the circle inside it; with the axis to the left or turned by 34 degrees it does not.
        [Fact]
        public void AnEllipseWithItsStartNotAtItsRight_HoldsALevelCircle()
        {
            Assert.Equal("1 16", Hatches(Ellipse(50, 50, -30, 0, 0.6), Circle(55, 50, 4)));
        }
    }
}
