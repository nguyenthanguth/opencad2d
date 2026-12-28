using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A plot stopped is heard while the display list it needs is made, which of a large drawing is most of the wait. No
    /// half-made list is kept, and the canvas, painted while the plot's host is asked, makes its list whole and undisturbed.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // CadRender sets the canvas's measure, which other tests read as none.
    public sealed class PlotStoppedInTheListTests : IDisposable
    {
        private const int Lines = 20000;

        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;
        private readonly Func<string, bool, bool, int, string> _fallback = CadTrueTypeFonts.FallbackFamily;
        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c50p-" + Guid.NewGuid().ToString("N"));

        public PlotStoppedInTheListTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTrueTypeFonts.FallbackFamily = _fallback;
            CadTextInk.CanvasEm = _em;
            Directory.Delete(_folder, true);
        }

        // The lines in model space, or in a block inserted once, whose list is made inside one entity of the space.
        private static CadDocument Drawing(bool inBlock, bool sheet = false)
        {
            var database = new DxfDatabase("AC1027");
            DxfBlockTableRecord into = database.ModelSpace;

            if (inBlock)
            {
                into = new DxfBlockTableRecord { Name = "MANY" };
                database.BlockTable.Add(into);
            }

            for (int i = 0; i < Lines; i++)
            {
                into.AppendEntity(new DxfLine(new GeoPoint3(0, i * 0.01, 0), new GeoPoint3(100, (i + 1) * 0.01, 0)));
            }

            if (inBlock)
            {
                database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), into));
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
                case "svg":
                    CadRender.WriteSvg(path, document, options);
                    break;
                case "png":
                    CadRender.WritePng(path, document, options);
                    break;
                default:
                    throw new ArgumentException("No such kind: " + kind);
            }
        }

        [Theory]
        [InlineData("pdf", false)]
        [InlineData("pdf", true)]
        [InlineData("svg", false)]
        [InlineData("png", false)]
        [InlineData("png", true)]
        public void EscWhileTheListIsMade_KeepsNoList_AndWritesNothing(string kind, bool inBlock)
        {
            string path = Path.Combine(_folder, "kept." + kind);
            CadDocument document = Drawing(inBlock);
            int now = 0;
            var progress = new CadProgress { Clock = () => now += 100 };
            progress.CancelPoll = () => true;

            using (progress.Start("Plotting", null, true).MakeCurrent())
            {
                Assert.ThrowsAny<OperationCanceledException>(() => Write(kind, path, document));
            }

            Assert.False(document.KeepsDisplay(document.ModelSpace));
            Assert.False(File.Exists(path));
            // Made afresh and whole for who asks next.
            Assert.Equal(Lines, Items(document));
        }

        private static int Items(CadDocument document) => document.GetDisplay(document.ModelSpace).Items.Count;

        // A repaint while the host is asked, as the app's window pumps it: the canvas's list is whole, and is the one kept.
        [Fact]
        public void TheCanvasPaintedWhileTheHostIsAsked_HasItsListWhole()
        {
            CadDocument document = Drawing(inBlock: false);
            string path = Path.Combine(_folder, "painted.pdf");
            int now = 0;
            var progress = new CadProgress { Clock = () => now += 100 };
            int painted = 0;
            progress.CancelPoll = () =>
            {
                painted = document.GetDisplay(document.ModelSpace).Items.Count;
                return true;
            };

            using (progress.Start("Plotting", null, true).MakeCurrent())
            {
                Assert.ThrowsAny<OperationCanceledException>(() => Write("pdf", path, document));
            }

            Assert.Equal(Lines, painted);
            Assert.True(document.KeepsDisplay(document.ModelSpace));
            Assert.Equal(Lines, Items(document));
        }

        // The plot's own list, made where the plot resolves transparency or draws in another order than the screen.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APlotsOwnList_IsStoppedToo(bool inBlock)
        {
            CadDocument document = Drawing(inBlock);
            int now = 0;
            var progress = new CadProgress { Clock = () => now += 100 };
            progress.CancelPoll = () => true;
            var models = new CadPlotModels();

            using (CadProgressMeter meter = progress.Start("Plotting", null, true))
            {
                Assert.ThrowsAny<OperationCanceledException>(() =>
                    document.GetPlotDisplay(document.ModelSpace, true, models, meter)
                );
            }

            Assert.Null(models.Find(document, true));
        }

        [Fact]
        public void APlotNotStopped_KeepsTheListTheCanvasShows()
        {
            CadDocument document = Drawing(inBlock: false);
            string path = Path.Combine(_folder, "whole.pdf");

            using (new CadProgress().Start("Plotting", null, true).MakeCurrent())
            {
                Write("pdf", path, document);
            }

            Assert.True(File.Exists(path));
            Assert.True(document.KeepsDisplay(document.ModelSpace));
            Assert.Equal(Lines, Items(document));
        }
    }
}
