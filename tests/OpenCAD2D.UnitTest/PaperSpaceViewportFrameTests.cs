using System;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A viewport on a layer that is off, frozen or frozen on the sheet (VPLAYER in paper space) is drawn without its frame and
    /// still shows its model space, as AutoCAD 2021 plots it (measured in accoreconsole).
    /// </summary>
    public class PaperSpaceViewportFrameTests
    {
        [Theory]
        [InlineData("-LAYER", "OFF")]
        [InlineData("-LAYER", "Freeze")]
        [InlineData("VPLAYER", "Freeze")]
        public void AViewportOnAHiddenLayerShowsItsModelWithoutItsFrame(string command, string option)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "New", "V", Enter);
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "CLAYER", "V");
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "CLAYER", "0");
            DisplayViewport2 Drawn() =>
                document.GetDisplay(document.CurrentSpace).Items.OfType<DisplayViewport2>().SingleOrDefault();
            Assert.False(Drawn().IsFrameHidden);

            if (command == "VPLAYER")
            {
                Run(session, command, option, "V", "Current", Enter);
            }
            else
            {
                Run(session, command, option, "V", Enter);
            }

            DisplayViewport2 viewport = Drawn();
            Assert.NotNull(viewport);
            Assert.True(viewport.IsFrameHidden);
            Assert.NotEmpty(viewport.Model.Items);
            // A frame that is not seen is not picked, by a point or by a box.
            Assert.True(viewport.DistanceTo(10, 60) > 1E300);
            Assert.False(viewport.Touches(new DisplayBox(0, 0, 20, 20)));
            Assert.False(viewport.IsInside(new DisplayBox(0, 0, 300, 200)));
            Assert.True(document.Undo());
            Assert.False(Drawn().IsFrameHidden);
        }

        [Fact]
        public void ThePlotOfAViewportOnALayerThatIsOffHasTheModelAndNoFrame()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "New", "V", Enter);
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "CLAYER", "V");
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "CLAYER", "0");
            // The strokes of the picture, each the number of its points: the frame is one of four, the model's line one of two.
            int Frames() =>
                CadVectorPicture
                    .Of(document, document.CurrentSpace, null, DisplayBox.Empty)
                    .Items.OfType<CadVectorStroke>()
                    .Count(stroke => stroke.Xy.Length == 8);
            int Strokes() =>
                CadVectorPicture
                    .Of(document, document.CurrentSpace, null, DisplayBox.Empty)
                    .Items.OfType<CadVectorStroke>()
                    .Count();
            Assert.Equal(1, Frames());
            Assert.Equal(2, Strokes());

            Run(session, "-LAYER", "OFF", "V", Enter);

            Assert.Equal(0, Frames());
            Assert.Equal(1, Strokes());
        }

        [Fact]
        public void TheRasterPlotOfAViewportOnALayerThatIsOffHasTheModelAndNoFrame()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "New", "V", Enter);
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "CLAYER", "V");
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "CLAYER", "0");
            // The top of the frame, and the model's line across the middle of it.
            Assert.True(Inked(document, 110, 110));
            Assert.True(Inked(document, 110, 60));

            Run(session, "-LAYER", "OFF", "V", Enter);

            Assert.False(Inked(document, 110, 110));
            Assert.True(Inked(document, 110, 60));
        }

        // Whether there is ink within half a millimetre of a point of the sheet, plotted 1:1.
        private static bool Inked(CadDocument document, double x, double y)
        {
            const double PerMillimetre = 10.0;
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 220, 130),
                FitToPaper = false,
                PaperUnits = 1,
                DrawingUnits = 1,
            };
            CadPlotPage page = CadPlotPage.Compute(document, document.CurrentSpace, settings, DisplayBox.Empty);
            int height = (int)Math.Ceiling(page.SheetHeight * PerMillimetre);

            using (var bitmap = new SKBitmap((int)Math.Ceiling(page.SheetWidth * PerMillimetre), height))
            {
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    canvas.Clear(SKColors.White);
                    renderer.RenderPlot(
                        canvas,
                        document,
                        document.CurrentSpace,
                        page,
                        settings,
                        new Affine2(PerMillimetre, 0.0, 0.0, -PerMillimetre, 0.0, height)
                    );
                }

                int column = (int)Math.Round(page.DrawingToSheet.X(x, y) * PerMillimetre);
                int row = height - (int)Math.Round(page.DrawingToSheet.Y(x, y) * PerMillimetre);

                for (int j = row - 5; j <= row + 5; j++)
                {
                    for (int i = column - 5; i <= column + 5; i++)
                    {
                        if (bitmap.GetPixel(i, j).Red < 200)
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        }

        [Fact]
        public void AViewportMadeInvisibleItselfIsStillGoneWithItsLayerOff()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYER", "New", "V", "OFF", "V", Enter);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "CLAYER", "0");
            Run(session, "MV", P(10, 10), P(210, 110));
            DxfViewport viewport = All<DxfViewport>(document.CurrentSpace).Single(v => v.Number > 1);
            viewport.Layer = "V";
            viewport.Visible = false;

            Assert.Empty(document.GetDisplay(document.CurrentSpace).Items.OfType<DisplayViewport2>());
        }
    }
}
