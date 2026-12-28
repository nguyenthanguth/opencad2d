using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A plot, an export or a picture stopped writes nothing: a file that was there before stays whole, byte for byte, and no
    /// half-written one is left beside it.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // CadRender sets the canvas's measure, which other tests read as none.
    public sealed class PlotStoppedTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;
        private readonly Func<string, bool, bool, int, string> _fallback = CadTrueTypeFonts.FallbackFamily;
        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c47p-" + Guid.NewGuid().ToString("N"));
        private readonly byte[] _before = { 1, 2, 3, 4 };

        public PlotStoppedTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTrueTypeFonts.FallbackFamily = _fallback;
            CadTextInk.CanvasEm = _em;
            Directory.Delete(_folder, true);
        }

        private static CadDocument Drawing()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 4000; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(100, i + 1, 0)));
            }

            CadDocument document = CadDocument.From(database, "stopped.dxf");
            CadRender.Prepare(document);
            return document;
        }

        private static void Write(string kind, string path, CadDocument document)
        {
            var options = new CadRenderOptions { Width = 400 };

            switch (kind)
            {
                case "pdf":
                    CadOutputJobs.PlotPdf(path, document, new Remote.CadRemotePlotRequest());
                    break;
                case "pdfs":
                    CadOutputJobs.PublishPdf(
                        path,
                        document,
                        new[] { new Remote.CadRemotePlotRequest(), new Remote.CadRemotePlotRequest() }
                    );
                    break;
                case "svg":
                    CadRender.WriteSvg(path, document, options);
                    break;
                default:
                    CadRender.WritePng(path, document, options);
                    break;
            }
        }

        [Theory]
        [InlineData("pdf")]
        [InlineData("pdfs")]
        [InlineData("png")]
        [InlineData("svg")]
        public void AStopAskedBefore_WritesNothing(string kind)
        {
            string path = Path.Combine(_folder, "kept." + kind);
            File.WriteAllBytes(path, _before);
            CadDocument document = Drawing();

            using (CadProgressMeter meter = new CadProgress().Start("Plotting", null, true).MakeCurrent())
            {
                meter.Cancel();
                Assert.ThrowsAny<OperationCanceledException>(() => Write(kind, path, document));
            }

            Assert.Equal(_before, File.ReadAllBytes(path));
            Assert.Equal(new[] { path }, Directory.GetFiles(_folder));
        }

        // Esc heard while the page is drawn: the host is asked from within the drawing of the items, and nothing follows.
        [Theory]
        [InlineData("pdf")]
        [InlineData("png")]
        [InlineData("svg")]
        public void EscWhileThePageIsDrawn_StopsIt(string kind)
        {
            string path = Path.Combine(_folder, "kept." + kind);
            File.WriteAllBytes(path, _before);
            CadDocument document = Drawing();
            int now = 0;
            int asked = 0;
            var progress = new CadProgress { Clock = () => now += 100 };
            progress.CancelPoll = () => ++asked >= 3;

            using (progress.Start("Plotting", null, true).MakeCurrent())
            {
                Assert.ThrowsAny<OperationCanceledException>(() => Write(kind, path, document));
            }

            Assert.Equal(3, asked);
            Assert.Equal(_before, File.ReadAllBytes(path));
            Assert.Equal(new[] { path }, Directory.GetFiles(_folder));
        }

        // The files of the vector commands, made on the command line: Esc leaves the command with *Cancel* and no file.
        [Theory]
        [InlineData("SVGOUT", "svg")]
        [InlineData("WMFOUT", "wmf")]
        [InlineData("PSOUT", "eps")]
        public void EscWhileAVectorFileIsMade_LeavesTheCommandAndWritesNothing(string command, string extension)
        {
            CadCommandSession session = EditingDrawings.Session(Drawing());
            int now = 0;
            session.Progress.Clock = () => now += 100;
            session.Progress.CancelPoll = () => true;
            string path = Path.Combine(_folder, "kept." + extension);
            string[] all = session.Document.ModelSpace.Block.OfType<DxfLine>().Select(l => l.Handle).ToArray();

            switch (command)
            {
                case "SVGOUT":
                    EditingDrawings.Run(session, command, path, all, EditingDrawings.Enter);
                    break;
                case "WMFOUT":
                    EditingDrawings.Run(session, command, path, all, EditingDrawings.Enter);
                    break;
                default:
                    EditingDrawings.Run(session, command, path);

                    for (int i = 0; i < 8 && session.IsRunning; i++)
                    {
                        EditingDrawings.Run(session, EditingDrawings.Enter);
                    }

                    break;
            }

            Assert.False(session.IsRunning);
            Assert.Contains("*Cancel*", session.History);
            Assert.Empty(Directory.GetFiles(_folder));
        }

        [Theory]
        [InlineData("pdf")]
        [InlineData("png")]
        public void AMeterNotStopped_WritesTheFile(string kind)
        {
            string path = Path.Combine(_folder, "made." + kind);

            using (new CadProgress().Start("Plotting", null, true).MakeCurrent())
            {
                Write(kind, path, Drawing());
            }

            Assert.True(new FileInfo(path).Length > 1000);
        }
    }
}
