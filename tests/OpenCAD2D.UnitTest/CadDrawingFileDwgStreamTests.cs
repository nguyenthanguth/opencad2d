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
    /// <c>DxfWriter</c>'s default <c>*Active</c> VPORT group 72 from 100 to AutoCAD 2021's 1000), verifies progress
    /// reporting, error messages and <c>.bak</c> rules, and (when <c>OPENCAD2D_DWG_CEILING_TEST=1</c> is set) verifies
    /// saving past the .NET string limit.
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
            "226E029E88C39D7685D49CCD5F780BF12F8DDB88133B7CA8F16E54E34A2AA39F",
            "79E39CB4227821CFE60A57C317743DCD0CD34AC11BB6B3FC97BF5B06D8485E12"
        )]
        [InlineData(
            "AC1032",
            ".dwg",
            "226E029E88C39D7685D49CCD5F780BF12F8DDB88133B7CA8F16E54E34A2AA39F",
            "79E39CB4227821CFE60A57C317743DCD0CD34AC11BB6B3FC97BF5B06D8485E12"
        )]
        [InlineData(
            "AC1027",
            ".dwg",
            "4BE5F4E1A7960AA309C2F1514E17D9A45EEFD6CD66056999D7233E925224FFC8",
            "CBBA56CCC88556674185642BBCFD51D4D0E37A0E5ADCFFC1A48374FC39C9C02B"
        )]
        [InlineData(
            "AC1024",
            ".dwg",
            "D521B2BD41583640BC1309240845C4F0908A60776C89950E254B3BCCA72DAE7B",
            "F4758C5B6AEC7731907224EC526DA02C05CEE301E1806FC10FE547DD4C930081"
        )]
        [InlineData(
            "AC1021",
            ".dwg",
            "9C93497A2F4846497817BBC58021CC14C9E0AA8B476B515F1656BCD82D7C8106",
            "761B14C672EF738D4FDF05B1E533D0E04809C1A6AFFA3416C187E0CBDF88E178"
        )]
        [InlineData(
            "AC1018",
            ".dwg",
            "6506BF05EB72BC7AEBE0D17575A9161C8BA6FA611256DA6F5461F9746FD834C4",
            "B850273D7E2CBC88863F57B86E33342E4B730F752250A44934A7B108213D0C28"
        )]
        [InlineData(
            "AC1015",
            ".dwg",
            "D9DD7E83227926B27D721BDB38704B8D613BC711390CDE317612073558E5DD63",
            "6DD07AFB13B9D0D124DA1F3C5874F1F4CD7A5B0D1313D28A95727F339AF7B23F"
        )]
        [InlineData(
            "AC1032",
            ".dwt",
            "226E029E88C39D7685D49CCD5F780BF12F8DDB88133B7CA8F16E54E34A2AA39F",
            "79E39CB4227821CFE60A57C317743DCD0CD34AC11BB6B3FC97BF5B06D8485E12"
        )]
        [InlineData(
            "AC1032",
            ".dws",
            "226E029E88C39D7685D49CCD5F780BF12F8DDB88133B7CA8F16E54E34A2AA39F",
            "79E39CB4227821CFE60A57C317743DCD0CD34AC11BB6B3FC97BF5B06D8485E12"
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
                "39B10D45C4B9F8BF78A10FC59DCEFDDE8E0BD43F492FEF30589CFCE984F9BF70",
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
