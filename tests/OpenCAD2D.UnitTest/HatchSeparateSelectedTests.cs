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
    /// does so where the island's first point lies on that loop, or where that loop is a circle and the island's first point
    /// is level with its centre; concentric circles 15, 10 and 5 make two hatches, two squares one inside the other make one.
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
    }
}
