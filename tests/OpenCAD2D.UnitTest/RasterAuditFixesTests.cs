using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public sealed class RasterAuditFixesTests
    {
        internal static void WriteLe16(byte[] b, int at, int v)
        {
            b[at] = (byte)(v & 0xFF);
            b[at + 1] = (byte)((v >> 8) & 0xFF);
        }

        internal static void WriteLe32(byte[] b, int at, uint v)
        {
            b[at] = (byte)(v & 0xFF);
            b[at + 1] = (byte)((v >> 8) & 0xFF);
            b[at + 2] = (byte)((v >> 16) & 0xFF);
            b[at + 3] = (byte)((v >> 24) & 0xFF);
        }

        internal static byte[] MakeTiff(
            IReadOnlyList<(ushort tag, ushort type, uint count, uint value)> entries,
            byte[] extra = null
        )
        {
            // Minimal little-endian classic TIFF: 8-byte header, IFD at 8, optional extra payload right after IFD.
            int ifdSize = 2 + entries.Count * 12 + 4;
            int total = 8 + ifdSize + (extra?.Length ?? 0);
            var d = new byte[total];
            d[0] = (byte)'I';
            d[1] = (byte)'I';
            WriteLe16(d, 2, 42);
            WriteLe32(d, 4, 8);
            WriteLe16(d, 8, entries.Count);
            int p = 10;

            foreach ((ushort tag, ushort type, uint count, uint value) in entries)
            {
                WriteLe16(d, p, tag);
                WriteLe16(d, p + 2, type);
                WriteLe32(d, p + 4, count);
                WriteLe32(d, p + 8, value);
                p += 12;
            }

            WriteLe32(d, p, 0);

            if (extra != null)
            {
                Buffer.BlockCopy(extra, 0, d, 8 + ifdSize, extra.Length);
            }

            return d;
        }

        [Fact]
        public void Bmp_OverflowHeaderSizeOrNegativeBitsOffset_ReturnsFalseInsteadOfIndexOutOfRange()
        {
            // (1) Info header size = 0x7FFFFFF8 overflows palette = at + size to negative.
            var badSize = new byte[64];
            badSize[0] = (byte)'B';
            badSize[1] = (byte)'M';
            WriteLe32(badSize, 10, 54);
            WriteLe32(badSize, 14, 0x7FFFFFF8u);
            WriteLe32(badSize, 18, 1);
            WriteLe32(badSize, 22, 1);
            WriteLe16(badSize, 26, 1);
            WriteLe16(badSize, 28, 8);
            Assert.False(CadRasterReader.TryRead(badSize, "x.bmp", true, out _));

            // (2) 24-bit BMP with negative bitsOffset (-1) and huge size.
            var negOff = new byte[64];
            negOff[0] = (byte)'B';
            negOff[1] = (byte)'M';
            WriteLe32(negOff, 10, 0xFFFFFFFFu);
            WriteLe32(negOff, 14, 0x7FFFFFF8u);
            WriteLe32(negOff, 18, 1);
            WriteLe32(negOff, 22, 1);
            WriteLe16(negOff, 26, 1);
            WriteLe16(negOff, 28, 24);
            Assert.False(CadRasterReader.TryRead(negOff, "x.bmp", true, out _));
        }

        [Fact]
        public void Pcx_PerLineSmallerThanWidthTimesBits_ReturnsFalseInsteadOfIndexOutOfRange()
        {
            var pcx = new byte[128];
            pcx[0] = 0x0A;
            pcx[1] = 5;
            pcx[2] = 1;
            pcx[3] = 8; // bits = 8
            WriteLe16(pcx, 8, 15); // width = 16
            WriteLe16(pcx, 10, 0); // height = 1
            pcx[65] = 1; // planes = 1
            WriteLe16(pcx, 66, 1); // perLine = 1 < 16

            Assert.False(CadRasterReader.TryRead(pcx, "x.pcx", true, out _));
        }

        [Fact]
        public void Tiff_PlanarTiledIndexOverflow_DoesNotThrowIndexOutOfRange()
        {
            // Planar tiled TIFF: width=1000, height=1_000_000, tile 1x1, samples=4, planar=2 -> (p*down+band)*across overflows int at p=3.
            // Use small width/height? Wait: with 1000x1_000_000 and 1x1 tiles, band loop runs 1_000_000 times if it doesn't fail!
            // With tileWidth=1, tileLength=1, across=1000, down=1_000_000, p=3 at band=0: (3*1_000_000 + 0)*1000 = 3_000_000_000 > int.MaxValue!
            // Keep height small? No, to trigger p*down*across > int.MaxValue while keeping band loop fast (only 1 band!),
            // wait: down=1_000_000 would loop 1M bands AFTER fix unless we check!
            // Better: width=1000, height=3_000_000? Still loops bands.
            // What if width=1_000_000, height=1000, tileWidth=1, tileLength=1000 -> across=1_000_000, down=1, samples=4, planar=2!
            // Wait: across=1_000_000 * tileWidth=1 -> BandFits checks tileLength * chunkRowBytes * across * planes <= limit?
            // Let's check with width=1000, height=1_000_000? No, wait: with width=1000, height=2_147_484, tileLength=1_000_000 -> down=3!
            // Better: width=100_000, height=100_000? That exceeds MostRawPixels*4 (1.2e9).
            // With width=1000, height=1_000_000, tileWidth=1, tileLength=1, samples=4 -> pixel count = 1e9 <= 1.2e9!
            //Wait: how about tileWidth=1, tileLength=1, across=1_000_000, down=1, width=1_000_000, height=1, samples=4, planar=2?
            // Then band=0..0 (ONLY 1 BAND!), p=0..3, c=0..999_999: at p=3, (3*1+0)*1_000_000 = 3_000_000 (doesn't overflow int).
            // To overflow int with down=2: across=1_000_000_000 would fail BandFits.
            // What about width=1000, height=1_000_000, tileWidth=1, tileLength=1 -> on current code it throws at band=0, p=3 IMMEDIATELY,
            // and after fix it would loop 1_000_000 bands (1_000_000 * 4000 = 4 billion iterations -> slow!).
            // Wait: if we have SamplesPerPixel=4, Planar=2, width=1000, height=1_000_000, tileWidth=1, tileLength=1, why does TIFF even allow 4 billion empty tiles when offsets.Length == 1?!
            // Let's test stripped TIFF height=1_100_000_000, width=1 (down overflows to -1) AND planar tiled TIFF with width=1_000_000, height=1_000, tileWidth=1, tileLength=1000? No, check!
            byte[] tiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1000), // ImageWidth
                    (257, 4, 1, 1000000), // ImageLength
                    (258, 3, 1, 8), // BitsPerSample
                    (262, 3, 1, 2), // Photometric = RGB
                    (277, 3, 1, 4), // SamplesPerPixel = 4
                    (284, 3, 1, 2), // PlanarConfiguration = 2
                    (322, 4, 1, 1), // TileWidth = 1
                    (323, 4, 1, 1), // TileLength = 1
                    (324, 4, 1, 8), // TileOffsets = [8]
                    (325, 4, 1, 1), // TileByteCounts = [1]
                }
            );

            // A planar tiled TIFF requiring 4 billion tiles when only 1 offset exists must fail cleanly, never throw IndexOutOfRangeException or spin forever.
            bool ok = CadRasterReader.TryRead(tiff, "x.tif", true, out _);
            Assert.False(ok);
        }

        [Fact]
        public void Bmp_WideIndexedPixelOffset_DoesNotOverflowInt()
        {
            // x = 268_435_456 with bits = 8 -> x * bits = 2_147_483_648 (int overflow in 32-bit math).
            // Verify with a negative rowStart trick? Better: rowStart = -268_435_456 so rowStart + (bit >> 3) == 0!
            // If int bit = x * bits overflows to int.MinValue (-2147483648), bit >> 3 = -268_435_456, rowStart + (bit >> 3) = -536_870_912 -> IndexOutOfRangeException!
            // With long bit = (long)x * bits, (int)(bit >> 3) = +268_435_456, rowStart + 268_435_456 = 0 -> returns data[0] (0x5A)!
            var data = new byte[] { 0x5A };
            Assert.Equal(0x5A, CadBmpFile.IndexedPixel(data, -268435456, 268435456, 8));
        }

        [Fact]
        public void Bmp_BitfieldsFullWidthMaskAndV4AlphaMask_DecodeAccurately()
        {
            // (1) #37: 32-bit BI_BITFIELDS with full 32-bit mask 0xFFFFFFFF and pixel 0xFFFFFFFF must scale to 255, not 0.
            var fullMask = new byte[14 + 40 + 12 + 4];
            fullMask[0] = (byte)'B';
            fullMask[1] = (byte)'M';
            WriteLe32(fullMask, 10, 14 + 40 + 12);
            WriteLe32(fullMask, 14, 40);
            WriteLe32(fullMask, 18, 1);
            WriteLe32(fullMask, 22, 1);
            WriteLe16(fullMask, 26, 1);
            WriteLe16(fullMask, 28, 32);
            WriteLe32(fullMask, 30, 3); // BI_BITFIELDS
            WriteLe32(fullMask, 54, 0xFFFFFFFFu); // R mask
            WriteLe32(fullMask, 58, 0x0000FF00u); // G mask
            WriteLe32(fullMask, 62, 0x000000FFu); // B mask
            WriteLe32(fullMask, 66, 0xFFFFFFFFu); // pixel

            Assert.True(CadRasterReader.TryRead(fullMask, "mask.bmp", true, out CadRaster r1));
            Assert.Equal(255, r1.Rgba[0]);

            // (2a) #38: 32-bit BITMAPV4HEADER (size 108) with BI_BITFIELDS (compression 3) and alpha mask 0xFF000000
            // decodes alpha when at least one pixel has non-zero alpha.
            var v4 = new byte[14 + 108 + 8];
            v4[0] = (byte)'B';
            v4[1] = (byte)'M';
            WriteLe32(v4, 10, 14 + 108);
            WriteLe32(v4, 14, 108);
            WriteLe32(v4, 18, 2);
            WriteLe32(v4, 22, 1);
            WriteLe16(v4, 26, 1);
            WriteLe16(v4, 28, 32);
            WriteLe32(v4, 30, 3); // BI_BITFIELDS
            WriteLe32(v4, 54, 0x00FF0000u); // R
            WriteLe32(v4, 58, 0x0000FF00u); // G
            WriteLe32(v4, 62, 0x000000FFu); // B
            WriteLe32(v4, 66, 0xFF000000u); // A (bV4AlphaMask)
            WriteLe32(v4, 122, 0x00FF8040u); // pixel 0: alpha = 0 (transparent)
            WriteLe32(v4, 126, 0xFFFF8040u); // pixel 1: alpha = 255 (opaque)

            Assert.True(CadRasterReader.TryRead(v4, "v4.bmp", true, out CadRaster r2));
            Assert.Equal(0, r2.Rgba[3]);
            Assert.Equal(255, r2.Rgba[7]);

            // (2b) #38: When the alpha mask is set but EVERY pixel has alpha == 0, decode as opaque (255).
            var v4AllZero = (byte[])v4.Clone();
            WriteLe32(v4AllZero, 122, 0x00FF8040u);
            WriteLe32(v4AllZero, 126, 0x00102030u);

            Assert.True(CadRasterReader.TryRead(v4AllZero, "v4-zero-alpha.bmp", true, out CadRaster r3));
            Assert.Equal(255, r3.Rgba[3]);
            Assert.Equal(255, r3.Rgba[7]);
        }

        [Fact]
        public void RasterEdgeCases_RleDeltaOverflowCcittRunOverflowTiff16BitPaletteAndGrayAlpha()
        {
            // (1) #52(1): RLE8 with 8_421_505 delta jumps (00 02 FF 00) + 01 00 must not overflow x to negative.
            int jumps = 8421505;
            var rle = new byte[14 + 40 + 4 + jumps * 4 + 4];
            rle[0] = (byte)'B';
            rle[1] = (byte)'M';
            int pixOff = 14 + 40 + 4;
            WriteLe32(rle, 10, (uint)pixOff);
            WriteLe32(rle, 14, 40);
            WriteLe32(rle, 18, 1);
            WriteLe32(rle, 22, 1);
            WriteLe16(rle, 26, 1);
            WriteLe16(rle, 28, 8);
            WriteLe32(rle, 30, 1); // RLE8
            WriteLe32(rle, 46, 1); // biClrUsed = 1
            int pos = pixOff;
            for (int i = 0; i < jumps; i++)
            {
                rle[pos++] = 0x00;
                rle[pos++] = 0x02;
                rle[pos++] = 0xFF;
                rle[pos++] = 0x00;
            }
            rle[pos++] = 0x01;
            rle[pos++] = 0x00;
            rle[pos++] = 0x00;
            rle[pos++] = 0x01;
            Assert.True(CadRasterReader.TryRead(rle, "rle.bmp", true, out CadRaster rRle));
            Assert.Equal(1, rRle.Width);

            // (2) #52(2): CCITT make-up code 2560 ("000000011111", 12 bits) repeated 838_861 times + white 0 ("00110101").
            // Two 12-bit codes pack into 3 bytes: 0x01 0xF0 0x1F.
            int pairs = 419432; // 838_864 make-up codes -> 2_147_491_840 > int.MaxValue!
            var fax = new byte[pairs * 3 + 4];
            for (int i = 0; i < pairs; i++)
            {
                fax[i * 3] = 0x01;
                fax[i * 3 + 1] = 0xF0;
                fax[i * 3 + 2] = 0x1F;
            }
            fax[pairs * 3] = 0x35; // white 0 terminating code "00110101"
            byte[] decoded = CadCcitt.Decode(fax, 0, fax.Length, 8, 1, 2, false);
            Assert.Single(decoded);

            // (3a) #52(3): TIFF grayscale 8-bit + associated alpha (ExtraSamples = 1), pixel (128, 128) -> un-premultiplied (255, 255, 255, 128).
            int ifdEnd = 8 + 2 + 10 * 12 + 4;
            var extraGray = new byte[] { 128, 128 }; // pixel = (128, 128)
            byte[] grayTiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1), // Width
                    (257, 4, 1, 1), // Height
                    (258, 3, 2, 8u | (8u << 16)), // BitsPerSample = [8, 8] (inline 4 bytes)
                    (262, 3, 1, 1), // Photometric = BlackIsZero
                    (273, 4, 1, (uint)ifdEnd), // StripOffsets
                    (277, 3, 1, 2), // SamplesPerPixel = 2
                    (278, 4, 1, 1), // RowsPerStrip
                    (279, 4, 1, 2), // StripByteCounts
                    (338, 3, 1, 1), // ExtraSamples = 1 (associated alpha)
                    (259, 3, 1, 1), // Compression = 1 (none)
                },
                extraGray
            );
            Assert.True(CadRasterReader.TryRead(grayTiff, "gray.tif", true, out CadRaster rGray));
            Assert.Equal(255, rGray.Rgba[0]);
            Assert.Equal(255, rGray.Rgba[1]);
            Assert.Equal(255, rGray.Rgba[2]);
            Assert.Equal(128, rGray.Rgba[3]);

            // (3b) #52(3): TIFF 16-bit palette (Photometric = 3, BitsPerSample = 16) uses the 16-bit pixel index, not hardcoded 0.
            // ColorMap for 16-bit palette has 3 * 65536 shorts (393216 bytes). Set index 1 to red (0xFFFF, 0, 0).
            int palIfdEnd = 8 + 2 + 9 * 12 + 4;
            var palExtra = new byte[2 + 3 * 65536 * 2];
            WriteLe16(palExtra, 0, 1); // pixel index = 1
            WriteLe16(palExtra, 2 + 1 * 2, 0xFFFF); // red[1] = 0xFFFF
            byte[] palTiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1), // Width
                    (257, 4, 1, 1), // Height
                    (258, 3, 1, 16), // BitsPerSample = 16
                    (259, 3, 1, 1), // Compression = 1
                    (262, 3, 1, 3), // Photometric = Palette
                    (273, 4, 1, (uint)palIfdEnd), // StripOffsets
                    (277, 3, 1, 1), // SamplesPerPixel = 1
                    (279, 4, 1, 2), // StripByteCounts
                    (320, 3, 3 * 65536, (uint)(palIfdEnd + 2)), // ColorMap
                },
                palExtra
            );
            Assert.True(CadRasterReader.TryRead(palTiff, "pal16.tif", true, out CadRaster rPal));
            Assert.Equal(255, rPal.Rgba[0]);
            Assert.Equal(0, rPal.Rgba[1]);
            Assert.Equal(0, rPal.Rgba[2]);
        }
    }
}
