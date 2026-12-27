using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Rows of AutoCAD 2021's Properties (the LocalName its dumpallproperties gives) that were missing: an arc dimension's
    /// Arc length symbol, a jogged radius's Jog angle and locations, the rows of a gradient, sub-unit scales, Tolerance
    /// alignment, ISO pen width and a viewport's Layer property overrides.
    /// </summary>
    public class PropertiesMissingRowsTests
    {
        private static CadPropertyRow Row(CadDocument document, DxfEntity entity, string label) =>
            CadProperties
                .Describe(document, null, new[] { entity.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == label);

        private static void Set(CadDocument document, DxfEntity entity, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { entity.Handle }, label, value);
            Assert.True(result.Succeeded, label + ": " + result.Message);
        }

        private static bool Refused(CadDocument document, DxfEntity entity, string label, string value) =>
            !CadPropertyEditor.Set(document, new[] { entity.Handle }, label, value).Succeeded;

        [Fact]
        public void AnArcDimensionHasItsArcLengthSymbol()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "ARC", "C", "0,0", "10,0", "0,10", "DIMARC", "7.07,7.07", "12,12");
            DxfArcDimension dimension = All<DxfArcDimension>(document.ModelSpace).Single();

            Assert.Equal("Preceding dimension text", Row(document, dimension, "Arc length symbol").Value);
            Set(document, dimension, "Arc length symbol", "None");
            Assert.Equal(2, dimension.Dimarcsym);
            Assert.Equal("None", Row(document, dimension, "Arc length symbol").Value);
        }

        [Fact]
        public void AJoggedRadiusHasItsJogAngle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "0,0", "10", "DIMJOGGED", "10,0", "-5,0", "14,4", "12,0");
            DxfRadialDimensionLarge dimension = All<DxfRadialDimensionLarge>(document.ModelSpace).Single();

            Assert.Equal("45", Row(document, dimension, "Jog angle").Value);
            Set(document, dimension, "Jog angle", "30");
            Assert.Equal(Math.PI / 6, dimension.Dimjogang, 9);
            Assert.True(Refused(document, dimension, "Jog angle", "2"));
            Assert.True(Refused(document, dimension, "Jog angle", "91"));
        }

        [Fact]
        public void AGradientHasItsColoursAngleCentreAndName()
        {
            CadDocument document = Blank();
            var hatch = new DxfHatch();
            document.ApplyEdit("Add", null, s => s.Append(document.ModelSpace, hatch));
            hatch.SetGradient(DxfGradientPatternType.PreDefinedGradient, "CYLINDER");
            hatch.AppendLoop(
                DxfHatchLoopTypes.Default,
                new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(10, 0),
                    new GeoPoint2(10, 10),
                    new GeoPoint2(0, 10),
                    new GeoPoint2(0, 0),
                },
                new double[5]
            );

            Assert.Equal("Cylinder", Row(document, hatch, "Gradient name").Value);
            Assert.Equal("Yes", Row(document, hatch, "Centered").Value);
            Assert.Equal("0", Row(document, hatch, "Angle").Value);
            // Index 5, as AutoCAD's -HATCH writes a new gradient (63 is 5).
            Assert.Equal("Blue", Row(document, hatch, "Color 1").Value);

            Set(document, hatch, "Color 1", "1");
            Set(document, hatch, "Color 2", "5");
            Set(document, hatch, "Centered", "No");
            Set(document, hatch, "Angle", "30");
            Set(document, hatch, "Gradient name", "Inverted Curved");

            Assert.Equal(new[] { 1, 5 }, hatch.GetGradientColors().Select(c => (int)c.Color.ColorIndex).ToArray());
            Assert.Equal(1.0f, hatch.GradientShift);
            Assert.Equal(Math.PI / 6, hatch.GradientAngle, 9);
            Assert.Equal("INVCURVED", hatch.GradientName);
            Assert.True(Refused(document, hatch, "Color 1", "ByLayer"));
            Assert.True(Refused(document, hatch, "Gradient name", "Round"));

            // One undo step each.
            document.Undo();
            Assert.Equal("CYLINDER", All<DxfHatch>(document.ModelSpace).Single().GradientName);
        }

        // The rows of AutoCAD 2021's dumpallproperties (LocalName) that the lead had still to be taken: see below, each.

        [Fact]
        public void ALinearDimensionShowsItsSubUnitScalesAndTakesAToleranceAlignment()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,50", "40,50", "20,60", "DIMLINEAR", "0,70", "40,70", "20,80");
            DxfDimension[] two = All<DxfDimension>(document.ModelSpace).ToArray();

            Assert.Equal("100.0000", Row(document, two[0], "Dim sub-units scale").Value);
            Assert.Equal("100.0000", Row(document, two[0], "Alt sub-units scale").Value);
            Assert.True(Row(document, two[0], "Dim sub-units scale").IsReadOnly);
            Assert.Equal("Operational symbols", Row(document, two[0], "Tolerance alignment").Value);

            string[] handles = two.Select(d => d.Handle).ToArray();
            Assert.True(
                CadPropertyEditor.Set(document, handles, "Tolerance alignment", "Decimal separators").Succeeded
            );
            Assert.All(two, d => Assert.Equal(1, d.Dimtaln));
            document.Undo();
            Assert.All(All<DxfDimension>(document.ModelSpace), d => Assert.Equal(0, d.Dimtaln));
            document.Redo();
            var read = DxfDatabase.Parse(document.Database.ToText());
            Assert.All(read.ModelSpace.Cast<DxfEntity>().OfType<DxfDimension>(), d => Assert.Equal(1, d.Dimtaln));
        }

        [Fact]
        public void AJoggedRadiusHasItsJogAndCentreLocations()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", "0,0", "10", "DIMJOGGED", "10,0", "-5,0", "14,4", "12,0");
            DxfRadialDimensionLarge dimension = All<DxfRadialDimensionLarge>(document.ModelSpace).Single();

            Assert.Equal("-5.0000", Row(document, dimension, "Center location override X").Value);
            Set(document, dimension, "Center location override Y", "3");
            Set(document, dimension, "Jog location X", "2");
            Set(document, dimension, "Jog location Y", "1.5");
            Assert.Equal(new GeoPoint3(-5, 3, 0), dimension.OverrideCenter);
            Assert.Equal(new GeoPoint3(2, 1.5, 0), dimension.JogPoint);
            Assert.Equal("1.5000", Row(document, dimension, "Jog location Y").Value);
            document.Undo();
            Assert.NotEqual(1.5, All<DxfRadialDimensionLarge>(document.ModelSpace).Single().JogPoint.Y);
        }

        [Fact]
        public void AnIsoHatchHasItsPenWidth()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", "0,0", "30,20", "RECTANG", "40,0", "70,20");
            Run(session, "-HATCH", "P", "ACAD_ISO02W100", "1", "0", "5,5", Enter);
            Run(session, "-HATCH", "P", "ANSI31", "2", "0", "45,5", Enter);
            DxfHatch[] two = All<DxfHatch>(document.ModelSpace).ToArray();

            // AutoCAD 2021: the width in hundredths of a millimetre is a hundred times the scale; read only for a pattern
            // that is no ISO one, and blank where the scale is no pen's width.
            Assert.Equal("1.00 mm", Row(document, two[0], "ISO pen width").Value);
            Assert.False(Row(document, two[0], "ISO pen width").IsReadOnly);
            Assert.Equal("2.00 mm", Row(document, two[1], "ISO pen width").Value);
            Assert.True(Row(document, two[1], "ISO pen width").IsReadOnly);
            Assert.True(Refused(document, two[1], "ISO pen width", "0.50 mm"));

            Set(document, two[0], "ISO pen width", "0.50 mm");
            Assert.Equal(0.5, two[0].PatternScale, 12);
            Set(document, two[0], "Scale", "3");
            Assert.Equal(string.Empty, Row(document, two[0], "ISO pen width").Value);
            document.Undo();
            Assert.Equal("0.50 mm", Row(document, two[0], "ISO pen width").Value);
        }

        [Fact]
        public void AViewportSaysWhetherItsLayersHaveOverrides()
        {
            CadDocument document = LayoutTests.TwoViewports();
            CadSpace plan = document.Spaces.Single(s => s.Name == "Plan");
            DxfViewport viewport = plan
                .Block.Cast<DxfEntity>()
                .OfType<DxfViewport>()
                .OrderByDescending(v => v.Width * v.Height > 0 ? v.CenterPoint.X : double.MinValue)
                .First();

            Assert.Equal("No", Row(document, viewport, "Layer property overrides").Value);
            document.ApplyEdit("VPLAYER", null, s =>
                s.Database.LayerTable["0"].GetViewportOverrides(viewport).Color = DxfColor.FromColorIndex(
                    DxfColorMethod.ByAci,
                    1
                )
            );
            Assert.Equal("Yes", Row(document, viewport, "Layer property overrides").Value);
            Assert.True(Row(document, viewport, "Layer property overrides").IsReadOnly);
        }
    }
}
