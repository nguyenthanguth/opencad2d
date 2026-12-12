using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for audit42 package hat42b (rows 1, 2, 7, 11, 13, 16, 22, 24), measured against AutoCAD 2021.
    /// </summary>
    public sealed class HatchAudit42BTests
    {
        private static CadDocument SquareDoc(
            double x0 = 0.0,
            double y0 = 0.0,
            double x1 = 100.0,
            double y1 = 100.0,
            DxfMeasurementValue measurement = DxfMeasurementValue.Metric
        )
        {
            var database = new DxfDatabase("AC1027") { Measurement = measurement };
            var rect = new DxfPolyline { Closed = true };
            rect.AddVertexAt(0, new GeoPoint2(x0, y0), 0.0, 0.0, 0.0);
            rect.AddVertexAt(1, new GeoPoint2(x1, y0), 0.0, 0.0, 0.0);
            rect.AddVertexAt(2, new GeoPoint2(x1, y1), 0.0, 0.0, 0.0);
            rect.AddVertexAt(3, new GeoPoint2(x0, y1), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(rect);
            return CadDocument.From(database, "hat42b.dxf");
        }

        [Fact]
        public void Row13_HpLayerMissingLayer_CreatesLayerAndPlacesHatchOnIt()
        {
            CadDocument doc = SquareDoc();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "SETVAR", "HPLAYER", "NONEXISTENT_LAY");
            Assert.False(doc.Database.LayerTable.Has("NONEXISTENT_LAY"));

            Run(session, "-HATCH", P(50, 50), Enter);

            Assert.True(doc.Database.LayerTable.Has("NONEXISTENT_LAY"));
            DxfLayerTableRecord created = doc.Database.LayerTable["NONEXISTENT_LAY"];
            Assert.Equal(7, created.ColorIndex);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal("NONEXISTENT_LAY", hatch.Layer);

            // Undoing the hatch undoes the auto-created layer as well.
            doc.Undo();
            Assert.Empty(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.False(doc.Database.LayerTable.Has("NONEXISTENT_LAY"));
        }

        [Fact]
        public void Row13_HpLayerMissingLayer_LivePreviewDoesNotCreateLayer()
        {
            CadDocument doc = SquareDoc();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "SETVAR", "HPLAYER", "PREVIEW_ONLY_LAY");
            Run(session, "HATCH");
            Assert.NotEmpty(session.Prompt.Preview.Items(P(50, 50)));

            Assert.False(doc.Database.LayerTable.Has("PREVIEW_ONLY_LAY"));
            session.Escape();
        }

        [Fact]
        public void Row11_GradientNotCentered_SetsShiftToOne_AndDefaultsUseAci5AndAci2()
        {
            CadDocument doc = SquareDoc();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "G", "GR_LINEAR", "0", "N", P(50, 50), Enter);

            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.IsGradient);
            Assert.Equal(1.0f, hatch.GradientShift);
            DxfGradientColor[] colors = hatch.GetGradientColors();
            Assert.Equal(2, colors.Length);
            Assert.True(colors[0].Color.IsByAci);
            Assert.Equal(5, colors[0].Color.ColorIndex);
            Assert.Equal(0x0000FF, colors[0].Color.ColorValue & 0xFFFFFF);
            Assert.True(colors[1].Color.IsByAci);
            Assert.Equal(2, colors[1].Color.ColorIndex);
            Assert.Equal(0xFFFF00, colors[1].Color.ColorValue & 0xFFFFFF);
        }

        [Fact]
        public void Row11_GradientSingleAndTwoColorPrompts_OfferAci5BlueAndAci2Yellow()
        {
            CadDocument doc = SquareDoc();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "G", "T");
            Assert.Equal("New gradient color [Truecolor/COlorbook] <5 (blue)>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("New gradient second color:[Truecolor/COlorbook] <2 (yellow)>:", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void Row22_SolidHatch_AppliesBackgroundColor_AndWritesAcadOriginXData()
        {
            CadDocument doc = SquareDoc();
            doc.HatchSettings.BackgroundColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2);
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "S", P(50, 50), Enter);

            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.IsSolidFill);
            Assert.False(hatch.BackgroundColor.IsNone);
            Assert.Equal(2, hatch.BackgroundColor.ColorIndex);

            IReadOnlyList<DxfTypedValue> acad = hatch.GetXDataForApplication("ACAD");
            Assert.NotNull(acad);
            Assert.Contains(acad, v => v.TypeCode == 1010);

            // HATCHSETORIGIN on SOLID records the new origin in ACAD 1010 XData.
            Run(session, "HATCHSETORIGIN", new[] { hatch.Handle }, Enter, P(15, 25));
            IReadOnlyList<DxfTypedValue> moved = hatch.GetXDataForApplication("ACAD");
            Assert.NotNull(moved);
            double x = double.Parse(
                moved.First(v => v.TypeCode == 1010).Value,
                System.Globalization.CultureInfo.InvariantCulture
            );
            double y = double.Parse(
                moved.First(v => v.TypeCode == 1020).Value,
                System.Globalization.CultureInfo.InvariantCulture
            );
            Assert.Equal(15.0, x, 9);
            Assert.Equal(25.0, y, 9);
            // Existing background colour XData is preserved alongside ACAD origin XData.
            Assert.Equal(2, hatch.BackgroundColor.ColorIndex);
        }

        [Fact]
        public void Row22_GradientHatch_DoesNotApplyBackgroundColor_ButWritesAcadOriginXData()
        {
            CadDocument doc = SquareDoc();
            doc.HatchSettings.BackgroundColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 2);
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "G", "GR_LINEAR", "0", "Y", P(50, 50), Enter);

            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.IsGradient);
            Assert.True(hatch.BackgroundColor.IsNone);
            IReadOnlyList<DxfTypedValue> acad = hatch.GetXDataForApplication("ACAD");
            Assert.NotNull(acad);
            Assert.Contains(acad, v => v.TypeCode == 1010);
        }

        [Fact]
        public void Row7_UserDefinedHatch_AppliesOriginOnCreate_HatchSetOrigin_AndHatchEdit()
        {
            CadDocument doc = SquareDoc();
            doc.HatchSettings.OriginX = 10.0;
            doc.HatchSettings.OriginY = 5.0;
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "U", "30", "5", "Y", P(50, 50), Enter);

            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(DxfHatchPatternType.UserDefined, hatch.PatternType);
            Assert.Equal(2, hatch.NumberOfPatternDefinitions);
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(0).BaseY, 9);
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(1).BaseX, 9);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(1).BaseY, 9);

            // -HATCHEDIT Properties preserves the user-defined hatch's origin (measured in AutoCAD 2021).
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "P", "U", "45", "8", "Y");
            Assert.Equal(8.0, hatch.PatternSpace, 9);
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(0).BaseY, 9);
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(1).BaseX, 9);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(1).BaseY, 9);

            // HATCHSETORIGIN moves both families of a double user-defined hatch and updates ACAD XData.
            Run(session, "HATCHSETORIGIN", new[] { hatch.Handle }, Enter, P(3, 4));
            Assert.Equal(3.0, hatch.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(4.0, hatch.GetPatternDefinitionAt(0).BaseY, 9);
            Assert.Equal(3.0, hatch.GetPatternDefinitionAt(1).BaseX, 9);
            Assert.Equal(4.0, hatch.GetPatternDefinitionAt(1).BaseY, 9);
            IReadOnlyList<DxfTypedValue> acad = hatch.GetXDataForApplication("ACAD");
            Assert.NotNull(acad);
            Assert.Equal(
                3.0,
                double.Parse(
                    acad.First(v => v.TypeCode == 1010).Value,
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                9
            );
            Assert.Equal(
                4.0,
                double.Parse(
                    acad.First(v => v.TypeCode == 1020).Value,
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                9
            );

            // Undoing HATCHSETORIGIN restores (10, 5).
            doc.Undo();
            DxfHatch undone = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(10.0, undone.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(5.0, undone.GetPatternDefinitionAt(0).BaseY, 9);
        }

        [Fact]
        public void Row16_OriginModeWithSeparateHatches_UsesCombinedBoundingBoxOfAllLoops()
        {
            var database = new DxfDatabase("AC1027");
            var r1 = new DxfPolyline { Closed = true };
            r1.AddVertexAt(0, new GeoPoint2(10, 20), 0.0, 0.0, 0.0);
            r1.AddVertexAt(1, new GeoPoint2(50, 20), 0.0, 0.0, 0.0);
            r1.AddVertexAt(2, new GeoPoint2(50, 60), 0.0, 0.0, 0.0);
            r1.AddVertexAt(3, new GeoPoint2(10, 60), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(r1);
            var r2 = new DxfPolyline { Closed = true };
            r2.AddVertexAt(0, new GeoPoint2(70, 20), 0.0, 0.0, 0.0);
            r2.AddVertexAt(1, new GeoPoint2(110, 20), 0.0, 0.0, 0.0);
            r2.AddVertexAt(2, new GeoPoint2(110, 80), 0.0, 0.0, 0.0);
            r2.AddVertexAt(3, new GeoPoint2(70, 80), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(r2);
            CadDocument doc = CadDocument.From(database, "sep-origin.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            // Combined bounding box is [10..110, 20..80], whose centre (HPORIGINMODE = 5) is (60, 50).
            Run(session, "SETVAR", "HPORIGINMODE", "5");
            Run(session, "-HATCH", "A", "H", "Y", Enter, P(30, 40), P(90, 40), Enter);

            List<DxfHatch> hatches = doc.ModelSpace.Block.OfType<DxfHatch>().ToList();
            Assert.Equal(2, hatches.Count);

            foreach (DxfHatch hatch in hatches)
            {
                DxfPatternDefinition line = hatch.GetPatternDefinitionAt(0);
                Assert.Equal(60.0, line.BaseX, 9);
                Assert.Equal(50.0, line.BaseY, 9);
            }

            // Select objects with HPORIGINMODE = 1 (BottomLeft) and HPSEPARATE = 1 also uses combined [10..110, 20..80] -> (10, 20).
            doc.Undo();
            Run(session, "SETVAR", "HPORIGINMODE", "1");
            Run(session, "-HATCH", "S", new[] { r1.Handle, r2.Handle }, Enter, Enter);
            List<DxfHatch> selectedHatches = doc.ModelSpace.Block.OfType<DxfHatch>().ToList();
            Assert.Equal(2, selectedHatches.Count);

            foreach (DxfHatch hatch in selectedHatches)
            {
                DxfPatternDefinition line = hatch.GetPatternDefinitionAt(0);
                Assert.Equal(10.0, line.BaseX, 9);
                Assert.Equal(20.0, line.BaseY, 9);
            }
        }

        [Fact]
        public void Row2_BuiltInPattern_RespectsMeasurementZeroVsOne_AndOriginMatches()
        {
            // AutoCAD 2021 (p2a-settings.txt:204-314): ANSI31 at scale 2, angle 30°
            // MEASUREMENT = 0 (imperial): offset (-0.241481, 0.0647048) (spacing 0.125 * 2 = 0.25)
            // MEASUREMENT = 1 (metric):   offset (-6.13363,  1.6435)    (spacing 3.175 * 2 = 6.35)
            CadDocument imperial = SquareDoc(measurement: DxfMeasurementValue.English);
            CadCommandSession impSession = Session(imperial);
            impSession.Tolerance = Tolerance.Default;
            Run(impSession, "-HATCH", "P", "ANSI31", "2", "30", P(50, 50), Enter);

            DxfHatch impHatch = Assert.Single(imperial.ModelSpace.Block.OfType<DxfHatch>());
            DxfPatternDefinition impLine = impHatch.GetPatternDefinitionAt(0);
            Assert.Equal(-0.24148145657, impLine.OffsetX, 6);
            Assert.Equal(0.06470476127, impLine.OffsetY, 6);

            // HATCHSETORIGIN on an imperial ANSI32 hatch recovers its exact imperial origin (no 25.4x drift).
            imperial.HatchSettings.PatternName = "ANSI32";
            imperial.HatchSettings.Scale = 1.0;
            imperial.HatchSettings.Angle = 0.0;
            imperial.HatchSettings.OriginX = 4.0;
            imperial.HatchSettings.OriginY = 3.0;
            Run(impSession, "HATCH", P(50, 50), Enter);
            DxfHatch impAnsi32 = imperial.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.Equal(4.0, CadHatchOrigin.Of(impAnsi32, imperial).X, 6);
            Assert.Equal(3.0, CadHatchOrigin.Of(impAnsi32, imperial).Y, 6);
            Assert.Equal(4.0 + 4.490128 / 25.4, impAnsi32.GetPatternDefinitionAt(1).BaseX, 5);

            // Metric drawing keeps exact metric spacing.
            CadDocument metric = SquareDoc(measurement: DxfMeasurementValue.Metric);
            CadCommandSession metSession = Session(metric);
            metSession.Tolerance = Tolerance.Default;
            Run(metSession, "-HATCH", "P", "ANSI31", "2", "30", P(50, 50), Enter);

            DxfHatch metHatch = Assert.Single(metric.ModelSpace.Block.OfType<DxfHatch>());
            DxfPatternDefinition metLine = metHatch.GetPatternDefinitionAt(0);
            Assert.Equal(-6.13362899694, metLine.OffsetX, 5);
            Assert.Equal(1.64350093638, metLine.OffsetY, 5);
        }

        [Fact]
        public void Row24_PatternNames_MatchAutoCadForUserSolidAndGradientByStyle()
        {
            // Measured in AutoCAD 2021 (probe.txt & probe3.txt):
            // -HATCH _P _U -> group 2 "_U", banner "Current hatch pattern:  _U"
            // -HATCH _P U  -> group 2 "_USER", banner "Current hatch pattern:  _USER"
            // -HATCH _P _S -> group 2 "_SOLID", banner "Current hatch pattern:  _SOLID", IsSolidFill = true
            // -HATCH _P S  -> group 2 "SOLID", banner "Current hatch pattern:  SOLID", IsSolidFill = true
            // -HATCH _P _G -> group 2 "SOLID" (Normal), "SOLID,_O" (Outer), "SOLID,_I" (Ignore), banner keeps non-gradient pattern
            CadDocument doc = SquareDoc();
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "_U", "0", "5", "N", P(50, 50), Enter);
            DxfHatch uHatch = doc.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.Equal("_U", uHatch.PatternName);
            Assert.Equal(DxfHatchPatternType.UserDefined, uHatch.PatternType);
            Assert.Contains("Current hatch pattern:  _U", session.History);

            Run(session, "-HATCH", "P", "U", "0", "5", "N", P(50, 50), Enter);
            DxfHatch userHatch = doc.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.Equal("_USER", userHatch.PatternName);
            Assert.Contains("Current hatch pattern:  _USER", session.History);

            Run(session, "-HATCH", "P", "_S", P(50, 50), Enter);
            DxfHatch underSolid = doc.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.True(underSolid.IsSolidFill);
            Assert.Equal("_SOLID", underSolid.PatternName);
            Assert.Contains("Current hatch pattern:  _SOLID", session.History);

            Run(session, "-HATCH", "P", "S", P(50, 50), Enter);
            DxfHatch plainSolid = doc.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.True(plainSolid.IsSolidFill);
            Assert.Equal("SOLID", plainSolid.PatternName);

            // Gradient under Outer (default HPISLANDDETECTION = 1) writes "SOLID,_O" and keeps Current hatch pattern non-gradient.
            Run(session, "-HATCH", "P", "G", "GR_LINEAR", "0", "Y", P(50, 50), Enter);
            DxfHatch gradOuter = doc.ModelSpace.Block.OfType<DxfHatch>().Last();
            Assert.True(gradOuter.IsGradient);
            Assert.Equal("SOLID,_O", gradOuter.PatternName);
            Assert.DoesNotContain("Current hatch pattern:  GR_LINEAR", session.History);

            // Gradient under Normal (0) writes "SOLID", under Ignore (2) writes "SOLID,_I".
            Run(session, "SETVAR", "HPISLANDDETECTION", "0");
            Run(session, "-HATCH", "P", "G", "GR_LINEAR", "0", "Y", P(50, 50), Enter);
            Assert.Equal("SOLID", doc.ModelSpace.Block.OfType<DxfHatch>().Last().PatternName);

            Run(session, "SETVAR", "HPISLANDDETECTION", "2");
            Run(session, "-HATCH", "P", "G", "GR_LINEAR", "0", "Y", P(50, 50), Enter);
            Assert.Equal("SOLID,_I", doc.ModelSpace.Block.OfType<DxfHatch>().Last().PatternName);
        }

        [Fact]
        public void Row1_AssociativeHatch_FollowsBoundaryMoveScaleRotateStretchAndIslandEdits()
        {
            CadDocument doc = SquareDoc();
            DxfPolyline rect = Assert.Single(doc.ModelSpace.Block.OfType<DxfPolyline>());
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(50, 50), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(10000.0, hatch.Area, 4);

            // 1. MOVE boundary alone by (50, 20): hatch follows, pattern origin stays (0, 0).
            Run(session, "MOVE", new[] { rect.Handle }, Enter, P(0, 0), P(50, 20));
            Assert.True(hatch.Associative);
            Assert.Equal(10000.0, hatch.Area, 4);
            GeoAabb3 movedBox = hatch.GeometricExtents;
            Assert.Equal(50.0, movedBox.Min.X, 6);
            Assert.Equal(20.0, movedBox.Min.Y, 6);
            Assert.Equal(150.0, movedBox.Max.X, 6);
            Assert.Equal(120.0, movedBox.Max.Y, 6);
            Assert.Equal(0.0, hatch.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(0.0, hatch.GetPatternDefinitionAt(0).BaseY, 9);

            // 2. SCALE boundary alone x2 about (50, 20): hatch scales to Area = 40000, PatternScale stays 1.0.
            Run(session, "SCALE", new[] { rect.Handle }, Enter, P(50, 20), "2");
            Assert.True(hatch.Associative);
            Assert.Equal(40000.0, hatch.Area, 4);
            Assert.Equal(1.0, hatch.PatternScale, 9);

            // 3. ROTATE boundary alone 90° about (50, 20): hatch rotates, PatternAngle stays 0.0.
            Run(session, "ROTATE", new[] { rect.Handle }, Enter, P(50, 20), "90");
            Assert.True(hatch.Associative);
            Assert.Equal(40000.0, hatch.Area, 4);
            Assert.Equal(0.0, hatch.PatternAngle, 9);
            GeoAabb3 rotBox = hatch.GeometricExtents;
            Assert.Equal(-150.0, rotBox.Min.X, 6);
            Assert.Equal(20.0, rotBox.Min.Y, 6);
            Assert.Equal(50.0, rotBox.Max.X, 6);
            Assert.Equal(220.0, rotBox.Max.Y, 6);

            // 4. Undo restores previous state cleanly.
            doc.Undo();
            DxfHatch undone = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(undone.Associative);
            Assert.Equal(50.0, undone.GeometricExtents.Min.X, 6);
            Assert.Equal(250.0, undone.GeometricExtents.Max.X, 6);
        }

        [Fact]
        public void Row1_AssociativeHatch_FollowsStretchAndIslandMoveOrErase()
        {
            var database = new DxfDatabase("AC1027");
            var outer = new DxfPolyline { Closed = true };
            outer.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            outer.AddVertexAt(1, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            outer.AddVertexAt(2, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            outer.AddVertexAt(3, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(outer);
            var island = new DxfPolyline { Closed = true };
            island.AddVertexAt(0, new GeoPoint2(30, 30), 0.0, 0.0, 0.0);
            island.AddVertexAt(1, new GeoPoint2(70, 30), 0.0, 0.0, 0.0);
            island.AddVertexAt(2, new GeoPoint2(70, 70), 0.0, 0.0, 0.0);
            island.AddVertexAt(3, new GeoPoint2(30, 70), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(island);
            CadDocument doc = CadDocument.From(database, "island.dxf");

            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(10, 10), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(8400.0, hatch.Area, 4);

            // MOVE island inside outer boundary: island loop follows, stays associative.
            Run(session, "MOVE", new[] { island.Handle }, Enter, P(0, 0), P(10, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(8400.0, hatch.Area, 4);
            Assert.Equal(2, hatch.NumberOfLoops);

            // ERASE island: island loop is removed, outer loop stays associative, no disassociation notice.
            int beforeErase = session.History.Count;
            Run(session, "ERASE", new[] { island.Handle }, Enter);
            Assert.True(hatch.Associative);
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(10000.0, hatch.Area, 4);
            Assert.DoesNotContain(session.History.Skip(beforeErase), l =>
                l.Contains("Hatch boundary associativity removed.")
            );

            // STRETCH crossing window over right edge (+50, 0): hatch stretches to Area = 15000.
            Run(session, "STRETCH", "C", P(120, -10), P(80, 110), Enter, P(0, 0), P(50, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(15000.0, hatch.Area, 4);
            Assert.Equal(150.0, hatch.GeometricExtents.Max.X, 6);
        }

        [Fact]
        public void Row1_AssociativeHatch_DisassociatesOnBoundaryEraseOrStandaloneTransform_AndStaysAssociatedWhenTransformedTogether()
        {
            CadDocument doc = SquareDoc();
            DxfPolyline rect = Assert.Single(doc.ModelSpace.Block.OfType<DxfPolyline>());
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(50, 50), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());

            // Transform boundary + hatch together: stays associative, pattern transforms, no notice.
            int beforeTogether = session.History.Count;
            Run(session, "SCALE", new[] { rect.Handle, hatch.Handle }, Enter, P(0, 0), "2");
            Assert.True(hatch.Associative);
            Assert.Equal(2.0, hatch.PatternScale, 9);
            Assert.DoesNotContain(session.History.Skip(beforeTogether), l =>
                l.Contains("Hatch boundary associativity removed.")
            );

            // COPY boundary + hatch together: copied hatch associates with copied boundary.
            Run(session, "COPY", new[] { rect.Handle, hatch.Handle }, Enter, P(0, 0), P(300, 0), Enter);
            List<DxfHatch> hatches = doc.ModelSpace.Block.OfType<DxfHatch>().ToList();
            Assert.Equal(2, hatches.Count);
            DxfHatch copiedHatch = hatches.Single(h => h.Handle != hatch.Handle);
            DxfPolyline copiedRect = doc.ModelSpace.Block.OfType<DxfPolyline>().Single(p => p.Handle != rect.Handle);
            Assert.True(copiedHatch.Associative);
            Assert.Equal(copiedRect.Handle, Assert.Single(copiedHatch.GetAssociatedObjects()).Handle);

            // Transform hatch alone: disassociates and prints AutoCAD notice.
            int beforeAlone = session.History.Count;
            Run(session, "MOVE", new[] { hatch.Handle }, Enter, P(0, 0), P(10, 0));
            Assert.False(hatch.Associative);
            Assert.Empty(hatch.GetAssociatedObjects());
            Assert.Contains("Hatch boundary associativity removed.", session.History.Skip(beforeAlone));

            // ERASE outer boundary of copied hatch: disassociates and prints AutoCAD notice.
            int beforeBoundaryErase = session.History.Count;
            Run(session, "ERASE", new[] { copiedRect.Handle }, Enter);
            Assert.False(copiedHatch.Associative);
            Assert.Empty(copiedHatch.GetAssociatedObjects());
            Assert.Contains("Hatch boundary associativity removed.", session.History.Skip(beforeBoundaryErase));
        }

        [Fact]
        public void Row1_AssociativeHatch_FourLineBoundary_FollowsStretchAndDisassociatesWhenOpened()
        {
            var database = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 100, 0));
            var l3 = new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0));
            var l4 = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0));
            database.ModelSpace.AppendEntity(l1);
            database.ModelSpace.AppendEntity(l2);
            database.ModelSpace.AppendEntity(l3);
            database.ModelSpace.AppendEntity(l4);
            CadDocument doc = CadDocument.From(database, "four-lines.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(50, 50), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(4, hatch.GetAssociatedObjects().Count);

            // STRETCH right edge (+50, 0): 4 lines stay closed -> hatch updates to 150x100 and stays associative.
            Run(session, "STRETCH", "C", P(120, -10), P(80, 110), Enter, P(0, 0), P(50, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(15000.0, hatch.Area, 4);

            // MOVE right edge alone away by (50, 0) on a pick-internal-point (derived/polyline) four-LINE hatch:
            // breaks closure -> disassociates with notice. Measured in AutoCAD 2021 (.claude/tmp/ht70-acad/probe2.utf8.txt
            // B1, probe3.utf8.txt P2/P3, probe4.utf8.txt Q1 with CONSTRAINTINFER=0: ASSOC=0, "Hatch boundary associativity
            // removed.", 97=0; earlier nit41 probe-r2 H1/H5 stayed ASSOC=1 only because CONSTRAINTINFER=1 kept LINE.._C
            // corners coincident so the loop never opened). Select-objects multi-object hatches stay associative with
            // NotClosed instead (see HatchMultiObjectAssocTests).
            int beforeOpen = session.History.Count;
            Run(session, "MOVE", new[] { l2.Handle }, Enter, P(0, 0), P(50, 0));
            Assert.False(hatch.Associative);
            Assert.Empty(hatch.GetAssociatedObjects());
            Assert.Contains("Hatch boundary associativity removed.", session.History.Skip(beforeOpen));
        }

        [Fact]
        public void Row22_SolidAndGradientAcadOrigin_SurvivesHatchEditAndHatchEditor()
        {
            CadDocument doc = SquareDoc();
            CadCommandSession session = Session(doc);

            Run(session, "-HATCH", "P", "SOLID", P(50, 50), Enter);
            DxfHatch solid = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Run(session, "HATCHSETORIGIN", new[] { solid.Handle }, Enter, P(15, 25));

            // Edit via Hatch Editor (IslandStyle change): ACAD 1010 origin must stay (15, 25).
            CadHatchSettings edited = CadCommands.HatchSettingsOf(solid, doc);
            edited.IslandStyle = DxfHatchStyle.Normal;
            CadEditResult editorResult = CadHatchEditor.ApplySettings(doc, new[] { solid.Handle }, edited, out _);
            Assert.True(editorResult.Succeeded);

            IReadOnlyList<DxfTypedValue> solidAcad = solid.GetXDataForApplication("ACAD");
            Assert.NotNull(solidAcad);
            DxfTypedValue solidX = solidAcad.First(v => v.TypeCode == 1010);
            DxfTypedValue solidY = solidAcad.First(v => v.TypeCode == 1020);
            Assert.Equal(15.0, double.Parse(solidX.Value, CultureInfo.InvariantCulture), 6);
            Assert.Equal(25.0, double.Parse(solidY.Value, CultureInfo.InvariantCulture), 6);

            // Edit via -HATCHEDIT Properties on a Gradient hatch: ACAD 1010 origin must stay (15, 25).
            Run(session, "-HATCHEDIT", new[] { solid.Handle }, "P", "G", "GR_LINEAR", "45", "Y");
            IReadOnlyList<DxfTypedValue> gradAcad = solid.GetXDataForApplication("ACAD");
            Assert.NotNull(gradAcad);
            DxfTypedValue gradX = gradAcad.First(v => v.TypeCode == 1010);
            DxfTypedValue gradY = gradAcad.First(v => v.TypeCode == 1020);
            Assert.Equal(15.0, double.Parse(gradX.Value, CultureInfo.InvariantCulture), 6);
            Assert.Equal(25.0, double.Parse(gradY.Value, CultureInfo.InvariantCulture), 6);
        }

        [Fact]
        public void Row7_UserDefinedHatch_OriginDoesNotDriftOnSameValuesAngleOnlyOrHatchEditorEdit()
        {
            CadDocument doc = SquareDoc();
            doc.HatchSettings.OriginX = 10.0;
            doc.HatchSettings.OriginY = 5.0;
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "U", "30", "5", "Y", P(50, 50), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(0).BaseX, 6);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(0).BaseY, 6);

            // 1. Re-applying the exact same user-defined values through -HATCHEDIT must not add (10, 5) again.
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "P", "U", "30", "5", "Y");
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(0).BaseX, 6);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(0).BaseY, 6);
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(1).BaseX, 6);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(1).BaseY, 6);

            // 2. Changing only the angle through -HATCHEDIT must keep (10, 5), not rotate and add it.
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "P", "U", "45", "5", "Y");
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(0).BaseX, 6);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(0).BaseY, 6);
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(1).BaseX, 6);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(1).BaseY, 6);
            Assert.Equal(45.0, hatch.PatternAngle * 180.0 / Math.PI, 6);

            // 3. Changing a non-pattern setting (IslandStyle) via Hatch Editor must keep (10, 5).
            CadHatchSettings edited = CadCommands.HatchSettingsOf(hatch, doc);
            edited.IslandStyle = DxfHatchStyle.Normal;
            CadEditResult result = CadHatchEditor.ApplySettings(doc, new[] { hatch.Handle }, edited, out _);
            Assert.True(result.Succeeded);
            Assert.Equal(DxfHatchStyle.Normal, hatch.HatchStyle);
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(0).BaseX, 6);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(0).BaseY, 6);
            Assert.Equal(10.0, hatch.GetPatternDefinitionAt(1).BaseX, 6);
            Assert.Equal(5.0, hatch.GetPatternDefinitionAt(1).BaseY, 6);
        }

        [Fact]
        public void Row24_MatchPropAndPropertyEditor_TreatUnderscoreSolidAndUnderscoreUAsSolidAndUserDefined()
        {
            var database = new DxfDatabase("AC1027");
            var r1 = new DxfPolyline { Closed = true };
            r1.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            r1.AddVertexAt(1, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            r1.AddVertexAt(2, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            r1.AddVertexAt(3, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            var r2 = new DxfPolyline { Closed = true };
            r2.AddVertexAt(0, new GeoPoint2(150, 0), 0.0, 0.0, 0.0);
            r2.AddVertexAt(1, new GeoPoint2(250, 0), 0.0, 0.0, 0.0);
            r2.AddVertexAt(2, new GeoPoint2(250, 100), 0.0, 0.0, 0.0);
            r2.AddVertexAt(3, new GeoPoint2(150, 100), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(r1);
            database.ModelSpace.AppendEntity(r2);
            CadDocument doc = CadDocument.From(database, "matchprop-solid.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "_S", P(50, 50), Enter);
            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(200, 50), Enter);
            DxfHatch[] hatches = doc.ModelSpace.Block.OfType<DxfHatch>().ToArray();
            Assert.Equal(2, hatches.Length);
            DxfHatch solidSource = hatches[0];
            DxfHatch target = hatches[1];
            Assert.True(solidSource.IsSolidFill);
            Assert.Equal("_SOLID", solidSource.PatternName);
            Assert.False(target.IsSolidFill);

            // MATCHPROP from _SOLID to ANSI31 must leave the target a real solid fill, not an empty pattern.
            Run(session, "MATCHPROP", new[] { solidSource.Handle }, new[] { target.Handle }, Enter);
            Assert.True(target.IsSolidFill);
            Assert.Equal("_SOLID", target.PatternName);

            // Properties Type row on _SOLID must not wipe IsSolidFill.
            CadEditResult typeResult = CadPropertyEditor.Set(doc, new[] { solidSource.Handle }, "Type", "Predefined");
            Assert.True(typeResult.Succeeded);
            Assert.True(solidSource.IsSolidFill);

            // Properties Pattern name row accepting _U and _SOLID.
            CadEditResult userResult = CadPropertyEditor.Set(doc, new[] { target.Handle }, "Pattern name", "_U");
            Assert.True(userResult.Succeeded);
            Assert.Equal(DxfHatchPatternType.UserDefined, target.PatternType);
            Assert.Equal("_U", target.PatternName);
            Assert.False(target.IsSolidFill);

            CadEditResult solidAgain = CadPropertyEditor.Set(doc, new[] { target.Handle }, "Pattern name", "_SOLID");
            Assert.True(solidAgain.Succeeded);
            Assert.True(target.IsSolidFill);
            Assert.Equal("_SOLID", target.PatternName);
        }

        [Fact]
        public void Row2_CadMakeAndCadHatchOutlines_RespectMeasurementZeroInEnglishDrawings()
        {
            CadDocument doc = SquareDoc(measurement: DxfMeasurementValue.English);
            DxfPolyline square = Assert.Single(doc.ModelSpace.Block.OfType<DxfPolyline>());

            IReadOnlyList<string> madeAnsi = CadMake.Run(
                doc,
                "hatchFromHandles",
                new CadMakeArgs()
                    .Set("handles", new[] { square.Handle })
                    .Set("pattern", "ANSI31")
                    .Set("scale", 1.0)
                    .Set("angle", 0.0)
            );
            DxfHatch ansi = (DxfHatch)doc.FindEntity(Assert.Single(madeAnsi));
            DxfPatternDefinition ansiLine = ansi.GetPatternDefinitionAt(0);
            Assert.Equal(-0.0883883476, ansiLine.OffsetX, 6);
            Assert.Equal(0.0883883476, ansiLine.OffsetY, 6);

            // Pattern whose first line starts away from (0, 0) (AR-CONC) must recover origin (0, 0) via CadHatchOrigin.Of.
            IReadOnlyList<string> madeConc = CadMake.Run(
                doc,
                "hatchFromHandles",
                new CadMakeArgs()
                    .Set("handles", new[] { square.Handle })
                    .Set("pattern", "AR-CONC")
                    .Set("scale", 1.0)
                    .Set("angle", 0.0)
            );
            DxfHatch conc = (DxfHatch)doc.FindEntity(Assert.Single(madeConc));
            GeoPoint2 origin = CadHatchOrigin.Of(conc, doc);
            Assert.Equal(0.0, origin.X, 6);
            Assert.Equal(0.0, origin.Y, 6);
        }

        [Fact]
        public void Row1_CircleCutByLine_MovingLineKeepsPickedUpperRegion()
        {
            var database = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 50.0);
            var line = new DxfLine(new GeoPoint3(-60, 0, 0), new GeoPoint3(60, 0, 0));
            database.ModelSpace.AppendEntity(circle);
            database.ModelSpace.AppendEntity(line);
            CadDocument doc = CadDocument.From(database, "circle-line.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(0, 25), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.InRange(hatch.Area, 3920.0, 3935.0);

            // MOVE the dividing line up by (0, 10): the picked upper region shrinks to ~2933.7, never flipping to the lower ~4920.3.
            Run(session, "MOVE", new[] { line.Handle }, Enter, P(0, 0), P(0, 10));
            Assert.True(hatch.Associative);
            double expectedUpper = 50.0 * 50.0 * Math.Acos(10.0 / 50.0) - 10.0 * Math.Sqrt(50.0 * 50.0 - 10.0 * 10.0);
            Assert.InRange(hatch.Area, expectedUpper - 5.0, expectedUpper + 5.0);

            // MOVE both boundary objects away by (200, 0) without the hatch: rigid-shifted seed keeps the upper region.
            Run(session, "MOVE", new[] { circle.Handle, line.Handle }, Enter, P(0, 0), P(200, 0));
            Assert.True(hatch.Associative);
            Assert.InRange(hatch.Area, expectedUpper - 5.0, expectedUpper + 5.0);
        }

        [Fact]
        public void Row1_NonGeometricPropertyChange_DoesNotRebuildOrDropAssociativity_AndGapToleranceRebuilds()
        {
            // Part A: four lines with a 2-unit gap, GapTolerance = 3.
            var gapDb = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 98, 0));
            var l3 = new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0));
            var l4 = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0));
            gapDb.ModelSpace.AppendEntity(l1);
            gapDb.ModelSpace.AppendEntity(l2);
            gapDb.ModelSpace.AppendEntity(l3);
            gapDb.ModelSpace.AppendEntity(l4);
            CadDocument gapDoc = CadDocument.From(gapDb, "gap-assoc.dxf");
            gapDoc.HatchSettings.GapTolerance = 3.0;
            CadCommandSession gapSession = Session(gapDoc);
            gapSession.Tolerance = Tolerance.Default;

            Run(gapSession, "-HATCH", "P", "ANSI31", "1", "0", P(50, 50), Enter);
            DxfHatch gapHatch = Assert.Single(gapDoc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(gapHatch.Associative);
            Assert.InRange(gapHatch.Area, 9990.0, 10010.0);

            // CHPROP colour on one boundary line must neither drop associativity nor rewrite the hatch.
            Run(gapSession, "CHPROP", new[] { l1.Handle }, Enter, "C", "1", Enter);
            Assert.True(gapHatch.Associative);
            Assert.InRange(gapHatch.Area, 9990.0, 10010.0);

            // STRETCH right edge (+20, 0) while gap stays 2 (< GapTolerance 3): rebuild uses GapTolerance and stays associative.
            Run(gapSession, "STRETCH", "C", P(120, -10), P(80, 110), Enter, P(0, 0), P(20, 0));
            Assert.True(gapHatch.Associative);
            Assert.InRange(gapHatch.Area, 11990.0, 12010.0);

            // Part B: pick inside a circle, then CHPROP colour on the circle must leave hatch DXF bit-for-bit identical.
            var circleDb = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 50.0);
            circleDb.ModelSpace.AppendEntity(circle);
            CadDocument circleDoc = CadDocument.From(circleDb, "pick-circle-color.dxf");
            CadCommandSession circleSession = Session(circleDoc);
            circleSession.Tolerance = Tolerance.Default;

            Run(circleSession, "-HATCH", "P", "ANSI31", "1", "0", P(0, 0), Enter);
            DxfHatch circleHatch = Assert.Single(circleDoc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(circleHatch.Associative);
            CadHatchOrigin.AcDbHatchStart(circleHatch, out _, out IReadOnlyList<DxfTypedValue> rawBefore);
            var beforeGroups = rawBefore.Select(g => ((int)g.TypeCode, g.Value)).ToList();

            IReadOnlyList<CadEditRecord> changedRecords = null;
            circleDoc.Changed += (_, args) => changedRecords = args.Records;
            Run(circleSession, "CHPROP", new[] { circle.Handle }, Enter, "C", "1", Enter);

            Assert.True(circleHatch.Associative);
            Assert.DoesNotContain(changedRecords, r => r.Handle == circleHatch.Handle);
            CadHatchOrigin.AcDbHatchStart(circleHatch, out _, out IReadOnlyList<DxfTypedValue> rawAfter);
            var afterGroups = rawAfter.Select(g => ((int)g.TypeCode, g.Value)).ToList();
            Assert.Equal(beforeGroups, afterGroups);
        }

        [Fact]
        public void Row1_ActiveXVlaPutEndPointAndStartPoint_UpdatesAssociativeHatch()
        {
            var database = new DxfDatabase("AC1027");
            var bottom = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var right = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 100, 0));
            var top = new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0));
            var left = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0));
            database.ModelSpace.AppendEntity(bottom);
            database.ModelSpace.AppendEntity(right);
            database.ModelSpace.AppendEntity(top);
            database.ModelSpace.AppendEntity(left);
            CadDocument doc = CadDocument.From(database, "vla-assoc.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(50, 50), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.Equal(10000.0, hatch.Area, 4);

            // ActiveX property edits record "End point" / "Start point"; both must update the associative hatch.
            session.Feed("(vl-load-com)");
            session.Feed(
                "(vla-put-EndPoint (vlax-ename->vla-object (handent \"" + top.Handle + "\")) (vlax-3d-point -30 100 0))"
            );
            session.Feed(
                "(vla-put-StartPoint (vlax-ename->vla-object (handent \""
                    + left.Handle
                    + "\")) (vlax-3d-point -30 100 0))"
            );

            Assert.True(hatch.Associative);
            Assert.Equal(11500.0, hatch.Area, 4);
        }

        [Fact]
        public void Row1_UBandBoundary_MovedThenLineMoved_UpdatesSeedAndKeepsBandRegion()
        {
            var database = new DxfDatabase("AC1027");
            var uBand = new DxfPolyline { Closed = false };
            GeoPoint2[] pts =
            {
                new GeoPoint2(0, 100),
                new GeoPoint2(0, 0),
                new GeoPoint2(100, 0),
                new GeoPoint2(100, 100),
                new GeoPoint2(80, 100),
                new GeoPoint2(80, 20),
                new GeoPoint2(20, 20),
                new GeoPoint2(20, 100),
            };

            for (int i = 0; i < pts.Length; i++)
            {
                uBand.AddVertexAt(i, pts[i], 0.0, 0.0, 0.0);
            }

            var topLine = new DxfLine(new GeoPoint3(-10, 100, 0), new GeoPoint3(110, 100, 0));
            database.ModelSpace.AppendEntity(uBand);
            database.ModelSpace.AppendEntity(topLine);
            CadDocument doc = CadDocument.From(database, "u-band.dxf");
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;

            Run(session, "-HATCH", "P", "ANSI31", "1", "0", P(10, 50), Enter);
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);
            Assert.InRange(hatch.Area, 5195.0, 5205.0);

            // MOVE both boundary objects by (200, 0) without the hatch: band stays 5200 and seed moves to (210, 50).
            Run(session, "MOVE", new[] { uBand.Handle, topLine.Handle }, Enter, P(0, 0), P(200, 0));
            Assert.True(hatch.Associative);
            Assert.InRange(hatch.Area, 5195.0, 5205.0);
            Assert.True(hatch.NumSeedPoints >= 1);
            Assert.Equal(210.0, hatch.GetSeedPointAt(0).X, 4);
            Assert.Equal(50.0, hatch.GetSeedPointAt(0).Y, 4);

            // MOVE only the top line by (0, -5): updated seed stays inside the U-band -> area 5000 (not inner pocket 4500).
            Run(session, "MOVE", new[] { topLine.Handle }, Enter, P(0, 0), P(0, -5));
            Assert.True(hatch.Associative);
            Assert.InRange(hatch.Area, 4995.0, 5005.0);
        }
    }
}
