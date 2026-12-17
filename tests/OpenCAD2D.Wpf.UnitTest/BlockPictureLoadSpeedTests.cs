using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The first Blocks palette over a drawing of 300 000 objects and 200 blocks: the window's thread takes the drawing's text,
    /// makes its 200 tiles and asks for their pictures in about 0.13 s, where the copy of the drawing and the 200
    /// pictures take seconds more, which the tiles raise as each is done.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class BlockPictureLoadSpeedTests
    {
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the tests with xUnit's output.</summary>
        public BlockPictureLoadSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFirstPalette_ShowsItsTilesAtOnce_AndTheirPicturesComeOffTheWindowsThread()
        {
            CadDocument document = BlockPictureSpeedTests.Drawing.Value;
            var watch = Stopwatch.StartNew();
            var palette = new BlocksPaletteViewModel(new CadInsertRequest(document), null);
            int asked = palette.Tiles.Count(t => t.LoadedPicture == null);
            watch.Stop();

            _output.WriteLine(
                "first palette, "
                    + asked
                    + " tiles made and asked: "
                    + watch.Elapsed.TotalMilliseconds.ToString("F1")
                    + " ms"
            );
            Assert.Equal(200, asked);
            Assert.True(
                watch.Elapsed.TotalMilliseconds < 400.0,
                "the window's thread took " + watch.Elapsed.TotalMilliseconds + " ms"
            );

            var wait = Stopwatch.StartNew();

            while (palette.Tiles.Any(t => t.LoadedPicture == null) && wait.Elapsed.TotalSeconds < 120.0)
            {
                Thread.Sleep(20);
            }

            _output.WriteLine("all 200 pictures drawn after " + wait.Elapsed.TotalMilliseconds.ToString("F0") + " ms");
            Assert.True(palette.Tiles.All(t => t.LoadedPicture != null));
        }
    }
}
