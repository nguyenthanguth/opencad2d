using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The pictures of the Blocks palette and the Insert gallery: each block is drawn as a copy of the drawing draws it, and a
    /// drawing not edited since is not copied and drawn again by the next palette.
    /// </summary>
    public sealed class BlockPictureTests
    {
        /// <summary>
        /// A metric drawing with a block of each kind the palette draws: LINES (a box with a diagonal, on the layer RED, its base
        /// point at 5, 5), ARCS, WORDS (a TEXT and an MTEXT), HATCHED (a box with ANSI31 hatching), NESTED (INSERTs of LINES and
        /// ARCS, the second scaled by 2 and turned 30 degrees), TAGGED (a line and the attribute definition TAG), DYNAMIC (a
        /// panel with a Width and a visibility state) and NOTED (an annotative block of a line and an annotative text).
        /// </summary>
        internal static DxfDatabase Sample()
        {
            DxfDatabase db = CadTemplate.CreateMetric();
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "RED", ColorIndex = 1 });

            DxfBlockTableRecord lines = AddBlock(db, "LINES", new GeoPoint3(5, 5, 0));
            lines.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0)) { Layer = "RED" });
            lines.AppendEntity(new DxfLine(new GeoPoint3(40, 0, 0), new GeoPoint3(40, 20, 0)));
            lines.AppendEntity(new DxfLine(new GeoPoint3(40, 20, 0), new GeoPoint3(0, 20, 0)));
            lines.AppendEntity(new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(0, 0, 0)));
            lines.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 20, 0)) { ColorIndex = 3 });

            DxfBlockTableRecord arcs = AddBlock(db, "ARCS", GeoPoint3.Origin);
            arcs.AppendEntity(new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI));
            arcs.AppendEntity(new DxfCircle(new GeoPoint3(25, 0, 0), new GeoVector3(0, 0, 1), 6.0));

            DxfBlockTableRecord words = AddBlock(db, "WORDS", GeoPoint3.Origin);
            words.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 5.0,
                    TextString = "Plan A 12",
                    TextStyleName = "Standard",
                }
            );
            words.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(0, -12, 0),
                    TextHeight = 4.0,
                    Contents = "Two lines\\Pof words",
                }
            );

            DxfBlockTableRecord hatched = AddBlock(db, "HATCHED", GeoPoint3.Origin);
            var hatch = new DxfHatch();
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "ANSI31");
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(30, 0), new GeoPoint2(30, 20), new GeoPoint2(0, 20) },
                null
            );
            hatched.AppendEntity(hatch);
            hatched.AppendEntity(new DxfCircle(new GeoPoint3(15, 10, 0), new GeoVector3(0, 0, 1), 4.0));

            DxfBlockTableRecord nested = AddBlock(db, "NESTED", GeoPoint3.Origin);
            nested.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), lines));
            nested.AppendEntity(
                new DxfBlockReference(new GeoPoint3(60, 10, 0), arcs)
                {
                    ScaleFactors = new GeoVector3(2, 2, 2),
                    Rotation = 30.0 * Math.PI / 180.0,
                }
            );

            DxfBlockTableRecord tagged = AddBlock(db, "TAGGED", GeoPoint3.Origin);
            tagged.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 10, 0)));
            tagged.AppendEntity(new DxfAttributeDefinition(new GeoPoint3(2, 12, 0), "A", "TAG", "Tag", null));

            DxfBlockTableRecord dynamic = AddBlock(db, "DYNAMIC", GeoPoint3.Origin);
            DxfLine[] edges =
            {
                new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)),
                new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)),
            };

            foreach (DxfLine edge in edges)
            {
                dynamic.AppendEntity(edge);
            }

            var cross = new DxfLine(new GeoPoint3(40, 20, 0), new GeoPoint3(60, 30, 0));
            dynamic.AppendEntity(cross);
            DxfBlockLinearParameter width = dynamic.AddLinearParameter(
                "Width",
                "Overall width",
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(100, 0, 0),
                -20,
                DxfBlockParameterValueSet.List(new[] { 100.0, 150, 200 })
            );
            dynamic.AddStretchAction(width, new GeoPoint2(90, -10), new GeoPoint2(110, 60), edges.Take(3));
            dynamic.AddVisibilityParameter(
                "Mark",
                string.Empty,
                new GeoPoint3(50, -30, 0),
                new[]
                {
                    new DxfBlockVisibilityState("Cross", new DxfEntity[] { cross }),
                    new DxfBlockVisibilityState("Blank", new DxfEntity[0]),
                }
            );

            DxfBlockTableRecord noted = AddBlock(db, "NOTED", GeoPoint3.Origin);
            noted.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var note = new DxfDBText
            {
                Position = new GeoPoint3(0, 2, 0),
                Height = 2.5,
                TextString = "NOTE",
                TextStyleName = "Standard",
            };
            noted.AppendEntity(note);
            note.Annotative = DxfAnnotativeStates.True;
            noted.Annotative = DxfAnnotativeStates.True;

            db.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 500, 0), lines));
            return db;
        }

        private static DxfBlockTableRecord AddBlock(DxfDatabase db, string name, GeoPoint3 origin)
        {
            var block = new DxfBlockTableRecord { Name = name, Origin = origin };
            db.BlockTable.Add(block);
            return block;
        }

        /// <summary>The pixels of a picture, row by row.</summary>
        internal static byte[] Pixels(ImageSource picture)
        {
            var bitmap = (BitmapSource)picture;
            int stride = bitmap.PixelWidth * 4;
            var pixels = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, stride, 0);
            return pixels;
        }

        /// <summary>The picture of a block as the palette drew it before pictures were kept: a copy of the whole drawing, the block cloned out of it.</summary>
        internal static ImageSource Before(CadDocument document, string name, int width, int height) =>
            CadStylePreview.Block(DxfDatabase.Parse(document.Database.ToText()), name, document.Fonts, width, height);

        internal static int Differences(byte[] a, byte[] b) => a.Where((v, i) => v != b[i]).Count();

        [Fact]
        public void ThePalettesTiles_AreDrawnAsACopyOfTheDrawingDrawsThem_ForEveryKindOfBlock()
        {
            CadDocument document = CadDocument.From(Sample(), "blocks.dxf");
            var palette = new BlocksPaletteViewModel(new CadInsertRequest(document), null);
            Assert.Equal(
                new[] { "ARCS", "DYNAMIC", "HATCHED", "LINES", "NESTED", "NOTED", "TAGGED", "WORDS" },
                palette.Tiles.Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray()
            );

            foreach (BlockTileViewModel tile in palette.Tiles)
            {
                ImageSource picture = tile.Picture;
                Assert.NotNull(picture);
                byte[] shown = Pixels(picture);
                Assert.Equal(72 * 56 * 4, shown.Length);
                Assert.True(shown.Any(v => v != 0), "the block " + tile.Name + " is drawn blank");
                Assert.Equal(0, Differences(Pixels(Before(document, tile.Name, 72, 56)), shown));
            }
        }

        [Fact]
        public void TheGalleryAndTheDialogsPictures_AreDrawnAsACopyOfTheDrawingDrawsThem()
        {
            CadDocument document = CadDocument.From(Sample(), "blocks.dxf");

            foreach ((int width, int height) in new[] { (72, 48), (44, 44), (200, 170) })
            {
                var pictures = new BlockPictures(document.Database, document.Fonts, width, height);

                foreach (string name in new[] { "NESTED", "DYNAMIC", "NOTED", "TAGGED", "HATCHED", "WORDS" })
                {
                    Assert.Equal(
                        0,
                        Differences(Pixels(Before(document, name, width, height)), Pixels(pictures.Draw(name)))
                    );
                }
            }
        }

        [Fact]
        public void ABlockEditedBetweenTwoOpens_IsDrawnAsEditedTheSecondTime()
        {
            CadDocument document = CadDocument.From(Sample(), "blocks.dxf");
            var first = new BlocksPaletteViewModel(new CadInsertRequest(document), null);
            byte[] before = Pixels(first.Tiles.Single(t => t.Name == "LINES").Picture);

            document
                .Database.BlockTable["LINES"]
                .AppendEntity(new DxfCircle(new GeoPoint3(20, 10, 0), new GeoVector3(0, 0, 1), 9.0) { ColorIndex = 2 });
            var second = new BlocksPaletteViewModel(new CadInsertRequest(document), null);
            byte[] after = Pixels(second.Tiles.Single(t => t.Name == "LINES").Picture);

            Assert.NotEqual(0, Differences(before, after));
            Assert.Equal(0, Differences(Pixels(Before(document, "LINES", 72, 56)), after));
        }

        [Fact]
        public void ALayerRecoloured_ChangesThePicturesOfTheBlocksOnIt_AtTheNextOpen()
        {
            CadDocument document = CadDocument.From(Sample(), "blocks.dxf");
            var first = new BlocksPaletteViewModel(new CadInsertRequest(document), null);
            byte[] before = Pixels(first.Tiles.Single(t => t.Name == "LINES").Picture);

            document.Database.LayerTable["RED"].ColorIndex = 5;
            var second = new BlocksPaletteViewModel(new CadInsertRequest(document), null);
            byte[] after = Pixels(second.Tiles.Single(t => t.Name == "LINES").Picture);

            Assert.NotEqual(0, Differences(before, after));
            Assert.Equal(0, Differences(Pixels(Before(document, "LINES", 72, 56)), after));
        }
    }
}
