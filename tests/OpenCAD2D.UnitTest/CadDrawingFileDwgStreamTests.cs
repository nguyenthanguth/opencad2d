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
    /// <c>DxfWriter</c>'s default <c>*Active</c> VPORT group 72 from 100 to AutoCAD 2021's 1000, after
    /// <see cref="CadTemplate.CreateMetric"/> began writing <c>$PLIMMIN</c>/<c>$PLIMMAX</c> in step with Layout1's A3
    /// sheet, and after <see cref="CadTemplate.CreateMetric"/> aligned <c>XCLIPFRAME = 2</c> and <c>CENTEREXE = 3.5</c>
    /// with AutoCAD 2021's <c>acadiso.dwt</c>), verifies progress reporting, error messages and <c>.bak</c> rules, and (when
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

        // GeometryHelper writes its assembly version into the DWG's AppInfo, so the pinned hashes below are for the bytes
        // written as version 13.17.3.0 (the version they were taken with). GeometryHelper keeps the version to write in
        // the internal, thread-static field DwgFileWriter.AppVersionOverride (null = the assembly version), and
        // CadDrawingFile.Save writes on the calling thread, so setting it on the test's thread pins the file.
        private const string PinnedAppVersion = "13.17.3.0";

        private sealed class AppVersionPin : IDisposable
        {
            private static readonly System.Reflection.FieldInfo Field = typeof(DwgWriter)
                .Assembly.GetType("GeometryHelper.Dwg.DwgFileWriter", true)
                .GetField(
                    "AppVersionOverride",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic
                );

            private readonly object _before;

            public AppVersionPin()
            {
                Assert.NotNull(Field);
                _before = Field.GetValue(null);
                Field.SetValue(null, PinnedAppVersion);
            }

            public void Dispose() => Field.SetValue(null, _before);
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
        // All were re-pinned again in int30 for plot40a: the metric template's layouts have AutoCAD's DWG To PDF margins
        // (17 mm top and bottom on the turned sheets), which changes the paper limits and margins written. Re-pinned again for fp6: the metric
        // template holds the multileader and table styles Standard, as AutoCAD's acadiso.dwt does.
        [Theory]
        [InlineData(
            null,
            ".dwg",
            "B432EADFE832F77F058E5DC6F0BA2CA11947D6429EC2D0F65E572B61E8D6FAF7",
            "1F01314630DF480E4DC8C0D970A2B9413E91C0789C34E7C7304D1F3E5A2D081D"
        )]
        [InlineData(
            "AC1032",
            ".dwg",
            "B432EADFE832F77F058E5DC6F0BA2CA11947D6429EC2D0F65E572B61E8D6FAF7",
            "1F01314630DF480E4DC8C0D970A2B9413E91C0789C34E7C7304D1F3E5A2D081D"
        )]
        [InlineData(
            "AC1027",
            ".dwg",
            "B66EB698C4B36CBE11CFDFA0B4116556CFBA7777F78C237B7782E586AA32B8D8",
            "3859ABB2B827AB31EA0F3DABF56B201DCA23406EB4AD4ADFA59B7BFDA25DD343"
        )]
        [InlineData(
            "AC1024",
            ".dwg",
            "BB73171206A1777ECEFD87B892D15B223F686C4E932287F0729BC2BAB2018FAE",
            "A5E91484D65AB50E2245B50343EE47F3955A5DC09130C5CFAA7365444F1EEC24"
        )]
        [InlineData(
            "AC1021",
            ".dwg",
            "5902C0D80793CF517DDB423E4940AC3A51239B742E8641BB947BA16066622387",
            "836019E366DAFBEC4658BD68D5B99AD7EE0CF47FA58425F04C893FD139ABE8D8"
        )]
        [InlineData(
            "AC1018",
            ".dwg",
            "5DA098FFD42E7A462508D26D134C0D8FBAD63D79E1F9B6726E838D8DD24CBFC3",
            "2C20F31654CF7E94FBCDCD51A1040EB01ACD4C389AE4EBAA78F3CF15DB4FCEF5"
        )]
        [InlineData(
            "AC1015",
            ".dwg",
            "F33E457515E0068F1723341E4E1F63ABD8AE9C655D0954B894E5EEDE7A4E1F94",
            "A86E08FE2356A5C4300CEA09253D69B5C482163201F49AEF3506E66D4F087A6D"
        )]
        [InlineData(
            "AC1032",
            ".dwt",
            "B432EADFE832F77F058E5DC6F0BA2CA11947D6429EC2D0F65E572B61E8D6FAF7",
            "1F01314630DF480E4DC8C0D970A2B9413E91C0789C34E7C7304D1F3E5A2D081D"
        )]
        [InlineData(
            "AC1032",
            ".dws",
            "B432EADFE832F77F058E5DC6F0BA2CA11947D6429EC2D0F65E572B61E8D6FAF7",
            "1F01314630DF480E4DC8C0D970A2B9413E91C0789C34E7C7304D1F3E5A2D081D"
        )]
        public void CadDrawingFileSave_MatchesGoldenSha256FromMainF39c2102AndReportsProgress(
            string version,
            string extension,
            string expectedUneditedSha256,
            string expectedEditedSha256
        )
        {
            using (new AppVersionPin())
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
        }

        [Fact]
        public void CadDrawingFileSave_TemplateDescription_MatchesGoldenSha256FromMainF39c2102()
        {
            using (new AppVersionPin())
            {
                string folder = TestRun.Folder("dwg-stream-dwt-golden");
                string dwtPath = Path.Combine(folder, "metric.dwt");

                DxfDatabase database = MetricFrameDrawing();
                CadDrawingFile.Save(database, dwtPath, "AC1032", null, null, "Metric standard template", false);

                Assert.Equal(
                    "5CBD0C200126B48D1402842E474BB4E8CDA91B57A27F43120F1B3E6FF99A6547",
                    Sha256(File.ReadAllBytes(dwtPath))
                );
                Assert.Equal("Metric standard template", CadTemplate.DescriptionOf(dwtPath));
            }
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
