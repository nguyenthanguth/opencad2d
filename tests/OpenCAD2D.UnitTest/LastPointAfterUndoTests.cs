using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// U in the commands that ask a run of points puts the last point (LASTPOINT) back at the vertex left, so that a relative
    /// point typed next, @5,0, goes on from it and not from the vertex taken back: -HATCH draW boundary, 3DPOLY, MLINE, LEADER,
    /// WIPEOUT and XCLIP's Polygonal, as LINE and PLINE do (finding CMD-05; AutoCAD measured for LINE and PLINE only).
    /// </summary>
    public class LastPointAfterUndoTests
    {
        private static void AssertLastPointIs(GeoPoint2 expected, CadCommandSession session)
        {
            Near(expected, session.LastPoint);
        }

        [Fact]
        public void HatchDrawBoundary_Undo_PutsTheLastPointBack()
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = GeometryHelper.Tolerance.Default;

            Run(session, "-HATCH", "W", "N", P(10, 10), P(60, 10), P(60, 60), "U");

            AssertLastPointIs(P(60, 10), session);
        }

        [Fact]
        public void Pline3d_Undo_PutsTheLastPointBack()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "3DPOLY", P(0, 0), P(10, 0), P(10, 10), "U");

            AssertLastPointIs(P(10, 0), session);
        }

        [Fact]
        public void Mline_Undo_PutsTheLastPointBack()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "MLINE", P(0, 0), P(10, 0), P(10, 10), "U");

            AssertLastPointIs(P(10, 0), session);
        }

        [Fact]
        public void Leader_Undo_PutsTheLastPointBack()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "LEADER", P(0, 0), P(10, 10), P(20, 10), "U");

            AssertLastPointIs(P(10, 10), session);
        }

        [Fact]
        public void Wipeout_Undo_PutsTheLastPointBack()
        {
            CadCommandSession session = Session(Blank());

            Run(session, "WIPEOUT", P(0, 0), P(10, 0), P(10, 10), "U");

            AssertLastPointIs(P(10, 0), session);
        }

        [Fact]
        public void XclipPolygonal_Undo_PutsTheLastPointBack()
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "B" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 100, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            CadCommandSession session = Session(CadDocument.From(database, "xclip.dxf"));

            Run(
                session,
                "XCLIP",
                new[] { insert.Handle },
                Enter,
                "New boundary",
                "Polygonal",
                P(10, 10),
                P(60, 10),
                P(60, 60),
                "U"
            );

            AssertLastPointIs(P(60, 10), session);
        }
    }
}
