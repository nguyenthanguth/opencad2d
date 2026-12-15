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

        // ----- the buffer of the state before is used again -----

        [Fact]
        public void TheBufferAStateWasSavedInto_IsUsedAgainByTheNextOnceThatStateIsPacked()
        {
            CadDocument document = Large();
            AddCircleAndPack(document, 10);
            AddCircleAndPack(document, 20);
            CadDocument.KeptState third = AddCircleAndPack(document, 30);
            CadDocument.KeptState fourth = AddCircleAndPack(document, 40);

            // Each state is a few hundred bytes longer than the one before: a buffer made new for it has the length of the last
            // save and a thirty-second, so its capacity differs, and one used again has that of the state it was taken from.
            Assert.True(fourth.Length > third.Length);
            Assert.Equal(third.Capacity, fourth.Capacity);
        }

        [Fact]
        public void ADrawingThatGrewPastTheBufferUsedAgain_IsSavedAllTheSame_AndGivenBack()
        {
            CadDocument document = Large();
            AddCircleAndPack(document, 10);
            AddCircleAndPack(document, 20);
            CadDocument.KeptState third = AddCircleAndPack(document, 30);
            byte[] before = Saved(document);

            Assert.True(
                document
                    .ApplyEdit("LINES", null, s =>
                    {
                        for (int i = 0; i < 1500; i++)
                        {
                            s.Append(
                                s.Document.ModelSpace,
                                new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(100 + i, i, 0))
                            );
                        }
                    })
                    .Succeeded
            );
            byte[] after = Saved(document);

            // The array used again holds the length of the last save and 64 KB: 1 500 lines are more, so the save began in it, ran
            // out, and was made again into a buffer that grows, which is not that array.
            Assert.True(after.Length > third.Capacity, after.Length + " bytes against a buffer of " + third.Capacity);
            Assert.NotEqual(third.Capacity, document.NewestKept.Capacity);
            Assert.True(after.SequenceEqual(document.NewestKept.Bytes.Unpack()));

            Assert.True(document.Undo());
            Assert.True(before.SequenceEqual(Saved(document)));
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

        [Fact]
        public void TheArrayOfAPackedState_IsLetGoOfOnceNoEditTakesIt_WithinTheSpareLife()
        {
            CadDocument document = Large();
            document.SpareLife = TimeSpan.FromMilliseconds(50);
            AddCircleAndPack(document, 10);
            AddCircleAndPack(document, 20);
            AddCircleAndPack(document, 30);

            for (int i = 0; i < 600 && Field(document, "_spare") != null; i++)
            {
                Thread.Sleep(50);
            }

            Assert.Null(Field(document, "_spare"));

            // The next edit saves into a new buffer, and the one after it into that one's array once it is packed.
            CadDocument.KeptState fresh = AddCircleAndPack(document, 40);
            Assert.NotNull(fresh.Bytes);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static (WeakReference Document, WeakReference Spare) EditLargeDocumentAndLetGo()
        {
            CadDocument document = Large();
            Assert.Equal(TimeSpan.FromSeconds(30), document.SpareLife);

            AddCircleAndPack(document, 10);
            AddCircleAndPack(document, 20);
            WaitForReadAhead(document);

            object spare = Field(document, "_spare");
            Assert.NotNull(spare);

            return (new WeakReference(document), new WeakReference(spare));
        }

        [Fact]
        public void AClosedLargeDocument_AndItsUndoSpareArray_AreCollectableWithoutWaitingForSpareLife()
        {
            (WeakReference document, WeakReference spare) = EditLargeDocumentAndLetGo();

            for (int i = 0; i < 5 && (document.IsAlive || spare.IsAlive); i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }

            Assert.False(document.IsAlive, "closed document is still reachable while SpareLife has not elapsed");
            Assert.False(spare.IsAlive, "undo spare array is still reachable after the document was closed");
        }

        [Fact]
        public void ReusingTheUndoSpareBeforeSpareLifeExpires_IsNotClearedByTheEarlierTimer()
        {
            CadDocument document = Large();
            AddCircleAndPack(document, 10);

            document.SpareLife = TimeSpan.FromSeconds(30);
            AddCircleAndPack(document, 20);
            object firstSpare = Field(document, "_spare");
            long firstStamp = (long)Field(document, "_spareStamp");
            Assert.NotNull(firstSpare);

            // The next edit reuses the exact same array and advances the stamp.
            AddCircleAndPack(document, 30);
            object reusedSpare = Field(document, "_spare");
            long reusedStamp = (long)Field(document, "_spareStamp");
            Assert.Same(firstSpare, reusedSpare);
            Assert.NotEqual(firstStamp, reusedStamp);

            // Firing the earlier edit's stale release callback must not clear the reused array, while the current stamp does.
            MethodInfo releaseSpare = typeof(CadDocument).GetMethod(
                "ReleaseSpare",
                BindingFlags.NonPublic | BindingFlags.Instance
            );
            Assert.NotNull(releaseSpare);
            releaseSpare.Invoke(document, new object[] { firstStamp });
            Assert.Same(firstSpare, Field(document, "_spare"));

            releaseSpare.Invoke(document, new object[] { reusedStamp });
            Assert.Null(Field(document, "_spare"));
        }

        [Fact]
        public void AnArrayMoreThanTwiceTheDrawingAnd64KB_IsNotUsedAgain()
        {
            CadDocument document = Large();
            AddCircleAndPack(document, 10);
            AddCircleAndPack(document, 20);
            AddCircleAndPack(document, 30);
            typeof(CadDocument)
                .GetField("_spare", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(document, new byte[1 << 20]);

            AddCircle(document, 40);

            Assert.NotEqual(1 << 20, document.NewestKept.Capacity);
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
