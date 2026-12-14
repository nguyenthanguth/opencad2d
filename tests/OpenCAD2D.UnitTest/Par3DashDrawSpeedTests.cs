using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The canvas draws dashed lines whose patterns are laid out one by one (each has its own start, and the stretches left drawn on at
    /// its ends) in not much more time than it did when every line started its pattern at its start, and a viewport that lays them out
    /// again in not much more than the same lines drawn in model space.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class Par3DashDrawSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public Par3DashDrawSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>20 000 lines 60 to 114 long in rows 5 apart, DASHED (12.7 and 6.35) or continuous, red.</summary>
        private static CadDocument Lines(bool dashed, int count = 20000)
        {
            var db = new DxfDatabase("AC1027");
            var linetype = new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 };
            linetype.SetDashLengthAt(0, 12.7);
            linetype.SetDashLengthAt(1, -6.35);
            db.LinetypeTable.Add(linetype);

            for (int i = 0; i < count; i++)
            {
                double x = (i % 200) * 5.0;
                double y = (i / 200) * 5.0;
                double length = 60.0 + (i % 997) * 0.0537;
                var line = new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + length, y, 0))
                {
                    Linetype = dashed ? "DASHED" : "Continuous",
                    Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1),
                };
                db.ModelSpace.AppendEntity(line);
            }

            return CadDocument.From(db, "dashed.dxf");
        }

        private static double RenderOnce(CadDocument document, CadSpace space, CadView view)
        {
            using (var bitmap = new SKBitmap(1600, 1200, SKColorType.Rgba8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                var watch = Stopwatch.StartNew();
                renderer.Render(canvas, document, space, view, new CanvasOptions { Background = 0, Paper = 0 });
                watch.Stop();
                return watch.Elapsed.TotalMilliseconds;
            }
        }

        /// <summary>The quickest draw of each of two drawings in turn, the two taken one after the other each time so that a busy machine slows both.</summary>
        private static (double First, double Second) Quickest(
            (CadDocument Document, CadSpace Space) first,
            (CadDocument Document, CadSpace Space) second,
            CadView view,
            int runs
        )
        {
            double a = double.MaxValue;
            double b = double.MaxValue;
            RenderOnce(first.Document, first.Space, view);
            RenderOnce(second.Document, second.Space, view);

            for (int r = 0; r < runs; r++)
            {
                a = Math.Min(a, RenderOnce(first.Document, first.Space, view));
                b = Math.Min(b, RenderOnce(second.Document, second.Space, view));
            }

            return (a, b);
        }

        private static CadView ModelView()
        {
            var view = new CadView(1600, 1200);
            view.ZoomTo(new DisplayBox(0, 0, 1000, 500), 0.0);
            return view;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TwentyThousandDashedLinesOfDistinctLengths_AreDrawnInAFewTimesTheTimeOfTheSameLinesSolid()
        {
            CadDocument dashed = Lines(true);
            CadDocument solid = Lines(false);
            CadView view = ModelView();
            dashed.GetDisplay(dashed.ModelSpace);
            solid.GetDisplay(solid.ModelSpace);
            (double solidMs, double dashedMs) = Quickest(
                (solid, solid.ModelSpace),
                (dashed, dashed.ModelSpace),
                view,
                9
            );

            _output.WriteLine($"20000 lines drawn: dashed {dashedMs:0.0} ms, solid {solidMs:0.0} ms");

            // Measured at 2.1 to 2.3 times the solid draw: 49 ms against 24 before the pattern was laid out line by line, 62 (2.6 times) when it
            // was, and 54 now. A pattern started at the start of every line took one effect for all of them; one that starts elsewhere
            // takes one for each of its phases, and a line has its ends drawn on (those of lines in a row are drawn as one path).
            Assert.True(dashedMs < solidMs * 2.5, $"dashed {dashedMs:0.0} ms, solid {solidMs:0.0} ms");
        }

        /// <summary>A layout with one viewport that shows 5 000 DASHED lines at 2:1, with PSLTSCALE <paramref name="pslt"/>.</summary>
        private static (CadDocument Document, CadSpace Layout) ViewportDocument(int pslt)
        {
            CadDocument document = Lines(true, 5000);
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport();

            document.ApplyEdit("setup", null, s =>
            {
                if (!layout.Block.OfType<DxfViewport>().Any())
                {
                    s.Append(layout, new DxfViewport { Width = 297, Height = 210 });
                }

                viewport.SetDatabaseDefaults(s.Database);
                s.Append(layout, viewport);
                viewport.CenterPoint = new GeoPoint3(500, 250, 0);
                viewport.Width = 1000;
                viewport.Height = 500;
                viewport.ViewCenter = new GeoPoint2(500, 125);
                viewport.ViewHeight = 250;
                viewport.On = true;
            });
            CadCommandSession session = EditingDrawings.Session(document);
            EditingDrawings.Run(session, "TILEMODE", "0");
            EditingDrawings.Run(session, "PSLTSCALE", pslt.ToString());
            document.GetDisplay(layout);
            return (document, layout);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void DashedLinesInAViewportThatScalesThePattern_AreDrawnInAFewTimesTheTimeOfThoseOfModelSpace()
        {
            var view = new CadView(1600, 1200);
            view.ZoomTo(new DisplayBox(0, 0, 1000, 500), 0.0);
            (double viewportMs, double modelMs) = Quickest(ViewportDocument(1), ViewportDocument(0), view, 9);

            _output.WriteLine(
                $"5000 lines in a viewport at 2:1: pattern laid out again {viewportMs:0.0} ms, as model space has it {modelMs:0.0} ms"
            );

            // Measured at 1.2 to 1.4 times (laying a pattern out again is a length and some arithmetic for a line).
            Assert.True(viewportMs < modelMs * 2.5, $"scaled {viewportMs:0.0} ms, model {modelMs:0.0} ms");
        }
    }
}
