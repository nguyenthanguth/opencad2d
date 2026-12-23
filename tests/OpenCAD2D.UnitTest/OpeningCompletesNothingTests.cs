using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A save puts in what AutoCAD 2021 refuses a file without; opening a drawing, and copying one to read it back, puts in
    /// nothing.
    /// </summary>
    public sealed class OpeningCompletesNothingTests
    {
        // A HEADER and one LINE: AutoCAD 2021 crashes on it.
        private static readonly string Lacking = (
            "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|0|LINE|8|0|10|0|20|0|11|100|21|0|"
            + "0|ENDSEC|0|EOF|"
        ).Replace('|', '\n');

        // A drawing that writes no handles is read anew with them, from its own text and not from a save of it: a drawing a
        // program hands over keeps what it holds, and has no more sections than it came with.
        [Fact]
        public void ADrawingWithoutHandles_IsGivenThemWithNothingElsePutIn()
        {
            DxfDatabase handed = DxfDatabase.Parse(
                (
                    "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|0|LINE|8|0|10|0|20|0|11|100|21|0|"
                    + "0|ENDSEC|0|EOF|"
                ).Replace('|', '\n')
            );

            CadDocument document = CadDocument.From(handed, "bare");

            Assert.NotNull(document.Database.ModelSpace.Single().Handle);
            Assert.DoesNotContain("OBJECTS", document.Database.ToText());
        }

        // The drawing in the memory keeps lacking what its file holds: it is not modified for that, and saving again writes
        // the same file but for the times of the save.
        [Fact]
        public void AfterASaveThatPutSomethingIn_TheDrawingIsNotModified_AndASecondSaveWritesTheSameFile()
        {
            string folder = Path.Combine(Path.GetTempPath(), "OpenCAD2D-resave-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "lacking.dxf");
                CadDocument document = CadDocument.From(DxfDatabase.Parse(Lacking), "lacking");
                document.SaveAs(path, null, null);
                string first = WithoutTimes(File.ReadAllText(path));

                Assert.False(document.IsModified);
                Assert.False(document.Undo());

                document.Save();

                Assert.False(document.IsModified);
                Assert.Equal(first, WithoutTimes(File.ReadAllText(path)));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // Lacking with handles, so that it is opened as it stands.
        private static DxfDatabase LackingWithHandles() =>
            DxfDatabase.Parse(Lacking.Replace("0\nLINE\n", "0\nLINE\n5\nB8\n"));

        // A savepoint inside a group is the drawing as it stands, not as a save would write it.
        [Fact]
        public void ASavepointReadBack_PutsNothingIn()
        {
            CadDocument document = CadDocument.From(LackingWithHandles(), "lacking");
            CadCommandSession session = Session(document);
            document.BeginGroup("G");
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            CadGroupMark mark = document.MarkGroup();
            Run(session, "LINE", P(20, 20), P(30, 30), Enter);

            document.BackTo(mark);

            Assert.Equal(2, document.Database.ModelSpace.Count());
            Assert.DoesNotContain("OBJECTS", document.Database.ToText());
            document.EndGroup();
        }

        // The drawing an undo leaves is known to save to the bytes of its step, and is not read again for it.
        [Fact]
        public async Task TheDrawingLeftByAnUndo_IsReusedWhereItLacksWhatASaveWouldPutIn()
        {
            CadDocument document = CadDocument.From(LackingWithHandles(), "lacking");
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            Run(session, "LINE", P(20, 20), P(30, 30), Enter);
            Run(session, "U");
            await document.ReadingAhead;
            DxfDatabase first = document.Database;

            Run(session, "REDO");
            await document.ReadingAhead;
            Run(session, "U");

            Assert.Same(first, document.Database);
        }

        // The header's times of a save: TDCREATE to TDUSRTIMER, and the two GUIDs a save gives the file.
        private static string WithoutTimes(string text) =>
            Regex.Replace(text, @"(\$TD[A-Z]+|\$VERSIONGUID)\r?\n[^\n]*\n[^\n]*\n", "$1\n");

        // SAVE, QSAVE and SAVEAS print these sentences: a drawing that lacked nothing gets none.
        [Theory]
        [InlineData(null)]
        [InlineData("AC1032")]
        public void ASaveThatPutsInWhatAutoCadNeeds_SaysSo(string version)
        {
            string folder = Path.Combine(Path.GetTempPath(), "OpenCAD2D-saysaid-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument lacking = CadDocument.From(
                    DxfDatabase.Parse(
                        "0|SECTION|2|HEADER|9|$ACADVER|1|AC1015|0|ENDSEC|0|SECTION|2|ENTITIES|0|LINE|8|0|10|0|20|0|11|100|21|0|0|ENDSEC|0|EOF|".Replace(
                            '|',
                            '\n'
                        )
                    ),
                    "bare"
                );
                CadDocument whole = CadDocument.From(new DxfDatabase("AC1032"), "whole");

                lacking.SaveAs(Path.Combine(folder, "lacking.dxf"), version, null);
                whole.SaveAs(Path.Combine(folder, "whole.dxf"), version, null);

                Assert.StartsWith("The file lacked what AutoCAD needs", Assert.Single(lacking.LeftOutOfDxf));
                Assert.Empty(whole.LeftOutOfDxf);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
