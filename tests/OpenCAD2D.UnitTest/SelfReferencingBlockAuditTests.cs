using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AUDIT and RECOVER on a drawing whose blocks insert themselves, as a damaged file can hold (ghm7). AutoCAD 2021's AUDIT
    /// (measured in accoreconsole) tells it under "Auditing Blocks": "Blocks are self referencing", a line
    /// <c>Block "A" references block "B"</c> for each step of the path walked from each block that reaches a loop, and, with
    /// Yes, <c>The reference to block "B" from block "A" will be deleted</c> (the block the closing INSERT stands in first),
    /// each loop one error; the INSERT that closes the loop becomes a text <c>Circular block ref "A"</c> at the origin. The file
    /// is opened from a saved drawing, as a damaged one comes.
    /// </summary>
    public sealed class SelfReferencingBlockAuditTests
    {
        private static string Block(string name, string target) =>
            TestDrawings.Block(name, TestDrawings.Line(0, 0, 10, 0), TestDrawings.Insert(target, 20, 0));

        // A document opened from the saved text of a drawing with the blocks given and one INSERT of A in model space.
        private static CadDocument Opened(params string[] blocks)
        {
            DxfDatabase database = TestDrawings.Drawing(null, string.Concat(blocks), TestDrawings.Insert("A", 0, 0));

            using (var stream = new MemoryStream())
            {
                database.Save(stream);
                return CadDocument.Open(new MemoryStream(stream.ToArray()), "loops.dxf");
            }
        }

        private static List<string> Told(CadCommandSession session, string answer)
        {
            int before = session.History.Count;
            Run(session, "AUDIT", answer);
            return session.History.Skip(before).ToList();
        }

        private static List<DxfBlockReference> InsertsIn(CadDocument document, string block) =>
            document.Database.BlockTable[block].OfType<DxfBlockReference>().ToList();

        [Fact]
        public void AuditNo_OfABlockThatInsertsItself_TellsItUnderAuditingBlocks_AsAutoCadDoes()
        {
            CadDocument document = Opened(Block("A", "A"));
            CadCommandSession session = Session(document);

            List<string> told = Told(session, "No");

            Assert.Equal(
                new[]
                {
                    "Auditing Blocks",
                    "Blocks are self referencing",
                    "Block \"A\" references block \"A\"",
                    " 1       Blocks audited",
                    "Auditing AcDsRecords",
                    "Total errors found 1 fixed 0",
                    "Erased 0 objects",
                },
                told.SkipWhile(l => l != "Auditing Blocks").ToArray()
            );
            Assert.Single(InsertsIn(document, "A"));
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void AuditYes_OfABlockThatInsertsItself_DeletesTheReference_AsOneUndoStep()
        {
            CadDocument document = Opened(Block("A", "A"));
            CadCommandSession session = Session(document);

            List<string> told = Told(session, "Yes");

            Assert.Equal(
                new[]
                {
                    "Auditing Blocks",
                    "Blocks are self referencing",
                    "Block \"A\" references block \"A\"",
                    "The reference to block \"A\" from block \"A\" will be deleted",
                    " 1       Blocks audited",
                    "Auditing AcDsRecords",
                    "Total errors found 1 fixed 1",
                    "Erased 0 objects",
                },
                told.SkipWhile(l => l != "Auditing Blocks").ToArray()
            );
            Assert.Empty(InsertsIn(document, "A"));
            DxfDBText text = Assert.Single(document.Database.BlockTable["A"].OfType<DxfDBText>());
            Assert.Equal("Circular block ref \"A\"", text.TextString);
            Assert.Equal("AUDIT", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.Single(InsertsIn(document, "A"));
            Assert.Empty(document.Database.BlockTable["A"].OfType<DxfDBText>());
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void AuditYes_ThenAuditAgain_FindsNothing()
        {
            CadDocument document = Opened(Block("A", "A"));
            CadCommandSession session = Session(document);
            Told(session, "Yes");

            List<string> again = Told(session, "No");

            Assert.DoesNotContain("Blocks are self referencing", again);
            Assert.DoesNotContain(again, l => l.StartsWith("Block \"", StringComparison.Ordinal));
        }

        [Fact]
        public void AuditNo_OfTwoBlocksThatInsertEachOther_ListsThePathFromEachBlock()
        {
            CadDocument document = Opened(Block("A", "B"), Block("B", "A"));
            CadCommandSession session = Session(document);

            List<string> told = Told(session, "No");

            Assert.Equal(
                new[]
                {
                    "Auditing Blocks",
                    "Blocks are self referencing",
                    "Block \"A\" references block \"B\"",
                    "Block \"B\" references block \"A\"",
                    "Blocks are self referencing",
                    "Block \"B\" references block \"A\"",
                    "Block \"A\" references block \"B\"",
                    " 2       Blocks audited",
                    "Auditing AcDsRecords",
                    "Total errors found 2 fixed 0",
                    "Erased 0 objects",
                },
                told.SkipWhile(l => l != "Auditing Blocks").ToArray()
            );
        }

        [Fact]
        public void AuditYes_OfTwoBlocksThatInsertEachOther_DeletesTheInsertInTheSecond_AndTellsOneError()
        {
            CadDocument document = Opened(Block("A", "B"), Block("B", "A"));
            CadCommandSession session = Session(document);

            List<string> told = Told(session, "Yes");

            Assert.Equal(
                new[]
                {
                    "Auditing Blocks",
                    "Blocks are self referencing",
                    "Block \"A\" references block \"B\"",
                    "Block \"B\" references block \"A\"",
                    "The reference to block \"B\" from block \"A\" will be deleted",
                    " 2       Blocks audited",
                    "Auditing AcDsRecords",
                    "Total errors found 1 fixed 1",
                    "Erased 0 objects",
                },
                told.SkipWhile(l => l != "Auditing Blocks").ToArray()
            );
            Assert.Single(InsertsIn(document, "A"));
            Assert.Empty(InsertsIn(document, "B"));
        }

        [Fact]
        public void AuditYes_OfThreeBlocksInALoop_DeletesTheLastInsert()
        {
            CadDocument document = Opened(Block("A", "B"), Block("B", "C"), Block("C", "A"));
            CadCommandSession session = Session(document);

            List<string> told = Told(session, "Yes");

            Assert.Equal(
                new[]
                {
                    "Blocks are self referencing",
                    "Block \"A\" references block \"B\"",
                    "Block \"B\" references block \"C\"",
                    "Block \"C\" references block \"A\"",
                    "The reference to block \"C\" from block \"A\" will be deleted",
                },
                told.SkipWhile(l => l != "Blocks are self referencing").Take(5).ToArray()
            );
            Assert.Empty(InsertsIn(document, "C"));
        }

        [Fact]
        public void Audit_OfAnAnonymousBlockThatInsertsItself_NamesItWithoutItsNumber()
        {
            CadDocument document = Opened(
                TestDrawings.Block("A", TestDrawings.Line(0, 0, 10, 0)),
                Block("*U12", "*U12")
            );
            CadCommandSession session = Session(document);

            List<string> told = Told(session, "Yes");

            Assert.Contains("Block \"*U\" references block \"*U\"", told);
            Assert.Contains("The reference to block \"*U\" from block \"*U\" will be deleted", told);
            Assert.Contains("Total errors found 1 fixed 1", told);
        }

        [Fact]
        public void Audit_OfBlocksThatInsertOneAnotherWithoutALoop_TellsNothingOfBlocks()
        {
            CadDocument document = Opened(
                TestDrawings.Block(
                    "A",
                    TestDrawings.Line(0, 0, 10, 0),
                    TestDrawings.Insert("B", 20, 0),
                    TestDrawings.Insert("C", 40, 0)
                ),
                Block("B", "C"),
                TestDrawings.Block("C", TestDrawings.Line(0, 0, 10, 0))
            );
            CadCommandSession session = Session(document);

            List<string> told = Told(session, "Yes");

            Assert.DoesNotContain("Blocks are self referencing", told);
            Assert.Contains(" 3       Blocks audited", told);
            Assert.Contains("Total errors found 0 fixed 0", told);
            UndoSteps.AssertNoEdit(document);
        }

        [Fact]
        public void Recover_OfAFileWhoseBlockInsertsItself_TellsTheLoopAndOpensTheDrawingFixed()
        {
            DxfDatabase database = TestDrawings.Drawing(null, Block("A", "A"), TestDrawings.Insert("A", 0, 0));
            string path = Path.Combine(Path.GetTempPath(), "loops-" + Guid.NewGuid().ToString("N") + ".dxf");
            database.Save(path);

            try
            {
                CadDocument shown = null;
                CadCommandSession session = Session(Blank());
                session.UiRequested += (sender, e) =>
                {
                    shown = e.Name == "RECOVER" ? e.Document : shown;
                    e.Handled = e.Name == "RECOVER";
                };

                Run(session, "RECOVER", path);

                Assert.NotNull(shown);
                Assert.Contains("Blocks are self referencing", session.History);
                Assert.Contains("Block \"A\" references block \"A\"", session.History);
                Assert.Contains("The reference to block \"A\" from block \"A\" will be deleted", session.History);
                Assert.Contains("Total errors found 1 fixed 1", session.History);
                Assert.Empty(InsertsIn(shown, "A"));
                Assert.Equal(
                    "Circular block ref \"A\"",
                    Assert.Single(shown.Database.BlockTable["A"].OfType<DxfDBText>()).TextString
                );
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void TheCommandLineKindsOfTheAudit_CarryTheLoopAsASelfReferencingBlock()
        {
            CadDocument document = Opened(Block("A", "B"), Block("B", "A"));

            DxfRepairReport report = document.Database.Audit(false);

            Assert.Equal(2, report.CountOf(DxfRepairKind.SelfReferencingBlock));
            Assert.Equal("A>B>A", string.Join(">", report.Repairs[0].BlockPath));
        }
    }
}
