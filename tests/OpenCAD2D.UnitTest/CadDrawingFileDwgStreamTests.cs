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
            "12B17E68D6276CAD6CB88FF4ACACA490DF46045A1EAB2FC5707B94E88C0AF2A7",
            "5C31C718FA96783F209B2429F4624B76DA1326453A1FDE09C66FA2C7375051C4"
        )]
        [InlineData(
            "AC1032",
            ".dwg",
            "12B17E68D6276CAD6CB88FF4ACACA490DF46045A1EAB2FC5707B94E88C0AF2A7",
            "5C31C718FA96783F209B2429F4624B76DA1326453A1FDE09C66FA2C7375051C4"
        )]
        [InlineData(
            "AC1027",
            ".dwg",
            "0491BFC8891D4A18C63EE7976D0B7A792812914ECA34D063E125B5F3DA4EA568",
            "57ECE4AD0E2916D2E7373DE91A131824F0DD34B933ECFC61A3188A60D6599A5B"
        )]
        [InlineData(
            "AC1024",
            ".dwg",
            "75DB664E64AB2D611A343B81CAC162878593A6955A6CFA5B8436E5AA14C91638",
            "0BB3825B45DC260ACF557A3F78843AF5BD19FD96FA7443821705CCBEF203D204"
        )]
        [InlineData(
            "AC1021",
            ".dwg",
            "23CDB19C7E61C8BBB242F4E5E8C7399784F25A32E79602CEF5C44DD98FFFC9DB",
            "C0AE9653C50B8428D46A7E304E309E48C3350D5284FF32232CF3E9594C681E3A"
        )]
        [InlineData(
            "AC1018",
            ".dwg",
            "842F30809DAEB8EDEF875E4396CD6687F04C05BD0BB1B2283AA53DFD576C8F81",
            "1F739013B2DF0DBF5F2024593DA5B5F41FED592D20DADC2F331EF43D177735A0"
        )]
        [InlineData(
            "AC1015",
            ".dwg",
            "392B80C6DA3EC13BD7B1246B6C893A32D0C4D8B91DB069A6F27FFB2C64A0B8F7",
            "EFDD9454B5DFECF95B3A0D96EE5F90EF7BE8D65C1B35B4EB1CB28B6A8E7DAA13"
        )]
        [InlineData(
            "AC1032",
            ".dwt",
            "12B17E68D6276CAD6CB88FF4ACACA490DF46045A1EAB2FC5707B94E88C0AF2A7",
            "5C31C718FA96783F209B2429F4624B76DA1326453A1FDE09C66FA2C7375051C4"
        )]
        [InlineData(
            "AC1032",
            ".dws",
            "12B17E68D6276CAD6CB88FF4ACACA490DF46045A1EAB2FC5707B94E88C0AF2A7",
            "5C31C718FA96783F209B2429F4624B76DA1326453A1FDE09C66FA2C7375051C4"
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
                "5A7559362DA51D80E05E0ABAC7FDC6D8FC640F27DCF1C6F4EEE00E7ABC29653B",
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
