using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// A text drawn in bands of rows (<see cref="SkiaCanvasRenderer.RenderSceneBanded"/>) is drawn whole where a seam crosses it:
    /// the letters of a TrueType text reach below the baseline (g, j, p, q and y about 0.3 of the height), lean over by the slant
    /// of the style and run past the width the display list estimates, none of which its box holds, so that a band must look
    /// at a text by what its letters can reach and not by its box. Each picture is drawn on 400 by 400 pixels in two or more
    /// bands and compared with the one a single thread draws: the two may differ only on the rows beside a seam, where
    /// Skia shades the edge of the clip.
    /// </summary>
    public class CanvasBandsTextTests
    {
        private const int Size = 400;

        /// <summary>A model space of a line across 400 by 400 (so that the view is 0 to 400 each way) and the entities given.</summary>
        private static CadDocument Drawing(params DxfEntity[] entities)
        {
            var db = new DxfDatabase("AC1027");
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Arial", FileName = "arial.ttf" });
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(Size, Size, 0)));

            foreach (DxfEntity entity in entities)
            {
                db.ModelSpace.AppendEntity(entity);
            }

            return CadDocument.From(db, "text-bands.dxf");
        }

        private static DxfDBText Text(
            string words,
            double x,
            double y,
            double height,
            double rotation = 0.0,
            double oblique = 0.0
        ) =>
            new DxfDBText
            {
                TextString = words,
                Position = new GeoPoint3(x, y, 0),
                Height = height,
                Rotation = rotation,
                Oblique = oblique,
                TextStyleName = "Arial",
            };

        /// <summary>The picture of the model space in a number of bands: 0 to 400 each way at 400 by 400 pixels.</summary>
        private static SKBitmap Picture(CadDocument document, int bands)
        {
            var view = new CadView(Size, Size);
            view.ZoomTo(new DisplayBox(0, 0, Size, Size));
            var bitmap = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Bgra8888, SKAlphaType.Premul));

            using (var renderer = new SkiaCanvasRenderer { ForceBands = bands })
            {
                renderer.RenderSceneBanded(
                    bitmap.Info,
                    bitmap.GetPixels(),
                    bitmap.RowBytes,
                    document,
                    document.ModelSpace,
                    view,
                    new CanvasOptions()
                );
            }

            return bitmap;
        }

        /// <summary>
        /// The pixels that differ by more than a third of the range of a colour (cut ink differs by all of it; the shade of a curve
        /// cut by a seam, along its edge, by a few tens) between two pictures and lie more than two rows from every seam of
        /// <paramref name="bands"/> bands (the seam between band k - 1 and k is the row k * 400 / bands), and the number of
        /// pixels that differ at all, for a message.
        /// </summary>
        private static int FarFromSeams(SKBitmap one, SKBitmap many, int bands, out int differ, out string worst)
        {
            var seams = new List<int>();

            for (int k = 1; k < bands; k++)
            {
                seams.Add(k * Size / bands);
            }

            differ = 0;
            worst = "none";
            int farthest = 0;
            int strongest = 0;
            int far = 0;

            for (int y = 0; y < Size; y++)
            {
                bool nearSeam = seams.Exists(s => y >= s - 2 && y <= s + 1);

                for (int x = 0; x < Size; x++)
                {
                    SKColor p = one.GetPixel(x, y);
                    SKColor q = many.GetPixel(x, y);
                    int d = Math.Max(
                        Math.Abs(p.Red - q.Red),
                        Math.Max(Math.Abs(p.Green - q.Green), Math.Abs(p.Blue - q.Blue))
                    );

                    if (d > 0)
                    {
                        differ++;
                    }

                    if (d > 96 && !nearSeam)
                    {
                        far++;
                        farthest = Math.Max(farthest, seams.Min(s => Math.Abs(y - s)));
                        strongest = Math.Max(strongest, d);
                    }
                }
            }

            worst = "up to " + farthest + " rows from a seam, by " + strongest;
            return far;
        }

        private static void AssertWholeInBands(CadDocument document, string what, params int[] bandCounts)
        {
            using (SKBitmap one = Picture(document, 1))
            {
                foreach (int bands in bandCounts)
                {
                    using (SKBitmap many = Picture(document, bands))
                    {
                        int far = FarFromSeams(one, many, bands, out int differ, out string worst);
                        Assert.True(
                            far == 0,
                            what
                                + ": "
                                + far
                                + " pixels differ away from the seams of "
                                + bands
                                + " bands ("
                                + differ
                                + " in all, "
                                + worst
                                + ")."
                        );
                    }
                }
            }
        }

        [Fact]
        public void ADescenderLeftOfASeamIsNotCutOffAtIt()
        {
            // "gjpqy gjpqy" 150 high on a view of 0.9 pixel to the unit: the baseline lies 27 pixels above the seam of two bands
            // (row 200) and the descenders of the letters run 40 pixels below it, past a box that ends at the baseline.
            AssertWholeInBands(Drawing(Text("gjpqy gjpqy", 20, 230, 150)), "descenders over the seam of 2", 2, 3, 4);
        }

        [Fact]
        public void ASlantedTextTurnedUpwardIsNotCutOffWhereItsLettersLeanAcrossASeam()
        {
            // "HHHH" 50 high turned 90 degrees and slanted 60 degrees: the letters lean about 87 pixels past the end of the box
            // across the seam of two bands, the box lying wholly below it.
            AssertWholeInBands(
                Drawing(Text("HHHH", 200, 10, 50, Math.PI / 2.0, Math.PI / 3.0)),
                "a slanted text over the seam of 2",
                2,
                3,
                4
            );
        }

        [Fact]
        public void TextOfEveryTurnAndSlantIsDrawnWholeAcrossSeams()
        {
            foreach (double turn in new[] { 0.0, 0.5, Math.PI / 2.0, 2.4, Math.PI, 4.0, 3.0 * Math.PI / 2.0 })
            {
                foreach (double slant in new[] { 0.0, 0.26, 0.8, -0.8, 1.2 })
                {
                    // 90 high, its point at the middle of the picture, so that some part of it crosses a seam of each count.
                    AssertWholeInBands(
                        Drawing(Text("gjpqy Hgy", 200, 200, 90, turn, slant)),
                        "turn " + turn + " slant " + slant,
                        2,
                        3,
                        5
                    );
                }
            }
        }

        [Fact]
        public void AGlyphWiderThanMostIsNotCutOffAtASeam()
        {
            // The three-em dash (U+2E3B) is 3 ems, 4.2 heights, wide where most letters are under one height: a bound of
            // 1.7 heights a letter left its far end out of a band that a seam cuts it from. Turned 90 degrees it runs up the
            // picture across the seams.
            AssertWholeInBands(
                Drawing(Text("\u2E3B", 200, 140, 40, Math.PI / 2.0)),
                "a three-em dash over the seams",
                2,
                5,
                7
            );
        }

        /// <summary>
        /// The drawing with 32 texts far off the view, 10 000 high and in their order the first of the list: they are the 32
        /// farthest-reaching texts, which a band looks at itself (the few), so that any text after them is one the pick index
        /// finds for a band by its box grown by how far the letters reach (<c>MaxReach</c>).
        /// </summary>
        private static CadDocument DrawingWithTheFewTaken(params DxfEntity[] entities)
        {
            var all = new List<DxfEntity>();

            for (int i = 0; i < 32; i++)
            {
                all.Add(Text("WWWWWWWWWW", 1e7 + i * 1e6, 0, 1e4));
            }

            all.AddRange(entities);
            return Drawing(all.ToArray());
        }

        /// <summary>
        /// The drawing of <see cref="DrawingWithTheFewTaken"/> with the entities given placed ahead of the 32 far texts: a text
        /// among them is kept as one of the few at first and then pushed out by the 32 that reach farther, so that the reach of
        /// the others must count it (<c>MaxReach</c>) for the pick index to find it.
        /// </summary>
        private static CadDocument DrawingWithTheFewTakenLater(params DxfEntity[] entities)
        {
            var all = new List<DxfEntity>(entities);

            for (int i = 0; i < 32; i++)
            {
                all.Add(Text("WWWWWWWWWW", 1e7 + i * 1e6, 0, 1e4));
            }

            return Drawing(all.ToArray());
        }

        [Fact]
        public void ADescenderLeftOfASeamIsNotCutOffWhenTheTextIsPushedOutOfTheFew()
        {
            AssertWholeInBands(
                DrawingWithTheFewTakenLater(Text("gjpqy gjpqy", 20, 230, 150)),
                "descenders over the seam of 2, the text pushed out of the few",
                2,
                3,
                4
            );
        }

        [Fact]
        public void ADescenderLeftOfASeamIsNotCutOffWhenThePickIndexFindsTheText()
        {
            AssertWholeInBands(
                DrawingWithTheFewTaken(Text("gjpqy gjpqy", 20, 230, 150)),
                "descenders over the seam of 2, the text found by the index",
                2,
                3,
                4
            );
        }

        [Fact]
        public void ASlantedTextTurnedUpwardIsNotCutOffWhenThePickIndexFindsTheText()
        {
            AssertWholeInBands(
                DrawingWithTheFewTaken(Text("HHHH", 200, 10, 50, Math.PI / 2.0, Math.PI / 3.0)),
                "a slanted text over the seam of 2, found by the index",
                2,
                3,
                4
            );
        }

        [Fact]
        public void AGlyphWiderThanMostIsNotCutOffWhenThePickIndexFindsTheText()
        {
            AssertWholeInBands(
                DrawingWithTheFewTaken(Text("\u2E3B", 200, 140, 40, Math.PI / 2.0)),
                "a three-em dash over the seams, found by the index",
                2,
                5,
                7
            );
        }

        [Fact]
        public void AnMTextOfSeveralLooksWithDescendersIsDrawnWholeAcrossSeams()
        {
            // A run of twice the height of the text makes its parts taller than the MTEXT's own height, which its box follows.
            var words = new DxfMText
            {
                Location = new GeoPoint3(20, 250, 0),
                TextHeight = 70,
                Contents = "gjpqy\\P{\\H2x;gjpqy}\\Pyyy",
            };
            AssertWholeInBands(Drawing(words), "an MTEXT over the seams", 2, 3, 4);
        }
    }
}
