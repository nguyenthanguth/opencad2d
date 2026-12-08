using System;
using System.IO;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit35 LOW Core findings (#26, #27, #30).
    /// </summary>
    public sealed class Audit35LowCoreIoTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "oc2d-a35low-" + Guid.NewGuid().ToString("N"));

        public Audit35LowCoreIoTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, true);
            }
            catch { }
        }

        // Row #26
        [Fact]
        public void Row26_CadSettingsFile_IsWhole_rejects_all_nul_whitespace_and_truncated_primitives()
        {
            Assert.False(CadSettingsFile.IsWhole(new byte[64]));
            Assert.False(CadSettingsFile.IsWhole(Encoding.UTF8.GetBytes("   \r\n\t  ")));
            Assert.False(CadSettingsFile.IsWhole(Encoding.UTF8.GetBytes("tru")));
            Assert.True(CadSettingsFile.IsWhole(Encoding.UTF8.GetBytes("{}")));
            Assert.True(CadSettingsFile.IsWhole(Encoding.UTF8.GetBytes("[1, 2]")));
        }

        [System.Runtime.InteropServices.DllImport(
            "kernel32.dll",
            CharSet = System.Runtime.InteropServices.CharSet.Unicode,
            SetLastError = true
        )]
        private static extern bool CreateHardLink(
            string lpFileName,
            string lpExistingFileName,
            IntPtr lpSecurityAttributes
        );

        // Row #27
        [Fact]
        public void Row27_SaveAs_to_hardlink_of_own_file_does_not_prompt_to_replace()
        {
            string folder = Path.Combine(_root, "row27-hardlink");
            Directory.CreateDirectory(folder);
            string dxfPath = Path.Combine(folder, "plan.dxf");
            string aliasPath = Path.Combine(folder, "alias.dxf");

            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDrawingFile.Save(db, dxfPath);
            Assert.True(CreateHardLink(aliasPath, dxfPath, IntPtr.Zero));

            CadDocument doc = CadDocument.Open(dxfPath);

            try
            {
                CadCommandSession session = Session(doc);
                Run(session, "FILEDIA", "0");
                Run(session, "LINE", P(0, 0), P(5, 5), Enter);
                Assert.True(doc.IsModified);

                // Saving over a hardlink to the drawing's own file must recognize the same file and not prompt to replace.
                Run(session, "SAVEAS", "DXF", "16", aliasPath);

                Assert.False(session.IsRunning);
                Assert.DoesNotContain(session.History, line =>
                    line.IndexOf("already exists", StringComparison.OrdinalIgnoreCase) >= 0
                );
                Assert.False(doc.IsModified);
            }
            finally
            {
                doc.Xrefs.Dispose();
            }
        }

        [Fact]
        public void Row27_CadRecovery_Open_recovers_dxf_preserving_filename_and_audits_dwg()
        {
            string folder = Path.Combine(_root, "row27");
            Directory.CreateDirectory(folder);
            string dxfPath = Path.Combine(folder, "plan.dxf");
            string dwgPath = Path.Combine(folder, "plan.dwg");

            DxfDatabase db = CadTemplate.CreateMetric();
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            CadDrawingFile.Save(db, dxfPath);
            CadDrawingFile.Save(db, dwgPath);

            CadDocument recDxf = CadRecovery.Open(dxfPath, out DxfRepairReport dxfReport);
            Assert.NotNull(recDxf);
            Assert.NotNull(dxfReport);
            Assert.EndsWith("plan.dxf", recDxf.Database.Filename, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(CadRecovery.Lines(dxfReport), line =>
                line.IndexOf("a stream", StringComparison.OrdinalIgnoreCase) >= 0
            );

            CadDocument recDwg = CadRecovery.Open(dwgPath, out DxfRepairReport dwgReport);
            Assert.NotNull(recDwg);
            Assert.NotNull(dwgReport);
        }

        // Row #30
        [Fact]
        public void Row30_TableExport_rejects_stray_colon_and_wildcard_names_with_Invalid_file_name()
        {
            string folder = Path.Combine(_root, "row30");
            Directory.CreateDirectory(folder);
            DxfDatabase db = CadTemplate.CreateMetric();
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 2, 10.0, 20.0);
            table.SetTextString(0, 0, "A1");
            db.ModelSpace.AppendEntity(table);
            CadDocument doc = CadDocument.From(db);
            CadCommandSession session = Session(doc);
            Run(session, "FILEDIA", "0");

            string validCsv = Path.Combine(folder, "ok.csv");
            Run(session, "TABLEEXPORT", new[] { table.Handle }, Path.Combine(folder, "bad*name.csv"), validCsv);

            Assert.Contains("Invalid file name.", session.History);
            Assert.True(File.Exists(validCsv));
        }
    }
}
