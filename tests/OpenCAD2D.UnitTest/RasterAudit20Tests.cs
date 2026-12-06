using System;
using System.Collections.Generic;
using Xunit;
using static OpenCAD2D.UnitTest.RasterAuditFixesTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit20 findings in Raster: TIFF chunk count guard (#5), extreme-aspect-ratio reduction and
    /// allocation guards (#6), WhiteIsZero associated-alpha unpremultiplication (#7), SampleFormat checks (#32), FillOrder=2
    /// on non-CCITT 1-bit TIFFs (#33), ExtraSamples unspecified/multi-channel/palette/CMYK alpha (#34), high-bpp DIB color
    /// table offset (#35), truncated Deflate strip (#54), negative-height RLE and BITMAPV2 ALPHABITFIELDS (#55),
    /// alpha-weighted downsampling (#56), and 32-bit palette TGA alpha (#57).
    /// </summary>
    public sealed class RasterAudit20Tests
    {
        // #5: Tiled or stripped TIFF requiring far more chunks than TileOffsets/StripOffsets is refused cleanly.
        [Fact]
        public void Tiff_MissingTileOrStripOffsets_IsRefused()
        {
            byte[] tiled = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 100), // ImageWidth
                    (257, 4, 1, 1000), // ImageLength
                    (258, 3, 1, 8), // BitsPerSample
                    (259, 3, 1, 1), // Compression = None
                    (262, 3, 1, 1), // Photometric = BlackIsZero
                    (277, 3, 1, 1), // SamplesPerPixel
                    (322, 4, 1, 1), // TileWidth
                    (323, 4, 1, 1), // TileLength
                    (324, 4, 1, 8), // TileOffsets = [8] (only 1 offset for 100 000 tiles)
                    (325, 4, 1, 1), // TileByteCounts
                }
            );
            Assert.False(CadRasterReader.TryRead(tiled, "tiles.tif", true, out _));

            byte[] stripped = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1), // ImageWidth
                    (257, 4, 1, 50000), // ImageLength
                    (258, 3, 1, 8), // BitsPerSample
                    (259, 3, 1, 1), // Compression = None
                    (262, 3, 1, 1), // Photometric = BlackIsZero
                    (273, 4, 1, 8), // StripOffsets = [8] (only 1 offset for 50 000 strips)
                    (277, 3, 1, 1), // SamplesPerPixel
                    (278, 4, 1, 1), // RowsPerStrip = 1
                    (279, 4, 1, 1), // StripByteCounts
                }
            );
            Assert.False(CadRasterReader.TryRead(stripped, "strips.tif", true, out _));

            // Full audit repros: 1 billion tiles (1000x1_000_000, 1x1) and 1.2 billion strips (1x1_200_000_000).
            byte[] billionTiles = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1000),
                    (257, 4, 1, 1000000),
                    (258, 3, 1, 8),
                    (259, 3, 1, 1),
                    (262, 3, 1, 1),
                    (277, 3, 1, 1),
                    (322, 4, 1, 1),
                    (323, 4, 1, 1),
                    (324, 4, 1, 8),
                    (325, 4, 1, 1),
                }
            );
            Assert.False(CadRasterReader.TryRead(billionTiles, "billion-tiles.tif", true, out _));

            byte[] billionStrips = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1),
                    (257, 4, 1, 1200000000),
                    (258, 3, 1, 8),
                    (259, 3, 1, 1),
                    (262, 3, 1, 1),
                    (273, 4, 1, 8),
                    (277, 3, 1, 1),
                    (278, 4, 1, 1),
                    (279, 4, 1, 1),
                }
            );
            Assert.False(CadRasterReader.TryRead(billionStrips, "billion-strips.tif", true, out _));
        }

        // #6: Extreme aspect ratio keeps keptWidth*keptHeight <= MostPixels; huge-row TIFF/BMP and empty RLE TGA do not OOM.
        [Fact]
        public void Raster_ExtremeAspectRatioAndOversizedHeaders_RespectLimitsWithoutOom()
        {
            // (a) CadRasterSink on 40_000_000 x 1 must reduce enough that KeptWidth * KeptHeight <= MostPixels.
            var wide = new CadRaster { Width = 40000000, Height = 1 };
            var sink = new CadRasterSink(wide);
            sink.Finish();
            Assert.True(
                (long)wide.KeptWidth * wide.KeptHeight <= (long)CadRasterSink.MostPixels,
                $"Expected kept pixels <= {CadRasterSink.MostPixels}, got {wide.KeptWidth} x {wide.KeptHeight}."
            );

            // (b) 18-byte RLE TGA claiming 20000x15000 32-bit streams transparently without allocating a 1.2 GB raw buffer,
            // and small header-only TGAs (uncompressed and RLE) read as transparent as before.
            var tga = new byte[18];
            tga[2] = 10; // RLE true-color
            WriteLe16(tga, 12, 20000);
            WriteLe16(tga, 14, 15000);
            tga[16] = 32;
            tga[17] = 8;
            Assert.True(CadRasterReader.TryRead(tga, "huge.tga", true, out CadRaster hugeTga));
            Assert.True((long)hugeTga.KeptWidth * hugeTga.KeptHeight <= (long)CadRasterSink.MostPixels);
            Assert.Equal(0, hugeTga.Rgba[3]);

            foreach (byte type in new byte[] { 2, 10 })
            {
                var emptyTga = new byte[18];
                emptyTga[2] = type;
                WriteLe16(emptyTga, 12, 4);
                WriteLe16(emptyTga, 14, 4);
                emptyTga[16] = 32;
                emptyTga[17] = 8;
                Assert.True(CadRasterReader.TryRead(emptyTga, "empty.tga", true, out CadRaster emptyRaster));
                Assert.Equal(new byte[4 * 4 * 4], emptyRaster.Rgba);
            }

            // (c) 54-byte BMP claiming 300_000_000 x 1 must be refused without allocating 2.4 GB.
            var bmp = new byte[54];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            WriteLe32(bmp, 10, 54);
            WriteLe32(bmp, 14, 40);
            WriteLe32(bmp, 18, 300000000);
            WriteLe32(bmp, 22, 1);
            WriteLe16(bmp, 26, 1);
            WriteLe16(bmp, 28, 24);
            Assert.False(CadRasterReader.TryRead(bmp, "wide.bmp", true, out _));

            // (d) 150-byte CCITT TIFF claiming 500_000_000 x 1 must be refused without OOM.
            byte[] tiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 500000000), // ImageWidth
                    (257, 4, 1, 1), // ImageLength
                    (258, 3, 1, 1), // BitsPerSample
                    (259, 3, 1, 4), // Compression = CCITT Group 4
                    (262, 3, 1, 0), // Photometric = WhiteIsZero
                    (273, 4, 1, 8), // StripOffsets
                    (277, 3, 1, 1), // SamplesPerPixel
                    (278, 4, 1, 1), // RowsPerStrip
                    (279, 4, 1, 1), // StripByteCounts
                }
            );
            Assert.False(CadRasterReader.TryRead(tiff, "wide-fax.tif", true, out _));
        }

        // #7: WhiteIsZero + associated alpha unpremultiplies before inverting 255 - v.
        [Fact]
        public void Tiff_WhiteIsZeroWithAssociatedAlpha_UnpremultipliesBeforeInverting()
        {
            int ifdEnd = 8 + 2 + 10 * 12 + 4;
            // Two pixels: (v=128, a=128) is 50%-alpha black -> (0,0,0,128); (v=64, a=128) is 50%-alpha mid-grey -> (128,128,128,128).
            var pixels = new byte[] { 128, 128, 64, 128 };
            byte[] tiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 2), // Width
                    (257, 4, 1, 1), // Height
                    (258, 3, 2, 8u | (8u << 16)), // BitsPerSample = [8, 8]
                    (259, 3, 1, 1), // Compression = None
                    (262, 3, 1, 0), // Photometric = WhiteIsZero
                    (273, 4, 1, (uint)ifdEnd), // StripOffsets
                    (277, 3, 1, 2), // SamplesPerPixel = 2
                    (278, 4, 1, 1), // RowsPerStrip
                    (279, 4, 1, 4), // StripByteCounts
                    (338, 3, 1, 1), // ExtraSamples = 1 (associated alpha)
                },
                pixels
            );

            Assert.True(CadRasterReader.TryRead(tiff, "white-is-zero-alpha.tif", true, out CadRaster raster));
            Assert.Equal(new byte[] { 0, 0, 0, 128, 128, 128, 128, 128 }, raster.Rgba);
        }

        // #32: Signed integer SampleFormat (2) and per-channel floating point SampleFormat ([1,1,1,3]) are refused.
        [Fact]
        public void Tiff_SignedOrPerChannelFloatSampleFormat_IsRefused()
        {
            int ifdEnd = 8 + 2 + 10 * 12 + 4;
            byte[] signedTiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1),
                    (257, 4, 1, 1),
                    (258, 3, 1, 8),
                    (259, 3, 1, 1),
                    (262, 3, 1, 1),
                    (273, 4, 1, (uint)ifdEnd),
                    (277, 3, 1, 1),
                    (278, 4, 1, 1),
                    (279, 4, 1, 1),
                    (339, 3, 1, 2), // SampleFormat = 2 (signed int)
                },
                new byte[] { 0xFF }
            );
            Assert.False(CadRasterReader.TryRead(signedTiff, "signed.tif", true, out _));

            // 4-channel RGBA where channel 3 is IEEE float (SampleFormat = [1, 1, 1, 3]).
            var extra = new byte[8 + 8 + 4]; // BitsPerSample[4] + SampleFormat[4] + 1 pixel
            for (int i = 0; i < 4; i++)
            {
                WriteLe16(extra, i * 2, 8);
            }

            WriteLe16(extra, 8, 1);
            WriteLe16(extra, 10, 1);
            WriteLe16(extra, 12, 1);
            WriteLe16(extra, 14, 3); // float on channel 3
            byte[] mixedFloat = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1),
                    (257, 4, 1, 1),
                    (258, 3, 4, (uint)ifdEnd),
                    (259, 3, 1, 1),
                    (262, 3, 1, 2),
                    (273, 4, 1, (uint)(ifdEnd + 16)),
                    (277, 3, 1, 4),
                    (278, 4, 1, 1),
                    (279, 4, 1, 4),
                    (339, 3, 4, (uint)(ifdEnd + 8)),
                },
                extra
            );
            Assert.False(CadRasterReader.TryRead(mixedFloat, "mixed-float.tif", true, out _));
        }

        // #33: FillOrder = 2 reverses bit order for uncompressed (and non-CCITT) 1-bit TIFFs.
        [Fact]
        public void Tiff_FillOrder2UncompressedOneBit_ReversesBitsPerByte()
        {
            int ifdEnd = 8 + 2 + 10 * 12 + 4;
            // 8x1 BlackIsZero, FillOrder=2, byte 0x01 -> bit 0 is pixel 0 (white 255), bits 1..7 are pixels 1..7 (black 0).
            byte[] tiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 8),
                    (257, 4, 1, 1),
                    (258, 3, 1, 1),
                    (259, 3, 1, 1), // Uncompressed
                    (262, 3, 1, 1), // BlackIsZero
                    (266, 3, 1, 2), // FillOrder = 2 (LSB-to-MSB)
                    (273, 4, 1, (uint)ifdEnd),
                    (277, 3, 1, 1),
                    (278, 4, 1, 1),
                    (279, 4, 1, 1),
                },
                new byte[] { 0x01 }
            );

            Assert.True(CadRasterReader.TryRead(tiff, "lsb.tif", true, out CadRaster raster));
            Assert.Equal(255, raster.Rgba[0]); // pixel 0 is white
            Assert.Equal(0, raster.Rgba[7 * 4]); // pixel 7 is black
        }

        // #34: ExtraSamples=[0] (unspecified) stays opaque; Gray+Alpha+Extra, Palette+Alpha, and CMYK+Alpha read alpha.
        [Fact]
        public void Tiff_ExtraSamplesUnspecifiedAndAlphaAcrossPhotometrics_DecodesAlphaAccurately()
        {
            // (a) RGB + ExtraSamples=[0] (unspecified, e.g. RGBX/NIR) with channel 4 == 0 must stay opaque red.
            int ifdEnd = 8 + 2 + 10 * 12 + 4;
            var rgbxExtra = new byte[8 + 4];
            for (int i = 0; i < 4; i++)
            {
                WriteLe16(rgbxExtra, i * 2, 8);
            }

            rgbxExtra[8] = 255;
            rgbxExtra[9] = 0;
            rgbxExtra[10] = 0;
            rgbxExtra[11] = 0;
            byte[] rgbx = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1),
                    (257, 4, 1, 1),
                    (258, 3, 4, (uint)ifdEnd),
                    (259, 3, 1, 1),
                    (262, 3, 1, 2),
                    (273, 4, 1, (uint)(ifdEnd + 8)),
                    (277, 3, 1, 4),
                    (278, 4, 1, 1),
                    (279, 4, 1, 4),
                    (338, 3, 1, 0), // ExtraSamples = [0] (unspecified)
                },
                rgbxExtra
            );
            Assert.True(CadRasterReader.TryRead(rgbx, "rgbx.tif", true, out CadRaster rRgbx));
            Assert.Equal(new byte[] { 255, 0, 0, 255 }, rRgbx.Rgba);

            // (b) Gray + Unassociated Alpha + Extra (Samples=3, ExtraSamples=[2, 0]).
            var gaeExtra = new byte[6 + 3];
            WriteLe16(gaeExtra, 0, 8);
            WriteLe16(gaeExtra, 2, 8);
            WriteLe16(gaeExtra, 4, 8);
            gaeExtra[6] = 200; // gray
            gaeExtra[7] = 100; // alpha
            gaeExtra[8] = 50; // extra
            byte[] gae = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1),
                    (257, 4, 1, 1),
                    (258, 3, 3, (uint)ifdEnd),
                    (259, 3, 1, 1),
                    (262, 3, 1, 1),
                    (273, 4, 1, (uint)(ifdEnd + 6)),
                    (277, 3, 1, 3),
                    (278, 4, 1, 1),
                    (279, 4, 1, 3),
                    (338, 3, 2, 2u | (0u << 16)), // ExtraSamples = [2, 0]
                },
                gaeExtra
            );
            Assert.True(CadRasterReader.TryRead(gae, "gae.tif", true, out CadRaster rGae));
            Assert.Equal(new byte[] { 200, 200, 200, 100 }, rGae.Rgba);

            // (c) Palette + Unassociated Alpha (Photometric=3, Samples=2, ExtraSamples=[2]).
            int palIfdEnd = 8 + 2 + 11 * 12 + 4;
            var palExtra = new byte[2 + 3 * 256 * 2];
            palExtra[0] = 1; // index 1
            palExtra[1] = 64; // alpha 64
            WriteLe16(palExtra, 2 + 1 * 2, 0xFFFF); // red[1] = 255
            byte[] palAlpha = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1),
                    (257, 4, 1, 1),
                    (258, 3, 2, 8u | (8u << 16)),
                    (259, 3, 1, 1),
                    (262, 3, 1, 3),
                    (273, 4, 1, (uint)palIfdEnd),
                    (277, 3, 1, 2),
                    (278, 4, 1, 1),
                    (279, 4, 1, 2),
                    (320, 3, 3 * 256, (uint)(palIfdEnd + 2)),
                    (338, 3, 1, 2), // unassociated alpha
                },
                palExtra
            );
            Assert.True(CadRasterReader.TryRead(palAlpha, "pala.tif", true, out CadRaster rPal));
            Assert.Equal(new byte[] { 255, 0, 0, 64 }, rPal.Rgba);

            // (d) CMYK + Unassociated Alpha (Photometric=5, Samples=5, ExtraSamples=[2]).
            var cmykaExtra = new byte[10 + 5];
            for (int i = 0; i < 5; i++)
            {
                WriteLe16(cmykaExtra, i * 2, 8);
            }

            cmykaExtra[10] = 0; // C
            cmykaExtra[11] = 255; // M
            cmykaExtra[12] = 255; // Y
            cmykaExtra[13] = 0; // K -> red (255, 0, 0)
            cmykaExtra[14] = 80; // alpha
            byte[] cmyka = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1),
                    (257, 4, 1, 1),
                    (258, 3, 5, (uint)ifdEnd),
                    (259, 3, 1, 1),
                    (262, 3, 1, 5),
                    (273, 4, 1, (uint)(ifdEnd + 10)),
                    (277, 3, 1, 5),
                    (278, 4, 1, 1),
                    (279, 4, 1, 5),
                    (338, 3, 1, 2),
                },
                cmykaExtra
            );
            Assert.True(CadRasterReader.TryRead(cmyka, "cmyka.tif", true, out CadRaster rCmyka));
            Assert.Equal(new byte[] { 255, 0, 0, 80 }, rCmyka.Rgba);
        }

        // #35: 24-bit DIB with biClrUsed > 0 skips the optional color table before reading pixels.
        [Fact]
        public void Dib_TwentyFourBitWithOptionalColorTable_SkipsColorTable()
        {
            // 40-byte BITMAPINFOHEADER + 4-entry (16-byte) color table + 4-byte padded 1x1 BGR row.
            var dib = new byte[40 + 16 + 4];
            WriteLe32(dib, 0, 40);
            WriteLe32(dib, 4, 1);
            WriteLe32(dib, 8, 1);
            WriteLe16(dib, 12, 1);
            WriteLe16(dib, 14, 24);
            WriteLe32(dib, 32, 4); // biClrUsed = 4 -> 16 bytes of palette
            // Fill palette with dummy bytes (0x11) and actual pixel at offset 56 with BGR = (0x33, 0x66, 0x99).
            for (int i = 40; i < 56; i++)
            {
                dib[i] = 0x11;
            }

            dib[56] = 0x33;
            dib[57] = 0x66;
            dib[58] = 0x99;

            Assert.True(CadRasterReader.TryRead(dib, "table.dib", true, out CadRaster raster));
            Assert.Equal(new byte[] { 0x99, 0x66, 0x33, 255 }, raster.Rgba);
        }

        // #54: Truncated 1-byte Deflate strip at end of file does not throw ArgumentException inside Deflate.
        [Fact]
        public void Tiff_OneByteTruncatedDeflateStrip_ReadsBlankWithoutThrowing()
        {
            int ifdEnd = 8 + 2 + 9 * 12 + 4;
            byte[] tiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1),
                    (257, 4, 1, 1),
                    (258, 3, 1, 8),
                    (259, 3, 1, 8), // Deflate
                    (262, 3, 1, 1),
                    (273, 4, 1, (uint)ifdEnd),
                    (277, 3, 1, 1),
                    (278, 4, 1, 1),
                    (279, 4, 1, 1),
                },
                new byte[] { 0x78 }
            );
            // Directly calling Deflate on a 1-byte strip at the end of the array must not throw ArgumentException,
            // and a bare 2-byte zlib header with no payload returns null.
            Assert.Equal(new byte[] { 0 }, CadTiffFile.Deflate(new byte[] { 0x78 }, 0, 1, 1));
            Assert.Null(CadTiffFile.Deflate(new byte[] { 0x78, 0x9C }, 0, 2, 1));
            Assert.True(CadRasterReader.TryRead(tiff, "trunc-deflate.tif", true, out CadRaster raster));
            Assert.Equal(new byte[] { 0, 0, 0, 255 }, raster.Rgba);
        }

        // Round 2 #2: A multi-strip TIFF with one corrupt strip leaves that strip blank while rendering the remaining strips.
        [Fact]
        public void Tiff_TwoStripsWithOneCorruptDeflateStrip_LeavesBadStripBlankAndRendersGoodStrip()
        {
            byte[] badStrip = { 0x78, 0x9C, 0xFF, 0xFF };
            byte[] goodStrip = PdfTestFile.Zlib(new byte[] { 200, 100, 50 });
            int ifdEnd = 8 + 2 + 9 * 12 + 4;
            // Extra layout: BitsPerSample[3] (6 B) + StripOffsets[2] (8 B) + StripByteCounts[2] (8 B) + badStrip + goodStrip
            int bitsAt = ifdEnd;
            int offsetsAt = bitsAt + 6;
            int countsAt = offsetsAt + 8;
            int badAt = countsAt + 8;
            int goodAt = badAt + badStrip.Length;
            var extra = new byte[6 + 8 + 8 + badStrip.Length + goodStrip.Length];
            WriteLe16(extra, 0, 8);
            WriteLe16(extra, 2, 8);
            WriteLe16(extra, 4, 8);
            WriteLe32(extra, 6, (uint)badAt);
            WriteLe32(extra, 10, (uint)goodAt);
            WriteLe32(extra, 14, (uint)badStrip.Length);
            WriteLe32(extra, 18, (uint)goodStrip.Length);
            Buffer.BlockCopy(badStrip, 0, extra, 22, badStrip.Length);
            Buffer.BlockCopy(goodStrip, 0, extra, 22 + badStrip.Length, goodStrip.Length);

            byte[] tiff = MakeTiff(
                new (ushort, ushort, uint, uint)[]
                {
                    (256, 4, 1, 1), // Width = 1
                    (257, 4, 1, 2), // Height = 2
                    (258, 3, 3, (uint)bitsAt), // BitsPerSample = [8, 8, 8]
                    (259, 3, 1, 8), // Compression = Deflate
                    (262, 3, 1, 2), // Photometric = RGB
                    (273, 4, 2, (uint)offsetsAt), // StripOffsets = [badAt, goodAt]
                    (277, 3, 1, 3), // SamplesPerPixel = 3
                    (278, 4, 1, 1), // RowsPerStrip = 1
                    (279, 4, 2, (uint)countsAt), // StripByteCounts
                },
                extra
            );

            Assert.True(CadRasterReader.TryRead(tiff, "one-bad-strip.tif", true, out CadRaster raster));
            Assert.Equal(new byte[] { 0, 0, 0, 255, 200, 100, 50, 255 }, raster.Rgba);
        }

        // #55: (a) RLE DIB with negative height keeps bottom-up order; (b) BITMAPV2 (size 52) + BI_ALPHABITFIELDS (6) skips 4th mask.
        [Fact]
        public void Dib_RleNegativeHeightAndV2AlphaBitfields_DecodeAtRightPositions()
        {
            // (a) 1x2 RLE8 DIB with biHeight = -2: row 0 (bottom) = index 0 (red), row 1 (top) = index 1 (blue).
            var rle = new byte[40 + 8 + 8];
            WriteLe32(rle, 0, 40);
            WriteLe32(rle, 4, 1);
            WriteLe32(rle, 8, unchecked((uint)-2));
            WriteLe16(rle, 12, 1);
            WriteLe16(rle, 14, 8);
            WriteLe32(rle, 16, 1); // BI_RLE8
            WriteLe32(rle, 32, 2); // biClrUsed = 2
            // Palette[0] = red (BGR 0,0,255), Palette[1] = blue (BGR 255,0,0)
            rle[40 + 2] = 255;
            rle[44 + 0] = 255;
            // RLE stream: row 0 (bottom): 1x index 0, EOL; row 1 (top): 1x index 1, EOF
            int p = 48;
            rle[p++] = 1;
            rle[p++] = 0;
            rle[p++] = 0;
            rle[p++] = 0;
            rle[p++] = 1;
            rle[p++] = 1;
            rle[p++] = 0;
            rle[p++] = 1;

            Assert.True(CadRasterReader.TryRead(rle, "neg.rle", true, out CadRaster rRle));
            // Top pixel (y=0) must be blue (0,0,255,255), bottom pixel (y=1) must be red (255,0,0,255).
            Assert.Equal(new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, rRle.Rgba);

            // (b) 1x1 32-bit DIB with BITMAPV2INFOHEADER (size 52) and BI_ALPHABITFIELDS (compression 6).
            var v2 = new byte[56 + 4];
            WriteLe32(v2, 0, 52); // size = 52 (only covers R,G,B masks; alpha mask sits at 52..55)
            WriteLe32(v2, 4, 1);
            WriteLe32(v2, 8, 1);
            WriteLe16(v2, 12, 1);
            WriteLe16(v2, 14, 32);
            WriteLe32(v2, 16, 6); // BI_ALPHABITFIELDS
            WriteLe32(v2, 40, 0x00FF0000u); // R
            WriteLe32(v2, 44, 0x0000FF00u); // G
            WriteLe32(v2, 48, 0x000000FFu); // B
            WriteLe32(v2, 52, 0xFF000000u); // A (past size 52!)
            WriteLe32(v2, 56, 0x80102030u); // pixel: A=0x80, R=0x10, G=0x20, B=0x30

            Assert.True(CadRasterReader.TryRead(v2, "v2alpha.dib", true, out CadRaster rV2));
            Assert.Equal(new byte[] { 0x10, 0x20, 0x30, 0x80 }, rV2.Rgba);
        }

        // #56: CadRasterSink averages reduced blocks with alpha weighting so transparent black does not darken opaque white.
        [Fact]
        public void RasterSink_DownsamplingTransparentAndOpaquePixels_UsesAlphaWeightedAverage()
        {
            // 4002 x 4002 (> 16M pixels -> reduction = 2). Top-left 2x2 block has 2 opaque white + 2 transparent black.
            const int size = 4002;
            var raster = new CadRaster { Width = size, Height = size };
            var sink = new CadRasterSink(raster);
            var row0 = new byte[size * 4];
            var row1 = new byte[size * 4];
            // (0,0) and (1,0) opaque white; (0,1) and (1,1) transparent black (zeros).
            row0[0] = row0[1] = row0[2] = row0[3] = 255;
            row0[4] = row0[5] = row0[6] = row0[7] = 255;
            sink.Add(row0, 0);
            sink.Add(row1, 0);
            sink.Finish();

            Assert.Equal(2, raster.Reduction);
            Assert.Equal(
                new byte[] { 255, 255, 255, 128 },
                new[] { raster.Rgba[0], raster.Rgba[1], raster.Rgba[2], raster.Rgba[3] }
            );

            // Bottom-up RLE TGA matches top-down pixel-for-pixel via streaming CadRasterSink.
            byte[] expected = RasterFormatTests.Pattern(13, 9, alpha: true);
            byte[] bottomUpRle = RasterFormatTests.Tga(10, 32, 13, 9, expected, false, true, alpha: true);
            Assert.True(CadRasterReader.TryRead(bottomUpRle, "bu-rle.tga", true, out CadRaster buRaster));
            Assert.Equal(expected, buRaster.Rgba);
        }

        // #57: Colour-mapped TGA with 32-bit palette entries and 8 alpha bits keeps each entry's alpha.
        [Fact]
        public void Tga_ColourMappedWith32BitPaletteAlpha_PreservesPaletteAlpha()
        {
            var tga = new List<byte>
            {
                0, // id length
                1, // color map type = 1
                1, // image type = 1 (uncompressed color-mapped)
                0,
                0, // map start = 0
                2,
                0, // map length = 2
                32, // mapBits = 32 (BGRA)
                0,
                0,
                0,
                0,
                2,
                0, // width = 2
                1,
                0, // height = 1
                8, // pixel bits = 8 (index)
                0x28, // top-down (0x20) | 8 alpha bits (0x08)
                // Palette entry 0: red transparent (B=0, G=0, R=255, A=0)
                0,
                0,
                255,
                0,
                // Palette entry 1: green half-alpha (B=0, G=255, R=0, A=128)
                0,
                255,
                0,
                128,
                // Pixels: index 0, index 1
                0,
                1,
            };

            Assert.True(CadRasterReader.TryRead(tga.ToArray(), "pal32.tga", true, out CadRaster raster));
            Assert.Equal(new byte[] { 255, 0, 0, 0, 0, 255, 0, 128 }, raster.Rgba);
        }
    }
}
