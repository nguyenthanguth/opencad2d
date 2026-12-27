using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.TestSupport;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>A layout with no sheet, never visited, plotted to PDF: Letter in an imperial drawing, A3 in a metric one.</summary>
    public class McpLayoutNoSheetTests
    {
        [Theory]
        [InlineData(false, 792.0, 612.0)]
        [InlineData(true, 1190.55, 841.89)]
        public void PlotPdf_OfALayoutWithNoSheet_TakesThatOfItsUnits(bool metric, double width, double height)
        {
            string folder = TestFolder.Make("no-sheet-" + (metric ? "metric" : "imperial"));
            string path = Path.Combine(folder, "plan.dwg");
            DxfDatabase database = metric ? CadTemplate.CreateMetric() : CadTemplate.CreateImperial();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
            database.Save(path);

            using (var session = new McpSession(new McpOptions()))
            {
                session.Start();
                var tools = new DrawingTools(session);
                tools.OpenDrawing(path, true);
                string pdf = Path.Combine(folder, "plan.pdf");

                tools.PlotPdf(pdf, "Layout1");

                Match box = Regex.Match(
                    Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(pdf)),
                    @"/MediaBox\s*\[\s*0\s+0\s+([0-9.]+)\s+([0-9.]+)\s*\]"
                );
                Assert.Equal(width, double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture), 1);
                Assert.Equal(height, double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture), 1);
            }
        }
    }
}
