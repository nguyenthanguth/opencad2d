using System;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The display list a picture with plot styles takes where the plot is transparent and TRANSPARENCYDISPLAY off is made
    /// once while previews follow one another: 300,000 lines took 400 ms a picture for 210.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // CadRender sets the canvas's measure, which other tests read as none.
    public class KeptPreviewDisplayTests : IDisposable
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

        // A red line, half transparent, in a drawing whose model space plots its transparency.
        private static CadDocument Faint(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "SETVAR", "CECOLOR", "1");
            Run(session, "SETVAR", "CETRANSPARENCY", "50");
            Run(session, "LINE", P(0, 50), P(300, 50), Enter);
            CadSpace model = document.ModelSpace;
            CadPlotSettings settings = CadPlotSettings.Read(document, model);
            settings.PlotTransparency = true;
            CadLayouts.Written(settings.ApplyTo(document, model));
            return document;
        }

        private static byte[] Picture(CadDocument document, bool preview, string layout = "Model") =>
            CadRender
                .Draw(
                    document,
                    new CadRenderOptions
                    {
                        Layout = layout,
                        Box = new DisplayBox(0.0, 0.0, 300.0, 100.0),
                        Width = 300,
                        Height = 100,
                        PlotPreview = preview,
                        PlotStyle = preview ? string.Empty : null,
                    }
                )
                .Rgb;

        [Fact]
        public void TheSecondPreviewTakesTheListOfTheFirst_AndDrawsTheSame()
        {
            CadDocument document = Faint(out _);

            byte[] first = Picture(document, true);
            DisplayList2 kept = document.KeptPreviewDisplay;

            Assert.NotNull(kept);
            Assert.Equal(first, Picture(document, true));
            Assert.Same(kept, document.KeptPreviewDisplay);
        }

        [Fact]
        public void AChangeOfTheDrawingLetsTheListGo_AndTheNextPreviewShowsIt()
        {
            CadDocument document = Faint(out CadCommandSession session);
            byte[] first = Picture(document, true);

            Run(session, "LINE", P(0, 20), P(300, 20), Enter);

            Assert.Null(document.KeptPreviewDisplay);
            byte[] second = Picture(document, true);
            Assert.NotEqual(first, second);

            Run(session, "U");

            Assert.Null(document.KeptPreviewDisplay);
            Assert.Equal(first, Picture(document, true));
            Run(session, "REDO");
            Assert.Equal(second, Picture(document, true));
        }

        [Fact]
        public void AHandlerOfTheEditSeesTheEditInItsPreview()
        {
            CadDocument document = Faint(out CadCommandSession session);
            Picture(document, true);
            byte[] heard = null;
            // Told before Changed, with the display lists already marked old.
            document.ObjectAppended += (s, e) => heard = Picture(document, true);

            Run(session, "LINE", P(0, 20), P(300, 20), Enter);

            Assert.Equal(Picture(document, true), heard);
        }

        [Fact]
        public void ARegenerationLetsTheListGo()
        {
            CadDocument document = Faint(out _);
            Picture(document, true);

            document.Regen();

            Assert.Null(document.KeptPreviewDisplay);
        }

        [Fact]
        public void APictureThatIsNoSuchPreviewLetsTheListGo()
        {
            CadDocument document = Faint(out _);
            Picture(document, true);

            Picture(document, false);

            Assert.Null(document.KeptPreviewDisplay);

            Picture(document, true);
            document.TransparencyDisplay = true;
            Picture(document, true);

            // With TRANSPARENCYDISPLAY on the screen's own list carries the transparency: no second one.
            Assert.Null(document.KeptPreviewDisplay);
        }

        [Fact]
        public void AnotherSpaceTakesAListOfItsOwn()
        {
            CadDocument document = Faint(out _);
            CadSpace sheet = document.Spaces[1];
            CadPlotSettings settings = CadPlotSettings.Read(document, sheet);
            settings.PlotTransparency = true;
            CadLayouts.Written(settings.ApplyTo(document, sheet));
            Picture(document, true);
            DisplayList2 model = document.KeptPreviewDisplay;

            Picture(document, true, sheet.Name);

            Assert.NotNull(document.KeptPreviewDisplay);
            Assert.NotSame(model, document.KeptPreviewDisplay);
        }
    }
}
