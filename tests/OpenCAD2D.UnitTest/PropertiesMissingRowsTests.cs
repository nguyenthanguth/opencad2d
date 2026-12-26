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
    /// Arc length symbol, a jogged radius's Jog angle and the rows of a gradient.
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
            Assert.Equal("0,0,255", Row(document, hatch, "Color 1").Value);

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
    }
}
