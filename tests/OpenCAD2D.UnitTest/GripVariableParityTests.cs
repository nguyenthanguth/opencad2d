using System;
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
    /// Audit60 rows H1 and H8 in Core: 11 GRIP* system variables (GRIPBLOCK belongs to gp60a) and CENTERMT registered in
    /// OpenCAD2D.Core with AutoCAD 2021 ranges, defaults, App storage, undo without modifying the drawing, GRIPS 0/1/2
    /// filtering with one consistent index space, and locked-layer entities showing no grips and never hanging GRIP edit.
    /// </summary>
    public sealed class GripVariableParityTests
    {
        private static CadCommandSession StartSession(CadDocument document = null)
        {
            CadCommandSession session = Session(document ?? Blank());
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static object LispGet(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).ValueForLisp(session);

        private static bool LispSet(CadCommandSession session, string name, object value) =>
            session.Registry.FindVariable(name).SetFromLisp(session, value);

        [Theory]
        [InlineData("GRIPS", 2, 0, 2, -1, 3, 1, "Requires an integer between 0 and 2.")]
        [InlineData("GRIPOBJLIMIT", 100, 0, 32767, -1, 32768, 25, "Requires an integer between 0 and 32767.")]
        [InlineData("GRIPSUBOBJMODE", 1, 0, 3, -1, 4, 2, "Requires an integer between 0 and 3.")]
        [InlineData("GRIPMULTIFUNCTIONAL", 3, 0, 3, -1, 4, 2, "Requires an integer between 0 and 3.")]
        [InlineData("GRIPSIZE", 5, 1, 255, 0, 256, 10, "Requires an integer between 1 and 255.")]
        [InlineData("GRIPCOLOR", 150, 1, 255, 0, 256, 3, "Requires an integer between 1 and 255.")]
        [InlineData("GRIPHOT", 12, 1, 255, 0, 256, 1, "Requires an integer between 1 and 255.")]
        [InlineData("GRIPHOVER", 11, 1, 255, 0, 256, 5, "Requires an integer between 1 and 255.")]
        [InlineData("GRIPCONTOUR", 251, 1, 255, 0, 256, 7, "Requires an integer between 1 and 255.")]
        [InlineData("GRIPDYNCOLOR", 140, 1, 255, 0, 256, 30, "Requires an integer between 1 and 255.")]
        [InlineData("GRIPTIPS", 1, 0, 1, -1, 2, 0, "Requires 0 or 1 only.")]
        [InlineData("CENTERMT", 0, 0, 1, -1, 2, 1, "Requires 0 or 1 only.")]
        public void H1_GripAndCenterMtVariables_AreRegisteredInCoreWithAutoCadDefaultsBoundsStorageAndUndo(
            string name,
            int expectedDefault,
            int minValue,
            int maxValue,
            int belowMin,
            int aboveMax,
            int newValue,
            string refusal
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);

            CadSystemVariable variable = session.Registry.FindVariable(name);
            Assert.NotNull(variable);
            Assert.Equal(CadVariableKind.Integer, variable.Kind);
            Assert.Equal(CadVariableStorage.App, variable.Storage);
            Assert.False(variable.IsInDrawing);
            Assert.Equal(expectedDefault, LispGet(session, name));
            Assert.False(string.IsNullOrWhiteSpace(variable.Description));

            // Direct variable prompt: out-of-range refused with AutoCAD's exact message, then valid value accepted.
            Run(session, name);
            Assert.Equal("Enter new value for " + name + " <" + expectedDefault + ">:", session.PromptText);
            Run(session, belowMin.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(session.IsRunning);
            Assert.Equal(refusal, session.History.Last());
            Run(session, aboveMax.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.True(session.IsRunning);
            Assert.Equal(refusal, session.History.Last());
            Run(session, newValue.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.False(session.IsRunning);
            Assert.Equal(newValue, LispGet(session, name));
            Assert.False(document.IsModified);

            // Undo restores the default without dirtying the drawing (DBMOD=0 in AutoCAD 2021).
            Assert.True(document.CanUndo);
            Run(session, "U");
            Assert.Equal(expectedDefault, LispGet(session, name));
            Assert.False(document.IsModified);

            // Boundary values accepted via AutoLISP setvar and out-of-range rejected.
            Assert.True(LispSet(session, name, minValue));
            Assert.Equal(minValue, LispGet(session, name));
            Assert.True(LispSet(session, name, maxValue));
            Assert.Equal(maxValue, LispGet(session, name));
            // AutoCAD 2021 (accoreconsole): setvar takes any int16 of GRIPS where SETVAR refuses it, and keeps it.
            Assert.Equal(name == "GRIPS", LispSet(session, name, belowMin));
            Assert.Equal(name == "GRIPS", LispSet(session, name, aboveMax));
            Assert.False(document.IsModified);
        }

        [Fact]
        public void H1_GripsSystemVariable_HidesAllGripsAtZero_AndHidesPolylineMidpointsAtOne()
        {
            var database = new DxfDatabase("AC1027");
            var polyline = new DxfPolyline { Closed = false };
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            polyline.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            database.ModelSpace.AppendEntity(polyline);

            var line = new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(50, 50, 0));
            database.ModelSpace.AppendEntity(line);

            CadDocument document = CadDocument.From(database, "grips.dxf");
            CadCommandSession session = StartSession(document);

            // GRIPS = 2 (default): 3 vertices + 2 segment midpoints = 5 grips on polyline, 3 on line.
            IReadOnlyList<CadGrip> gripsAtTwo = CadGrips.Shown(document, polyline);
            Assert.Equal(5, gripsAtTwo.Count);
            Assert.Equal(2, gripsAtTwo.Count(g => g.Kind == CadGripKind.SegmentMiddle));
            Assert.Equal(3, CadGrips.Shown(document, line).Count);

            // GRIPS = 1: vertex grips remain, segment-midpoint grips are omitted; line still keeps its 3 grips.
            Run(session, "GRIPS", "1");
            IReadOnlyList<CadGrip> gripsAtOne = CadGrips.Shown(document, polyline);
            Assert.Equal(3, gripsAtOne.Count);
            Assert.All(gripsAtOne, g => Assert.Equal(CadGripKind.Vertex, g.Kind));
            Assert.Equal(3, CadGrips.Shown(document, line).Count);

            // GRIPS = 0: all grips are hidden and StartGripEdit refuses to start.
            Run(session, "GRIPS", "0");
            Assert.Empty(CadGrips.Shown(document, polyline));
            Assert.Empty(CadGrips.Shown(document, line));
            Assert.False(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 0) }));
        }

        [Fact]
        public void H1_RevCloudWithGripsOne_UsesConsistentIndicesAcrossShownStartGripEditMoveRotateAndDrag()
        {
            CadDocument document = Blank();
            CadCommandSession session = StartSession(document);
            Run(session, "REVCLOUDARCVARIANCE", "0", "REVCLOUDAPPROXARCLEN", "10", "REVCLOUD", P(0, 0), P(60, 40));
            Run(session, "REVCLOUDGRIPS", "1", "GRIPS", "1");

            DxfPolyline cloud = All<DxfPolyline>(document.ModelSpace).Last();
            string handle = cloud.Handle;
            IReadOnlyList<CadGrip> shown = CadGrips.Shown(document, cloud);
            Assert.Equal(4, shown.Count);
            Assert.All(shown, g => Assert.Equal(CadGripKind.Vertex, g.Kind));
            Near(P(0, 0), shown[0].Point, 1E-6);
            Near(P(0, 40), shown[1].Point, 1E-6);
            Near(P(60, 40), shown[2].Point, 1E-6);
            Near(P(60, 0), shown[3].Point, 1E-6);

            // Every corner's shown index starts a grip edit with that exact corner as its base point.
            foreach (CadGrip corner in shown)
            {
                Assert.True(
                    session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, corner.Index) }),
                    "StartGripEdit refused corner grip " + corner.Index + " at " + corner.Point
                );
                Assert.True(session.Prompt.BasePoint.HasValue);
                Near(corner.Point, session.Prompt.BasePoint.Value, 1E-6);
                Run(session, Esc);
            }

            // Hidden segment midpoint indices cannot start a grip edit or drag.
            Assert.False(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, 1) }));
            Assert.True(document.GripDrag(handle, 1, P(10, 20)).Refused);

            // MOVE from corner (0, 40) to (10, 40) shifts the cloud by (+10, 0), not from (60, 40).
            CadGrip topLeft = shown[1];
            document.Selection.Set(new[] { handle });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, topLeft.Index) }));
            Run(session, Enter, P(10, 40));
            Assert.False(session.IsRunning);
            IReadOnlyList<CadGrip> afterMove = CadGrips.Shown(document, document.FindEntity(handle));
            Near(P(10, 0), afterMove[0].Point, 1E-6);
            Near(P(10, 40), afterMove[1].Point, 1E-6);
            Near(P(70, 40), afterMove[2].Point, 1E-6);
            Near(P(70, 0), afterMove[3].Point, 1E-6);

            // Undo MOVE, then ROTATE 90 degrees about corner (0, 40): (0, 40) stays fixed and (0, 0) goes to (40, 40).
            Run(session, "U");
            document.Selection.Set(new[] { handle });
            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, topLeft.Index) }));
            Run(session, "RO", "90");
            Assert.False(session.IsRunning);
            IReadOnlyList<CadGrip> afterRotate = CadGrips.Shown(document, document.FindEntity(handle));
            Near(P(40, 40), afterRotate[0].Point, 1E-5);
            Near(P(0, 40), afterRotate[1].Point, 1E-5);

            // Undo ROTATE, then GripDrag on corner (60, 40) using its shown Index matches the exact result at GRIPS = 2.
            Run(session, "U");
            CadGrip topRight = CadGrips.Shown(document, document.FindEntity(handle))[2];
            Assert.Equal(4, topRight.Index);
            Assert.True(document.GripDrag(handle, topRight.Index, P(80, 50)).Succeeded);
            var drawnAtGripsOne = (DxfPolyline)document.FindEntity(handle);
            List<GeoPoint2> verticesAtOne = Enumerable
                .Range(0, drawnAtGripsOne.NumberOfVertices)
                .Select(drawnAtGripsOne.GetPoint2dAt)
                .ToList();

            Run(session, "U", "GRIPS", "2");
            Assert.True(document.GripDrag(handle, 4, P(80, 50)).Succeeded);
            var drawnAtGripsTwo = (DxfPolyline)document.FindEntity(handle);
            Assert.Equal(verticesAtOne.Count, drawnAtGripsTwo.NumberOfVertices);

            for (int i = 0; i < verticesAtOne.Count; i++)
            {
                Near(verticesAtOne[i], drawnAtGripsTwo.GetPoint2dAt(i), 1E-9);
            }
        }

        [Fact]
        public void H8_LockedLayerObject_ShowsNoGrips_AndCannotStartOrHangGripEdit()
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1", IsLocked = true });
            var lockedLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "L1" };
            database.ModelSpace.AppendEntity(lockedLine);

            CadDocument document = CadDocument.From(database, "locked.dxf");
            CadCommandSession session = StartSession(document);
            document.Selection.Set(new[] { lockedLine.Handle });

            // Objects on a locked layer display no grips and cannot start a grip edit.
            Assert.Empty(CadGrips.Shown(document, lockedLine));
            Assert.False(session.StartGripEdit(new[] { new KeyValuePair<string, int>(lockedLine.Handle, 0) }));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void H8_GripEditMove_DoesNotHangWhenLayerIsLockedBeforeTransform()
        {
            var database = new DxfDatabase("AC1027");
            var layer = new DxfLayerTableRecord { Name = "L1", IsLocked = false };
            database.LayerTable.Add(layer);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "L1" };
            database.ModelSpace.AppendEntity(line);

            CadDocument document = CadDocument.From(database, "locked-mid.dxf");
            CadCommandSession session = StartSession(document);
            document.Selection.Set(new[] { line.Handle });

            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 0) }));
            // Lock the layer while the grip edit is active, then switch to MOVE and supply a point.
            layer.IsLocked = true;
            Run(session, Enter);
            Assert.Contains("** MOVE **", session.History);
            Run(session, P(20, 0));

            // Must terminate cleanly rather than looping "** MOVE **" forever, and leave the locked line unmoved.
            Assert.False(session.IsRunning);
            Assert.Equal(0.0, line.StartPoint.X, 9);
            Assert.Equal(10.0, line.EndPoint.X, 9);
        }
    }
}
