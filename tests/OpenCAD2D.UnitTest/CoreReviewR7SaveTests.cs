using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The atomic write every drawing save goes through (R7): the new file is whole before it takes the old one's place.</summary>
    public class CoreReviewR7SaveTests
    {
        private static string NewFolder() => TestRun.Folder("r7save", Guid.NewGuid().ToString("N"));

        [Fact]
        public void AWriteThatFailsPartWay_LeavesTheOldFile_AndNoTemporaryFile()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            File.WriteAllText(path, "old");

            var failure = Assert.Throws<IOException>(() =>
                CadDrawingFile.WriteAtomically(
                    path,
                    temporary =>
                    {
                        File.WriteAllText(temporary, "half of the new");
                        throw new IOException("The disk is full.");
                    },
                    true
                )
            );

            Assert.Equal("The disk is full.", failure.Message);
            Assert.Equal("old", File.ReadAllText(path));
            Assert.Equal(new[] { "plan.dxf" }, Directory.GetFiles(folder).Select(Path.GetFileName));
        }

        [Fact]
        public void AWriteThatSucceeds_TakesThePlaceOfTheOldFile_KeepingItAsTheBakWhereAsked()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            File.WriteAllText(path, "old");

            CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "new"), true);

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal("old", File.ReadAllText(Path.Combine(folder, "plan.bak")));

            CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "newer"), false);

            Assert.Equal("newer", File.ReadAllText(path));
            Assert.Equal("old", File.ReadAllText(Path.Combine(folder, "plan.bak")));
            Assert.Equal(
                new[] { "plan.bak", "plan.dxf" },
                Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void AWriteWhereNoFileIsThere_MakesIt_WithNoBak()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dwg");

            CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "new"), true);

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal(new[] { "plan.dwg" }, Directory.GetFiles(folder).Select(Path.GetFileName));
        }

        [Fact]
        public void ANameThatEndsInBak_IsWrittenOverWithoutABackupOfItself()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "old");

            CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "new"), true);

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal(new[] { "plan.bak" }, Directory.GetFiles(folder).Select(Path.GetFileName));
        }

        [Fact]
        public void AReadOnlyBak_IsClearedAndReplaced_TheSaveStillGoesThrough()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "old");
            File.WriteAllText(bak, "older");
            File.SetAttributes(bak, FileAttributes.ReadOnly);

            CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "new"), true);

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal("old", File.ReadAllText(bak));
            Assert.Equal(
                new[] { "plan.bak", "plan.dxf" },
                Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void ABakAnotherProgramHolds_IsLeftAsItIs_AndTheSaveIsMadeWithoutABackup()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "old");
            File.WriteAllText(bak, "older");

            using (new FileStream(bak, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "new"), true);
            }

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal("older", File.ReadAllText(bak));
            Assert.Equal(
                new[] { "plan.bak", "plan.dxf" },
                Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void AFileAnotherProgramHolds_IsStillWritten_ByCopyingTheFinishedFileOver_TheOldOneKeptAsTheBak()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            string bak = Path.Combine(folder, "plan.bak");
            File.WriteAllText(path, "old");
            File.WriteAllText(bak, "older");

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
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
        public void ADrawingThatIsASymbolicLink_IsSavedWhereItLeads_AndTheLinkStays()
        {
            string folder = NewFolder();
            string real = Path.Combine(folder, "real");
            Directory.CreateDirectory(real);
            string target = Path.Combine(real, "plan.dxf");
            File.WriteAllText(target, "old");
            string link = Path.Combine(folder, "plan.dxf");

            if (!SettingsFileSafetyTests.MakeFileLink(link, target))
            {
                // No Developer Mode or privilege to make a link on this machine: nothing to check here.
                return;
            }

            CadDrawingFile.WriteAtomically(link, temporary => File.WriteAllText(temporary, "new"), true);

            Assert.Equal("new", File.ReadAllText(target));
            Assert.NotEqual(0, (int)(File.GetAttributes(link) & FileAttributes.ReparsePoint));
            Assert.Equal("old", File.ReadAllText(Path.Combine(real, "plan.bak")));
            Assert.Equal(
                new[] { "plan.bak", "plan.dxf" },
                Directory.GetFiles(real).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void ASavedDatabase_KeepsItsFilename_NotTheTemporaryFiles()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            var database = new GeometryHelper.Dxf.DxfDatabase("AC1027");
            string was = database.Filename;

            CadDrawingFile.Save(database, path);

            Assert.DoesNotContain(".tmp", database.Filename ?? string.Empty);
            Assert.Equal(was, database.Filename);
        }
    }
}
