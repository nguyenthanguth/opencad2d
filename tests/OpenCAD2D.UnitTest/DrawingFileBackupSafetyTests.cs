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

        [Fact]
        public void Saving_over_a_target_held_with_FileShare_Read_and_Delete_succeeds_and_keeps_the_old_file_as_bak()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "old");
            File.WriteAllText(bak, "older");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "new"), true);
            }

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal("old", File.ReadAllText(bak));
            Assert.Equal(
                new[] { "plan.bak", "plan.dxf" },
                Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void A_copy_over_that_fails_part_way_keeps_the_staged_old_file_and_restores_the_older_bak()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "CURRENT_VERSION");
            File.WriteAllText(bak, "PRECIOUS_OLDER_BACKUP");

            IOException failure;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                failure = Assert.Throws<IOException>(() =>
                    CadDrawingFile.WriteAtomicallyWithReplace(
                        path,
                        temporary => File.WriteAllText(temporary, "NEW_VERSION"),
                        true,
                        (temporary, target) =>
                        {
                            using (
                                var stream = new FileStream(
                                    target,
                                    FileMode.Open,
                                    FileAccess.Write,
                                    FileShare.ReadWrite
                                )
                            )
                            {
                                stream.SetLength(0);
                                byte[] half = System.Text.Encoding.ASCII.GetBytes("HALF");
                                stream.Write(half, 0, half.Length);
                            }

                            throw new IOException("The disk is full.");
                        }
                    )
                );
            }

            const string marker = "The previous file is kept as ";
            Assert.Contains("The disk is full.", failure.Message);
            Assert.Contains(marker, failure.Message);
            int start = failure.Message.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            string kept = failure.Message.Substring(start).TrimEnd('.');
            Assert.True(File.Exists(kept), "The staged copy of the previous file should be kept on disk: " + kept);
            Assert.Equal("CURRENT_VERSION", File.ReadAllText(kept));
            Assert.Equal("PRECIOUS_OLDER_BACKUP", File.ReadAllText(bak));
        }

        [Fact]
        public void Saving_over_a_target_held_with_FileShare_Read_preserves_a_read_only_older_bak_and_its_attribute()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "CURRENT_VERSION");
            File.WriteAllText(bak, "PRECIOUS_OLDER_BACKUP");
            File.SetAttributes(bak, FileAttributes.ReadOnly);

            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    Assert.Throws<IOException>(() =>
                        CadDrawingFile.WriteAtomically(
                            path,
                            temporary => File.WriteAllText(temporary, "NEW_VERSION"),
                            true
                        )
                    );
                }

                Assert.Equal("CURRENT_VERSION", File.ReadAllText(path));
                Assert.Equal("PRECIOUS_OLDER_BACKUP", File.ReadAllText(bak));
                Assert.NotEqual(0, (int)(File.GetAttributes(bak) & FileAttributes.ReadOnly));
                Assert.Equal(
                    new[] { "plan.bak", "plan.dxf" },
                    Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
                );
            }
            finally
            {
                if (File.Exists(bak))
                {
                    File.SetAttributes(bak, FileAttributes.Normal);
                }
            }
        }

        [Fact]
        public void When_copy_over_succeeds_but_committing_the_new_bak_fails_the_older_bak_is_restored()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "CURRENT_VERSION");
            File.WriteAllText(bak, "PRECIOUS_OLDER_BACKUP");
            FileStream stagedLock = null;

            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    CadDrawingFile.WriteAtomicallyWithReplace(
                        path,
                        temporary => File.WriteAllText(temporary, "NEW_VERSION"),
                        true,
                        (temporary, target) =>
                        {
                            CadSettingsFile.Replace(temporary, target);

                            // Lock the staged copy of the previous file so CommitBackup fails after the copy-over succeeded.
                            string staged = Directory
                                .GetFiles(folder, "plan.bak.*.tmp")
                                .Single(f => File.ReadAllText(f) == "CURRENT_VERSION");
                            stagedLock = new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.None);
                        }
                    );
                }
            }
            finally
            {
                stagedLock?.Dispose();
            }

            Assert.Equal("NEW_VERSION", File.ReadAllText(path));
            Assert.True(File.Exists(bak), "The older .bak should be restored when committing the new backup fails.");
            Assert.Equal("PRECIOUS_OLDER_BACKUP", File.ReadAllText(bak));
        }
    }
}
