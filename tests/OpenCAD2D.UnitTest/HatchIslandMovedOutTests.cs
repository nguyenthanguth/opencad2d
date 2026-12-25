using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The path type flags (group 92) AutoCAD 2021 gives the loops of an associative hatch whose islands are moved, measured by
    /// accoreconsole: a loop gone outside every other is external (1), one come inside another loses it, and the depth says which
    /// is outermost (16).
    /// </summary>
    public sealed class HatchIslandMovedOutTests
    {
        private static (CadDocument Doc, CadCommandSession Session, DxfHatch Hatch) Nested()
        {
            var database = new DxfDatabase("AC1027");

            foreach ((double x0, double x1) in new[] { (0.0, 100.0), (20.0, 80.0) })
            {
                var square = new DxfPolyline { Closed = true };
                square.AddVertexAt(0, new GeoPoint2(x0, x0), 0.0, 0.0, 0.0);
                square.AddVertexAt(1, new GeoPoint2(x1, x0), 0.0, 0.0, 0.0);
                square.AddVertexAt(2, new GeoPoint2(x1, x1), 0.0, 0.0, 0.0);
                square.AddVertexAt(3, new GeoPoint2(x0, x1), 0.0, 0.0, 0.0);
                square.Closed = true;
                database.ModelSpace.AppendEntity(square);
            }

            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 10.0));
            CadDocument document = CadDocument.From(database, "islands.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-HATCH", P(10, 10), Enter);
            return (document, session, Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>()));
        }

        private static int[] Flags(DxfHatch hatch) =>
            Enumerable.Range(0, hatch.NumberOfLoops).Select(i => (int)hatch.LoopTypeAt(i)).ToArray();

        private static string Move(CadDocument document, CadCommandSession session, DxfEntity what, double dx)
        {
            Run(session, "MOVE", new[] { what.Handle }, Enter, P(0, 0), P(dx, 0));
            return what.Handle;
        }

        [Fact]
        public void AMiddleLoopMovedOutAndBack_ChangesTheFlagsAsAutoCadDoes()
        {
            (CadDocument document, CadCommandSession session, DxfHatch hatch) = Nested();
            DxfPolyline middle = document.ModelSpace.Block.OfType<DxfPolyline>().Skip(1).First();
            Assert.Equal(new[] { 7, 22, 6 }, Flags(hatch));

            Move(document, session, middle, 200);
            Assert.True(hatch.Associative);
            Assert.Equal(new[] { 7, 7, 22 }, Flags(hatch));

            Move(document, session, middle, -200);
            Assert.Equal(new[] { 7, 22, 6 }, Flags(hatch));
        }

        [Fact]
        public void AnInnerLoopMovedOut_IsExternal()
        {
            (CadDocument document, CadCommandSession session, DxfHatch hatch) = Nested();
            DxfCircle inner = document.ModelSpace.Block.OfType<DxfCircle>().Single();

            Move(document, session, inner, 200);

            Assert.True(hatch.Associative);
            Assert.Equal(new[] { 7, 22, 7 }, Flags(hatch));
            Assert.Equal(100.0 * 100.0 - 60.0 * 60.0 + System.Math.PI * 100.0, hatch.Area, 3);
        }

        [Fact]
        public void AnOuterLoopMovedOffItsIsland_LeavesTheIslandExternalAndOutermost()
        {
            var database = new DxfDatabase("AC1027");
            var square = new DxfPolyline { Closed = true };
            square.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            square.AddVertexAt(1, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            square.AddVertexAt(2, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            square.AddVertexAt(3, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            square.Closed = true;
            database.ModelSpace.AppendEntity(square);
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 10.0));
            CadDocument document = CadDocument.From(database, "island.dxf");
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-HATCH", P(10, 10), Enter);
            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());

            Move(document, session, square, 200);

            Assert.True(hatch.Associative);
            Assert.Equal(new[] { 7, 23 }, Flags(hatch));
        }
    }
}
