using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The readers of pictures and of PDF streams on sizes the file names: a size too big for an array is refused or left
    /// alone, never thrown out of the reader or decoded wrong; and the plot stamp file and the transmittal on the odd
    /// values the review found.
    /// </summary>
    public class RasterPdfLimitsTests
    {
        private static readonly string Folder = TestRun.Folder("rasterpdflimits");

        private static string Fresh()
        {
            string folder = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static void Short(List<byte> bytes, int value)
        {
            bytes.Add((byte)value);
            bytes.Add((byte)(value >> 8));
        }

        private static void Long(List<byte> bytes, long value)
        {
            Short(bytes, (int)(value & 0xFFFF));
            Short(bytes, (int)((value >> 16) & 0xFFFF));
        }

        private static void Entry(List<byte> bytes, int tag, int type, long count, long value)
        {
            Short(bytes, tag);
            Short(bytes, type);
            Long(bytes, count);

            if (type == 3 && count == 1)
            {
                Short(bytes, (int)value);
                Short(bytes, 0);
            }
            else
            {
                Long(bytes, value);
            }
        }

        /// <summary>A little-endian TIFF of 8-bit RGB in one strip of all its rows, with 100 bytes of data after the directory.</summary>
        private static byte[] OneStripTiff(int width, int height)
        {
            var bytes = new List<byte>(new byte[] { (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0 });
            Short(bytes, 8);
            Entry(bytes, 256, 3, 1, width);
            Entry(bytes, 257, 3, 1, height);
            Entry(bytes, 258, 3, 3, 122);
            Entry(bytes, 259, 3, 1, 1);
            Entry(bytes, 262, 3, 1, 2);
            Entry(bytes, 273, 4, 1, 128);
            Entry(bytes, 277, 3, 1, 3);
            Entry(bytes, 278, 4, 1, height);
            Entry(bytes, 279, 4, 1, 100);
            Long(bytes, 0);
            Short(bytes, 8);
            Short(bytes, 8);
            Short(bytes, 8);
            bytes.AddRange(new byte[100]);
            return bytes.ToArray();
        }

        [Fact]
        public void ATiffOfOneStripPastTwoGigabytes_IsRefused_NotThrownOutOfTheReader()
        {
            // 40 000 by 20 000 pixels of RGB in one strip: 2.4 thousand million bytes, which no array holds.
            byte[] file = OneStripTiff(40000, 20000);

            bool read = CadRasterReader.TryRead(file, "scan.tif", true, out CadRaster raster);

            Assert.False(read);
            Assert.Null(raster);

            // The size alone is still told, for ATTACH.
            Assert.True(CadRasterReader.TryRead(file, "scan.tif", false, out CadRaster described));
            Assert.Equal(40000, described.Width);
            Assert.Equal(20000, described.Height);
        }

        [Fact]
        public void ABmpWhoseHeightIsTheSmallestInt_IsNoPicture_AndItsHeaderReadsWithoutThrowing()
        {
            var file = new List<byte>(new byte[] { (byte)'B', (byte)'M' });
            Long(file, 57);
            Long(file, 0);
            Long(file, 54);
            Long(file, 40);
            Long(file, 1);
            Long(file, int.MinValue);
            Short(file, 1);
            Short(file, 24);
            file.AddRange(new byte[24]);
            file.AddRange(new byte[3]);
            string path = Path.Combine(Fresh(), "tall.bmp");
            File.WriteAllBytes(path, file.ToArray());

            Assert.False(CadRasterReader.TryRead(file.ToArray(), "tall.bmp", false, out CadRaster _));
            Assert.False(CadImageFile.TryDescribe(path, out CadRaster _));
            Assert.False(CadImageFile.IsBitonal(path));
        }

        [Fact]
        public void ATrueColourTgaWithAColourMap_IsReadByItsOwnPixels_NotThroughTheMap()
        {
            var rgba = new byte[13 * 9 * 4];

            for (int i = 0; i < 13 * 9; i++)
            {
                rgba[4 * i] = (byte)(i * 7);
                rgba[4 * i + 1] = (byte)(i * 3 + 20);
                rgba[4 * i + 2] = (byte)(i * 11 + 5);
                rgba[4 * i + 3] = 255;
            }

            byte[] file = RasterFormatTests.Tga(2, 24, 13, 9, rgba, true, false, new[] { 0x112233, 0x445566 });

            Assert.True(CadRasterReader.TryRead(file, "mapped.tga", true, out CadRaster raster));

            Assert.Equal(rgba, raster.Rgba);
        }

        private static PdfDict Parameters(double predictor, double columns, double colors = 1, double bits = 8) =>
            new PdfDict
            {
                ["Predictor"] = predictor,
                ["Columns"] = columns,
                ["Colors"] = colors,
                ["BitsPerComponent"] = bits,
            };

        [Fact]
        public void APredictorWithAHugeRow_IsLeftUndecoded_AndAllocatesNothingOfItsSize()
        {
            byte[] data = { 0, 5, 0, 7, 0, 9 };
            byte[] flate = PdfTestFile.Zlib(data);
            long before = GC.GetTotalMemory(true);

            byte[] decoded = PdfFilters.Apply("FlateDecode", flate, Parameters(12, 268435000));

            Assert.Equal(data, decoded);
            Assert.True(GC.GetTotalMemory(false) - before < 50 * 1024 * 1024);
        }

        [Fact]
        public void APredictorWhoseRowPassesAnInt_IsLeftUndecoded_NotCutIntoRowsOfTheWrongWidth()
        {
            byte[] data = { 0, 5, 0, 7, 0, 9 };
            byte[] flate = PdfTestFile.Zlib(data);

            // The row is 536 870 913 bytes, which a 32-bit product turns into one byte.
            byte[] decoded = PdfFilters.Apply("FlateDecode", flate, Parameters(12, 536870913));

            Assert.Equal(data, decoded);
        }

        [Fact]
        public void TheTiffPredictor_OfSixteenBitSamplesAndOfFourBitOnes_AddsEachSampleToTheOneBefore()
        {
            // Three 16-bit samples of one colour, each stored as the step from the one before it: 1, 1, 1 is 1, 2, 3.
            byte[] sixteen = PdfFilters.Apply(
                "FlateDecode",
                PdfTestFile.Zlib(new byte[] { 0, 1, 0, 1, 0, 1 }),
                Parameters(2, 3, 1, 16)
            );
            Assert.Equal(new byte[] { 0, 1, 0, 2, 0, 3 }, sixteen);

            // Four 4-bit samples: 1, 1, 1, 1 is 1, 2, 3, 4.
            byte[] four = PdfFilters.Apply(
                "FlateDecode",
                PdfTestFile.Zlib(new byte[] { 0x11, 0x11 }),
                Parameters(2, 4, 1, 4)
            );
            Assert.Equal(new byte[] { 0x12, 0x34 }, four);
        }

        [Fact]
        public void APictureWithASoftMaskOfTenMillionRows_KeepsItsPicture()
        {
            var file = new PdfTestFile();
            int mask = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 1 /Height 10000000 /ColorSpace /DeviceGray /BitsPerComponent 8",
                new byte[] { 255 }
            );
            int image = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 300 /Height 300 /ColorSpace /DeviceGray /BitsPerComponent 8 /SMask "
                    + mask
                    + " 0 R",
                new byte[300 * 300]
            );
            file.Page("q 10 0 0 10 0 0 cm /Im0 Do Q", "/XObject << /Im0 " + image + " 0 R >>", out int root);

            PdfScene scene = PdfDocument.Open(file.Build(root)).Scene(1);

            Assert.IsType<PdfPicture>(Assert.Single(scene.Items));
        }

        [Fact]
        public void APlotStampFileWithNaNOffsetsAndHeight_KeepsTheStampsOwn()
        {
            string path = Path.Combine(Fresh(), "nan.pss");
            new CadPlotStamp
            {
                OffsetX = double.NaN,
                OffsetY = double.NaN,
                TextHeight = double.NaN,
            }.SaveParameterFile(path);
            var stamp = new CadPlotStamp
            {
                OffsetX = 7.0,
                OffsetY = 8.0,
                TextHeight = 0.25,
            };

            stamp.LoadParameterFile(path);

            Assert.Equal(7.0, stamp.OffsetX);
            Assert.Equal(8.0, stamp.OffsetY);
            Assert.Equal(0.25, stamp.TextHeight);
        }

        [Fact]
        public void APlotStampUserFieldThatEndsInABrace_IsReadBackWhole_AndTheFieldsAfterItAreKept()
        {
            string path = Path.Combine(Fresh(), "braces.pss");
            var written = new CadPlotStamp { UserFields = new[] { "Rev A{", "Issued for tender" } };
            written.SaveParameterFile(path);
            var read = new CadPlotStamp();

            read.LoadParameterFile(path);

            Assert.Equal(new[] { "Rev A{", "Issued for tender" }, read.UserFields.ToArray());
        }

        [Fact]
        public void TheTransmittal_WritingItsZip_LeavesAFileNamedLikeItsTemporaryOneAlone()
        {
            string folder = Fresh();
            string coverPath = Path.Combine(folder, "cover.dwg");
            CadDocument.From(SheetSetTestDrawings.Build("Sheet"), "cover.dwg").SaveAs(coverPath);
            CadSheetSetFile file = CadSheetSetFile.Create(
                Path.Combine(folder, "Tower.dst"),
                "Example Tower",
                null,
                SheetSetFileTests.Counter()
            );
            file.Clock = () => new DateTime(2026, 11, 26, 5, 30, 0, DateTimeKind.Utc);
            file.Change(set =>
            {
                CadSheetSetSheet sheet = set.ImportLayouts(coverPath, new[] { "Sheet" }, false).Single();
                sheet.Number = "G-001";
                sheet.Title = "Cover Sheet";
            });
            string zip = Path.Combine(folder, "out", "tower.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(zip));
            string users = zip + ".tmp";
            File.WriteAllText(users, "the user's own file", new UTF8Encoding(false));
            var transmittal = new CadTransmittal(file, Path.Combine(folder, "styles"), null);

            transmittal.Write(transmittal.Gather(null), zip);

            Assert.True(File.Exists(zip));
            Assert.Equal("the user's own file", File.ReadAllText(users));
        }

        [Fact]
        public void ABandOfOneStripOf19000By19000RgbPixels_FitsTheGuard_AndOneOf40000By20000DoesNot()
        {
            // 1.083 thousand million bytes: read on the release before the guard was 1 GiB, and an array of it can be made.
            Assert.True(CadTiffFile.BandFits(19000, 19000L * 3, 1, 19000));
            Assert.True(CadTiffFile.BandFits(1, 120000, 1, 40000));

            // 2.4 thousand million bytes: more than an array holds. A band just under 2 GiB less the LZW slack still fits.
            Assert.False(CadTiffFile.BandFits(20000, 120000, 1, 40000));
            Assert.True(CadTiffFile.BandFits(2147479495, 1, 1, 1));
            Assert.False(CadTiffFile.BandFits(2147479496, 1, 1, 1));
        }
    }
}
