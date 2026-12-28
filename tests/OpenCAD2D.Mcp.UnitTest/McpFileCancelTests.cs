using System;
using System.IO;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>A server that works on a drawing file: a cancelled request stops a plot, a publish and a picture of it.</summary>
    public class McpFileCancelTests
    {
        private static string Drawing(string folder, int lines)
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < lines; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, i * 0.001, 0), new GeoPoint3(100, i * 0.001, 0))
                );
            }

            string path = Path.Combine(folder, "lines.dxf");
            database.Save(path);
            return path;
        }

        private static void Run(DrawingTools tools, string tool, string file, CancellationToken cancel)
        {
            switch (tool)
            {
                case "plot_pdf":
                    tools.PlotPdf(file, overwrite: true, cancel: cancel);
                    break;
                case "publish_pdf":
                    tools.PublishPdf(file, new[] { new PublishSheet() }, overwrite: true, cancel: cancel);
                    break;
                case "export_svg":
                    tools.ExportSvg(file, overwrite: true, cancel: cancel);
                    break;
                default:
                    tools.RenderPng(width: 4000, cancel: cancel);
                    break;
            }
        }

        // Cancelled before the tool starts, and while it is at work: 100 000 lines take seconds to draw.
        [Theory]
        [InlineData("plot_pdf", ".pdf", 0)]
        [InlineData("plot_pdf", ".pdf", 100)]
        [InlineData("publish_pdf", ".pdf", 0)]
        [InlineData("publish_pdf", ".pdf", 100)]
        [InlineData("export_svg", ".svg", 0)]
        [InlineData("export_svg", ".svg", 100)]
        [InlineData("render_png", ".png", 0)]
        [InlineData("render_png", ".png", 100)]
        public void ACancelledRequest_StopsTheWorkOnAFile_AndWritesNothing(string tool, string extension, int after)
        {
            string folder = TestFolder.Make("file-cancel");
            string path = Drawing(folder, 100000);
            string file = Path.Combine(folder, "kept" + extension);
            byte[] before = { 1, 2, 3, 4 };
            File.WriteAllBytes(file, before);

            using (var session = new McpSession(new McpOptions { File = path }))
            {
                session.Start();
                var tools = new DrawingTools(session);
                using var cancel = new CancellationTokenSource();

                if (after == 0)
                {
                    cancel.Cancel();
                }
                else
                {
                    cancel.CancelAfter(after);
                }

                Assert.ThrowsAny<OperationCanceledException>(() => Run(tools, tool, file, cancel.Token));
                Assert.Equal(before, File.ReadAllBytes(file));
                Assert.Single(Directory.GetFiles(folder, "kept*"));

                // The drawing is as it was, and the next request is answered.
                Assert.False(session.Run("info", false, drawing => drawing.IsModified));
                tools.PlotPdf(Path.Combine(folder, "next.pdf"), box: new[] { 0.0, 0, 10, 10 });
            }
        }
    }
}
