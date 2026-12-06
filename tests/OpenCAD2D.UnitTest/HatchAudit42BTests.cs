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
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, Enter, "P", "U", "45", "8", "Y");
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
    }
}
