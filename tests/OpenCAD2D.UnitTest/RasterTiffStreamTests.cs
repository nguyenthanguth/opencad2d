using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The size, resolution and kind of a TIFF are read from the head of the file and its directory alone, not from all of it:
    /// a scan of hundreds of megabytes is not read into memory to tell whether it is bitonal. Every file is made here, in a
    /// folder of the test's own.
    /// </summary>
    public sealed class RasterTiffStreamTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-tiff-stream-" + Guid.NewGuid().ToString("N")
        );

        public RasterTiffStreamTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        /// <summary>A stream over bytes that counts how many it has handed out.</summary>
        private sealed class CountingStream : MemoryStream
        {
            public CountingStream(byte[] bytes)
                : base(bytes, false) { }

            public long Handed { get; private set; }

            public override int Read(byte[] buffer, int offset, int count)
            {
                int n = base.Read(buffer, offset, count);
                Handed += n;
                return n;
            }
        }

        /// <summary>A bilevel scan of 8 000 by 2 500 pixels: 2.5 MB of pixels, the directory behind them.</summary>
        private static byte[] BilevelScan(bool bigEndian, int compression)
        {
            byte[][] rows = Enumerable.Range(0, 2500).Select(y => new byte[1000]).ToArray();
            return RasterFormatTests.Tiff(
                8000,
                rows,
                new RasterFormatTests.TiffOptions
                {
                    Photometric = 0,
                    Samples = 1,
                    Bits = 1,
                    BigEndian = bigEndian,
                    Compression = compression,
                    Resolution = 300,
                    RowsPerStrip = 50,
                }
            );
        }

        [Theory]
        [InlineData(false, 1)]
        [InlineData(true, 1)]
        [InlineData(false, 32773)]
        public void ABilevelScan_IsDescribedFromItsDirectory_WithoutReadingItsPixels(bool bigEndian, int compression)
        {
            byte[] file = BilevelScan(bigEndian, compression);
            var stream = new CountingStream(file);

            Assert.True(CadTiffFile.TryDescribe(stream, out CadRaster raster));
            Assert.True(CadTiffFile.TryRead(file, false, out CadRaster whole));

            Assert.Equal(8000, raster.Width);
            Assert.Equal(2500, raster.Height);
            Assert.True(raster.IsBitonal);
            Assert.Equal(whole.MillimetresX, raster.MillimetresX);
            Assert.Equal(whole.MillimetresY, raster.MillimetresY);
            Assert.Equal(25.4 / 300, raster.MillimetresX, 6);
            Assert.Null(raster.Rgba);
            Assert.True(stream.Handed < 64 * 1024, stream.Handed + " bytes of " + file.Length + " were read.");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ATrueColourTiff_IsDescribedAsTheWholeFileReadIs(bool bigEndian)
        {
            byte[] file = RasterFormatTests.Tiff(
                13,
                Enumerable.Range(0, 9).Select(y => new byte[13 * 3]).ToArray(),
                new RasterFormatTests.TiffOptions
                {
                    BigEndian = bigEndian,
                    Resolution = 96,
                    ResolutionUnit = 3,
                }
            );

            Assert.True(CadTiffFile.TryDescribe(new MemoryStream(file), out CadRaster raster));
            Assert.True(CadTiffFile.TryRead(file, false, out CadRaster whole));

            Assert.Equal((whole.Width, whole.Height), (raster.Width, raster.Height));
            Assert.Equal(whole.MillimetresX, raster.MillimetresX);
            Assert.Equal(whole.MillimetresY, raster.MillimetresY);
            Assert.False(raster.IsBitonal);
        }

        [Fact]
        public void AFileThatIsNoTiff_OrCutShort_IsNotDescribed()
        {
            byte[] file = BilevelScan(false, 1);

            Assert.False(CadTiffFile.TryDescribe(new MemoryStream(new byte[] { 1, 2, 3 }), out _));
            Assert.False(CadTiffFile.TryDescribe(new MemoryStream(new byte[40]), out _));
            Assert.False(CadTiffFile.TryDescribe(new MemoryStream(file.Take(300).ToArray()), out _));
        }

        [Fact]
        public void TheBitonalCheckOfAFileOnDisk_ToldByItsDirectory_GivesTheAnswerAsBefore()
        {
            string bilevel = Path.Combine(_folder, "scan.tif");
            string colour = Path.Combine(_folder, "photo.tiff");
            File.WriteAllBytes(bilevel, BilevelScan(false, 32773));
            File.WriteAllBytes(
                colour,
                RasterFormatTests.Tiff(
                    13,
                    Enumerable.Range(0, 9).Select(y => new byte[13 * 3]).ToArray(),
                    new RasterFormatTests.TiffOptions()
                )
            );

            Assert.True(CadImageFile.IsBitonal(bilevel));
            Assert.False(CadImageFile.IsBitonal(colour));
            Assert.True(CadImageFile.TryRead(bilevel, out int width, out int height, out double mx, out _));
            Assert.Equal((8000, 2500), (width, height));
            Assert.Equal(25.4 / 300, mx, 6);
        }
    }
}
