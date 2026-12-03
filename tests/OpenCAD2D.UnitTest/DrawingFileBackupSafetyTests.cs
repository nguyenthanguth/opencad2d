using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Saving over a target that cannot be written (read-only or held open with <see cref="FileShare.Read"/>) fails with a
    /// sentence explaining why and leaves both the target and any older <c>.bak</c> file unchanged.
    /// </summary>
    public class DrawingFileBackupSafetyTests
    {
        private static string NewFolder() => TestRun.Folder("baksafety", Guid.NewGuid().ToString("N"));

        private static CadDocument MakeDrawing(string text)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    TextString = text,
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10,
                    Layer = "0",
                }
            );
            return CadDocument.From(database);
        }

        [Fact]
        public void Saving_over_a_read_only_target_fails_with_a_sentence_and_leaves_target_and_older_bak_unchanged()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            MakeDrawing("CURRENT_VERSION").SaveAs(path);
            byte[] originalTarget = File.ReadAllBytes(path);
            File.WriteAllText(bak, "PRECIOUS_OLDER_BACKUP");
            File.SetAttributes(path, FileAttributes.ReadOnly);

            try
            {
                CadDocument updated = MakeDrawing("NEW_VERSION");

                UnauthorizedAccessException failure = Assert.Throws<UnauthorizedAccessException>(() =>
                    updated.SaveAs(path, null, keepBackup: true)
                );

                Assert.False(string.IsNullOrWhiteSpace(failure.Message));
                Assert.Equal(originalTarget, File.ReadAllBytes(path));
                Assert.Equal("PRECIOUS_OLDER_BACKUP", File.ReadAllText(bak));
                Assert.Equal(0, (int)(File.GetAttributes(bak) & FileAttributes.ReadOnly));
                Assert.Equal(
                    new[] { "plan.bak", "plan.dxf" },
                    Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
                );
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
                if (File.Exists(bak))
                {
                    File.SetAttributes(bak, FileAttributes.Normal);
                }
            }
        }

        [Fact]
        public void Saving_over_a_target_held_with_FileShare_Read_fails_with_a_sentence_and_leaves_target_and_older_bak_unchanged()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            MakeDrawing("CURRENT_VERSION").SaveAs(path);
            byte[] originalTarget = File.ReadAllBytes(path);
            File.WriteAllText(bak, "PRECIOUS_OLDER_BACKUP");
            CadDocument updated = MakeDrawing("NEW_VERSION");

            IOException failure;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                failure = Assert.Throws<IOException>(() => updated.SaveAs(path, null, keepBackup: true));
            }

            Assert.False(string.IsNullOrWhiteSpace(failure.Message));
            Assert.Equal(originalTarget, File.ReadAllBytes(path));
            Assert.Equal("PRECIOUS_OLDER_BACKUP", File.ReadAllText(bak));
            Assert.Equal(
                new[] { "plan.bak", "plan.dxf" },
                Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void Saving_over_a_read_only_target_with_no_existing_bak_leaves_no_bak_or_temporary_file()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            File.WriteAllText(path, "CURRENT_VERSION");
            File.SetAttributes(path, FileAttributes.ReadOnly);

            try
            {
                UnauthorizedAccessException failure = Assert.Throws<UnauthorizedAccessException>(() =>
                    CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "NEW_VERSION"), true)
                );

                Assert.False(string.IsNullOrWhiteSpace(failure.Message));
                Assert.Equal("CURRENT_VERSION", File.ReadAllText(path));
                Assert.Equal(new[] { "plan.dxf" }, Directory.GetFiles(folder).Select(Path.GetFileName));
            }
            finally
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }
    }
}
