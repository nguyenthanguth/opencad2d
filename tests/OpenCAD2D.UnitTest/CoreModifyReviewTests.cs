using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the second review of the draw and modify commands found: a distance typed in feet and inches at OFFSET, XLINE Offset,
    /// POLYGON, MINSERT and SCALE Reference, WIPEOUT Polyline on a locked layer, EXTEND of an old-style polyline and LENGTHEN's
    /// value asked again. The last three were measured in AutoCAD 2021's console (accoreconsole through standard input).
    /// </summary>
    public sealed class CoreModifyReviewTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument Architectural()
        {
            CadDocument document = Blank();
            document.Database.Lunits = 4;
            return document;
        }

        private static DxfLine AddLine(CadDocument document, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        private static DxfPolyline2d AddHeavy(CadDocument document, bool closed, params double[] xy)
        {
            var points = new List<GeoPoint3>();

            for (int i = 0; i < xy.Length; i += 2)
            {
                points.Add(new GeoPoint3(xy[i], xy[i + 1], 0));
            }

            var heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                points,
                0.0,
                closed,
                0,
                0,
                new double[points.Count]
            );
            document.Database.ModelSpace.AppendEntity(heavy);
            return heavy;
        }

        [Fact]
        public void OffsetTypedInFeetAndInches_IsReadInTheDrawingsUnits()
        {
            CadDocument document = Architectural();
            DxfLine line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "OFFSET", "1'6\"");

            Assert.StartsWith("Select object to offset", session.PromptText, System.StringComparison.Ordinal);
            Run(session, new[] { line.Handle }, P(5, 10));
            DxfLine made = All<DxfLine>(document.ModelSpace).Single(l => l.Handle != line.Handle);
            Near(new GeoPoint3(0, 18, 0), made.StartPoint);
            Near(new GeoPoint3(10, 18, 0), made.EndPoint);
        }

        [Fact]
        public void OffsetsRecentInputEntry_InArchitecturalUnits_IsTakenWhenChosen()
        {
            CadDocument document = Architectural();
            CadCommandSession session = Start(document, "CIRCLE", "5,0", "7", Esc, "OFFSET");

            Assert.Equal(new[] { "0'-7\"", "0'-5\"" }, session.RecentInput);
            Assert.True(session.FeedRecentInput(0));
            Assert.StartsWith("Select object to offset", session.PromptText, System.StringComparison.Ordinal);
        }

        [Fact]
        public void XlineOffsetTypedInFeetAndInches_IsReadInTheDrawingsUnits()
        {
            CadDocument document = Architectural();
            DxfLine line = AddLine(document, 0, 0, 10, 0);

            CadCommandSession session = Start(document, "XLINE", "O", "1'6\"");

            Assert.Equal("Select a line object:", session.PromptText);
            Run(session, new[] { line.Handle }, P(5, 30), Enter);
            DxfXline offset = Assert.Single(All<DxfXline>(document.ModelSpace));
            Assert.Equal(18.0, offset.BasePoint.Y, 9);
        }

        [Fact]
        public void PolygonsRadiusInFeetAndInches_LaysItAsTheSameRadiusInInchesDoes()
        {
            GeoPoint2[] Corners(string radius)
            {
                CadDocument document = Architectural();
                Start(document, "POLYGON", "4", "100,50", "I", radius);
                DxfPolyline polygon = Assert.Single(All<DxfPolyline>(document.ModelSpace));
                return Enumerable.Range(0, polygon.NumberOfVertices).Select(polygon.GetPoint2dAt).ToArray();
            }

            GeoPoint2[] inches = Corners("18");
            GeoPoint2[] feet = Corners("1'6\"");

            Assert.Equal(4, feet.Length);

            for (int i = 0; i < 4; i++)
            {
                Near(inches[i], feet[i]);
            }
        }

        [Fact]
        public void MinsertsSpacings_TypedInFeetAndInches_AreReadInTheDrawingsUnits()
        {
            CadDocument document = Plan();
            document.Database.Lunits = 4;
            CadCommandSession session = Start(document, "MINSERT", "BOX", "100,100");

            if (session.PromptText.StartsWith("Enter X scale factor", System.StringComparison.Ordinal))
            {
                Run(session, "1", Enter);
            }
            else
            {
                Run(session, "1");
            }

            Run(session, "0", "3", "4", "1'6\"", "2'");

            Assert.False(session.IsRunning);
            DxfMInsertBlock array = All<DxfBlockReference>(document.ModelSpace).OfType<DxfMInsertBlock>().Single();
            Assert.Equal(18.0, array.RowSpacing, 9);
            Assert.Equal(24.0, array.ColumnSpacing, 9);
        }

        [Fact]
        public void ScaleReferenceLength_TypedInFeetAndInches_IsReadInTheDrawingsUnits()
        {
            CadDocument document = Architectural();
            DxfLine line = AddLine(document, 0, 0, 10, 0);

            Start(document, "SCALE", new[] { line.Handle }, Enter, P(0, 0), "R", "1'", "24");

            // The reference length is 12 and the new length 24: the line is twice as long.
            Near(new GeoPoint3(20, 0, 0), Entity<DxfLine>(document, line.Handle).EndPoint);
        }

        [Fact]
        public void WipeoutPolylineWithEraseYes_LeavesAPolylineOnALockedLayer_AsAutoCadDoes()
        {
            // AutoCAD 2021: "Erase polyline? Y" on a polyline of a locked layer says "Unable to erase polyline.", makes the
            // wipeout on the current layer and leaves the polyline.
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LOCKED", IsLocked = true });
            DxfPolyline polyline = new DxfPolyline { Layer = "LOCKED", Closed = true };
            polyline.AddVertexAt(0, P(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, P(10, 0), 0, 0, 0);
            polyline.AddVertexAt(2, P(10, 10), 0, 0, 0);
            polyline.AddVertexAt(3, P(0, 10), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(polyline);

            CadCommandSession session = Start(document, "WIPEOUT", "P", new[] { polyline.Handle }, "Y");

            Assert.Contains("Unable to erase polyline.", session.History);
            Assert.NotNull(document.FindEntity(polyline.Handle));
            // The wipeout is made on the current layer, not on the locked one of the polyline.
            Assert.Equal("0", Assert.Single(All<DxfWipeout>(document.ModelSpace)).Layer);
        }

        [Fact]
        public void ExtendAnOpenOldStylePolyline_RunsItsLastSegmentOn_AsAutoCadDoes()
        {
            // AutoCAD 2021: a POLYLINE (0,0)-(10,0)-(10,10) and a line at y 30, EXTEND picked at (10,9): the end goes to (10,30).
            CadDocument document = Blank();
            DxfPolyline2d heavy = AddHeavy(document, false, 0, 0, 10, 0, 10, 10);
            AddLine(document, -10, 30, 30, 30);

            Start(document, "EXTEND", P(10, 9), Enter);

            List<DxfVertex2d> vertices = Entity<DxfPolyline2d>(document, heavy.Handle).ToList();
            Assert.Equal(3, vertices.Count);
            Near(new GeoPoint3(10, 30, 0), Entity<DxfPolyline2d>(document, heavy.Handle).VertexPosition(vertices[2]));
        }

        [Fact]
        public void ExtendAnOpenThreeDPolyline_RunsItsLastSegmentOn_AsAutoCadDoes()
        {
            // AutoCAD 2021: a 3DPOLY (0,-20)-(10,-20)-(10,-10) and a line at y -5, EXTEND picked at (10,-11): the end goes to (10,-5).
            CadDocument document = Blank();
            var corners = new[] { new GeoPoint3(0, -20, 0), new GeoPoint3(10, -20, 0), new GeoPoint3(10, -10, 0) };
            var space = new DxfPolyline3d(DxfPoly3dType.SimplePoly, corners, false);
            document.Database.ModelSpace.AppendEntity(space);
            AddLine(document, -10, -5, 30, -5);

            Start(document, "EXTEND", P(10, -11), Enter);

            Near(new GeoPoint3(10, -5, 0), Entity<DxfPolyline3d>(document, space.Handle).EndPoint);
        }

        [Fact]
        public void LengthenPercentAndTotalWithNoughtOrBelow_SayItAndAskTheValueAgain_AsAutoCadDoes()
        {
            // AutoCAD 2021: "Value must be positive and nonzero." and then "Enter percentage length <100.0000>:" again, for 0
            // and for -5 in turn, and the same at "Specify total length".
            CadDocument document = Blank();
            DxfLine line = AddLine(document, 0, 0, 100, 0);

            CadCommandSession session = Start(document, "LENGTHEN", "P", "0");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Assert.StartsWith("Enter percentage length", session.PromptText, System.StringComparison.Ordinal);
            Run(session, "-5");
            Assert.StartsWith("Enter percentage length", session.PromptText, System.StringComparison.Ordinal);
            Run(session, "150");
            Assert.Equal("Select an object to change or [Undo]:", session.PromptText);
            Run(session, P(10, 0), Enter);
            Near(new GeoPoint3(-50, 0, 0), Entity<DxfLine>(document, line.Handle).StartPoint);

            session = Start(document, "LENGTHEN", "T", "-3");
            Assert.StartsWith("Specify total length", session.PromptText, System.StringComparison.Ordinal);
            Run(session, "140");
            Assert.Equal("Select an object to change or [Undo]:", session.PromptText);
            Run(session, P(90, 0), Enter);
            DxfLine totalled = Entity<DxfLine>(document, line.Handle);
            Assert.Equal(140.0, totalled.StartPoint.DistanceTo(totalled.EndPoint), 9);
        }
    }
}
