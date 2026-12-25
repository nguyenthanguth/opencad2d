using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ZOOM Object takes a TrueType text by its letters and its font's cell, as ZOOM Extents and EXTMIN/EXTMAX do, not by the
    /// display's guess of 0.6 of its height a letter: "AgWMWq jyf_|" of arial.ttf 10 high at (100, 100) reaches from 97.04
    /// to 112.65 and to 192.11, where the guess said (100, 100) to (172, 110).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)] // Sets the canvas's measure, which other tests read as none.
    public sealed class ZoomObjectTextBoxTests : IDisposable
    {
        private readonly Func<string, bool, bool, string, double> _measure = CadTrueTypeFonts.MeasureWidth;

        private readonly Func<string, bool, bool, double> _em = CadTextInk.CanvasEm;

        public void Dispose()
        {
            CadTrueTypeFonts.MeasureWidth = _measure;
            CadTextInk.CanvasEm = _em;
        }

        [Fact]
        public void ZoomObject_ShowsTheLettersOfAText_NotTheGuessOfItsBox()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Under test", FileName = "arial.ttf" });
            var text = new DxfDBText
            {
                Position = new GeoPoint3(100, 100, 0),
                Height = 10.0,
                TextString = "AgWMWq jyf_|",
            };
            database.ModelSpace.AppendEntity(text);
            text.TextStyleName = "Under test";
            CadDocument document = CadDocument.From(database, "zoom.dxf");
            CadRender.Prepare(document);
            document.Regen();
            CadCommandSession session = Session(document);

            session.Editor.ZoomObjects(new[] { text.Handle });

            // A square canvas or wider: the box's width decides, so the view's middle is the box's middle.
            DisplayBox view = session.CommandView.VisibleBox;
            Assert.Equal((99.98 + 192.11) / 2.0, (view.MinX + view.MaxX) / 2.0, 1);
            Assert.Equal((97.04 + 112.65) / 2.0, (view.MinY + view.MaxY) / 2.0, 1);
        }
    }
}
