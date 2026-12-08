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
    /// AutoCAD 2021 inquiry parity (audit50 rows 7, 10, 11 and 13): DBLIST, DIST Multiple points and LASTPOINT,
    /// AREA Arc/Length/CLose/Undo while picking points, MEASUREGEOM Volume, remembered option, ARea eXit, Radius loop
    /// and Angle prompt, and STATUS Gcenter / OSMODE F3 bit 16384.
    /// </summary>
    public class InquiryParityIn50cTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void DbListListsEveryEntityInModelThenPaperSpace_AndWritesNothingWhenEmpty()
        {
            CadDocument empty = Blank();
            CadCommandSession emptySession = Start(empty);
            int beforeEmpty = emptySession.History.Count;
            Run(emptySession, "DBLIST");
            Assert.False(emptySession.IsRunning);
            Assert.Equal(beforeEmpty + 1, emptySession.History.Count);

            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "LINE", "0,0", "10,0", Enter);
            Run(session, "CTAB", "Layout1");
            Run(session, "CIRCLE", "2,2", "1");
            Run(session, "CTAB", "Model");
            Run(session, "CIRCLE", "50,0", "5");

            int mark = session.History.Count;
            Run(session, "DBLIST");
            string[] listed = session.History.Skip(mark).ToArray();

            int modelLine = Array.FindIndex(listed, l => l.Contains("LINE") && l.Contains("Layer: \"0\""));
            int modelCircle = Array.FindIndex(listed, l => l.Contains("radius    5.0000"));
            int paperCircle = Array.FindIndex(listed, l => l.Contains("radius    1.0000"));
            Assert.True(modelLine >= 0 && modelCircle > modelLine, string.Join("\n", listed));
            Assert.True(paperCircle > modelCircle, string.Join("\n", listed));
            Assert.Contains(listed, l => l.Contains("Space: Model space"));
            Assert.Contains(listed, l => l.Contains("Space: Paper space"));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void DistMultiplePoints_MeasuresStraightLengthArcUndoAndClose_AsAutoCad2021Does()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DIST", P(0, 0));

            Assert.Equal("Specify second point or [Multiple points]:", session.PromptText);
            Run(session, "M");
            Assert.Equal("Specify next point or [Arc/Length/Undo/Total] <Total>:", session.PromptText);

            Run(session, "U");
            Assert.Equal("All segments already undone.", session.History.Last());

            Run(session, P(10, 0));
            Assert.Equal("Distance = 10.0000", session.History.Last());
            Assert.Equal("Specify next point or [Arc/Close/Length/Undo/Total] <Total>:", session.PromptText);

            Run(session, "L");
            Assert.Equal("Specify length of line:", session.PromptText);
            Run(session, "5");
            Assert.Equal("Distance = 15.0000", session.History.Last());

            Run(session, P(15, 10));
            Assert.Equal("Distance = 25.0000", session.History.Last());

            Run(session, "C");
            Assert.Equal("Distance = 43.0278", session.History.Last());
            Assert.False(session.IsRunning);
            Assert.Equal(
                43.027756377319946,
                (double)session.Registry.FindVariable("DISTANCE").ValueForLisp(session),
                6
            );
            Near(P(15, 10), session.LastPoint);

            // Arc, Line, Total: (0,0)-(10,0), semicircle to (10,10), line to (0,10) -> 10 + 5*pi + 10 = 35.7080.
            Run(session, "DIST", P(0, 0), "M", P(10, 0), "A");
            Assert.Equal("Distance = 10.0000", session.History.Last());
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or\n"
                    + "[Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:",
                session.PromptText
            );
            Run(session, P(10, 10));
            Assert.Equal("Distance = 25.7080", session.History.Last());
            Run(session, "U");
            Assert.Equal("Distance = 10.0000", session.History.Last());
            // Undo in arc mode stays in arc mode, matching AutoCAD 2021.
            Assert.StartsWith("Specify endpoint of arc", session.PromptText, StringComparison.Ordinal);
            Run(session, P(10, 10), "L", P(0, 10), "T");
            Assert.Equal("Distance = 35.7080", session.History.Last());
            Assert.False(session.IsRunning);
            Near(P(0, 10), session.LastPoint);

            // CLose in arc mode: semicircle to (10,10) then quarter-circle arc back to (0,0) -> 41.4159.
            Run(session, "DIST", P(0, 0), "M", P(10, 0), "A", P(10, 10), "CL");
            Assert.Equal("Distance = 41.4159", session.History.Last());
            Assert.False(session.IsRunning);
            Near(P(10, 10), session.LastPoint);
        }

        [Fact]
        public void AreaOfPoints_SupportsArcLengthArcCloseAndUndo_AsAutoCad2021Does()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "AREA", P(0, 0));

            Assert.Equal("Specify next point or [Arc/Length/Undo]:", session.PromptText);
            Run(session, P(10, 0));
            Assert.Equal("Specify next point or [Arc/Length/Undo]:", session.PromptText);

            // Arc semicircle from (10,0) to (10,10), then Line to (0,10), Enter -> Area = 139.2699, Perimeter = 45.7080.
            Run(session, "A");
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or\n"
                    + "[Angle/CEnter/CLose/Direction/Line/Radius/Second pt/Undo]:",
                session.PromptText
            );
            Run(session, P(10, 10), "L");
            Assert.Equal("Specify next point or [Arc/Length/Undo/Total] <Total>:", session.PromptText);
            Run(session, P(0, 10), Enter);
            Assert.Equal("Area = 139.2699, Perimeter = 45.7080", session.History.Last());
            Assert.Equal(139.2699, (double)session.Registry.FindVariable("AREA").ValueForLisp(session), 4);
            Assert.Equal(45.7080, (double)session.Registry.FindVariable("PERIMETER").ValueForLisp(session), 4);

            // Length in line mode: (0,0)->(10,0), Length 5 -> (15,0), (15,10), (0,10) -> Area = 150.0000, Perimeter = 50.0000.
            Run(session, "AREA", P(0, 0), P(10, 0), "L");
            Assert.Equal("Specify length of line:", session.PromptText);
            Run(session, "5", P(15, 10), P(0, 10), Enter);
            Assert.Equal("Area = 150.0000, Perimeter = 50.0000", session.History.Last());

            // CLose in arc mode: (0,0)->(10,0), Arc (10,10), CLose -> Area = 117.8097, Perimeter = 41.4159.
            Run(session, "AREA", P(0, 0), P(10, 0), "A", P(10, 10), "CL");
            Assert.Equal("Area = 117.8097, Perimeter = 41.4159", session.History.Last());

            // Two-point arc with CEnter: (0,0), Arc, CEnter (5,0), (10,0), Enter -> Area = 39.2699, Perimeter = 25.7080.
            Run(session, "AREA", P(0, 0), "A");
            Assert.Equal(
                "Specify endpoint of arc (hold Ctrl to switch direction) or\n"
                    + "[Angle/CEnter/Direction/Line/Radius/Second pt/Undo]:",
                session.PromptText
            );
            Run(session, "CE", P(5, 0), P(10, 0), Enter);
            Assert.Equal("Area = 39.2699, Perimeter = 25.7080", session.History.Last());

            // Undo in arc mode stays in arc mode; Line switches back to line mode.
            Run(session, "AREA", P(0, 0), P(10, 0), "A", P(10, 10), "U");
            Assert.StartsWith("Specify endpoint of arc", session.PromptText, StringComparison.Ordinal);
            Run(session, "L", P(10, 10), P(0, 10), Enter);
            Assert.Equal("Area = 100.0000, Perimeter = 40.0000", session.History.Last());
        }

        [Fact]
        public void MeasureGeomVolume_MeasuresPointsObjectAddAndSubtract_AsAutoCad2021Does()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document, "MEASUREGEOM");

            Assert.Equal(
                "Enter an option [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] <Distance>:",
                session.PromptText
            );
            Run(session, "V");
            Assert.Equal(
                "Specify first corner point or [Object/Add volume/Subtract volume/eXit] <Object>:",
                session.PromptText
            );

            // Points + height: 10x10x5 = 500.0000.
            Run(session, P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter);
            Assert.Equal("Specify height:", session.PromptText);
            Run(session, "5");
            Assert.Equal("Volume = 500.0000", session.History.Last());
            Assert.Equal(
                "Enter an option [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] <Volume>:",
                session.PromptText
            );

            // Object: non-area line re-prompts, then circle A3 (radius 10, area 314.1593) * height 2 = 628.3185.
            Run(session, "V", "O", new[] { "A1" });
            Assert.Equal("Selected object does not have an area", session.History.Last());
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, new[] { "A3" }, "2");
            Assert.Equal("Volume = 628.3185", session.History.Last());

            // Add and Subtract volume: 10x10x5 (500) - 2x5x5 (50) = 450.0000.
            Run(
                session,
                "V",
                "A",
                P(0, 0),
                P(10, 0),
                P(10, 10),
                P(0, 10),
                Enter,
                "5",
                "S",
                P(0, 0),
                P(2, 0),
                P(2, 5),
                P(0, 5),
                Enter,
                "5",
                Enter
            );
            Assert.Contains("Total Volume = 500.0000", session.History);
            Assert.Contains("Total Volume = 450.0000", session.History);
            Assert.Equal(
                "Enter an option [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] <Volume>:",
                session.PromptText
            );
            Run(session, "X");
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void DistAndMeasureGeomDistance_KeepLastPointAtFirstPoint_WhileMultipleKeepsLastPickedPoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DIST", P(5, 5), P(15, 15));

            Assert.Equal(
                14.142135623730951,
                (double)session.Registry.FindVariable("DISTANCE").ValueForLisp(session),
                6
            );
            Near(P(5, 5), session.LastPoint);

            Run(session, "MEASUREGEOM", "D", P(1, 2), P(31, 42), "X");
            Assert.Equal(50.0, (double)session.Registry.FindVariable("DISTANCE").ValueForLisp(session), 6);
            Near(P(1, 2), session.LastPoint);

            Run(session, "MEASUREGEOM", "D", P(0, 0), "M", P(10, 0), P(10, 10), Enter, "X");
            Assert.Equal(20.0, (double)session.Registry.FindVariable("DISTANCE").ValueForLisp(session), 6);
            Near(P(10, 10), session.LastPoint);
        }

        [Fact]
        public void MeasureGeomRemembersLastOption_AreaOffersExit_RadiusLoopsOnWrongPick_AndAngleCapitalizesSpecifyVertex()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document, "MEASUREGEOM");

            // Radius: wrong pick writes AutoCAD's wording and loops Select arc or circle:, Enter returns with <Radius>.
            Run(session, "R", new[] { "A1" });
            Assert.Equal("Object selected is not a circle or arc.", session.History.Last());
            Assert.Equal("Select arc or circle:", session.PromptText);
            Run(session, (object)new[] { "A3" });
            Assert.Equal("Diameter = 20.0000", session.History.Last());
            Assert.Equal(
                "Enter an option [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] <Radius>:",
                session.PromptText
            );

            // Pressing Enter repeats Radius.
            Run(session, Enter);
            Assert.Equal("Select arc or circle:", session.PromptText);
            Run(session, Enter);
            Assert.Equal(
                "Enter an option [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] <Radius>:",
                session.PromptText
            );

            // Angle: <Specify vertex> has capital S, and menu remembers <Angle>.
            Run(session, "AN");
            Assert.Equal("Select arc, circle, line, or <Specify vertex>:", session.PromptText);
            Run(session, Enter, P(0, 0), P(10, 0), P(10, 10));
            Assert.Equal(
                "Enter an option [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] <Angle>:",
                session.PromptText
            );

            // ARea inside MEASUREGEOM offers eXit at main and Add/Subtract prompts, and returns with <ARea>.
            Run(session, "AR");
            Assert.Equal(
                "Specify first corner point or [Object/Add area/Subtract area/eXit] <Object>:",
                session.PromptText
            );
            Run(session, "A");
            Assert.Equal("Specify first corner point or [Object/Subtract area/eXit]:", session.PromptText);
            Run(session, "X");
            Assert.Equal(
                "Enter an option [Distance/Radius/Angle/ARea/Volume/Quick/Mode/eXit] <ARea>:",
                session.PromptText
            );

            // Standalone AREA does not offer eXit.
            Run(session, "X", "AREA");
            Assert.Equal("Specify first corner point or [Object/Add area/Subtract area] <Object>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void StatusListsGcenterAndHandlesOsmodeOffBit16384_AsAutoCad2021Does()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            int osmode = 0;
            session.Registry.AddVariable(CadSystemVariable.Integer("OSMODE", 0, 32767, () => osmode, v => osmode = v));

            var expected = new Dictionary<int, string>
            {
                [0] = "Object snap modes:    None",
                [1024] = "Object snap modes:    Gcenter",
                [1029] = "Object snap modes:    Center, Endpoint, Gcenter",
                [16384] = "Object snap modes:",
                [16385] = "Object snap modes:    Endpoint,",
                [17408] = "Object snap modes:    Gcenter,",
                [17413] = "Object snap modes:    Center, Endpoint, Gcenter,",
            };

            foreach (KeyValuePair<int, string> pair in expected)
            {
                osmode = pair.Key;
                int before = session.History.Count;
                Run(session, "STATUS");
                string line = session
                    .History.Skip(before)
                    .Single(l => l.StartsWith("Object snap modes:", StringComparison.Ordinal));
                Assert.Equal(pair.Value, line);
            }
        }

        [Fact]
        public void DistMultipleUndoLeavesLastPointAtLastPickedPoint_AndAreaUndoAtFirstPointPrintsBothLines()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "DIST", P(0, 0), "M", P(10, 0), P(20, 0), "U", Enter);

            Assert.Equal(10.0, (double)session.Registry.FindVariable("DISTANCE").ValueForLisp(session), 6);
            Near(P(20, 0), session.LastPoint);

            int mark = session.History.Count;
            Run(session, "AREA", P(0, 0), "U", P(10, 0), P(10, 10), Enter);
            string[] lines = session.History.Skip(mark).ToArray();
            Assert.Contains("All segments already undone.", lines);
            Assert.Contains("Command has been completely undone.", lines);
            Assert.Equal("Area = 50.0000, Perimeter = 34.1421", lines.Last());
        }

        [Fact]
        public void DbListUsesListedHeader_AndMultipleAreaVolumeAndRadiusUseDrawingUnits()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document);
            Run(session, "CTAB", "Layout1");
            Run(session, "CIRCLE", "2,2", "1");
            Run(session, "CTAB", "Model");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 14.5);
            document.Database.ModelSpace.AppendEntity(circle);
            document.Regen();
            string circleHandle = circle.Handle;

            int mark = session.History.Count;
            Run(session, "DBLIST");
            string[] listed = session.History.Skip(mark).ToArray();
            Assert.Contains(listed, l => l.Contains("Layout: Layout1"));

            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            document.Database.Unitmode = 0;

            Run(session, "DIST", P(0, 0), "M", P(14.5, 0), Enter);
            Assert.Equal("Distance = 1'-2 1/2\"", session.History.Last());

            Run(session, "AREA", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter);
            Assert.Equal("Area = 100.00 square in. (0.6944 square ft.), Perimeter = 3'-4\"", session.History.Last());

            mark = session.History.Count;
            Run(session, "MEASUREGEOM", "R", new[] { circleHandle }, "X");
            string[] radiusLines = session.History.Skip(mark).ToArray();
            Assert.Contains("Radius = 1'-2 1/2\"", radiusLines);
            Assert.Contains("Diameter = 2'-5\"", radiusLines);

            // MEASUREGEOM Volume: AutoCAD 2021 writes plain fixed decimals to LUPREC places for LUNITS 1-5 (ignoring
            // DIMZIN), appending " cu in" for Engineering (3) and Architectural (4).
            document.Database.Lunits = 2;
            document.Database.Luprec = 4;
            document.Database.Dimzin = 8;
            Run(session, "MEASUREGEOM", "V", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12");
            Assert.Equal("Volume = 1200.0000", session.History.Last());
            Run(session, "X");

            document.Database.Lunits = 4;
            document.Database.Luprec = 4;
            document.Database.Dimzin = 8;
            Run(session, "MEASUREGEOM", "V", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12");
            Assert.Equal("Volume = 1200.0000 cu in", session.History.Last());
            Run(session, "X");

            document.Database.Luprec = 1;
            Run(session, "MEASUREGEOM", "V", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12");
            Assert.Equal("Volume = 1200.0 cu in", session.History.Last());
            Run(session, "X");

            document.Database.Lunits = 3;
            document.Database.Luprec = 2;
            mark = session.History.Count;
            Run(session, "MEASUREGEOM", "V", "A", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12", Enter, "X");
            string[] addVolumeLines = session.History.Skip(mark).ToArray();
            Assert.Contains("Volume = 1200.00 cu in", addVolumeLines);
            Assert.Equal(2, addVolumeLines.Count(l => l == "Total Volume = 1200.00 cu in"));

            // Object volume path in Engineering units: circle radius 14.5 (area 660.519855...) * height 1.
            Run(session, "MEASUREGEOM", "V", "O", new[] { circleHandle }, "1");
            Assert.Equal("Volume = 660.52 cu in", session.History.Last());
            Run(session, "X");

            // Scientific (LUNITS 1) and Fractional (LUNITS 5) also write plain fixed decimals to LUPREC places.
            document.Database.Lunits = 1;
            document.Database.Luprec = 4;
            Run(session, "MEASUREGEOM", "V", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12");
            Assert.Equal("Volume = 1200.0000", session.History.Last());
            Run(session, "X");

            document.Database.Luprec = 2;
            Run(session, "MEASUREGEOM", "V", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12.005");
            Assert.Equal("Volume = 1200.50", session.History.Last());
            Run(session, "X");

            document.Database.Lunits = 5;
            document.Database.Luprec = 4;
            Run(session, "MEASUREGEOM", "V", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12.005");
            Assert.Equal("Volume = 1200.5000", session.History.Last());
            Run(session, "X");

            document.Database.Luprec = 2;
            Run(session, "MEASUREGEOM", "V", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12.00375");
            Assert.Equal("Volume = 1200.38", session.History.Last());
            Run(session, "X");

            document.Database.Luprec = 0;
            Run(session, "MEASUREGEOM", "V", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12.005");
            Assert.Equal("Volume = 1201", session.History.Last());
            Run(session, "X");

            // Subtract volume (negative Total Volume), measured in AutoCAD 2021 (rev-in50c-acad/r3/p6.out C9).
            document.Database.Lunits = 2;
            document.Database.Luprec = 4;
            document.Database.Dimzin = 0;
            mark = session.History.Count;
            Run(session, "MEASUREGEOM", "V", "S", P(0, 0), P(10, 0), P(10, 10), P(0, 10), Enter, "12", Enter, "X");
            string[] subtractVolumeLines = session.History.Skip(mark).ToArray();
            Assert.Contains("Volume = 1200.0000", subtractVolumeLines);
            Assert.Equal(2, subtractVolumeLines.Count(l => l == "Total Volume = -1200.0000"));
        }
    }
}
