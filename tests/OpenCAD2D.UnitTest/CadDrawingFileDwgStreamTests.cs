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
        // (17 mm top and bottom on the turned sheets), which changes the paper limits and margins written.
        [Theory]
        [InlineData(
            null,
            ".dwg",
            "D5F2F2591F2873CBFC05089A3CC9FB62FACF8075107521BFA3DB7EB20A3BB02A",
            "91B376D23D4EE7EEB577EE795B83E445AAA4BF4CD42DAB4F9A5D21DE1A7B53AA"
        )]
        [InlineData(
            "AC1032",
            ".dwg",
            "D5F2F2591F2873CBFC05089A3CC9FB62FACF8075107521BFA3DB7EB20A3BB02A",
            "91B376D23D4EE7EEB577EE795B83E445AAA4BF4CD42DAB4F9A5D21DE1A7B53AA"
        )]
        [InlineData(
            "AC1027",
            ".dwg",
            "617A1816BFAFFCA7455D701EC0E0594B30B1C6BC89F9C2501C40640262219103",
            "48D4B513B556CA93AB436CE4B3AF2EB5DD8CA19DE1124955F377B998FFF5B089"
        )]
        [InlineData(
            "AC1024",
            ".dwg",
            "5746D4EEA414ACF336DCCA4AD9EA7122C792006AA2615D90EBD750CA28A37316",
            "96BAB7A136A41B54B5F643AA6A8737602A363E404DBC916CCA616A9875DD6130"
        )]
        [InlineData(
            "AC1021",
            ".dwg",
            "562EAEA58FDD71D79CAFC1EB3112A434B5C5908815FE0692A3FD7AA7B595FD9F",
            "0D6F8D380FF3D7DF95264DFAA6ACC3D8C8DE6CAE7D25F607CC1938E6F48F8661"
        )]
        [InlineData(
            "AC1018",
            ".dwg",
            "23EF783F5D075C0588263C9990A95E226E9E088CBECA59C66C0C9BC306566427",
            "0112C893DC9709E5CA606E75B3E2B43B47AC411B0E2092AAA358C713A35A43F6"
        )]
        [InlineData(
            "AC1015",
            ".dwg",
            "D7A510DEF4D97F18A6B90D4B72C6681BC840896B0F13D4A0A3FD879B2E691336",
            "D4DF014F0C19973491C1CBB1719317DCEBACCD0E529AC405491FE53ED706CDCD"
        )]
        [InlineData(
            "AC1032",
            ".dwt",
            "D5F2F2591F2873CBFC05089A3CC9FB62FACF8075107521BFA3DB7EB20A3BB02A",
            "91B376D23D4EE7EEB577EE795B83E445AAA4BF4CD42DAB4F9A5D21DE1A7B53AA"
        )]
        [InlineData(
            "AC1032",
            ".dws",
            "D5F2F2591F2873CBFC05089A3CC9FB62FACF8075107521BFA3DB7EB20A3BB02A",
            "91B376D23D4EE7EEB577EE795B83E445AAA4BF4CD42DAB4F9A5D21DE1A7B53AA"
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
                    "B0B14A9E80CF7F6D4CF7AF97046B09BF56F91A26F1EFB940525AFF44B45187F6",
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
