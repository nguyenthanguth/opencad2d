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
    /// Regression tests for audit9 package a9hat (Hatch, Array, ArrayEdit and PgpBasics), matched against AutoCAD 2021's
    /// headless accoreconsole.
    /// </summary>
    public class Audit9HatchArrayTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static string AddLine(
            CadDocument document,
            double x0,
            double y0,
            double x1,
            double y1,
            string layer = "0"
        )
        {
            var line = new DxfLine(new GeoPoint3(x0, y0, 0.0), new GeoPoint3(x1, y1, 0.0)) { Layer = layer };
            document.ApplyEdit("add", null, s => s.Append(document.ModelSpace, line));
            return line.Handle;
        }

        private static string AddRect(
            CadDocument document,
            double x0,
            double y0,
            double x1,
            double y1,
            string layer = "0"
        )
        {
            var poly = new DxfPolyline { Closed = true, Layer = layer };
            poly.AddVertexAt(0, new GeoPoint2(x0, y0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(x1, y0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(x1, y1), 0.0, 0.0, 0.0);
            poly.AddVertexAt(3, new GeoPoint2(x0, y1), 0.0, 0.0, 0.0);
            document.ApplyEdit("add", null, s => s.Append(document.ModelSpace, poly));
            return poly.Handle;
        }

        private static string AddCircle(CadDocument document, double cx, double cy, double radius, string layer = "0")
        {
            var circle = new DxfCircle(new GeoPoint3(cx, cy, 0.0), new GeoVector3(0.0, 0.0, 1.0), radius)
            {
                Layer = layer,
            };
            document.ApplyEdit("add", null, s => s.Append(document.ModelSpace, circle));
            return circle.Handle;
        }

        private static CadAssocArray ReadArray(CadDocument document)
        {
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            return CadArrays.ReadArray(document, record, out _);
        }

        private sealed class RefusingGate : ICadEditGate
        {
            public bool Refuse { get; set; }

            public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord edit, out string reason)
            {
                if (Refuse)
                {
                    reason = "Blocked by test gate.";
                    return false;
                }

                reason = null;
                return true;
            }
        }

        // Row 12: -ARRAY MAXARRAY / 32767 limit and Polar fill = 0
        [Fact]
        public void Row12_ArrayTyped_RectangularExceedingMaxArray_IsRejectedBeforeDistancePrompts()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);
            CadCommandSession session = Start(document, "-ARRAY", new[] { line }, Enter, "R", "400", "400");

            Assert.False(session.IsRunning);
            Assert.Contains("Request rejected.", session.History);
            Assert.Contains("This would create approximately 159999 objects,", session.History);
            Assert.Contains("exceeding the limit of 100000 objects imposed", session.History);
            Assert.Contains("by the MaxArray setting.", session.History);
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void Row12_ArrayTyped_PolarZeroFill_AsksAngleBetweenItems()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);
            CadCommandSession session = Start(document, "-ARRAY", new[] { line }, Enter, "P", P(50, 0), "6", "0");

            Assert.True(session.IsRunning);
            Assert.Equal("Angle between items (+=ccw, -=cw):", session.PromptText);
            Run(session, "30", "Y");
            Assert.False(session.IsRunning);
            Assert.Equal(6, All<DxfLine>(document.ModelSpace).Count());
        }

        [Fact]
        public void Row12_ArrayTyped_PolarStepExceeding32767_EndsAsOneElementArray()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);
            CadCommandSession session = Start(
                document,
                "-ARRAY",
                new[] { line },
                Enter,
                "P",
                P(50, 0),
                Enter,
                "360",
                "0.01"
            );

            Assert.False(session.IsRunning);
            Assert.Contains("One-element array, nothing to do.", session.History);
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        // Row 13: MEASURE rejects objects requiring more than 32767 segments
        [Fact]
        public void Row13_Measure_Exceeding32767Segments_SaysObjectIsTooLong()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 32768, 0);
            CadCommandSession session = Start(document, "MEASURE", new[] { line }, "1");

            Assert.False(session.IsRunning);
            Assert.Contains("Object is too long.", session.History);
            Assert.Empty(All<DxfDBPoint>(document.ModelSpace));

            CadCommandSession tiny = Start(document, "MEASURE", new[] { line }, "1e-9");
            Assert.False(tiny.IsRunning);
            Assert.Contains("Object is too long.", tiny.History);
            Assert.Empty(All<DxfDBPoint>(document.ModelSpace));
        }

        // Row 22: -HATCHEDIT Remove boundaries drops only the selected island, not subsequent islands
        [Fact]
        public void Row22_HatchEditTyped_RemoveBoundaries_KeepsUnselectedIslandsAfterSelectedIsland()
        {
            CadDocument document = Blank();
            AddRect(document, 0, 0, 100, 100);
            string c1 = AddCircle(document, 30, 50, 10);
            AddCircle(document, 70, 50, 10);

            Start(document, "-HATCH", "P", "ANSI31", "1", "0", P(10, 50), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(3, hatch.NumberOfLoops);

            Start(document, "-HATCHEDIT", new[] { hatch.Handle }, Enter, "R", new[] { c1 }, Enter);

            DxfHatch edited = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(2, edited.NumberOfLoops);
        }

        // Row 23: -HATCHEDIT ANnotative and Properties preserve per-hatch settings across multiple hatches
        [Fact]
        public void Row23_HatchEditTyped_AnnotativeOnMultipleHatches_PreservesEachHatchsPattern()
        {
            CadDocument document = Blank();
            AddRect(document, 0, 0, 40, 40);
            AddRect(document, 60, 0, 100, 40);

            Start(document, "-HATCH", "P", "ANSI31", "1", "0", P(20, 20), Enter);
            Start(document, "-HATCH", "P", "SOLID", P(80, 20), Enter);
            List<DxfHatch> hatches = All<DxfHatch>(document.ModelSpace).ToList();
            Assert.Equal(2, hatches.Count);
            DxfHatch h1 = hatches.Single(h => h.PatternName == "ANSI31");
            DxfHatch h2 = hatches.Single(h => h.PatternName == "SOLID");

            Start(document, "-HATCHEDIT", new[] { h1.Handle, h2.Handle }, Enter, "AN", "Y");

            DxfHatch h2After = (DxfHatch)document.FindEntity(h2.Handle);
            Assert.Equal("SOLID", h2After.PatternName);
            Assert.Equal(DxfAnnotativeStates.True, h2After.Annotative);
        }

        [Fact]
        public void Row23_HatchEditTyped_PropertiesOnMultipleHatches_PreservesEachHatchsAnnotativeState()
        {
            CadDocument document = Blank();
            AddRect(document, 0, 0, 40, 40);
            AddRect(document, 60, 0, 100, 40);

            Start(document, "-HATCH", "P", "ANSI31", "1", "0", "AN", "N", P(20, 20), Enter);
            Start(document, "-HATCH", "P", "ANSI31", "1", "0", "AN", "Y", P(80, 20), Enter);
            List<DxfHatch> hatches = All<DxfHatch>(document.ModelSpace).ToList();
            DxfHatch plain = hatches.Single(h => h.Annotative != DxfAnnotativeStates.True);
            DxfHatch anno = hatches.Single(h => h.Annotative == DxfAnnotativeStates.True);

            Start(document, "-HATCHEDIT", new[] { plain.Handle, anno.Handle }, Enter, "P", "ANSI31", "2", "0");

            DxfHatch annoAfter = (DxfHatch)document.FindEntity(anno.Handle);
            Assert.Equal(DxfAnnotativeStates.True, annoAfter.Annotative);
        }

        // Row 24: HATCHEDIT preserves existing hatch origin
        [Fact]
        public void Row24_HatchEdit_PreservesNonZeroHatchOrigin()
        {
            CadDocument document = Blank();
            AddRect(document, 0, 0, 100, 100);
            Start(document, "-HATCH", "P", "ANSI31", "1", "0", P(50, 50), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));

            Start(document, "HATCHSETORIGIN", new[] { hatch.Handle }, Enter, P(10, 5));
            GeoPoint2 before = CadHatchOrigin.Of((DxfHatch)document.FindEntity(hatch.Handle), document);
            Assert.Equal(10.0, before.X, 4);
            Assert.Equal(5.0, before.Y, 4);

            Start(document, "HATCHEDIT", new[] { hatch.Handle }, "ANSI31", "2", "0");

            GeoPoint2 after = CadHatchOrigin.Of((DxfHatch)document.FindEntity(hatch.Handle), document);
            Assert.Equal(10.0, after.X, 4);
            Assert.Equal(5.0, after.Y, 4);
        }

        // Row 26: ARRAYEDIT Angle between & Fill angle support EXpression and match AutoCAD 2021 defaults and negative Fill EX normalization
        [Fact]
        public void Row26_ArrayEdit_PolarAngleBetweenAndFillAngle_SupportExpressionAndAutoCadDefaults()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);
            Start(document, "ARRAYPOLAR", new[] { line }, Enter, P(50, 0), "AS", "Y", "I", "4", "F", "-180", "X");
            string arrayHandle = Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle;

            // AutoCAD 2021 (probe_array2:389, probe_r2_polar:103): Fill default after ARRAYPOLAR I 4 F -180 is unsigned <180>.
            CadCommandSession session = Start(document, "ARRAYEDIT", new[] { arrayHandle }, "F");
            Assert.Equal("Specify the angle to fill (+=ccw, -=cw) or [EXpression] <180>:", session.PromptText);

            Run(session, "EX");
            Assert.Equal("Enter expression<180>:", session.PromptText);

            // AutoCAD 2021 (probe_round3:184-192, probe_r2_polar:295-305): F EX -90 normalizes to 270 CCW -> Angle between <90>, Fill <-90>.
            Run(session, "-90", "F");
            Assert.Equal("Specify the angle to fill (+=ccw, -=cw) or [EXpression] <-90>:", session.PromptText);

            Run(session, Enter, "A");
            Assert.Equal("Specify angle between items or [EXpression] <90>:", session.PromptText);

            Run(session, "EX");
            Assert.Equal("Enter expression<90>:", session.PromptText);

            Run(session, "45", "X");
            Assert.False(session.IsRunning);

            CadAssocArray edited = ReadArray(document);
            Assert.Equal(45.0, edited.Between * 180.0 / Math.PI, 4);
            Assert.False(edited.Clockwise);
        }

        // Round 3 (D4 + FillWays): ARRAYPOLAR create Fill/Angle defaults are unsigned under ANGDIR 0 and 1,
        // and ARRAYPOLAR/ARRAYEDIT print (+=ccw, -=cw) under ANGDIR 1 while -ARRAY Polar prints (+=cw, -=ccw).
        [Fact]
        public void Row26_ArrayPolarCreate_FillAndAngleDefaultsAreUnsigned_UnderAngdirZeroAndOne()
        {
            // ANGDIR = 0: ARRAYPOLAR I 4 F -180 then F offers unsigned <180> (base 4638eba5 offered <-180>).
            CadDocument doc0 = Blank();
            string line0 = AddLine(doc0, 50, 0, 60, 0);
            CadCommandSession s0 = Start(
                doc0,
                "ARRAYPOLAR",
                new[] { line0 },
                Enter,
                P(0, 0),
                "I",
                "4",
                "F",
                "-180",
                "F"
            );
            Assert.Equal("Specify the angle to fill (+=ccw, -=cw) or [EXpression] <180>:", s0.PromptText);
            Run(s0, Enter, "A");
            Assert.Equal("Specify angle between items or [EXpression] <60>:", s0.PromptText);
            Run(s0, Esc);

            // ANGDIR = 1: AutoCAD 2021 (probe_r2_polar3:145,149; probe_r3:89,116-138) prints (+=ccw, -=cw) and <180>/<60>
            // for ARRAYPOLAR and ARRAYEDIT, while classic -ARRAY Polar prints (+=cw, -=ccw).
            CadDocument doc1 = Blank();
            doc1.ApplyEdit("angdir", null, s => s.Database.Angdir = true);
            string line1 = AddLine(doc1, 50, 0, 60, 0);
            CadCommandSession classic = Start(doc1, "-ARRAY", new[] { line1 }, Enter, "P", P(0, 0), "4");
            Assert.Equal("Specify the angle to fill (+=cw, -=ccw) <360>:", classic.PromptText);
            Run(classic, Esc);

            CadCommandSession s1 = Start(
                doc1,
                "ARRAYPOLAR",
                new[] { line1 },
                Enter,
                P(0, 0),
                "AS",
                "Y",
                "I",
                "4",
                "F",
                "-180",
                "F"
            );
            Assert.Equal("Specify the angle to fill (+=ccw, -=cw) or [EXpression] <180>:", s1.PromptText);
            Run(s1, Enter, "A");
            Assert.Equal("Specify angle between items or [EXpression] <60>:", s1.PromptText);
            Run(s1, Enter, "X");

            string arrayHandle = Assert.Single(All<DxfBlockReference>(doc1.ModelSpace)).Handle;
            CadCommandSession edit1 = Start(doc1, "ARRAYEDIT", new[] { arrayHandle }, "F");
            Assert.Equal("Specify the angle to fill (+=ccw, -=cw) or [EXpression] <180>:", edit1.PromptText);
            Run(edit1, Esc);
        }

        [Fact]
        public void ArrayPolarAndArrayEdit_UnderAngdirOne_RefusesPositiveAngleBetweenAndMatchesAutoCadDirections()
        {
            // Measured in AutoCAD 2021 (fu-acad/p5_arraypolar, p5b_arraypolar, p5c_arrayedit) with ANGDIR = 1:
            // - Angle between (A): 30 is refused ("Value must be positive and nonzero."), -30 is accepted (CCW: +30, +60);
            // - Fill angle (F): 30 is accepted (CW: -15, -30) and -30 is accepted (CCW: +15, +30);
            // - A -> EX -> 30 and F -> EX -> 30 both place items CCW (+30, +60 and +15, +30);
            // - ARRAYEDIT -> A: 30 is refused ("Value must be positive and nonzero.") and -30 is accepted (CCW).
            CadDocument doc = Blank();
            doc.ApplyEdit("angdir", null, s => s.Database.Angdir = true);
            string c1 = AddCircle(doc, 10, 0, 1);

            CadCommandSession s1 = Start(
                doc,
                "ARRAYPOLAR",
                new[] { c1 },
                Enter,
                P(0, 0),
                "AS",
                "N",
                "I",
                "3",
                "A",
                "30"
            );
            Assert.True(s1.IsRunning);
            Assert.Contains("Value must be positive and nonzero.", s1.History);
            Assert.StartsWith("Specify angle between items", s1.PromptText, StringComparison.Ordinal);

            // Typing -30 under ANGDIR=1 is accepted and places items CCW at 0, +30, +60 deg.
            Run(s1, "-30", "X");
            Assert.False(s1.IsRunning);
            List<GeoPoint3> centers = All<DxfCircle>(doc.ModelSpace).Select(c => c.Center).ToList();
            Assert.Equal(3, centers.Count);
            Assert.Contains(centers, p => Math.Abs(p.X - 8.660254) < 1e-3 && Math.Abs(p.Y - 5.0) < 1e-3);
            Assert.Contains(centers, p => Math.Abs(p.X - 5.0) < 1e-3 && Math.Abs(p.Y - 8.660254) < 1e-3);

            // Fill angle 30 under ANGDIR=1 is accepted and places items CW at 0, -15, -30 deg.
            CadDocument docFill = Blank();
            docFill.ApplyEdit("angdir", null, s => s.Database.Angdir = true);
            string c2 = AddCircle(docFill, 10, 0, 1);
            CadCommandSession s2 = Start(
                docFill,
                "ARRAYPOLAR",
                new[] { c2 },
                Enter,
                P(0, 0),
                "AS",
                "N",
                "I",
                "3",
                "F",
                "30",
                "X"
            );
            Assert.False(s2.IsRunning);
            Assert.DoesNotContain("Value must be positive and nonzero.", s2.History);
            List<GeoPoint3> fillCenters = All<DxfCircle>(docFill.ModelSpace).Select(c => c.Center).ToList();
            Assert.Equal(3, fillCenters.Count);
            Assert.Contains(fillCenters, p => Math.Abs(p.X - 8.660254) < 1e-3 && Math.Abs(p.Y + 5.0) < 1e-3);

            // A -> EX -> 30 under ANGDIR=1 places items CCW at 0, +30, +60 deg.
            CadDocument docEx = Blank();
            docEx.ApplyEdit("angdir", null, s => s.Database.Angdir = true);
            string c3 = AddCircle(docEx, 10, 0, 1);
            Start(docEx, "ARRAYPOLAR", new[] { c3 }, Enter, P(0, 0), "AS", "N", "I", "3", "A", "EX", "30", "X");
            List<GeoPoint3> exCenters = All<DxfCircle>(docEx.ModelSpace).Select(c => c.Center).ToList();
            Assert.Equal(3, exCenters.Count);
            Assert.Contains(exCenters, p => Math.Abs(p.X - 8.660254) < 1e-3 && Math.Abs(p.Y - 5.0) < 1e-3);
            Assert.Contains(exCenters, p => Math.Abs(p.X - 5.0) < 1e-3 && Math.Abs(p.Y - 8.660254) < 1e-3);

            // ARRAYEDIT -> A -> 30 under ANGDIR=1 also refuses "Value must be positive and nonzero.".
            CadDocument docEdit = Blank();
            docEdit.ApplyEdit("angdir", null, s => s.Database.Angdir = true);
            string c4 = AddCircle(docEdit, 10, 0, 1);
            Start(docEdit, "ARRAYPOLAR", new[] { c4 }, Enter, P(0, 0), "AS", "Y", "I", "3", "X");
            string arrHandle = Assert.Single(All<DxfBlockReference>(docEdit.ModelSpace)).Handle;
            CadCommandSession sEdit = Start(docEdit, "ARRAYEDIT", new[] { arrHandle }, "A", "30");
            Assert.True(sEdit.IsRunning);
            Assert.Contains("Value must be positive and nonzero.", sEdit.History);
            Run(sEdit, "-30", "X");
            Assert.False(sEdit.IsRunning);
            CadAssocArray edited = ReadArray(docEdit);
            Assert.Equal(30.0, edited.Between * 180.0 / Math.PI, 4);
            Assert.False(edited.Clockwise);
        }

        // Row 27: ARRAYEDIT REPlace supports Key Point keyword
        [Fact]
        public void Row27_ArrayEdit_Replace_HandlesKeyPointKeyword()
        {
            CadDocument document = Blank();
            string src = AddLine(document, 0, 0, 10, 0);
            Start(
                document,
                "ARRAYRECT",
                new[] { src },
                Enter,
                "AS",
                "Y",
                "COL",
                "2",
                "20",
                "R",
                "1",
                Enter,
                Enter,
                "X"
            );
            string arrayHandle = Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle;

            string rep = AddLine(document, 100, 0, 120, 0);
            CadCommandSession session = Start(
                document,
                "ARRAYEDIT",
                new[] { arrayHandle },
                "REP",
                new[] { rep },
                Enter,
                "K"
            );

            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);
            Run(session, P(101, 0), "S", "X");
            Assert.False(session.IsRunning);

            // Key point P(101, 0) snaps to endpoint (100, 0) of replacement line (100,0)-(120,0);
            // array base point is centroid (5, 0), so replaced line starts at (5, 0) -> (25, 0).
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfLine replaced = Assert.Single(CadArrays.SourcesOf(insert).OfType<DxfLine>());
            GeoPoint3 worldStart = insert.BlockTransform.Transform(replaced.StartPoint);
            Assert.Equal(5.0, worldStart.X, 4);
            Assert.Equal(0.0, worldStart.Y, 4);
        }

        // Row 44: -HATCH Specified allows equal-area adjacent halves and inner island area
        [Fact]
        public void Row44_HatchTyped_Specified_AllowsEqualAreaSplitHalvesAndInnerIsland()
        {
            CadDocument document = Blank();
            AddRect(document, 0, 0, 100, 100);
            AddLine(document, 50, 0, 50, 100);

            CadCommandSession split = Start(document, "-HATCH", "P", "SOLID", P(25, 50), P(75, 50), Enter);
            Assert.DoesNotContain("This area has already been specified.", split.History);
            DxfHatch splitHatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(2, splitHatch.NumberOfLoops);

            CadDocument nestedDoc = Blank();
            AddRect(nestedDoc, 0, 0, 100, 100);
            AddRect(nestedDoc, 30, 30, 70, 70);

            CadCommandSession nested = Start(nestedDoc, "-HATCH", "P", "SOLID", P(10, 50), P(50, 50), Enter);
            Assert.DoesNotContain("This area has already been specified.", nested.History);
            DxfHatch nestedHatch = Assert.Single(All<DxfHatch>(nestedDoc.ModelSpace));
            Assert.Equal(3, nestedHatch.NumberOfLoops);
        }

        // Row 45: -HATCHEDIT separate Hatches respects nesting regardless of loop order; -HATCH remove Boundaries drops orphaned islands
        [Fact]
        public void Row45_HatchSeparate_InnerPickedBeforeOuter_StaysOneAnnularHatch()
        {
            CadDocument document = Blank();
            string outer = AddRect(document, 0, 0, 100, 100);
            string inner = AddCircle(document, 50, 50, 15);

            Start(document, "-HATCH", "P", "SOLID", "S", new[] { inner, outer }, Enter, Enter);

            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(2, hatch.NumberOfLoops);

            Start(document, "-HATCHEDIT", new[] { hatch.Handle }, Enter, "H");

            Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(2, All<DxfHatch>(document.ModelSpace).Single().NumberOfLoops);
        }

        [Fact]
        public void Row45_HatchTyped_RemoveBoundaries_DropsOrphanedIslandWhenItsOuterIsRemoved()
        {
            CadDocument document = Blank();
            string outer1 = AddRect(document, 0, 0, 100, 100);
            string island1 = AddCircle(document, 50, 50, 15);
            string outer2 = AddRect(document, 150, 0, 250, 100);

            Start(
                document,
                "-HATCH",
                "P",
                "SOLID",
                "S",
                new[] { outer1, island1, outer2 },
                Enter,
                "remove Boundaries",
                new[] { outer1 },
                Enter,
                Enter,
                Enter
            );

            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(1, hatch.NumberOfLoops);
        }

        // Row 46: -HATCH Properties when current is Gradient offers <Gradient> and Enter enters gradient prompts
        [Fact]
        public void Row46_HatchPropertiesTyped_WhenCurrentIsGradient_EnterStaysInGradientPrompts()
        {
            CadDocument document = Blank();
            document.HatchSettings.Type = CadHatchType.Gradient;
            document.HatchSettings.GradientName = "GR_LINEAR";

            CadCommandSession session = Start(document, "-HATCH", "P");
            Assert.Equal("Enter a pattern name or [?/Solid/User defined/Gradient] <Gradient>:", session.PromptText);

            Run(session, Enter);
            Assert.Equal("Enter a gradient name or [?/Single color/Two color] <GR_LINEAR>:", session.PromptText);
            Run(session, Esc);
        }

        // Row 47: ARRAYPOLAR and ARRAYEDIT preserve fill angle across Items = 1 -> Items = 4
        [Fact]
        public void Row47_PolarArray_ItemsToOneAndBackToFour_PreservesFillAngle()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 10, 0);
            Start(
                document,
                "ARRAYPOLAR",
                new[] { line },
                Enter,
                P(50, 0),
                "AS",
                "Y",
                "F",
                "180",
                "I",
                "1",
                "I",
                "4",
                "X"
            );

            CadAssocArray array = ReadArray(document);
            Assert.Equal(4, array.Items);
            Assert.Equal(60.0, array.Between * 180.0 / Math.PI, 4);

            string handle = Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle;
            Start(document, "ARRAYEDIT", new[] { handle }, "I", "1", "I", "4", "X");

            CadAssocArray edited = ReadArray(document);
            Assert.Equal(4, edited.Items);
            Assert.Equal(60.0, edited.Between * 180.0 / Math.PI, 4);
        }

        // Row 48: ARRAYRECT Spacing/Unit cell, ARRAYPOLAR Angle between/Fill angle, and -HATCH Properties reject <= 0
        [Fact]
        public void Row48_ArrayAndHatch_RefuseZeroOrNonPositiveSpacingScaleAndAngles()
        {
            CadDocument rectDoc = Blank();
            string rectLine = AddLine(rectDoc, 0, 0, 10, 0);
            CadCommandSession rect = Start(rectDoc, "ARRAYRECT", new[] { rectLine }, Enter, "S", "0");
            Assert.Contains("Value must be nonzero.", rect.History);
            Assert.Equal("Specify the distance between columns or [Unit cell] <15.0000>:", rect.PromptText);
            Run(rect, "20", "0");
            Assert.Equal(2, rect.History.Count(l => l == "Value must be nonzero."));
            Assert.Equal("Specify the distance between rows <1.0000>:", rect.PromptText);
            Run(rect, "10", "S", "U", P(0, 0), P(0, 0), "X");
            CadAssocArray rectArr = ReadArray(rectDoc);
            Assert.Equal(20.0, rectArr.ColumnSpacing, 4);
            Assert.Equal(10.0, rectArr.RowSpacing, 4);

            CadDocument polarDoc = Blank();
            string polarLine = AddLine(polarDoc, 0, 0, 10, 0);
            CadCommandSession polar = Start(polarDoc, "ARRAYPOLAR", new[] { polarLine }, Enter, P(50, 0), "A", "0");
            Assert.Contains("Value must be positive and nonzero.", polar.History);
            Assert.Equal("Specify angle between items or [EXpression] <60>:", polar.PromptText);
            Run(polar, "60", "F", "0");
            Assert.Contains("The parameter cannot be set to 0.  Enter a non-zero number or expression.", polar.History);
            Assert.Equal("Specify the angle to fill (+=ccw, -=cw) or [EXpression] <360>:", polar.PromptText);
            Run(polar, Esc);

            CadDocument hatchDoc = Blank();
            CadCommandSession hatch = Start(hatchDoc, "-HATCH", "P", "ANSI31", "0");
            Assert.Contains("Value must be positive and nonzero.", hatch.History);
            Assert.Equal("Specify a scale for the pattern <1.0000>:", hatch.PromptText);
            Run(hatch, "2", "0", "P", "U", "0", "-1");
            Assert.Equal(2, hatch.History.Count(l => l == "Value must be positive and nonzero."));
            Assert.Equal("Specify spacing between the lines <1.0000>:", hatch.PromptText);
            Run(hatch, Esc);
        }

        // Row 49: ARRAYEDIT refuses array on locked layer; HATCHSETBOUNDARY does not erase locked boundary
        [Fact]
        public void Row49_LockedLayer_RefusedByArrayEditAndNotErasedByHatchSetBoundary()
        {
            CadDocument arrDoc = Blank();
            arrDoc.ApplyEdit("layer", null, s =>
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LockedArr" })
            );
            string line = AddLine(arrDoc, 0, 0, 10, 0, "LockedArr");
            Start(arrDoc, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "X");
            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(arrDoc.ModelSpace));
            arrDoc.ApplyEdit("lock", null, s =>
            {
                s.Document.FindEntity(arrayInsert.Handle).Layer = "LockedArr";
                s.Database.LayerTable["LockedArr"].IsLocked = true;
            });

            CadCommandSession arrSession = Start(arrDoc, "ARRAYEDIT", new[] { arrayInsert.Handle });
            Assert.Contains("1 was on a locked layer.", arrSession.History);
            Assert.Equal("Select array:", arrSession.PromptText);
            Run(arrSession, Esc);

            CadDocument hatchDoc = Blank();
            hatchDoc.ApplyEdit("layer", null, s =>
                s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LockedBnd" })
            );
            AddRect(hatchDoc, 0, 0, 50, 50);
            Start(hatchDoc, "-HATCH", "P", "SOLID", P(25, 25), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(hatchDoc.ModelSpace));
            string lockedRect = AddRect(hatchDoc, 100, 0, 150, 50, "LockedBnd");
            hatchDoc.ApplyEdit("lock", null, s => s.Database.LayerTable["LockedBnd"].IsLocked = true);

            CadCommandSession hsb = Start(
                hatchDoc,
                "HATCHSETBOUNDARY",
                new[] { hatch.Handle },
                new[] { lockedRect },
                Enter,
                "Y"
            );
            Assert.Contains("1 was on a locked layer.", hsb.History);
            Assert.NotNull(hatchDoc.FindEntity(lockedRect));
            Assert.False(hatchDoc.FindEntity(lockedRect).IsErased);
        }

        // Row 99: DIVIDE and MEASURE reject layout and anonymous block names
        [Fact]
        public void Row99_DivideAndMeasure_RejectLayoutAndAnonymousBlocks()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 100, 0);

            CadCommandSession div = Start(document, "DIVIDE", new[] { line }, "B", "*Model_Space");
            Assert.Contains("Invalid block name.", div.History);
            Assert.Equal("Enter name of block to insert:", div.PromptText);
            Run(div, Esc);

            CadCommandSession meas = Start(document, "MEASURE", new[] { line }, "B", "*Paper_Space");
            Assert.Contains("Invalid block name.", meas.History);
            Assert.Equal("Enter name of block to insert:", meas.PromptText);
            Run(meas, Esc);
        }

        // Round 3: DIVIDE and MEASURE treat empty Enter at "Enter name of block to insert:" as "Invalid block name." and re-ask (probe_r3_div:61-90)
        [Fact]
        public void Row99_DivideAndMeasure_EmptyEnterAtBlockPrompt_WritesInvalidBlockNameAndReasks()
        {
            CadDocument document = Blank();
            string line = AddLine(document, 0, 0, 100, 0);

            CadCommandSession div = Start(document, "DIVIDE", new[] { line }, "B", Enter);
            Assert.True(div.IsRunning);
            Assert.Contains("Invalid block name.", div.History);
            Assert.Equal("Enter name of block to insert:", div.PromptText);
            Run(div, Esc);

            CadCommandSession meas = Start(document, "MEASURE", new[] { line }, "B", Enter);
            Assert.True(meas.IsRunning);
            Assert.Contains("Invalid block name.", meas.History);
            Assert.Equal("Enter name of block to insert:", meas.PromptText);
            Run(meas, Esc);
        }

        // Row 100: HIDEOBJECTS / UNISOLATEOBJECTS check c.Apply result before mutating IsolationHidden
        [Fact]
        public void Row100_HideAndUnisolate_PreserveIsolationStateWhenEditGateRefuses()
        {
            CadDocument document = Blank();
            var gate = new RefusingGate();
            document.EditGate = gate;
            string line = AddLine(document, 0, 0, 50, 0);

            // HIDEOBJECTS refused by EditGate must not add handle to IsolationHidden and prints the refusal once.
            gate.Refuse = true;
            CadCommandSession hideRefused = Start(document, "HIDEOBJECTS", new[] { line }, Enter);
            Assert.Empty(document.IsolationHidden);
            Assert.True(document.FindEntity(line).Visible);
            Assert.Single(hideRefused.History, l => l == "Blocked by test gate.");

            // Hide normally, then refuse UNISOLATEOBJECTS: IsolationHidden stays intact, line stays hidden, refusal printed once.
            gate.Refuse = false;
            Start(document, "HIDEOBJECTS", new[] { line }, Enter);
            Assert.Contains(line, document.IsolationHidden);
            Assert.False(document.FindEntity(line).Visible);

            gate.Refuse = true;
            CadCommandSession refused = Start(document, "UNISOLATEOBJECTS");
            Assert.DoesNotContain("1 object(s) unisolated.", refused.History);
            Assert.Single(refused.History, l => l == "Blocked by test gate.");
            Assert.Contains(line, document.IsolationHidden);
            Assert.False(document.FindEntity(line).Visible);
        }

        // Row 110: SamePattern uses tolerance and case-insensitive names (no needless annotative teardown on 1 ULP drift)
        [Fact]
        public void Row110_ApplyEditedSettings_SamePatternToleratesAngleRoundTripAndCase()
        {
            CadDocument document = Blank();
            AddRect(document, 0, 0, 100, 100);
            Start(document, "-HATCH", "P", "ANSI31", "1", "29", "AN", "Y", P(50, 50), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(DxfAnnotativeStates.True, hatch.Annotative);

            // Snapshot the sub-dictionary entries of ACDB_ANNOTATIONSCALES before the edit.
            DxfDBDictionary scalesBefore = (DxfDBDictionary)hatch.ExtensionDictionary.GetAt("AcDbContextDataManager");
            DxfDBDictionary annoBefore = (DxfDBDictionary)scalesBefore.GetAt("ACDB_ANNOTATIONSCALES");
            List<string> entryHandlesBefore = annoBefore.Select(e => e.Value.Handle).ToList();
            Assert.NotEmpty(entryHandlesBefore);

            // 29 degrees round-tripped through radians differs from 29.0 by 1 ULP; lowercase pattern name too.
            CadHatchSettings settings = CadCommands.HatchSettingsOf(
                (DxfHatch)document.FindEntity(hatch.Handle),
                document
            );
            settings.PatternName = "ansi31";
            settings.Angle = 29.0;
            settings.Associative = false;

            document.ApplyEdit("edit", null, s => CadCommands.ApplyEditedSettings(s, hatch.Handle, settings));

            DxfHatch after = (DxfHatch)document.FindEntity(hatch.Handle);
            DxfDBDictionary scalesAfter = (DxfDBDictionary)after.ExtensionDictionary.GetAt("AcDbContextDataManager");
            DxfDBDictionary annoAfter = (DxfDBDictionary)scalesAfter.GetAt("ACDB_ANNOTATIONSCALES");
            List<string> entryHandlesAfter = annoAfter.Select(e => e.Value.Handle).ToList();

            // When SamePattern matches within tolerance, annotative contexts are kept without teardown/recreation.
            Assert.Equal(entryHandlesBefore, entryHandlesAfter);

            // Turning the hatch by less than 1 degree (29 -> 29.5 and 29 -> 29.99) must still rebuild its scale contexts.
            foreach (double changedAngle in new[] { 29.5, 29.99 })
            {
                CadDocument turnDoc = Blank();
                AddRect(turnDoc, 0, 0, 100, 100);
                Start(turnDoc, "-HATCH", "P", "ANSI31", "1", "29", "AN", "Y", P(50, 50), Enter);
                DxfHatch current = Assert.Single(All<DxfHatch>(turnDoc.ModelSpace));
                DxfDBDictionary mgrBefore = (DxfDBDictionary)
                    current.ExtensionDictionary.GetAt("AcDbContextDataManager");
                List<string> handlesBefore = ((DxfDBDictionary)mgrBefore.GetAt("ACDB_ANNOTATIONSCALES"))
                    .Select(e => e.Value.Handle)
                    .ToList();

                CadHatchSettings turned = CadCommands.HatchSettingsOf(current, turnDoc);
                turned.Angle = changedAngle;
                turnDoc.ApplyEdit("turn", null, s => CadCommands.ApplyEditedSettings(s, current.Handle, turned));

                DxfHatch rebuilt = (DxfHatch)turnDoc.FindEntity(current.Handle);
                DxfDBDictionary mgrAfter = (DxfDBDictionary)rebuilt.ExtensionDictionary.GetAt("AcDbContextDataManager");
                List<string> handlesAfter = ((DxfDBDictionary)mgrAfter.GetAt("ACDB_ANNOTATIONSCALES"))
                    .Select(e => e.Value.Handle)
                    .ToList();

                Assert.NotEqual(handlesBefore, handlesAfter);
            }
        }

        // Row 116: -HATCH draW boundary closes a 2-arc boundary returned to start point
        [Fact]
        public void Row116_HatchTyped_DrawBoundary_TwoArcsReturnedToStart_CreatesHatch()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "-HATCH",
                "P",
                "SOLID",
                "W",
                "N",
                P(0, 0),
                "A",
                P(0, 10),
                P(0, 0),
                Enter,
                Enter,
                Enter
            );

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Unable to fill the boundary with solid.", session.History);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Equal(1, hatch.NumberOfLoops);
        }
    }
}
