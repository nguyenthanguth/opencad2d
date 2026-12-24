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
    /// with AutoCAD 2021's <c>acadiso.dwt</c>, and after a DWG of R2018 began naming maintenance release 174, as AutoCAD
    /// 2021's does, in bytes 0x3C and 0x40, the only two that changed), verifies progress reporting, error messages and <c>.bak</c> rules, and (when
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

        // The hashes were pinned again when the metric template took the empty dictionaries ACAD_PLOTSETTINGS and ACAD_COLOR:
        // the drawing saved holds two objects more and the handles made after them are two higher.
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
        // template holds the multileader and table styles Standard, as AutoCAD's acadiso.dwt does. Re-pinned again for ms1: a new template drawing also holds the multileader style Annotative, as acadiso.dwt does.
        // Re-pinned again for ms2, all of them and the template's: a new template drawing also holds the dimension style Annotative,
        // the Arial font of its text styles and the description Standard of its multileader and table styles, as acadiso.dwt does.
        [Theory]
        [InlineData(
            null,
            ".dwg",
            "E0585278AD642288552CDFAE17DD4904DC8706D7E3C2F0377709984E432F81D8",
            "DCCC7B55C124A7D12344CEBFCF6FC999F66FC2646EC9DE789F970F04D97CCEAC"
        )]
        [InlineData(
            "AC1032",
            ".dwg",
            "E0585278AD642288552CDFAE17DD4904DC8706D7E3C2F0377709984E432F81D8",
            "DCCC7B55C124A7D12344CEBFCF6FC999F66FC2646EC9DE789F970F04D97CCEAC"
        )]
        [InlineData(
            "AC1027",
            ".dwg",
            "DCA21B1F9FD06E9605EBD7C0D3628523559B155EA57349938B01A476F4E94629",
            "E307414D1E930129059D1348A6AC8F95064C7968A744A684E539D2F9648E24C7"
        )]
        [InlineData(
            "AC1024",
            ".dwg",
            "9C9B02C5AC2FD03439FBCE3010E51C2DE421300CAA19E49DD8D34AAF8A5F7C4B",
            "989DEAC169F4ABA572ADD3AAFE70A9C6B9A76A9328857825C5B86AC8A308E87D"
        )]
        [InlineData(
            "AC1021",
            ".dwg",
            "86454F4A6976512D75524AD00C840B5A558504F76D48B9133C2C900B2091EDF6",
            "F79E49F7637B7B1597C2C7705E9E4E4C0C9FB41F41477599FC399B156BB1E419"
        )]
        [InlineData(
            "AC1018",
            ".dwg",
            "0A7CEA12E8A72E4E49FBE3B8EABD2494604DF1786FB181E27EB9EE3570D52A13",
            "7C76F32890533571AAF6ADB31BE6128F15A49DB5BF05EA820D9139962BFE7F10"
        )]
        [InlineData(
            "AC1015",
            ".dwg",
            "8ABE607E1367B556AB3FF2B620587264DDDA021EEF54D63365D68506B3A9B6A7",
            "09E681BF2E1FED06B9D3AB7E5FCDAB88904DAF5175B84B6CFA90BD9888F99F49"
        )]
        [InlineData(
            "AC1032",
            ".dwt",
            "E0585278AD642288552CDFAE17DD4904DC8706D7E3C2F0377709984E432F81D8",
            "DCCC7B55C124A7D12344CEBFCF6FC999F66FC2646EC9DE789F970F04D97CCEAC"
        )]
        [InlineData(
            "AC1032",
            ".dws",
            "E0585278AD642288552CDFAE17DD4904DC8706D7E3C2F0377709984E432F81D8",
            "DCCC7B55C124A7D12344CEBFCF6FC999F66FC2646EC9DE789F970F04D97CCEAC"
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
                    "760107BEA842E6415B1D7004D4FACF4F32D5DF6D4CFD2C30528DF83B9542F402",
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
