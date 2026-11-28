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
    }
}
