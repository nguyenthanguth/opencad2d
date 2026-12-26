using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The pictures of the blocks of a drawing hold what the drawing's own layer 0, text style Standard and dimension style
    /// Standard say, which the new drawing a picture is drawn in has records of its own of, and hold the whole of a word.
    /// </summary>
    public sealed class BlockPictureRecordsTests
    {
        private static DxfDatabase Drawing(params DxfEntity[] entities)
        {
            var database = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "UNIT" };
            database.BlockTable.Add(block);

            foreach (DxfEntity entity in entities)
            {
                block.AppendEntity(entity);
            }

            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            return database;
        }

        private static DxfDBText Word(string style) =>
            new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 10,
                TextString = "UNIT",
                TextStyleName = style,
            };

        private static void Font(DxfDatabase database, string style, string file)
        {
            DxfTextStyleTableRecord record = database.TextStyleTable[style];
            record.FileName = file;
        }

        // The two ways a picture is made: from a copy of the whole drawing, and from a copy of the block alone.
        private static BitmapSource[] Both(DxfDatabase database)
        {
            CadDocument document = CadDocument.From(database, "blocks.dxf");
            return new[]
            {
                (BitmapSource)new BlockPictures(document.Database, document.Fonts, 72, 56).Draw("UNIT"),
                (BitmapSource)BlockPictures.BlockByBlock(document.Database, document.Fonts, 72, 56).Draw("UNIT"),
            };
        }

        private static byte[] Pixels(ImageSource picture) => BlockPictureTests.Pixels(picture);

        [Theory]
        [InlineData("times.ttf")]
        [InlineData("romans.shx")]
        public void AWordInStandard_IsDrawnInStandardsFont_AsOneInAStyleOfTheSameFont(string font)
        {
            var database = Drawing(Word("Standard"));
            Font(database, "Standard", font);
            var same = Drawing();
            same.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "SAME" });
            Font(same, "SAME", font);
            same.BlockTable["UNIT"].AppendEntity(Word("SAME"));

            BitmapSource[] shown = Both(database);
            BitmapSource[] oracle = Both(same);

            for (int way = 0; way < 2; way++)
            {
                Assert.Equal(0, BlockPictureTests.Differences(Pixels(oracle[way]), Pixels(shown[way])));
            }
        }

        [Fact]
        public void AnObjectOnLayerZero_IsDrawnInTheColourTheDrawingGivesLayerZero()
        {
            var database = Drawing(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 10, 0)));
            database.LayerTable["0"].Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);

            foreach (BitmapSource picture in Both(database))
            {
                byte[] pixels = Pixels(picture);
                int red = 0;
                int grey = 0;

                // Blue, green, red, alpha.
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    red += pixels[i + 2] > 100 && pixels[i + 1] < 60 ? 1 : 0;
                    grey += pixels[i + 1] > 60 ? 1 : 0;
                }

                Assert.True(red > 10, "red pixels: " + red);
                Assert.Equal(0, grey);
            }
        }

        [Theory]
        [InlineData("Standard")]
        [InlineData("ISO-25")]
        public void ALeaderInADimensionStyleANewDrawingHasToo_HasTheArrowOfTheDrawingsStyle(string style)
        {
            DxfDatabase With(bool own)
            {
                var leader = new DxfLeader();
                leader.AppendVertex(new GeoPoint3(0, 0, 0));
                leader.AppendVertex(new GeoPoint3(30, 20, 0));
                DxfDatabase database = Drawing(leader);
                leader.DimensionStyle = style;

                if (own)
                {
                    leader.Dimasz = 8;
                }
                else
                {
                    database.DimStyleTable[style].Dimasz = 8;
                }

                return database;
            }

            BitmapSource[] shown = Both(With(own: false));
            BitmapSource[] oracle = Both(With(own: true));

            for (int way = 0; way < 2; way++)
            {
                Assert.Equal(0, BlockPictureTests.Differences(Pixels(oracle[way]), Pixels(shown[way])));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ABlockOnLayerZero_IsShownThoughLayerZeroIsOffOrFrozen(bool off)
        {
            var database = Drawing(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(20, 10, 0)));
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "A" });
            database.Clayer = "A";

            if (off)
            {
                database.LayerTable["0"].IsOff = true;
            }
            else
            {
                database.LayerTable["0"].IsFrozen = true;
            }

            foreach (BitmapSource picture in Both(database))
            {
                Assert.Contains(Pixels(picture), v => v > 60 && v < 255);
            }
        }

        [Fact]
        public void AWordInTimes_IsWholeInItsPicture()
        {
            var database = Drawing();
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTES" });
            Font(database, "NOTES", "times.ttf");
            database.BlockTable["UNIT"].AppendEntity(Word("NOTES"));

            foreach (BitmapSource picture in Both(database))
            {
                byte[] pixels = Pixels(picture);
                int left = 72;
                int right = -1;

                for (int i = 0; i < pixels.Length; i += 4)
                {
                    if (pixels[i + 1] > 40)
                    {
                        left = Math.Min(left, i / 4 % 72);
                        right = Math.Max(right, i / 4 % 72);
                    }
                }

                // The margin of 8 % each side leaves some 5 pixels empty.
                Assert.True(left >= 2 && right <= 69, "ink from " + left + " to " + right);
            }
        }
    }
}
