using System;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Blocks palette over a drawing of 300 000 objects and 200 blocks: a second palette over a drawing not edited since
    /// copies and draws nothing again.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class BlockPictureSpeedTests
    {
        internal static readonly Lazy<CadDocument> Drawing = new Lazy<CadDocument>(Big);
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the tests with xUnit's output.</summary>
        public BlockPictureSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>
        /// A drawing of 250 000 lines and 50 000 circles in model space and 200 blocks BLK000 to BLK199, each a box with a
        /// diagonal and a circle, 6 mm to 25 mm across.
        /// </summary>
        internal static CadDocument Big()
        {
            DxfDatabase db = CadTemplate.CreateMetric();

            for (int i = 0; i < 200; i++)
            {
                var block = new DxfBlockTableRecord
                {
                    Name = "BLK" + i.ToString("000", System.Globalization.CultureInfo.InvariantCulture),
                    Origin = GeoPoint3.Origin,
                };
                db.BlockTable.Add(block);
                double side = 6.0 + i % 20;
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(side, 0, 0)));
                block.AppendEntity(new DxfLine(new GeoPoint3(side, 0, 0), new GeoPoint3(side, side, 0)));
                block.AppendEntity(new DxfLine(new GeoPoint3(side, side, 0), new GeoPoint3(0, side, 0)));
                block.AppendEntity(new DxfLine(new GeoPoint3(0, side, 0), new GeoPoint3(0, 0, 0)));
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(side, side, 0)));
                block.AppendEntity(
                    new DxfCircle(new GeoPoint3(side / 2, side / 2, 0), new GeoVector3(0, 0, 1), side / 4)
                );
            }

            for (int i = 0; i < 250000; i++)
            {
                double x = i % 500 * 10.0;
                double y = i / 500 * 10.0;
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8, y + 3, 0)));
            }

            for (int i = 0; i < 50000; i++)
            {
                db.ModelSpace.AppendEntity(
                    new DxfCircle(new GeoPoint3(i % 250 * 20.0, i / 250 * 20.0, 0), new GeoVector3(0, 0, 1), 4.0)
                );
            }

            return CadDocument.From(db, "big.dxf");
        }

        private static BlocksPaletteViewModel Open(CadDocument document) =>
            new BlocksPaletteViewModel(new CadInsertRequest(document), null);

        [Fact]
        [Trait("Category", "Timing")]
        public void ASecondPalette_DrawsItsFirstTile_WithoutCopyingTheDrawingAgain()
        {
            CadDocument document = Drawing.Value;
            Assert.NotNull(Open(document).Tiles[0].Picture);

            var watch = Stopwatch.StartNew();
            BlocksPaletteViewModel second = Open(document);
            object picture = second.Tiles[0].Picture;
            watch.Stop();

            _output.WriteLine("second palette, first tile: " + watch.Elapsed.TotalMilliseconds.ToString("F1") + " ms");
            Assert.NotNull(picture);
            Assert.True(
                watch.Elapsed.TotalMilliseconds < 150.0,
                "the first tile took " + watch.Elapsed.TotalMilliseconds + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ASecondPalette_DrawsAllItsTiles_WithoutDrawingThemAgain()
        {
            CadDocument document = Drawing.Value;

            foreach (BlockTileViewModel tile in Open(document).Tiles)
            {
                Assert.NotNull(tile.Picture);
            }

            var watch = Stopwatch.StartNew();
            BlocksPaletteViewModel second = Open(document);
            int drawn = second.Tiles.Count(t => t.Picture != null);
            watch.Stop();

            _output.WriteLine(
                "second palette, " + drawn + " tiles: " + watch.Elapsed.TotalMilliseconds.ToString("F1") + " ms"
            );
            Assert.Equal(200, drawn);
            Assert.True(
                watch.Elapsed.TotalMilliseconds < 100.0,
                "the tiles took " + watch.Elapsed.TotalMilliseconds + " ms"
            );
        }
    }
}
