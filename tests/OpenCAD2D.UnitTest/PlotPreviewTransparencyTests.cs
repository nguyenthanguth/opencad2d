using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A picture with plot styles displayed is as transparent as the plot: solid fills, lines and gradients alike.</summary>
    [Collection(ViewerSpeedCollection.Name)] // CadRender sets the canvas's measure, which other tests read as none.
    public class PlotPreviewTransparencyTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;
        private readonly Func<string, bool, bool, int, string> _fallback = CadTrueTypeFonts.FallbackFamily;
        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTrueTypeFonts.FallbackFamily = _fallback;
            CadTextInk.CanvasEm = _em;
        }

        // A solid red square, a red line and a red gradient square side by side, each half transparent.
        private static CadDocument Three(bool plotTransparency)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "SETVAR", "CECOLOR", "1");
            Run(session, "SETVAR", "CETRANSPARENCY", "50");
            Run(session, "RECTANG", P(0, 0), P(100, 100));
            Run(session, "RECTANG", P(200, 0), P(300, 100));
            Run(session, "LINE", P(120, 50), P(180, 50), Enter);
            CadHatchSettings fill = document.HatchSettings.Clone();
            fill.Type = CadHatchType.Solid;
            document.HatchSettings = fill;
            Run(session, "-HATCH", P(50, 50), Enter);
            fill = document.HatchSettings.Clone();
            fill.Type = CadHatchType.Gradient;
            fill.GradientName = "GR_LINEAR";
            document.HatchSettings = fill;
            Run(session, "-HATCH", P(250, 50), Enter);
            CadSpace model = document.ModelSpace;
            CadPlotSettings settings = CadPlotSettings.Read(document, model);
            settings.PlotTransparency = plotTransparency;
            CadLayouts.Written(settings.ApplyTo(document, model));
            return document;
        }

        // The green of the pixel at (x, 50), the least of the three rows about it: 0 for red at full strength.
        private static int Green(CadDocument document, bool display, int x)
        {
            document.TransparencyDisplay = display;
            CadRenderImage image = CadRender.Draw(
                document,
                new CadRenderOptions
                {
                    Layout = "Model",
                    Box = new DisplayBox(0.0, 0.0, 300.0, 100.0),
                    Width = 300,
                    Height = 100,
                    PlotPreview = true,
                    PlotStyle = string.Empty,
                }
            );
            int least = 255;

            for (int row = 48; row <= 52; row++)
            {
                least = System.Math.Min(least, image.Rgb[(row * image.Width + x) * 3 + 1]);
            }

            return least;
        }

        [Fact]
        public void WithoutPlotTransparencyEverythingIsOpaque()
        {
            CadDocument document = Three(false);

            foreach (int x in new[] { 50, 150, 250 })
            {
                Assert.Equal(Green(document, false, x), Green(document, true, x));
            }

            Assert.Equal(0, Green(document, true, 50));
        }

        [Fact]
        public void WithPlotTransparencyEverythingIsSeeThrough()
        {
            CadDocument document = Three(true);

            foreach (int x in new[] { 50, 150, 250 })
            {
                Assert.True(Green(document, true, x) > 60, "x = " + x + ": " + Green(document, true, x));
                Assert.Equal(Green(document, false, x), Green(document, true, x));
            }
        }
    }
}
