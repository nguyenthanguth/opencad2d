using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for audit51 rows 1, 2, 6, 8, 9 and 10 against AutoCAD 2021 (accoreconsole):
    /// MREDO, UNDOMARKS, REDO details, U/UNDO stopping at Mark, BLOCK/WBLOCK OOPS via CommitErased,
    /// UNDO Control Combine/Layer, UNDOCTL under Control None, and BEgin..End group label order.
    /// </summary>
    public sealed class Audit51UndoRedoOopsParityTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Var(CadCommandSession session, string name) =>
            LispEntityTests.Value(session, "(getvar \"" + name + "\")");

        private static CadView ViewOf(CadCommandSession session)
        {
            var view = new CadView(800, 600);
            view.ZoomTo(new DisplayBox(0, 0, 100, 50));
            session.View = view;
            return view;
        }

        private sealed class KeepAliveOwner : ICadEntityOwner
        {
            public string Name => "Test.Audit51KeepAlive";

            public CadEditRule GetEditRule(DxfEntity entity) => CadEditRule.Edit;

            public bool TryApply(CadDocument document, CadEdit edit) => true;
        }

        // ---- Row 6: BLOCK / WBLOCK OOPS through CommitErased ----

        [Fact]
        public void Row6_WblockPartialErase_WithKeepAliveOwner_OopsRestoresErasedLineWithoutDuplicatingSurvivor()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-audit51-wblock-part-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "LINE", P(0, 0), P(10, 0), Enter);
                Run(session, "LINE", P(0, 20), P(10, 20), Enter);
                DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
                new CadOwnerTag("Test.Audit51KeepAlive", "L2").WriteTo(lines[1]);
                document.Owners.Register(new KeepAliveOwner());

                Run(
                    session,
                    "-W",
                    Path.Combine(folder, "partial"),
                    Enter,
                    P(0, 0),
                    new[] { lines[0].Handle, lines[1].Handle },
                    Enter
                );
                Assert.Null(document.FindEntity(lines[0].Handle));
                Assert.NotNull(document.FindEntity(lines[1].Handle));

                Run(session, "OOPS");

                Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
                Assert.Single(All<DxfLine>(document.ModelSpace), l => Math.Abs(l.StartPoint.Y - 0.0) < 1e-6);
                Assert.Single(All<DxfLine>(document.ModelSpace), l => Math.Abs(l.StartPoint.Y - 20.0) < 1e-6);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void Row6_WblockZeroErased_WithKeepAliveOwner_PreservesPreviousOops()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-audit51-wblock-zero-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "LINE", P(0, 0), P(10, 0), Enter);
                Run(session, "LINE", P(0, 20), P(10, 20), Enter);
                DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();

                Run(session, "ERASE", new[] { lines[0].Handle }, Enter);
                Assert.Single(All<DxfLine>(document.ModelSpace));

                new CadOwnerTag("Test.Audit51KeepAlive", "L2").WriteTo(lines[1]);
                document.Owners.Register(new KeepAliveOwner());
                Run(session, "-W", Path.Combine(folder, "zero"), Enter, P(0, 0), new[] { lines[1].Handle }, Enter);
                Assert.NotNull(document.FindEntity(lines[1].Handle));

                Run(session, "OOPS");

                Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void Row6_BlockPartialErase_WithKeepAliveOwner_OopsRestoresErasedLineWithoutDuplicatingSurvivor()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);
            DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
            new CadOwnerTag("Test.Audit51KeepAlive", "L2").WriteTo(lines[1]);
            document.Owners.Register(new KeepAliveOwner());

            Run(session, "-BLOCK", "PARTBLK", P(0, 0), new[] { lines[0].Handle, lines[1].Handle }, Enter);
            Assert.True(document.Database.BlockTable.Has("PARTBLK"));
            Assert.Null(document.FindEntity(lines[0].Handle));
            Assert.NotNull(document.FindEntity(lines[1].Handle));

            Run(session, "OOPS");

            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.Single(All<DxfLine>(document.ModelSpace), l => Math.Abs(l.StartPoint.Y - 0.0) < 1e-6);
            Assert.Single(All<DxfLine>(document.ModelSpace), l => Math.Abs(l.StartPoint.Y - 20.0) < 1e-6);
        }

        // ---- Row 1: MREDO, UNDOMARKS, and REDO details ----

        [Fact]
        public void Row1_Mredo_SupportsCountAllLastInvalidInputsAndControlNone()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (probe3): fresh drawing MREDO Last says "The last UNDO operation has been already redone."
            Run(session, "MREDO");
            Assert.Equal("Enter number of actions or [All/Last]:", session.PromptText);
            Run(session, "L");
            Assert.Equal("The last UNDO operation has been already redone.", session.History.Last());

            // Empty Enter / All on empty redo stack -> "Nothing to redo".
            Run(session, "MREDO", Enter);
            Assert.Equal("Nothing to redo", session.History.Last());
            Run(session, "MREDO", "A");
            Assert.Equal("Nothing to redo", session.History.Last());

            // Draw 4 entities, undo all 4 one by one.
            Run(session, "LINE", P(0, 0), P(5, 0), Enter);
            Run(session, "CIRCLE", P(5, 5), "2");
            Run(session, "ARC", P(0, 0), P(5, 5), P(10, 0));
            Run(session, "POINT", P(1, 2));
            Run(session, "U", "U", "U", "U");
            Assert.Empty(document.ModelSpace.Block);

            // Invalid inputs rejected with AutoCAD's exact message.
            Run(session, "MREDO");
            foreach (string bad in new[] { "0", "-1", "32768", "2.5", "abc" })
            {
                Run(session, bad);
                Assert.Equal("Requires an integer between 1 and 32767, or option keyword.", session.History.Last());
                Assert.Equal("Enter number of actions or [All/Last]:", session.PromptText);
            }

            // MREDO 2 redoes LINE and CIRCLE on one line; MREDO All redoes ARC and POINT + Everything has been redone.
            Run(session, "2");
            Assert.Equal("LINE CIRCLE", session.History.Last());
            Assert.Equal(2, document.ModelSpace.Block.Count());

            Run(session, "MREDO", "A");
            Assert.Equal(
                new[] { "ARC POINT", "Everything has been redone" },
                session.History.Skip(session.History.Count - 2)
            );
            Assert.Equal(4, document.ModelSpace.Block.Count());

            // MREDO under UNDO Control None prints AutoCAD's exact disabled message (probe1).
            Run(session, "UNDO", "C", "N");
            Run(session, "MREDO");
            Assert.Equal("REDO and MREDO commands disabled. Use UNDO C to turn it on.", session.History.Last());
        }

        [Fact]
        public void Row1_UndomarksVariable_TracksMarksAndIsReadOnly()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Assert.Equal("0", Var(session, "UNDOMARKS"));

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "UNDO", "M");
            Assert.Equal("1", Var(session, "UNDOMARKS"));

            Run(session, "CIRCLE", P(5, 5), "2");
            Run(session, "UNDO", "M");
            Assert.Equal("2", Var(session, "UNDOMARKS"));

            Run(session, "UNDO", "B");
            Assert.Equal("1", Var(session, "UNDOMARKS"));

            Run(session, "UNDO", "B");
            Assert.Equal("0", Var(session, "UNDOMARKS"));

            // Read-only check via SETVAR.
            Run(session, "SETVAR", "UNDOMARKS");
            Assert.Contains("read only", session.History.Last(), StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Row1_Redo_RedoesWholeUndoNBatch_RejectsSecondRedo_AndClearsAfterNonUndoCommand()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(5, 0), Enter);
            Run(session, "CIRCLE", P(5, 5), "2");
            Run(session, "ARC", P(0, 0), P(5, 5), P(10, 0));

            // (c) UNDO 3 -> REDO restores all 3 entities (AutoCAD 02:317-323).
            Run(session, "UNDO", "3");
            Assert.Equal("ARC CIRCLE LINE", session.History.Last());
            Assert.Empty(document.ModelSpace.Block);

            Run(session, "REDO");
            Assert.Equal(
                new[] { "LINE CIRCLE ARC", "Everything has been redone" },
                session.History.Skip(session.History.Count - 2)
            );
            Assert.Equal(3, document.ModelSpace.Block.Count());

            // Second REDO when nothing remains says "Nothing to redo" (probe1:235-242).
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", session.History.Last());

            // (d) U, U, U -> REDO redoes 1, second REDO says "REDO must immediately follow the U or UNDO command."
            //     while MREDO 1 still redoes the next step (02:237-246, probe1:244-254).
            Run(session, "U", "U", "U");
            Run(session, "REDO");
            Assert.Equal("LINE", session.History.Last());
            Assert.Single(document.ModelSpace.Block);

            Run(session, "REDO");
            Assert.Equal("REDO must immediately follow the U or UNDO command.", session.History.Last());
            Assert.Single(document.ModelSpace.Block);

            Run(session, "MREDO", "1");
            Assert.Equal("CIRCLE", session.History.Last());
            Assert.Equal(2, document.ModelSpace.Block.Count());

            // MREDO Last after MREDO 1 reports already redone (probe1:309-316).
            Run(session, "MREDO", "L");
            Assert.Equal("The last UNDO operation has been already redone.", session.History.Last());

            Run(session, "MREDO", "A");
            Assert.Equal(3, document.ModelSpace.Block.Count());

            // UNDO 3 -> MREDO Last redoes all 3 (02:325-333).
            Run(session, "UNDO", "3");
            Run(session, "MREDO", "L");
            Assert.Equal(
                new[] { "LINE CIRCLE ARC", "Everything has been redone" },
                session.History.Skip(session.History.Count - 2)
            );
            Assert.Equal(3, document.ModelSpace.Block.Count());

            // (e) U followed by ID (non-modifying command) clears redo for both REDO and MREDO (01b:370-382).
            Run(session, "U");
            Run(session, "ID", P(0, 0));
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", session.History.Last());
            Run(session, "MREDO", "1");
            Assert.Equal("Nothing to redo", session.History.Last());
        }

        // ---- Row 2: U and UNDO <N> stop at Mark with "Mark encountered" ----

        [Fact]
        public void Row2_UAndUndoN_StopAtMark_PrintMarkEncountered_AndKeepPriorEntities()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (09:25-49): LINE -> UNDO Mark -> U prints "Mark encountered", UNDOMARKS=0, keeps LINE.
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "UNDO", "M");

            Run(session, "U");
            Assert.Equal("Mark encountered", session.History.Last());
            Assert.Single(document.ModelSpace.Block);
            Assert.Equal("0", Var(session, "UNDOMARKS"));

            // AutoCAD 2021 (probe1:510-525): REDO after U of Mark restores the mark (UNDOMARKS=1).
            Run(session, "REDO");
            Assert.Equal("Everything has been redone", session.History.Last());
            Assert.Equal("1", Var(session, "UNDOMARKS"));

            // AutoCAD 2021 (probe3:40-67): LINE -> Mark -> CIRCLE -> UNDO 5 stops at Mark, keeps LINE.
            Run(session, "CIRCLE", P(5, 5), "2");
            Run(session, "UNDO", "5");
            Assert.Equal(new[] { "CIRCLE", "Mark encountered" }, session.History.Skip(session.History.Count - 2));
            Assert.Equal("0", Var(session, "UNDOMARKS"));
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Empty(All<DxfCircle>(document.ModelSpace));

            // AutoCAD 2021 (09:59-88): LINE -> Mark -> CIRCLE -> U undoes CIRCLE (UNDOMARKS=1), next U hits Mark (UNDOMARKS=0).
            Run(session, "UNDO", "M");
            Run(session, "CIRCLE", P(2, 2), "1");
            Run(session, "U");
            Assert.Equal("CIRCLE", session.History.Last());
            Assert.Equal("1", Var(session, "UNDOMARKS"));

            Run(session, "U");
            Assert.Equal("Mark encountered", session.History.Last());
            Assert.Equal("0", Var(session, "UNDOMARKS"));
            Assert.Single(All<DxfLine>(document.ModelSpace));
        }

        // ---- Row 8: UNDO Control Combine (ZOOM/PAN) and Layer (-LAYER/LAYER) ----

        [Fact]
        public void Row8_UndoControlCombineYes_CombinesConsecutiveZoomCommands_AndRespectsToggleAndMarks()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadView view = ViewOf(session);
            double start = view.PixelsPerUnit;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "UNDO", "C", "C", "Y");

            // AutoCAD 2021 (01b:217-252, probe2:61-91): two ZOOMs combine into one U writing "ZOOM ZOOM",
            // REDO writes "ZOOM ZOOM" + "Everything has been redone".
            Run(session, "ZOOM", "2X");
            Run(session, "ZOOM", "2X");
            Assert.Equal(start * 4.0, view.PixelsPerUnit, 9);

            Run(session, "U");
            Assert.Equal("ZOOM ZOOM", session.History.Last());
            Assert.Equal(start, view.PixelsPerUnit, 9);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            Run(session, "REDO");
            Assert.Equal(
                new[] { "ZOOM ZOOM", "Everything has been redone" },
                session.History.Skip(session.History.Count - 2)
            );
            Assert.Equal(start * 4.0, view.PixelsPerUnit, 9);

            // AutoCAD 2021 (probe2:188-219): turning Combine off after zooming splits them on U.
            Run(session, "UNDO", "C", "C", "N");
            Run(session, "U");
            Assert.Equal("ZOOM", session.History.Last());
            Assert.Equal(start * 2.0, view.PixelsPerUnit, 9);
            Run(session, "U");
            Assert.Equal("ZOOM", session.History.Last());
            Assert.Equal(start, view.PixelsPerUnit, 9);

            // AutoCAD 2021 (probe3:152-175): a Mark between two ZOOMs prevents combining across it.
            Run(session, "UNDO", "C", "C", "Y");
            Run(session, "ZOOM", "2X");
            Run(session, "UNDO", "M");
            Run(session, "ZOOM", "2X");
            Run(session, "U");
            Assert.Equal("ZOOM", session.History.Last());
            Assert.Equal(start * 2.0, view.PixelsPerUnit, 9);
            Run(session, "U");
            Assert.Equal("Mark encountered", session.History.Last());
        }

        [Fact]
        public void Row8_UndoControlLayerYes_CombinesConsecutiveLayerCommands_AndRespectsToggle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-LAYER", "N", "LA,LB", Enter);
            Run(session, "LINE", P(0, 0), P(1, 0), Enter);
            Run(session, "UNDO", "C", "L", "Y");

            // AutoCAD 2021 (01b:293-321, probe2:274-316): consecutive -LAYER commands combine on U & REDO.
            Run(session, "-LAYER", "C", "1", "LA", Enter);
            Run(session, "-LAYER", "C", "2", "LB", Enter);
            Assert.Equal(1, document.Database.LayerTable["LA"].ColorIndex);
            Assert.Equal(2, document.Database.LayerTable["LB"].ColorIndex);

            Run(session, "U");
            Assert.Equal("-LAYER -LAYER", session.History.Last());
            Assert.Equal(7, document.Database.LayerTable["LA"].ColorIndex);
            Assert.Equal(7, document.Database.LayerTable["LB"].ColorIndex);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            Run(session, "REDO");
            Assert.Equal(
                new[] { "-LAYER -LAYER", "Everything has been redone" },
                session.History.Skip(session.History.Count - 2)
            );
            Assert.Equal(1, document.Database.LayerTable["LA"].ColorIndex);
            Assert.Equal(2, document.Database.LayerTable["LB"].ColorIndex);

            // AutoCAD 2021 (probe2:322-359): turning Layer off afterwards splits them on U.
            Run(session, "UNDO", "C", "L", "N");
            Run(session, "U");
            Assert.Equal("-LAYER", session.History.Last());
            Assert.Equal(1, document.Database.LayerTable["LA"].ColorIndex);
            Assert.Equal(7, document.Database.LayerTable["LB"].ColorIndex);
        }

        // ---- Row 9: UNDOCTL preserves bits 16 (Combine) and 32 (Layer) under Control None ----

        [Fact]
        public void Row9_Undoctl_UnderControlNone_PreservesCombineAndLayerBits()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (probe1:47-86): Control None gives 0, 16, 48, 32.
            Run(session, "UNDO", "C", "N");
            Assert.Equal("0", Var(session, "UNDOCTL"));

            Run(session, "UNDO", "C", "Y");
            Assert.Equal("16", Var(session, "UNDOCTL"));

            Run(session, "UNDO", "L", "Y");
            Assert.Equal("48", Var(session, "UNDOCTL"));

            Run(session, "UNDO", "C", "N");
            Assert.Equal("32", Var(session, "UNDOCTL"));
        }

        // ---- Row 10: BEgin..End group label order on U vs REDO ----

        [Fact]
        public void Row10_UndoBeginEndGroup_PrintsNewestFirstOnU_AndOldestFirstOnRedo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (01b:342-368, probe2:414-449):
            // BEgin -> LINE -> CIRCLE -> ARC -> End: U prints "GROUP ARC CIRCLE LINE", REDO prints "GROUP LINE CIRCLE ARC".
            Run(session, "UNDO", "BE");
            Run(session, "LINE", P(0, 0), P(1, 0), Enter);
            Run(session, "CIRCLE", P(2, 2), "1");
            Run(session, "ARC", P(0, 0), P(1, 1), P(2, 0));
            Run(session, "UNDO", "E");

            Run(session, "U");
            Assert.Equal("GROUP ARC CIRCLE LINE", session.History.Last());
            Assert.Empty(document.ModelSpace.Block);

            Run(session, "REDO");
            Assert.Equal(
                new[] { "GROUP LINE CIRCLE ARC", "Everything has been redone" },
                session.History.Skip(session.History.Count - 2)
            );
            Assert.Equal(3, document.ModelSpace.Block.Count());
        }

        // ---- Round 2 follow-ups: Ctrl+Y -> MREDO 1, Document.Redo() clearing LastUndoBatch, LAYERP clearing redo ----

        [Fact]
        public void Round2_MredoOneTwice_RestoresBothUndoneLines_AndCtrlYDefaultMapsToMredoOne()
        {
            Assert.Equal("MREDO 1", CadShortcuts.Default.Keys["Ctrl+Y"]);

            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            Assert.Equal(2, document.ModelSpace.Block.Count());

            Run(session, "U");
            Run(session, "U");
            Assert.Empty(document.ModelSpace.Block);
            Assert.True(document.HasStepsToRedo);

            Run(session, "MREDO", "1");
            Assert.Single(document.ModelSpace.Block);
            Assert.True(document.HasStepsToRedo);

            Run(session, "MREDO", "1");
            Assert.Equal(2, document.ModelSpace.Block.Count());
            Assert.False(document.HasStepsToRedo);
            Assert.Equal("Everything has been redone", session.History.Last());
        }

        [Fact]
        public void Round2_DocumentRedoApi_ClearsLastUndoBatch_SoTypedRedoDoesNotPutBackAnotherStep()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            Run(session, "U");
            Run(session, "U");
            Assert.Empty(document.ModelSpace.Block);

            // Simulate MCP / Remote redo via Document.Redo().
            Assert.True(document.Redo());
            Assert.Single(document.ModelSpace.Block);
            Assert.True(document.CanRedo);

            // Typed REDO must not put back another step because it did not immediately follow U/UNDO.
            Run(session, "REDO");
            Assert.Equal("REDO must immediately follow the U or UNDO command.", session.History.Last());
            Assert.Single(document.ModelSpace.Block);
            Assert.True(document.CanRedo);
        }

        [Fact]
        public void RedoRightAfterAUThatUndidNothingSaysItMustFollowTheU()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (accoreconsole): a new drawing, U -> "Everything has been undone", REDO -> "REDO must immediately follow the U or UNDO command."
            Run(session, "U");
            Assert.Equal("Everything has been undone", session.History.Last());

            Run(session, "REDO");
            Assert.Equal("REDO must immediately follow the U or UNDO command.", session.History.Last());

            // A U that says "Nothing to undo" does not take the step before it away: LINE, U, U, REDO puts the line back.
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "U");
            Run(session, "U");
            Assert.Equal("Nothing to undo", session.History.Last());
            Run(session, "REDO");
            Assert.Equal("Everything has been redone", session.History.Last());
            Assert.Single(document.ModelSpace.Block);
        }

        [Fact]
        public void RedoRightAfterAUThatSaidEverythingHasBeenUndoneWithNothingTakenBackDoesNotPutTheLineBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (accoreconsole): REDO, LINE, REDO, U -> "LINE", REDO, REDO -> "Nothing to redo", then U -> "LINE",
            // U -> "Everything has been undone" (nothing taken back), U -> "Nothing to undo", REDO -> "REDO must immediately follow
            // the U or UNDO command." and the line stays undone.
            Run(session, "REDO");
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "REDO");
            Run(session, "U");
            Run(session, "REDO");
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", session.History.Last());
            Run(session, "U");
            Run(session, "U");
            Assert.Equal("Everything has been undone", session.History.Last());
            Run(session, "U");
            Assert.Equal("Nothing to undo", session.History.Last());

            Run(session, "REDO");
            Assert.Equal("REDO must immediately follow the U or UNDO command.", session.History.Last());
            Assert.Empty(document.ModelSpace.Block);
        }

        [Fact]
        public void RedoAfterAUThatTookNothingAndAnotherCommand_SaysNothingToRedo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (accoreconsole): U -> "Everything has been undone", ID 1,1 (or REGEN, or LAYERP), REDO -> "Nothing to redo".
            Run(session, "U");
            Run(session, "ID", P(1, 1));
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", session.History.Last());

            Run(session, "U");
            Run(session, "REGEN");
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", session.History.Last());
        }

        [Fact]
        public void RedoAfterUndoBackThatTookNothing_SaysItMustFollowTheUndo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (accoreconsole), a new drawing: UNDO Back, Y -> "Everything has been undone", REDO -> "REDO must
            // immediately follow the U or UNDO command."; UNDO Back, Y again -> "Nothing to undo", U -> "Nothing to undo", REDO -> the same.
            Run(session, "UNDO", "B", "Y");
            Assert.Equal("Everything has been undone", session.History.Last());
            Run(session, "REDO");
            Assert.Equal("REDO must immediately follow the U or UNDO command.", session.History.Last());

            Run(session, "UNDO", "B", "Y");
            Assert.Equal("Nothing to undo", session.History.Last());
            Run(session, "U");
            Run(session, "REDO");
            Assert.Equal("REDO must immediately follow the U or UNDO command.", session.History.Last());

            // Steps taken back by UNDO Back are put again by REDO, and "Everything has been undone" comes with the names.
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 5), P(10, 5), Enter);
            Run(session, "UNDO", "B", "Y");
            Assert.Equal("Everything has been undone", session.History.Last());
            Run(session, "REDO");
            Assert.Equal("Everything has been redone", session.History.Last());
            Assert.Equal(2, document.ModelSpace.Block.Count());
        }

        [Fact]
        public void Round2_LayerpAfterUndo_ClearsPendingRedo_MatchingAutoCad2021()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (layerp-redo.utf8.txt): LINE -> U -> LAYERP (*No previous layer status*) -> REDO -> Nothing to redo.
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "U");
            Assert.Empty(document.ModelSpace.Block);
            Assert.True(document.CanRedo);

            Run(session, "LAYERP");
            Run(session, "REDO");
            Assert.Equal("Nothing to redo", session.History.Last());
            Assert.Empty(document.ModelSpace.Block);
            Assert.False(document.CanRedo);
        }
    }
}
