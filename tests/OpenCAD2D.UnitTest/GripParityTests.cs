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
    /// Audit60 rows H1 and H8 in Core: all 12 GRIP* system variables and CENTERMT registered in OpenCAD2D.Core with
    /// AutoCAD 2021 ranges, defaults, App storage, undo without modifying the drawing, GRIPS 0/1/2 filtering, and
    /// locked-layer entities showing no grips and never hanging GRIP edit.
    /// </summary>
    public sealed class GripParityTests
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
        [InlineData("GRIPBLOCK", 0, 0, 1, -1, 2, 1, "Requires 0 or 1 only.")]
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
            Assert.False(LispSet(session, name, belowMin));
            Assert.False(LispSet(session, name, aboveMax));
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
        public void H8_LockedLayerObject_ShowsNoGrips_AndCannotStartOrHangGripEdit()
        {
            var database = new DxfDatabase("AC1027");
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "L1", IsLocked = true });
            var lockedLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "L1" };
            database.ModelSpace.AppendEntity(lockedLine);

            CadDocument document = CadDocument.From(database, "locked.dxf");
            CadCommandSession session = StartSession(document);
            document.Selection.Set(new[] { lockedLine.Handle });

            // AutoCAD 2021: an object on a locked layer displays no grips and cannot start a grip edit.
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
