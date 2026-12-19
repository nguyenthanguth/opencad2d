using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What undo costs a drawing too large to read twice (Plan L + E, P11): above a size no redo is read ahead and what is
    /// packed and read ahead is done on a few threads of low priority; the buffer a state was saved into is used again; and
    /// the undo list holds no more than a budget of packed bytes, the oldest steps let go of, whole groups at a time. A drawing
    /// below the size does as it did. The size and the budget are lowered on the document so that a small drawing is large.
    /// </summary>
    public class UndoLargeDrawingTests
    {
        /// <summary>A document made large, as a drawing of 64 MB is: any size is over one byte.</summary>
        private static CadDocument Large()
        {
            CadDocument document = Plan();
            document.LargeDrawingLimit = 1;
            return document;
        }

        private static void AddCircle(CadDocument document, double x)
        {
            Assert.True(
                document
                    .ApplyEdit("CIRCLE", null, s =>
                        s.Append(
                            s.Document.ModelSpace,
                            new DxfCircle(new GeoPoint3(x, 0, 0), new GeoVector3(0, 0, 1), 5)
                        )
                    )
                    .Succeeded
            );
        }

        /// <summary>Adds a circle and waits until the state it kept is packed, as a user's pause between two edits does.</summary>
        private static CadDocument.KeptState AddCircleAndPack(CadDocument document, double x)
        {
            AddCircle(document, x);
            CadDocument.KeptState kept = document.NewestKept;
            Assert.NotNull(kept.Bytes);
            return kept;
        }

        private static byte[] Saved(CadDocument document)
        {
            var stream = new MemoryStream();
            document.Database.Save(stream);
            return stream.ToArray();
        }

        private static object Field(CadDocument document, string name) =>
            typeof(CadDocument).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(document);

        private static void WaitForReadAhead(CadDocument document) => ((Task)Field(document, "_reading")).Wait();

        // ----- a drawing over the size: no redo read ahead -----

        [Fact]
        public void ADrawingOverTheSize_ReadsTheUndoAhead_AndNoRedo()
        {
            CadDocument document = Large();
            AddCircle(document, 10);
            AddCircle(document, 20);
            AddCircle(document, 30);
            Assert.True(document.Undo());
            WaitForReadAhead(document);

            Assert.NotNull(Field(document, "_readUndo"));
            Assert.Null(Field(document, "_readRedo"));
        }

        [Fact]
        public void ADrawingUnderTheSize_ReadsBothAhead_AsItAlwaysDid()
        {
            CadDocument document = Plan();
            AddCircle(document, 10);
            AddCircle(document, 20);
            AddCircle(document, 30);
            Assert.True(document.Undo());
            WaitForReadAhead(document);

            Assert.NotNull(Field(document, "_readUndo"));
            Assert.NotNull(Field(document, "_readRedo"));
        }

        [Fact]
        public void ALargeDrawingUndoneAndRedone_IsGivenBackByteForByte_WhichOfTheTwoWasReadAhead()
        {
            CadDocument document = Large();
            var saved = new List<byte[]> { Saved(document) };

            for (int i = 0; i < 4; i++)
            {
                AddCircle(document, 10 * (i + 1));
                saved.Add(Saved(document));
            }

            for (int step = 3; step >= 0; step--)
            {
                Assert.True(document.Undo());
                Assert.True(saved[step].SequenceEqual(Saved(document)), "undo to step " + step);
            }

            for (int step = 1; step <= 4; step++)
            {
                Assert.True(document.Redo());
                Assert.True(saved[step].SequenceEqual(Saved(document)), "redo to step " + step);
            }
        }

        [Fact]
        public void ALargeDrawingReset_ToASnapshot_IsGivenBackByteForByte_ItsReadAheadOnLowPriorityThreads()
        {
            CadDocument document = Large();
            AddCircle(document, 10);
            CadSnapshot snapshot = document.TakeSnapshot();
            byte[] expected = Saved(document);

            for (int i = 0; i < 3; i++)
            {
                AddCircle(document, 100 + i);
                document.Reset(snapshot);
                WaitForReadAhead(document);
                Assert.True(expected.SequenceEqual(Saved(document)), "reset " + i);
            }
        }

        // ----- a few threads of low priority -----

        [Fact]
        public void PiecesPackedInTheBackground_RunOnAtMostAQuarterOfTheProcessorsAtBelowNormalPriority()
        {
            var threads = new HashSet<int>();
            var priorities = new HashSet<ThreadPriority>();
            var seen = new int[200];

            PackedDrawing.ForEachPiece(seen.Length, true, i =>
            {
                lock (threads)
                {
                    threads.Add(Thread.CurrentThread.ManagedThreadId);
                    priorities.Add(Thread.CurrentThread.Priority);
                }

                Interlocked.Increment(ref seen[i]);
                Thread.Sleep(1);
            });

            Assert.True(seen.All(n => n == 1), "every piece is run once");
            Assert.True(
                threads.Count <= Math.Max(1, Environment.ProcessorCount / 4),
                threads.Count + " threads on " + Environment.ProcessorCount + " processors"
            );
            Assert.Equal(new[] { ThreadPriority.BelowNormal }, priorities.ToArray());
        }

        [Fact]
        public void APieceThatFailsInTheBackground_IsThrownToTheCaller_AsItIs()
        {
            Assert.Throws<InvalidDataException>(() => PackedDrawing.ForEachPiece(8, true, i =>
                {
                    if (i == 5)
                    {
                        throw new InvalidDataException("piece 5");
                    }
                }));
        }

        [Fact]
        public void ADrawingPackedAndUnpackedInTheBackground_IsTheBytesPacked()
        {
            // Nine megabytes: three pieces of four, the last short; a pattern that packs, not a run of one byte.
            var raw = new byte[9 * 1024 * 1024 + 123];

            for (int i = 0; i < raw.Length; i++)
            {
                raw[i] = (byte)((i * 31) ^ (i >> 7));
            }

            PackedDrawing packed = PackedDrawing.Pack(raw, raw.Length, true);

            Assert.True(packed.PackedLength > 0);
            Assert.True(raw.SequenceEqual(packed.Unpack(true)));
            Assert.True(raw.SequenceEqual(packed.Unpack()));
            Assert.True(raw.SequenceEqual(PackedDrawing.Pack(raw, raw.Length).Unpack(true)));
        }

        [Fact]
        public async Task LargePackingsOfAProcess_RunOneAtATime_InTheOrderAsked()
        {
            int running = 0;
            int most = 0;
            var order = new List<int>();
            var tasks = new List<Task<PackedDrawing>>();

            for (int i = 0; i < 8; i++)
            {
                int number = i;
                tasks.Add(
                    PackedDrawing.InTurn(() =>
                    {
                        int now = Interlocked.Increment(ref running);
                        most = Math.Max(most, now);
                        Thread.Sleep(20);
                        order.Add(number);
                        Interlocked.Decrement(ref running);

                        if (number == 3)
                        {
                            throw new InvalidDataException("a packing that fails");
                        }

                        return PackedDrawing.Pack(new byte[10], 10);
                    })
                );
            }

            await Assert.ThrowsAsync<InvalidDataException>(() => Task.WhenAll(tasks));
            Assert.Equal(1, most);
            Assert.Equal(Enumerable.Range(0, 8), order);
            Assert.True(tasks[3].IsFaulted);
            Assert.True((await tasks[4]).PackedLength > 0, "the packing after the one that failed still runs");
        }

        [Fact]
        public void TheSizeOfALargeDrawing_IsOverTheMillionEntitiesOfTheSpeedTests()
        {
            // 1 000 000 entities are 77 MB as text and keep the readings ahead and the numbers the guide gives for them.
            Assert.True(CadDocument.LargeDrawingBytes > 100 << 20);
            Assert.Equal(CadDocument.LargeDrawingBytes, Plan().LargeDrawingLimit);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference EditLargeDocumentAndLetGo()
        {
            CadDocument document = Large();
            AddCircleAndPack(document, 10);
            AddCircleAndPack(document, 20);
            AddCircleAndPack(document, 30);
            Assert.True(document.Undo());
            WaitForReadAhead(document);

            return new WeakReference(document);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference PackAnArrayAndLetGo()
        {
            var array = new byte[SavedSlices.Share * 3];
            new Random(3).NextBytes(array);
            var saved = new SavedSlices();
            saved.Write(array, 0, array.Length);
            saved.Complete();
            Assert.Equal(array.Length, PackedDrawing.Pack(saved, false).Unpack().Length);

            return new WeakReference(array);
        }

        private static void CollectUntilDead(params WeakReference[] references)
        {
            for (int i = 0; i < 5 && references.Any(r => r.IsAlive); i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
        }

        [Fact]
        public void AClosedLargeDocument_IsCollectable_WhereTheTableOfPackedBlocksHoldsTheBlocksOfItsArrays()
        {
            WeakReference document = EditLargeDocumentAndLetGo();
            CollectUntilDead(document);

            Assert.False(document.IsAlive, "a closed document is still reachable after its states were packed");
        }

        [Fact]
        public void AnArrayPackedForUndo_IsCollectable_WhereTheTableOfPackedBlocksHoldsItsBlocks()
        {
            WeakReference array = PackAnArrayAndLetGo();
            CollectUntilDead(array);

            Assert.False(array.IsAlive, "the packed blocks keep the array they were packed from alive");
        }

        [Fact]
        public async Task WhereTheListIsCut_DoesNotDependOnWhichPacksAreFinished()
        {
            long weight = AddCircleAndPack(Plan(), 10).Weight;
            long budget = weight * 7 / 2;
            var gate = new ManualResetEventSlim();
            Task<PackedDrawing> blocker = PackedDrawing.InTurn(() =>
            {
                gate.Wait();
                return PackedDrawing.Pack(new byte[1], 1);
            });
            int limitUnpacked;
            int keptUnpacked;

            try
            {
                // Every packing of this document queues behind the blocker: none is finished when the list is cut.
                CadDocument unpacked = Large();
                unpacked.UndoBudget = budget;

                for (int i = 0; i < 10; i++)
                {
                    AddCircle(unpacked, 10 * (i + 1));
                }

                limitUnpacked = unpacked.UndoLimit;
                keptUnpacked = unpacked.KeptStateCount;
            }
            finally
            {
                gate.Set();
            }

            await blocker;
            CadDocument packed = Large();
            packed.UndoBudget = budget;

            for (int i = 0; i < 10; i++)
            {
                AddCircleAndPack(packed, 10 * (i + 1));
            }

            Assert.True(limitUnpacked > 0, "the list was cut");
            Assert.Equal(limitUnpacked, packed.UndoLimit);
            Assert.Equal(keptUnpacked, packed.KeptStateCount);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static async Task<WeakReference> PackedAndForgotten()
        {
            PackedDrawing packed = await PackedDrawing.InTurn(() => PackedDrawing.Pack(new byte[200000], 200000));
            return new WeakReference(packed);
        }

        [Fact]
        public async Task TheQueueOfPackings_DoesNotKeepTheLastDrawingPackedAlive()
        {
            WeakReference weak = await PackedAndForgotten();

            // The queue's continuation holds the packing task until it has run: wait for the queue to drain first.
            await PackedDrawing.InTurn(() => null);

            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.False(weak.IsAlive);
        }

        // ----- the budget of weight -----

        [Fact]
        public void TheUndoList_HoldsNoMoreThanItsBudgetOfWeight_TheOldestStepsLetGo()
        {
            long one = AddCircleAndPack(Plan(), 10).Weight;
            CadDocument document = Plan();
            document.UndoBudget = (one * 7) / 2;

            for (int i = 0; i < 12; i++)
            {
                AddCircleAndPack(document, 10 * (i + 1));
            }

            int kept = document.KeptStateCount;
            Assert.InRange(kept, 2, 5);
            Assert.True(document.UndoLimit > 0);

            int undone = 0;

            while (document.Undo())
            {
                undone++;
            }

            Assert.Equal(kept - 1, undone);
            Assert.False(document.CanUndo);

            // What is left is the drawing as it stood at the oldest step kept, with its circles.
            int circles = document.ModelSpace.Block.Cast<DxfEntity>().Count(e => e is DxfCircle && !e.IsErased);
            Assert.Equal(12 - undone, circles - PlanCircles());
        }

        private static int PlanCircles() =>
            Plan().ModelSpace.Block.Cast<DxfEntity>().Count(e => e is DxfCircle && !e.IsErased);

        [Fact]
        public void WhenTheListHasBeenCut_UTellsEverythingHasBeenUndoneOnce_ThenNothingToUndo()
        {
            long one = AddCircleAndPack(Plan(), 10).Weight;
            CadDocument document = Plan();
            document.UndoBudget = (one * 5) / 2;
            CadCommandSession session = Session(document);

            for (int i = 0; i < 10; i++)
            {
                AddCircleAndPack(document, 10 * (i + 1));
            }

            int steps = document.KeptStateCount - 1;
            Assert.InRange(steps, 1, 4);

            for (int i = 0; i < steps; i++)
            {
                Run(session, "U");
                Assert.Equal("CIRCLE", session.History.Last());
            }

            Run(session, "U");
            Assert.Equal("Everything has been undone", session.History.Last());
            Run(session, "U");
            Assert.Equal("Nothing to undo", session.History.Last());

            // As at the beginning of a list in AutoCAD 2021 (accoreconsole: LINE, CIRCLE, U, U, U, U, REDO): REDO right after the U that
            // took nothing says it must follow a U, and MREDO still puts the steps back.
            Run(session, "REDO");
            Assert.Equal("REDO must immediately follow the U or UNDO command.", session.History.Last());
            Run(session, "MREDO", "1");
            Assert.Contains("CIRCLE", session.History.Skip(session.History.Count - 3));
            Assert.True(document.CanUndo);
        }

        [Fact]
        public void ASnapshotWhosePointTheBudgetLetGo_IsResetToFromItsOwnBytes_TheUndoListStartingAfresh()
        {
            CadDocument document = Plan();
            document.UndoBudget = 0;
            AddCircleAndPack(document, 10);
            CadSnapshot snapshot = document.TakeSnapshot();
            byte[] expected = Saved(document);

            for (int i = 0; i < 3; i++)
            {
                AddCircleAndPack(document, 100 + i);
            }

            Assert.Equal(3, document.UndoLimit);
            document.Reset(snapshot);

            Assert.True(expected.SequenceEqual(Saved(document)));
            Assert.Equal(0, document.UndoLimit);
            Assert.False(document.CanUndo);

            // Where the list holds the point, as it does with no budget, the steps before it stay to undo.
            CadDocument kept = Plan();
            AddCircleAndPack(kept, 10);
            CadSnapshot point = kept.TakeSnapshot();
            AddCircleAndPack(kept, 100);
            kept.Reset(point);
            Assert.True(kept.CanUndo);
        }

        [Fact]
        public void TheDrawingsBelowALimitAReferenceEditSet_AreLetGoOfWithTheRestWhenTheBudgetCuts()
        {
            CadDocument document = Plan();

            for (int i = 0; i < 6; i++)
            {
                AddCircleAndPack(document, 10 * (i + 1));
            }

            // What REFCLOSE leaves under UNDO Control All: a limit with the drawings below it still kept.
            typeof(CadDocument)
                .GetField("_undoLimit", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(document, 2);
            document.UndoBudget = 0;
            AddCircleAndPack(document, 70);

            Assert.Equal(2, document.KeptStateCount);
        }

        [Fact]
        public void ABudgetOfNothing_LeavesTheLastStepToUndo()
        {
            CadDocument document = Plan();
            document.UndoBudget = 0;

            for (int i = 0; i < 5; i++)
            {
                AddCircleAndPack(document, 10 * (i + 1));
            }

            Assert.Equal(2, document.KeptStateCount);
            Assert.True(document.CanUndo);
            Assert.True(document.Undo());
            Assert.False(document.CanUndo);
            Assert.True(document.Redo());
        }

        [Fact]
        public void TheGroupJustMade_IsKeptWhole_WhateverTheBudget_AndTheStepBeforeItLetGo()
        {
            CadDocument document = Plan();
            document.UndoBudget = 0;
            AddCircleAndPack(document, 10);
            int before = Circles(document);

            document.BeginUndoGroup();
            AddCircleAndPack(document, 20);
            AddCircleAndPack(document, 30);
            AddCircleAndPack(document, 40);
            document.EndUndoGroup();

            // Made last, the group of three is the step kept; the circle before it is let go of, and the list begins at the group.
            Assert.Equal(1, document.UndoLimit);
            Assert.True(document.Undo());
            Assert.Equal(before, Circles(document));
            Assert.False(document.CanUndo);
        }

        private static int Circles(CadDocument document) =>
            document.ModelSpace.Block.Cast<DxfEntity>().Count(e => e is DxfCircle && !e.IsErased);

        [Fact]
        public void TheBudget_IsAppliedInTheBlockEditorToo_AndTheDiscardStillReadsTheStateItBeganAt()
        {
            CadDocument document = CadDocument.From(DxfDatabase.Parse(BigDrawing.Text(2000)), "budget-editor.dxf");
            AddCircleAndPack(document, 10);
            int inModel = Circles(document);
            int inBlock = document.Database.BlockTable["B20"].Count(e => e is DxfCircle && !e.IsErased);
            Assert.True(document.OpenBlockEditor("B20").Succeeded);
            document.UndoBudget = 0;

            for (int i = 0; i < 4; i++)
            {
                AddCircleInBlockEditor(document, i);
            }

            Assert.True(document.UndoLimit > 0);
            Assert.True(document.CloseBlockEditor(false).Succeeded);
            Assert.Null(document.BlockEditor);
            Assert.Equal(inBlock, document.Database.BlockTable["B20"].Count(e => e is DxfCircle && !e.IsErased));
            Assert.Equal(inModel, Circles(document));
        }

        private static void AddCircleInBlockEditor(CadDocument document, int i)
        {
            Assert.True(
                document
                    .ApplyEdit("CIRCLE", null, s =>
                        s.Append(
                            document.BlockEditor.Space,
                            new DxfCircle(new GeoPoint3(i, 0, 0), new GeoVector3(0, 0, 1), 1)
                        )
                    )
                    .Succeeded
            );
            Assert.NotNull(document.NewestKept.Bytes);
        }
    }
}
