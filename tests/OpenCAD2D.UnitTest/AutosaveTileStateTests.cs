using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An autosave writes the tiles of model space into its copy and leaves them still to be written by the next save of the
    /// drawing: a configuration saved by -VPORTS is in the file saved after it.
    /// </summary>
    public class AutosaveTileStateTests
    {
        private static bool SavedHasPair(CadDocument document)
        {
            string folder = Path.Combine(Path.GetTempPath(), "opencad2d-tiles-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "saved.dxf");
                document.SaveAs(path);
                return CadDrawingFile.Open(path).ViewportTable.Any(r => r.Name == "Pair");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ASaveAfterTheCopyOfADrawingWithAWaitingCommandStillWritesTheTiles()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-VPORTS", "S", "Pair");
            Run(session, "LINE", P(0, 0), P(10, 0));

            DxfDatabase copy = document.StateBeforeGroup();

            Assert.Contains(copy.ViewportTable, r => r.Name == "Pair");
            Run(session, Enter);
            Assert.True(SavedHasPair(document));
        }

        [Fact]
        public void TheCopyOfAWaitingCommandHasTheTilesAnEarlierCopyWrote()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "-VPORTS", "S", "Pair");

            using (document.ReadiedForCopy()) { }

            Run(session, "LINE", P(0, 5), P(10, 5));

            Assert.Contains(document.StateBeforeGroup().ViewportTable, r => r.Name == "Pair");
        }
    }
}
