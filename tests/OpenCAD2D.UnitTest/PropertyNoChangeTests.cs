using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A value typed into Properties that changes nothing leaves no undo step.</summary>
    public class PropertyNoChangeTests
    {
        [Fact]
        public void AssociativeNo_OnAHatchThatIsNot_IsNoStep()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "hatch.dxf");
            var hatch = new DxfHatch { Associative = false };
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "SOLID");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 0), new GeoPoint2(10, 10) },
                new[] { 0.0, 0.0, 0.0 }
            );
            document.ModelSpace.Block.AppendEntity(hatch);

            CadEditResult result = CadPropertyEditor.Set(document, new[] { hatch.Handle }, "Associative", "No");

            Assert.True(result.Succeeded);
            Assert.Null(document.NextUndo);
        }

        [Fact]
        public void ClosedNo_OnAClosedSplineWithNoInteriorKnot_IsNoStep()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "spline.dxf");
            var spline = new DxfSpline(
                3,
                false,
                true,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(10, 10, 0),
                    new GeoPoint3(20, -10, 0),
                    new GeoPoint3(0, 0, 0),
                },
                new[] { 0.0, 0, 0, 0, 1, 1, 1, 1 },
                null,
                1E-10,
                1E-10
            );
            document.ModelSpace.Block.AppendEntity(spline);
            Assert.True(spline.Closed);

            CadEditResult result = CadPropertyEditor.Set(document, new[] { spline.Handle }, "Closed", "No");

            Assert.True(result.Succeeded);
            Assert.Null(document.NextUndo);
        }
    }
}
