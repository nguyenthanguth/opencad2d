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
    }
}
