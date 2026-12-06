using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Marks a test that writes and opens a &gt;1.1 GB DXF to verify saving past the .NET string length ceiling: skipped in
    /// default runs so parallel test suites do not spike commit memory; set <c>OPENCAD2D_DWG_CEILING_TEST=1</c> to run it.
    /// </summary>
    internal sealed class LargeMemoryCeilingFactAttribute : FactAttribute
    {
        public LargeMemoryCeilingFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("OPENCAD2D_DWG_CEILING_TEST") != "1")
            {
                Skip =
                    "Writes and opens a >1.1 GB DXF to verify saving past the .NET string limit: set OPENCAD2D_DWG_CEILING_TEST=1 to run it.";
            }
            else if (!Environment.Is64BitProcess)
            {
                Skip = "Requires a 64-bit process to allocate >1.1 GB.";
            }
        }
    }

    /// <summary>
    /// <see cref="CadDrawingFile.Save"/> DWG streaming path (SPD-09): pins saved DWG/DWT/DWS output against golden SHA-256
    /// hashes (originally from main OpenCAD2D c93e9edd / GeometryHelper f39c2102, updated after GeometryHelper aligned
    /// <c>DxfWriter</c>'s default <c>*Active</c> VPORT group 72 from 100 to AutoCAD 2021's 1000, and after
    /// <see cref="CadTemplate.CreateMetric"/> began writing <c>$PLIMMIN</c>/<c>$PLIMMAX</c> in step with Layout1's A3
    /// sheet), verifies progress reporting, error messages and <c>.bak</c> rules, and (when
    /// <c>OPENCAD2D_DWG_CEILING_TEST=1</c> is set) verifies saving past the .NET string limit.
    /// </summary>
    public class CadDrawingFileDwgStreamTests
    {
        private static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", string.Empty);
            }
        }

        private static DxfDatabase MetricFrameDrawing()
        {
            DxfDatabase seed = CadTemplate.CreateMetric();
            seed.LayerTable.Add(new DxfLayerTableRecord { Name = "FRAME", ColorIndex = 1 });

            for (int i = 0; i < 400; i++)
            {
                double x = (i % 40) * 10.0;
                double y = (i / 40) * 10.0;
                seed.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 8.0, y + 4.0, 0)) { Layer = "FRAME" }
                );

                if ((i & 7) == 0)
                {
                    seed.ModelSpace.AppendEntity(
                        new DxfCircle(new GeoPoint3(x + 4.0, y + 2.0, 0), new GeoVector3(0, 0, 1), 1.5)
                    );
                }
            }

            byte[] saved;

            using (var memory = new MemoryStream())
            {
                seed.Save(memory);
                saved = memory.ToArray();
            }

            return DxfDatabase.Open(new MemoryStream(saved, false));
        }

        private static void AppendStreamEdit(DxfDatabase database)
        {
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "STREAM_ADDED", ColorIndex = 2 });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(50, -10, 0)) { Layer = "STREAM_ADDED" }
            );
        }

        [LargeMemoryCeilingFact]
        public void CadDrawingFileSave_PastDotNetStringLimit_WritesValidDwg()
        {
            string folder = TestRun.Folder("dwg-stream-ceiling");
            string dxfPath = Path.Combine(folder, "huge.dxf");
            string dwgPath = Path.Combine(folder, "huge.dwg");

            var seed = CadTemplate.CreateMetric();
            seed.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(1, 2, 0), new GeoPoint3(30, 40, 0)));
            seed.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(10, 20, 0), new GeoVector3(0, 0, 1), 5.0));

            byte[] baseDxf;

            using (var memory = new MemoryStream())
            {
                seed.Save(memory);
                baseDxf = memory.ToArray();
            }

            // Stream a valid > 1.1 G-char ASCII DXF straight to disk so we keep only one buffer on open.
            const int comments = 1050;
            const int payload = 1024 * 1024;
            byte[] open = Encoding.ASCII.GetBytes("999\r\n");
            byte[] close = Encoding.ASCII.GetBytes("\r\n");
            var single = new byte[open.Length + payload + close.Length];
            Buffer.BlockCopy(open, 0, single, 0, open.Length);

            for (int i = open.Length; i < open.Length + payload; i++)
            {
                single[i] = (byte)'A';
            }

            Buffer.BlockCopy(close, 0, single, open.Length + payload, close.Length);

            using (var file = new FileStream(dxfPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                for (int i = 0; i < comments; i++)
                {
                    file.Write(single, 0, single.Length);
                }

                file.Write(baseDxf, 0, baseDxf.Length);
            }

            Assert.True(new FileInfo(dxfPath).Length > 1_100_000_000L);

            DxfDatabase database = DxfDatabase.Open(dxfPath);

            try
            {
                Assert.Throws<OutOfMemoryException>(() => database.ToText());

                string left = CadDrawingFile.Save(database, dwgPath);

                Assert.Equal(string.Empty, left);
                Assert.True(CadDrawingFile.IsDwg(dwgPath));
                DxfDatabase back = DwgReader.Open(dwgPath);
                DxfLine line = Assert.Single(back.ModelSpace.OfType<DxfLine>());
                Assert.Equal(1.0, line.StartPoint.X, 9);
                Assert.Equal(30.0, line.EndPoint.X, 9);
                DxfCircle circle = Assert.Single(back.ModelSpace.OfType<DxfCircle>());
                Assert.Equal(5.0, circle.Radius, 9);
            }
            finally
            {
                try
                {
                    File.Delete(dxfPath);
                }
                catch (IOException)
                {
                    // Best-effort cleanup of the large temporary file.
                }
            }
        }

        // The R2004-format values (AC1018, AC1024, AC1027, AC1032) were re-pinned for GeometryHelper 22058768's writer fix: AppInfo is one page, not two.
        [Theory]
        [InlineData(
            null,
            ".dwg",
            "94E093E8954A78385866B9E4B4E909DDC4C15921425086ABE8F5BCD19BDF3952",
            "A89AFAB756D0ACF336F233B55F5811C04EE709709A95B96CEE662E139D46D50C"
        )]
        [InlineData(
            "AC1032",
            ".dwg",
            "94E093E8954A78385866B9E4B4E909DDC4C15921425086ABE8F5BCD19BDF3952",
            "A89AFAB756D0ACF336F233B55F5811C04EE709709A95B96CEE662E139D46D50C"
        )]
        [InlineData(
            "AC1027",
            ".dwg",
            "CEAEFEF92EB9EB8F44F02B2B20D7349E227B999F0979B0FDF231BDD223429B67",
            "237D14D9F0CE275B1BFB4242FD72862BAAB8604D8583AB44E0C8FEFCA7CE1B4E"
        )]
        [InlineData(
            "AC1024",
            ".dwg",
            "673F7752FAC8BF46D3047448CD8E9C8750B08C2FC2963C0C006CBF6875346068",
            "E7666201809B6570C654B045940C836599E9C6820980EC3AED7335142D9D8B9F"
        )]
        [InlineData(
            "AC1021",
            ".dwg",
            "A455AE59EBB73055AFB8D85E840D9B2073D5705A3265FA98EE76F36301A58C62",
            "B69702297D77A68A791EA28DDA32CBDCB29017D1AE3519D251494BF1F5894626"
        )]
        [InlineData(
            "AC1018",
            ".dwg",
            "543B3450E5422DC3FFF4D48E361D0EE63446F7C6F2056E28A478EA188C0B13DF",
            "DA620537DDC0CF0FD6ED15523EA3C31032E5A83B21BD3DAF3F9AB451F379C0C0"
        )]
        [InlineData(
            "AC1015",
            ".dwg",
            "CB0B5E1ECAC9F4C3AAE7F2CD5509C89F61A2042A0EBEC1DC9450AE377232E6B4",
            "798E0F98625331D9BAB75129A9255933A5C1FC5BFA9E7F594FD835E38E8407E8"
        )]
        [InlineData(
            "AC1032",
            ".dwt",
            "94E093E8954A78385866B9E4B4E909DDC4C15921425086ABE8F5BCD19BDF3952",
            "A89AFAB756D0ACF336F233B55F5811C04EE709709A95B96CEE662E139D46D50C"
        )]
        [InlineData(
            "AC1032",
            ".dws",
            "94E093E8954A78385866B9E4B4E909DDC4C15921425086ABE8F5BCD19BDF3952",
            "A89AFAB756D0ACF336F233B55F5811C04EE709709A95B96CEE662E139D46D50C"
        )]
        public void CadDrawingFileSave_MatchesGoldenSha256FromMainF39c2102AndReportsProgress(
            string version,
            string extension,
            string expectedUneditedSha256,
            string expectedEditedSha256
        )
        {
            string folder = TestRun.Folder("dwg-stream-bytes-" + (version ?? "default") + extension.TrimStart('.'));
            string uneditedPath = Path.Combine(folder, "unedited" + extension);
            string editedPath = Path.Combine(folder, "edited" + extension);
            string targetVersion = version ?? DwgWriter.DefaultVersion;

            DxfDatabase database = MetricFrameDrawing();

            var progress = new List<double>();
            string leftUnedited = CadDrawingFile.Save(
                database,
                uneditedPath,
                version,
                null,
                new ProgressRecorder(progress)
            );
            byte[] actualUnedited = File.ReadAllBytes(uneditedPath);

            Assert.Equal(string.Empty, leftUnedited);
            Assert.Equal(expectedUneditedSha256, Sha256(actualUnedited));
            Assert.Equal(0.0, progress[0]);
            Assert.Equal(1.0, progress[progress.Count - 1]);

            for (int i = 1; i < progress.Count; i++)
            {
                Assert.True(progress[i] >= progress[i - 1], "Progress moved backwards.");
            }

            // Confirm CadDrawingFile.Save matches public DwgWriter.Write output as well.
            using (var memory = new MemoryStream())
            {
                DwgWriter.Write(database, memory, targetVersion);
                Assert.Equal(memory.ToArray(), actualUnedited);
            }

            // Now edit the database so DxfFile streams through its edited slots too.
            AppendStreamEdit(database);

            string leftEdited = CadDrawingFile.Save(database, editedPath, version, null, null);
            byte[] actualEdited = File.ReadAllBytes(editedPath);

            Assert.Equal(string.Empty, leftEdited);
            Assert.Equal(expectedEditedSha256, Sha256(actualEdited));
        }

        [Fact]
        public void CadDrawingFileSave_TemplateDescription_MatchesGoldenSha256FromMainF39c2102()
        {
            string folder = TestRun.Folder("dwg-stream-dwt-golden");
            string dwtPath = Path.Combine(folder, "metric.dwt");

            DxfDatabase database = MetricFrameDrawing();
            CadDrawingFile.Save(database, dwtPath, "AC1032", null, null, "Metric standard template", false);

            Assert.Equal(
                "3DC09FC43384C3CE25D47538E505500589FBDFC5109840760A572F9142B1671C",
                Sha256(File.ReadAllBytes(dwtPath))
            );
            Assert.Equal("Metric standard template", CadTemplate.DescriptionOf(dwtPath));
        }

        [Fact]
        public void CadDrawingFileSave_PreservesUnsupportedVersionError_TemplateDescription_AndBackupRule()
        {
            string folder = TestRun.Folder("dwg-stream-rules");
            string path = Path.Combine(folder, "plan.dwg");
            string backup = Path.Combine(folder, "plan.bak");
            string dwtPath = Path.Combine(folder, "metric.dwt");

            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));

            CadDrawingFile.Save(database, path);
            byte[] firstBytes = File.ReadAllBytes(path);
            Assert.False(File.Exists(backup));

            // Unsupported DWG version keeps exact message and leaves existing file untouched.
            var refused = Assert.Throws<NotSupportedException>(() =>
                CadDrawingFile.Save(database, path, "AC1014", null, null)
            );
            Assert.Equal(
                "A DWG is written as AutoCAD 2018 (AC1032), 2013 (AC1027), 2010 (AC1024), 2007 (AC1021), 2004 (AC1018) or 2000 (AC1015) only, not as AC1014.",
                refused.Message
            );
            Assert.Equal(firstBytes, File.ReadAllBytes(path));

            // Saving with keepBackup = true keeps the prior bytes in .bak.
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 25.0));
            CadDrawingFile.Save(database, path, null, null, null, null, true);
            Assert.True(File.Exists(backup));
            Assert.Equal(firstBytes, File.ReadAllBytes(backup));
            Assert.NotEqual(firstBytes, File.ReadAllBytes(path));

            // Saving as .dwt with templateDescription writes the template section identically.
            CadDrawingFile.Save(database, dwtPath, "AC1032", null, null, "Metric standard template", false);
            Assert.True(CadDrawingFile.IsDwg(dwtPath));
            Assert.Equal("Metric standard template", CadTemplate.DescriptionOf(dwtPath));
        }

        private sealed class ProgressRecorder : IProgress<double>
        {
            private readonly List<double> _values;

            public ProgressRecorder(List<double> values) => _values = values;

            public void Report(double value) => _values.Add(value);
        }
    }
}
