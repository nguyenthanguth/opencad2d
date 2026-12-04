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
    /// hashes produced by main (OpenCAD2D c93e9edd / GeometryHelper f39c2102), verifies progress reporting, error messages
    /// and <c>.bak</c> rules, and (when <c>OPENCAD2D_DWG_CEILING_TEST=1</c> is set) verifies saving past the .NET string limit.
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

        [Theory]
        [InlineData(
            null,
            ".dwg",
            "A66FDD3CCD32D609A933D1D41C5677D5F9C65DFC29732C08A149FFAD830E2552",
            "EEBE9BE54BA8D9220E53204BE08469303649A209CE85DB49A68239E909CBAF06"
        )]
        [InlineData(
            "AC1032",
            ".dwg",
            "A66FDD3CCD32D609A933D1D41C5677D5F9C65DFC29732C08A149FFAD830E2552",
            "EEBE9BE54BA8D9220E53204BE08469303649A209CE85DB49A68239E909CBAF06"
        )]
        [InlineData(
            "AC1027",
            ".dwg",
            "7046DC135D676745CB2C0A3E98C384C9315F044B50F669FF36C2514A0F86AD0C",
            "B56BF6964469B901D2D11ACAAB51C7463CC84801442A466F39C9667D3B1FFFE1"
        )]
        [InlineData(
            "AC1024",
            ".dwg",
            "C99A15DA4C139565F4B2FE088132D867861F47301278ABEDE2F284AEA123104E",
            "0B8E491E8FBF9B234F3EB7F51B559C91F38E5460971A51FF5B98085A50060133"
        )]
        [InlineData(
            "AC1021",
            ".dwg",
            "A5130ED9B9708E78BF2BB1DA29DDC23E237DC6377F8C123B591CCA8A1F9C11CA",
            "CBEA32D9D6D25905F8D268E2A41B145EC4207A34316E03F378953F469E8EFF01"
        )]
        [InlineData(
            "AC1018",
            ".dwg",
            "3D55753B98BF5EAA89196D4876E2D3827D69E6D47592BFE9E68E1E9FABD4075D",
            "82130125EE988A9DCAE92EA800F41E73F9B73B1D511001BA0AB46C3AC873C5C7"
        )]
        [InlineData(
            "AC1015",
            ".dwg",
            "6566250C143609AD7ED6480DB9D0D8A35A96EF89B5A5D74050A201E5A1FD79F8",
            "FAA3A951A111387A6A466A97581C89C0639469979F8789D3295FADB26C4E643A"
        )]
        [InlineData(
            "AC1032",
            ".dwt",
            "A66FDD3CCD32D609A933D1D41C5677D5F9C65DFC29732C08A149FFAD830E2552",
            "EEBE9BE54BA8D9220E53204BE08469303649A209CE85DB49A68239E909CBAF06"
        )]
        [InlineData(
            "AC1032",
            ".dws",
            "A66FDD3CCD32D609A933D1D41C5677D5F9C65DFC29732C08A149FFAD830E2552",
            "EEBE9BE54BA8D9220E53204BE08469303649A209CE85DB49A68239E909CBAF06"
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
                "F89CBE2D7AD944F9252F2F0B4DA1FC45EEFD939472AA74AE034F4B655E8D3158",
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
