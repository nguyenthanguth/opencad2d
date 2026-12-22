using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>The drawing <c>new_drawing</c> makes is the app's new metric drawing: its styles and its MEASUREMENT.</summary>
    public class Ds1McpNewDrawingTests
    {
        [Fact]
        public void ANewDrawing_HasTheStylesAndTheMeasurementOfTheMetricTemplate()
        {
            using LocalBackend backend = LocalBackend.New();
            DxfDatabase made = backend.Document.Database;

            Assert.NotNull(made.GetHeader("$MEASUREMENT"));
            Assert.Equal(DxfMeasurementValue.Metric, made.Measurement);
            Assert.Equal(
                new[] { "Annotative", "Standard" },
                made.TextStyleTable.Select(s => s.Name).OrderBy(n => n, System.StringComparer.Ordinal)
            );
            Assert.Equal(
                new[] { "Annotative", "ISO-25", "Standard" },
                made.DimStyleTable.Select(s => s.Name).OrderBy(n => n, System.StringComparer.Ordinal)
            );
            Assert.NotNull(CadMLeaderStyleEditor.Find(made, "Standard"));
            Assert.NotNull(CadMLeaderStyleEditor.Find(made, "Annotative"));
        }
    }
}
