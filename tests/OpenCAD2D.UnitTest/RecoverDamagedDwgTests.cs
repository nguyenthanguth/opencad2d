using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.TestSupport;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A DWG that cannot be opened as it is is recovered, and is never written over.</summary>
    public sealed class RecoverDamagedDwgTests : IDisposable
    {
        private readonly string _folder = Directory
            .CreateDirectory(Path.Combine(Path.GetTempPath(), "recover-" + Guid.NewGuid().ToString("N")))
            .FullName;

        public void Dispose() => Directory.Delete(_folder, true);

        private string Damaged()
        {
            string path = Path.Combine(_folder, "plan.dwg");
            LostDwgMap.Write(path);
            return path;
        }

        [Fact]
        public void ADamagedDwg_IsNotOpenedAsItIs_AndRecoveringReadsItsLinesAndLeavesTheFile()
        {
            string path = Damaged();
            byte[] before = File.ReadAllBytes(path);
            DateTime written = File.GetLastWriteTimeUtc(path);
            Assert.Throws<FormatException>(() => CadDocument.Open(path));

            CadDocument document = CadRecovery.Open(path, out DxfRepairReport report);

            Assert.Equal(LostDwgMap.Lines, document.Database.ModelSpace.OfType<DxfLine>().Count());
            Assert.True(report.Count > 0);
            Assert.False(document.HasFile);
            Assert.Equal("plan.dwg (recovered)", document.Title);
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Equal(written, File.GetLastWriteTimeUtc(path));
        }

        [Theory]
        [InlineData("out.dwg", "AC1024")]
        [InlineData("out.dwg", "AC1032")]
        [InlineData("out.dxf", "AC1024")]
        [InlineData("out.dxf", "AC1032")]
        public void TheRecoveredDrawing_SavedUnderAName_PassesAudit(string name, string version)
        {
            CadDocument document = CadRecovery.Open(Damaged(), out _);
            string saved = Path.Combine(_folder, name);

            document.SaveAs(saved, version, null);

            CadDocument again = CadDocument.Open(saved);
            Assert.Equal(0, again.Database.Audit(false).Count);
            Assert.Equal(LostDwgMap.Lines, again.Database.ModelSpace.OfType<DxfLine>().Count());
        }
    }
}
