using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A block reference or an external reference whose own layer is frozen in a viewport (VPLAYER Freeze, the VP Freeze column
    /// of the Layer manager) is not drawn in that viewport, nor is anything inside it, whatever layers its contents are on, as
    /// AutoCAD 2021 draws it: on the screen and in a plot, and in the other viewports it stays as it was.
    /// </summary>
    public sealed class ViewportFrozenReferenceTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "vpfrozenref-" + Guid.NewGuid().ToString("N")
        );

        public ViewportFrozenReferenceTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private const double PixelsPerMillimetre = 4.0;

        /// <summary>The handles of the two viewports of <see cref="Layout"/>.</summary>
        private sealed class Sheet
        {
            public CadDocument Document;
            public string First;
            public string Second;
        }

        /// <summary>
        /// Adds the layers and a block to a drawing: a line from (-50, 0) to (50, 0) on layer GEOM, red, in a block named UNIT;
        /// the layers BLK, OUTL and INNL are green.
        /// </summary>
        private static DxfBlockTableRecord Unit(DxfDatabase db, string layerOfLine = "GEOM")
        {
            foreach (string name in new[] { "BLK", "OUTL", "INNL", "XR" })
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = name, ColorIndex = 3 });
            }

            db.LayerTable.Add(new DxfLayerTableRecord { Name = "GEOM", ColorIndex = 1 });
            var block = new DxfBlockTableRecord { Name = "UNIT", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(block);
            block.AppendEntity(
                new DxfLine(new GeoPoint3(-50, 0, 0), new GeoPoint3(50, 0, 0)) { Layer = layerOfLine, ColorIndex = 256 }
            );
            return block;
        }

        /// <summary>
        /// On Layout1 two viewports 200 by 100 at the scale 1:1 showing the model about (0, 0): the first about the paper point
        /// (110, 60), the second about (110, 200). The document is opened on its model space as it was built.
        /// </summary>
        private static Sheet Layout(CadDocument document)
        {
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "MV", P(10, 150), P(210, 250));
            var viewports = All<DxfViewport>(document.CurrentSpace).Where(v => v.Number != 1).ToList();

            foreach (DxfViewport viewport in viewports)
            {
                viewport.ViewCenter = new GeoPoint2(0, 0);
                viewport.ViewHeight = viewport.Height;
            }

            document.Regen();
            return new Sheet
            {
                Document = document,
                First = viewports[0].Handle,
                Second = viewports[1].Handle,
            };
        }

        /// <summary>A drawing with an INSERT of UNIT on the layer BLK, and the layout.</summary>
        private static Sheet OneInsert(string layerOfLine = "GEOM")
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            DxfBlockTableRecord block = Unit(db, layerOfLine);
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block) { Layer = "BLK" });
            return Layout(document);
        }

        /// <summary>
        /// A drawing with a block OUTER that holds an INSERT of UNIT on the layer INNL, and an INSERT of OUTER on the layer OUTL.
        /// </summary>
        private static Sheet NestedInserts()
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            DxfBlockTableRecord unit = Unit(db);
            var outer = new DxfBlockTableRecord { Name = "OUTER", Origin = new GeoPoint3(0, 0, 0) };
            db.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), unit) { Layer = "INNL" });
            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), outer) { Layer = "OUTL" });
            return Layout(document);
        }

        /// <summary>A drawing that attaches grid.dxf (a red line on GRID) as an external reference on the layer XR, and the layout.</summary>
        private Sheet OneXref()
        {
            DxfDatabase grid = CadTemplate.CreateMetric();
            grid.LayerTable.Add(new DxfLayerTableRecord { Name = "GRID", ColorIndex = 1 });
            grid.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(-50, 0, 0), new GeoPoint3(50, 0, 0)) { Layer = "GRID" }
            );
            grid.Save(Path.Combine(_folder, "grid.dxf"));

            DxfDatabase host = CadTemplate.CreateMetric();
            host.LayerTable.Add(new DxfLayerTableRecord { Name = "XR", ColorIndex = 3 });
            host.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), host.AttachXref(".\\grid.dxf", "grid")) { Layer = "XR" }
            );
            string path = Path.Combine(_folder, "host.dxf");
            host.Save(path);
            return Layout(CadDocument.Open(path));
        }

        private static void Freeze(Sheet sheet, string viewport, string layer) =>
            Assert.True(
                CadViewportLayerEditor.SetFrozen(sheet.Document, new[] { viewport }, new[] { layer }, true).Succeeded
            );

        /// <summary>The reddish pixels in the paper rectangle (x1, y1) to (x2, y2) of Layout1 drawn on the screen at 4 pixels to the millimetre.</summary>
        private static int RedIn(CadDocument document, double x1, double y1, double x2, double y2) =>
            InkIn(document, x1, y1, x2, y2, c => c.Red > c.Green + 40 && c.Red > c.Blue + 40);

        /// <summary>The greenish pixels in the paper rectangle (x1, y1) to (x2, y2) of Layout1 drawn on the screen at 4 pixels to the millimetre.</summary>
        private static int GreenIn(CadDocument document, double x1, double y1, double x2, double y2) =>
            InkIn(document, x1, y1, x2, y2, c => c.Green > c.Red + 40 && c.Green > c.Blue + 40);

        private static int InkIn(
            CadDocument document,
            double x1,
            double y1,
            double x2,
            double y2,
            Func<SKColor, bool> ink
        )
        {
            int width = (int)(220 * PixelsPerMillimetre);
            int height = (int)(260 * PixelsPerMillimetre);
            var view = new CadView(width, height);
            view.ZoomTo(new DisplayBox(0, 0, 220, 260), 0.0);
            var options = new CanvasOptions { Background = 0x000000 };

            using (var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.Render(canvas, document, document.Spaces[1], view, options);
                view.DrawingToPixel(x1, y2, out double left, out double top);
                view.DrawingToPixel(x2, y1, out double right, out double bottom);
                int count = 0;

                for (int y = (int)Math.Max(0, top); y < Math.Min(height, bottom); y++)
                {
                    for (int x = (int)Math.Max(0, left); x < Math.Min(width, right); x++)
                    {
                        if (ink(bitmap.GetPixel(x, y)))
                        {
                            count++;
                        }
                    }
                }

                return count;
            }
        }

        // The line through the first viewport is on the paper at y 60 from x 60 to 160; through the second at y 200.
        private static int RedFirst(CadDocument document) => RedIn(document, 55, 50, 165, 70);

        private static int RedSecond(CadDocument document) => RedIn(document, 55, 190, 165, 210);

        [Fact]
        public void TheLayerOfAnInsertFrozenInOneViewport_HidesTheContentsOnOtherLayersThere_AndNotInTheOther()
        {
            Sheet sheet = OneInsert();
            Assert.True(RedFirst(sheet.Document) > 50);
            Assert.True(RedSecond(sheet.Document) > 50);

            Freeze(sheet, sheet.First, "BLK");

            Assert.Equal(0, RedFirst(sheet.Document));
            Assert.True(RedSecond(sheet.Document) > 50);
        }

        [Fact]
        public void TheLayerOfAnInsertThatHoldsLayerZeroContent_StillHidesItInTheViewportItIsFrozenIn()
        {
            Sheet sheet = OneInsert("0");
            Assert.True(GreenIn(sheet.Document, 55, 50, 165, 70) > 50);

            Freeze(sheet, sheet.First, "BLK");

            Assert.Equal(0, GreenIn(sheet.Document, 55, 50, 165, 70));
            Assert.True(GreenIn(sheet.Document, 55, 190, 165, 210) > 50);
        }

        [Fact]
        public void TheLayerOfTheContentsFrozenInTheViewport_StillHidesThem()
        {
            Sheet sheet = OneInsert();

            Freeze(sheet, sheet.First, "GEOM");

            Assert.Equal(0, RedFirst(sheet.Document));
            Assert.True(RedSecond(sheet.Document) > 50);
        }

        [Fact]
        public void TheLayerOfAnInsertFrozenEverywhere_HidesItInBothViewports()
        {
            Sheet sheet = OneInsert();
            Assert.True(CadLayerEditor.SetFrozen(sheet.Document, "BLK", true).Succeeded);

            Assert.Equal(0, RedFirst(sheet.Document));
            Assert.Equal(0, RedSecond(sheet.Document));
        }

        [Fact]
        public void TheLayerOfAnInsertInsideABlockFrozenInTheViewport_HidesWhatThatInsertDraws()
        {
            Sheet sheet = NestedInserts();
            Assert.True(RedFirst(sheet.Document) > 50);

            Freeze(sheet, sheet.First, "INNL");

            Assert.Equal(0, RedFirst(sheet.Document));
            Assert.True(RedSecond(sheet.Document) > 50);
        }

        [Fact]
        public void TheLayerOfTheOutermostInsertFrozenInTheViewport_HidesTheNestedOnesToo()
        {
            Sheet sheet = NestedInserts();

            Freeze(sheet, sheet.Second, "OUTL");

            Assert.True(RedFirst(sheet.Document) > 50);
            Assert.Equal(0, RedSecond(sheet.Document));
        }

        [Fact]
        public void TheLayerOfAnExternalReferenceFrozenInOneViewport_HidesTheLayersOfItsDrawingThere_AndNotInTheOther()
        {
            Sheet sheet = OneXref();
            Assert.True(RedFirst(sheet.Document) > 50);
            Assert.True(RedSecond(sheet.Document) > 50);

            Freeze(sheet, sheet.First, "XR");

            Assert.Equal(0, RedFirst(sheet.Document));
            Assert.True(RedSecond(sheet.Document) > 50);
        }

        /// <summary>The PDF of Layout1, whole, at the paper's own size.</summary>
        private static string Pdf(CadDocument document)
        {
            var settings = new CadPlotSettings
            {
                Area = CadPlotArea.Window,
                Window = new DisplayBox(0, 0, 220, 260),
                FitToPaper = true,
            };

            using (var memory = new MemoryStream())
            {
                CadPdfWriter.Write(memory, document, document.Spaces[1], settings, DisplayBox.Empty);
                return Encoding.GetEncoding("iso-8859-1").GetString(memory.ToArray());
            }
        }

        [Fact]
        public void TheLayerOfAnInsertFrozenInAViewport_LeavesItOutOfThePdf_AsFreezingTheLayerOfItsContentsDoes()
        {
            Sheet unfrozen = OneInsert();
            Sheet outer = OneInsert();
            Sheet inner = OneInsert();
            Freeze(outer, outer.First, "BLK");
            Freeze(inner, inner.First, "GEOM");

            string frozenOuter = Pdf(outer.Document);

            Assert.NotEqual(Pdf(unfrozen.Document), frozenOuter);
            Assert.Equal(Pdf(inner.Document), frozenOuter);
        }

        [Fact]
        public void TheLayerOfAnExternalReferenceFrozenInAViewport_LeavesItOutOfThePdf_OnlyForThatViewport()
        {
            Sheet unfrozen = OneXref();
            Sheet first = OneXref();
            Sheet second = OneXref();
            Freeze(first, first.First, "XR");
            Freeze(second, second.Second, "XR");

            // The same drawing gives the same file, so each file that differs from the others plots another thing.
            string whole = Pdf(unfrozen.Document);
            Assert.Equal(whole, Pdf(unfrozen.Document));
            Assert.NotEqual(whole, Pdf(first.Document));
            Assert.NotEqual(whole, Pdf(second.Document));
            Assert.NotEqual(Pdf(first.Document), Pdf(second.Document));
        }
    }
}
