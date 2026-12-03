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
    /// Modify command parity fixes against AutoCAD 2021 (FIX-1 wave 2, c-d): OFFSET Multiple Undo, PEDIT Multiple
    /// Join-Undo-Width, STRETCH Window/Previous/locked-layer/CPolygon, and LENGTHEN Total Angle range validation.
    /// </summary>
    public class ModifyCommandsReviewTests
    {
        private static CadDocument Drawing(params string[] entities) =>
            CadDocument.From(TestDrawings.Drawing(string.Empty, string.Empty, entities), "modify-review.dxf");

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void OffsetMultiple_UndoTakesLastOffsetBack_AndReturnsToSelectObjectPrompt()
        {
            CadDocument document = Drawing(TestDrawings.Line(0, 0, 100, 0, handle: "B1"));
            string start = document.Database.ToText();

            CadCommandSession session = Start(document, "OFFSET", "10", P(50, 0), "M", P(50, 5), "U");

            Assert.Equal("Select object to offset or [Exit/Undo] <Exit>:", session.PromptText);
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.DoesNotContain("Cannot offset that object.", session.History);

            Run(session, P(50, 0), P(50, 5), Enter);

            Assert.DoesNotContain("Cannot offset that object.", session.History);
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace).OrderBy(l => l.StartPoint.Y).ToList();
            Assert.Equal(2, lines.Count);
            Near(new GeoPoint3(0, 0, 0), lines[0].StartPoint);
            Near(new GeoPoint3(0, 10, 0), lines[1].StartPoint);
            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.ToText());
        }

        [Fact]
        public void OffsetMultiple_TwoOffsetsThenUndo_KeepsFirstOffsetAndAllowsContinuingFromIt()
        {
            CadDocument document = Drawing(TestDrawings.Line(0, 0, 100, 0, handle: "B1"));

            CadCommandSession session = Start(document, "OFFSET", "10", P(50, 0), "M", P(50, 5), P(50, 25), "U");

            Assert.Equal("Select object to offset or [Exit/Undo] <Exit>:", session.PromptText);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);

            Run(session, P(50, 10), P(50, 25), Enter);

            Assert.DoesNotContain("Cannot offset that object.", session.History);
            List<double> levels = All<DxfLine>(document.ModelSpace)
                .Select(l => Math.Round(l.StartPoint.Y, 9))
                .OrderBy(y => y)
                .ToList();
            Assert.Equal(new[] { 0.0, 10.0, 20.0 }, levels);
        }

        [Fact]
        public void PeditMultiple_JoinThenUndoThenWidth_WidensBothRestoredPolylines()
        {
            CadDocument document = Drawing(
                TestDrawings.Polyline("0", "B1", false, 0, 0, 0, 10, 0, 0),
                TestDrawings.Polyline("0", "B2", false, 10, 0, 0, 20, 0, 0)
            );

            CadCommandSession session = Start(
                document,
                "PEDIT",
                "M",
                new[] { "B1", "B2" },
                Enter,
                "J",
                "0",
                "U",
                "W",
                "5",
                Enter
            );

            Assert.False(session.IsRunning);
            var first = Entity<DxfPolyline>(document, "B1");
            var second = Entity<DxfPolyline>(document, "B2");
            Assert.Equal(5.0, first.ConstantWidth, 9);
            Assert.Equal(5.0, second.ConstantWidth, 9);
        }

        [Fact]
        public void PeditMultiple_JoinThenWidthThenTwoUndosThenWidth_AppliesToBothPolylines()
        {
            CadDocument document = Drawing(
                TestDrawings.Polyline("0", "B1", false, 0, 0, 0, 10, 0, 0),
                TestDrawings.Polyline("0", "B2", false, 10, 0, 0, 20, 0, 0)
            );

            Start(document, "PEDIT", "M", new[] { "B1", "B2" }, Enter, "J", "0", "W", "3", "U", "U", "W", "5", Enter);

            Assert.Equal(5.0, Entity<DxfPolyline>(document, "B1").ConstantWidth, 9);
            Assert.Equal(5.0, Entity<DxfPolyline>(document, "B2").ConstantWidth, 9);
        }

        [Fact]
        public void Stretch_WindowBoxMovesWindowedObjectsWhole_WithoutStretchingVerticesOfCrossedObjects_AndSetsPrevious()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 100, 0, handle: "B1"),
                TestDrawings.Circle(0, 5, 2, handle: "B2")
            );

            CadCommandSession session = Start(
                document,
                "STRETCH",
                "C",
                P(90, -10),
                P(110, 10),
                "W",
                P(-10, -10),
                P(10, 10),
                Enter,
                P(0, 0),
                P(10, 0)
            );

            DxfLine line = Entity<DxfLine>(document, "B1");
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(110, 0, 0), line.EndPoint);
            Near(new GeoPoint3(10, 5, 0), Entity<DxfCircle>(document, "B2").Center);

            // AutoCAD 2021 sets Previous to STRETCH's selection ("2 found").
            Run(session, "MOVE", "P", Enter, P(0, 0), P(0, 20));

            Assert.Contains("2 found", session.History);
            Near(new GeoPoint3(0, 20, 0), Entity<DxfLine>(document, "B1").StartPoint);
            Near(new GeoPoint3(110, 20, 0), Entity<DxfLine>(document, "B1").EndPoint);
            Near(new GeoPoint3(10, 25, 0), Entity<DxfCircle>(document, "B2").Center);
        }

        [Fact]
        public void Stretch_SetsPreviousSelection_SoMovePreviousFindsStretchedObjects()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 100, 0, handle: "B1"),
                TestDrawings.Line(0, 10, 100, 10, handle: "B2")
            );

            CadCommandSession session = Start(
                document,
                "STRETCH",
                "C",
                P(90, -5),
                P(110, 15),
                Enter,
                P(0, 0),
                P(10, 0)
            );
            int before = session.History.Count;
            Run(session, "MOVE", "P", Enter, P(0, 0), P(0, 5));

            Assert.Contains("2 found", session.History.Skip(before));
            Near(new GeoPoint3(0, 5, 0), Entity<DxfLine>(document, "B1").StartPoint);
            Near(new GeoPoint3(110, 5, 0), Entity<DxfLine>(document, "B1").EndPoint);
            Near(new GeoPoint3(0, 15, 0), Entity<DxfLine>(document, "B2").StartPoint);
            Near(new GeoPoint3(110, 15, 0), Entity<DxfLine>(document, "B2").EndPoint);
        }

        [Fact]
        public void Stretch_ImpliedWindowBoxLeftToRight_DoesNotStretchVerticesOfCrossedObjects()
        {
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 100, 0, handle: "B1"),
                TestDrawings.Circle(0, 5, 2, handle: "B2")
            );

            Start(document, "STRETCH", P(110, -10), P(90, 10), P(-10, -10), P(10, 10), Enter, P(0, 0), P(10, 0));

            DxfLine line = Entity<DxfLine>(document, "B1");
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(110, 0, 0), line.EndPoint);
            Near(new GeoPoint3(10, 5, 0), Entity<DxfCircle>(document, "B2").Center);
        }

        [Fact]
        public void Stretch_LineInBothCrossingAndWindowBoxes_KeepsFirstSelectionMode_MatchingAutoCad()
        {
            // AutoCAD 2021 (accoreconsole str_w_and_c): a duplicate box keeps how the object was first selected.
            CadDocument document = Drawing(
                TestDrawings.Line(0, 0, 100, 0, handle: "B1"),
                TestDrawings.Line(0, 30, 100, 30, handle: "B2")
            );

            Start(
                document,
                "STRETCH",
                "C",
                P(90, -10),
                P(110, 10),
                "W",
                P(-10, -10),
                P(110, 10),
                Enter,
                P(0, 0),
                P(10, 0)
            );
            Near(new GeoPoint3(0, 0, 0), Entity<DxfLine>(document, "B1").StartPoint);
            Near(new GeoPoint3(110, 0, 0), Entity<DxfLine>(document, "B1").EndPoint);

            Start(
                document,
                "STRETCH",
                "W",
                P(-10, 20),
                P(110, 40),
                "C",
                P(90, 20),
                P(110, 40),
                Enter,
                P(0, 0),
                P(10, 0)
            );
            Near(new GeoPoint3(10, 30, 0), Entity<DxfLine>(document, "B2").StartPoint);
            Near(new GeoPoint3(110, 30, 0), Entity<DxfLine>(document, "B2").EndPoint);
        }

        [Fact]
        public void Stretch_LockedLayerObjects_WritesJoinedLockedLineRightAfterFound()
        {
            DxfDatabase database = TestDrawings.Drawing(
                TestDrawings.Layer("LK", 1),
                string.Empty,
                TestDrawings.Line(0, 0, 10, 0, "LK", handle: "B1"),
                TestDrawings.Line(0, 5, 10, 5, "LK", handle: "B2")
            );
            database.LayerTable["LK"].IsLocked = true;
            CadDocument document = CadDocument.From(database, "stretch-locked.dxf");

            CadCommandSession session = Start(document, "STRETCH", "C", P(5, -2), P(15, 8));

            Assert.True(session.IsRunning);
            Assert.Equal("Select objects:", session.PromptText);
            int foundIndex = session.History.ToList().IndexOf("2 found");
            Assert.True(foundIndex >= 0);
            Assert.Equal("2 were on a locked layer.", session.History[foundIndex + 1]);
            Assert.DoesNotContain("1 was on a locked layer.", session.History);

            int beforeEnter = session.History.Count;
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("2 were on a locked layer.", session.History.Skip(beforeEnter));
        }

        [Fact]
        public void Stretch_TwoLockedBoxes_WritesLockedLineAfterEachBox()
        {
            DxfDatabase database = TestDrawings.Drawing(
                TestDrawings.Layer("LK", 1),
                string.Empty,
                TestDrawings.Line(0, 0, 10, 0, "LK", handle: "B1"),
                TestDrawings.Line(0, 20, 10, 20, "LK", handle: "B2")
            );
            database.LayerTable["LK"].IsLocked = true;
            CadDocument document = CadDocument.From(database, "stretch-two-locked.dxf");

            CadCommandSession session = Start(document, "STRETCH", "C", P(5, -2), P(15, 2));
            int firstFound = session.History.ToList().IndexOf("1 found");
            Assert.True(firstFound >= 0);
            Assert.Equal("1 was on a locked layer.", session.History[firstFound + 1]);

            int beforeSecond = session.History.Count;
            Run(session, "C", P(5, 18), P(15, 22));
            List<string> secondLines = session.History.Skip(beforeSecond).ToList();
            int secondFound = secondLines.FindIndex(l => l.StartsWith("1 found", StringComparison.Ordinal));
            Assert.True(secondFound >= 0);
            Assert.Equal("1 was on a locked layer.", secondLines[secondFound + 1]);

            int beforeEnter = session.History.Count;
            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(2, session.History.Count(l => l == "1 was on a locked layer."));
            Assert.DoesNotContain("2 were on a locked layer.", session.History.Skip(beforeEnter));
        }

        [Fact]
        public void Stretch_CrossingPolygon_CountsOnlyObjectsCrossingPolygonNotItsBoundingBox()
        {
            // Line B1 lies outside the L-shaped polygon but inside its [0,100]x[0,100] bounding box; B2 crosses it.
            CadDocument document = Drawing(
                TestDrawings.Line(60, 60, 80, 60, handle: "B1"),
                TestDrawings.Line(10, 50, 30, 50, handle: "B2")
            );

            CadCommandSession session = Start(
                document,
                "STRETCH",
                "CP",
                P(0, 0),
                P(100, 0),
                P(100, 20),
                P(20, 20),
                P(20, 100),
                P(0, 100),
                Enter,
                Enter,
                P(0, 0),
                P(0, 10)
            );

            Assert.Contains("1 found", session.History);
            Assert.DoesNotContain("2 found", session.History);
            Near(new GeoPoint3(60, 60, 0), Entity<DxfLine>(document, "B1").StartPoint);
            Near(new GeoPoint3(80, 60, 0), Entity<DxfLine>(document, "B1").EndPoint);
            Near(new GeoPoint3(10, 60, 0), Entity<DxfLine>(document, "B2").StartPoint);
            Near(new GeoPoint3(30, 50, 0), Entity<DxfLine>(document, "B2").EndPoint);
        }

        [Fact]
        public void LengthenTotalAngle_RefusesValuesOutsideOpenRangeZeroTo360_AndAsksAgain()
        {
            var database = new DxfDatabase("AC1027");
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, Math.PI / 2);
            database.ModelSpace.AppendEntity(arc);
            CadDocument document = CadDocument.From(database, "lengthen-angle.dxf");

            CadCommandSession session = Start(document, "LENGTHEN", "T", "A");
            Assert.Equal("Specify total angle <57.2958>:", session.PromptText);

            foreach (string bad in new[] { "-10", "0", "360", "400" })
            {
                int before = session.History.Count;
                Run(session, bad);
                Assert.Contains("Value must be greater than 0 and less than 360.", session.History.Skip(before));
                Assert.Equal("Specify total angle <57.2958>:", session.PromptText);
            }

            Run(session, "180");
            Assert.Equal("Select an object to change:", session.PromptText);
            Run(session, P(1, 10), Enter);

            DxfArc changed = Entity<DxfArc>(document, arc.Handle);
            Assert.Equal(0.0, changed.StartAngle, 9);
            Assert.Equal(Math.PI, changed.EndAngle, 9);
        }

        [Fact]
        public void LengthenTotalAngle_WithAngdirClockwise_RefusesPositiveTurnAndReasks_MatchingAutoCad()
        {
            var database = new DxfDatabase("AC1027") { Angdir = true };
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), 10, 0, Math.PI / 2);
            database.ModelSpace.AppendEntity(arc);
            CadDocument document = CadDocument.From(database, "lengthen-angdir.dxf");

            CadCommandSession session = Start(document, "LENGTHEN", "T", "A", "45");

            Assert.Contains("Value must be greater than 0 and less than 360.", session.History);
            Assert.Equal("Specify total angle <57.2958>:", session.PromptText);

            Run(session, "-45", P(1, 10), Enter);
            Assert.Equal(Math.PI / 4, Entity<DxfArc>(document, arc.Handle).TotalAngle, 9);
        }
    }
}
