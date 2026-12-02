using System;
using System.Collections.Generic;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A save tells the shell its folder changed (B1): Explorer showed two plan.bak rows and no plan.dwg after a second save,
    /// though the folder held one of each, until it was refreshed. The tests see the notices through the seam of
    /// <see cref="ShellNotice"/> and never touch the shell.
    /// </summary>
    public class ShellNoticeSaveTests
    {
        private static string NewFolder() => TestRun.Folder("shellnotice", Guid.NewGuid().ToString("N"));

        private static CadDocument OneLine()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)));
            return CadDocument.From(database, "plan.dxf");
        }

        /// <summary>Runs an action with the notices of this thread collected; the folders told, in order.</summary>
        private static List<string> Told(Action action)
        {
            var told = new List<string>();
            ShellNotice.Observer = told.Add;

            try
            {
                action();
            }
            finally
            {
                ShellNotice.Observer = null;
            }

            return told;
        }

        private static CadCommandSession WithIsavebak(CadDocument document, bool on)
        {
            CadCommandSession session = Session(document);
            bool keep = on;
            session.Registry.AddVariable(
                CadSystemVariable.Integer("ISAVEBAK", 0, 1, () => keep ? 1 : 0, v => keep = v != 0)
            );
            return session;
        }

        private static void AssertTold(string folder, List<string> told) =>
            Assert.Equal(new[] { Path.GetFullPath(folder) }, told.ConvertAll(Path.GetFullPath));

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void QsaveWithIsavebak1_OverAnExistingFile_TellsTheFolderOnce(string extension)
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan" + extension);
            CadDocument document = OneLine();
            document.SaveAs(path);
            CadCommandSession session = WithIsavebak(document, true);

            List<string> told = Told(() => Run(session, "CIRCLE", P(500, 500), "30", "QSAVE"));

            Assert.True(File.Exists(Path.Combine(folder, "plan.bak")));
            AssertTold(folder, told);
        }

        [Fact]
        public void QsaveWithIsavebak0_TellsTheFolderOnce()
        {
            string folder = NewFolder();
            CadDocument document = OneLine();
            document.SaveAs(Path.Combine(folder, "plan.dxf"));
            CadCommandSession session = WithIsavebak(document, false);

            List<string> told = Told(() => Run(session, "CIRCLE", P(500, 500), "30", "QSAVE"));

            Assert.False(File.Exists(Path.Combine(folder, "plan.bak")));
            AssertTold(folder, told);
        }

        [Fact]
        public void SaveAsToANewFile_TellsItsFolderOnce()
        {
            string folder = NewFolder();
            CadDocument document = OneLine();
            CadCommandSession session = Session(document);
            Run(session, "FILEDIA", "0");

            List<string> told = Told(() => Run(session, "SAVEAS", Enter, Enter, Path.Combine(folder, "new.dwg")));

            Assert.True(File.Exists(Path.Combine(folder, "new.dwg")));
            AssertTold(folder, told);
        }

        [Fact]
        public void AFileAnotherProgramHolds_SavedByCopyingOver_TellsTheFolderOnce()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            File.WriteAllText(path, "old");

            List<string> told;

            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                told = Told(() =>
                    CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "new"), true)
                );
            }

            Assert.Equal("new", File.ReadAllText(path));
            AssertTold(folder, told);
        }

        [Fact]
        public void ASaveThatFails_TellsNothing()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            File.WriteAllText(path, "old");

            List<string> told = Told(() =>
                Assert.Throws<IOException>(() =>
                    CadDrawingFile.WriteAtomically(
                        path,
                        temporary =>
                        {
                            File.WriteAllText(temporary, "half");
                            throw new IOException("The disk is full.");
                        },
                        true
                    )
                )
            );

            Assert.Empty(told);
            Assert.Equal("old", File.ReadAllText(path));
        }

        [Fact]
        public void TheShellCall_IsMadeWithNoObserver_AndNeverFailsASave()
        {
            string folder = NewFolder();
            string path = Path.Combine(folder, "plan.dxf");
            File.WriteAllText(path, "old");

            CadDrawingFile.WriteAtomically(path, temporary => File.WriteAllText(temporary, "new"), true);

            Assert.Equal("new", File.ReadAllText(path));
            Assert.Equal("old", File.ReadAllText(Path.Combine(folder, "plan.bak")));
        }
    }
}
