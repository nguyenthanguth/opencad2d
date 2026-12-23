using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the drawing kept for the undo of a step costs (fault und1): the drawing saves itself as a few long runs of the bytes
    /// it was read from and a record for each thing the edits wrote, and the state of a step keeps those runs where they lie, so
    /// that a command on a large drawing no longer writes and allocates a copy of the whole drawing at its end.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class UndoStepCostTests
    {
        private readonly ITestOutputHelper _output;

        public UndoStepCostTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static CadDocument Open(int entities) =>
            CadDocument.Open(
                new MemoryStream(new UTF8Encoding(false).GetBytes(BigDrawing.Text(entities))),
                "undo-cost.dxf"
            );

        // The drawing as an undo step keeps it: a save would put in what AutoCAD needs to open the file.
        private static byte[] Saved(CadDocument document)
        {
            var stream = new MemoryStream();
            BigDrawing.SaveState(document.Database, stream);
            return stream.ToArray();
        }

        private static string HandleOf(int index) => (0x100 + index).ToString("X");

        private static CadEditResult AddLine(CadDocument document, double y) =>
            document.ApplyEdit("LINE", null, s =>
                s.Append(s.Document.ModelSpace, new DxfLine(new GeoPoint3(0, y, 0), new GeoPoint3(10, y, 0)))
            );

        private static CadEditResult Move(CadDocument document, string handle, double dx) =>
            document.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, handle, "Move") }, s =>
                s.Document.FindEntity(handle).TransformBy(GeoTransform3.Translation(new GeoVector3(dx, 0, 0)))
            );

        private static CadEditResult Erase(CadDocument document, string handle) =>
            document.ApplyEdit("ERASE", new[] { new CadEditRecord(CadEditRecordKind.Erased, handle) }, s =>
                s.Document.FindEntity(handle).Erase()
            );

        /// <summary>The edits of one run: each kind a command makes, so that the kept states share and copy in every way.</summary>
        private static IEnumerable<Func<CadDocument, CadEditResult>> Edits()
        {
            yield return d => AddLine(d, -100);
            yield return d => Move(d, HandleOf(10), 5);
            yield return d => Erase(d, HandleOf(20));
            yield return d => CadLayerEditor.Add(d, "Fresh");
            yield return d => CadLayerEditor.SetColor(d, "Steel", 5);
            yield return d => CadLayerEditor.SetOn(d, "Notes", false);
            yield return d => AddLine(d, -200);
            yield return d => Move(d, HandleOf(30), -7);
            yield return d => CadLayerEditor.SetOn(d, "Notes", true);
            yield return d => d.ApplyEdit("LINES", null, s =>
                {
                    for (int i = 0; i < 3000; i++)
                    {
                        s.Append(
                            s.Document.ModelSpace,
                            new DxfLine(new GeoPoint3(0, -i, 0), new GeoPoint3(100 + i, -i, 0))
                        );
                    }
                });
            yield return d => Erase(d, HandleOf(40));
        }

        [Theory]
        [InlineData(3000, false)]
        [InlineData(3000, true)]
        [InlineData(60, false)]
        public void EveryStateKept_IsTheBytesTheDrawingSavedAs_WhenItWasKept_AndStaysSoAfterTheEditsThatFollow(
            int entities,
            bool large
        )
        {
            CadDocument document = Open(entities);

            if (large)
            {
                document.LargeDrawingLimit = 1;
            }

            Assert.True(AddLine(document, -1).Succeeded);
            var expected = new List<byte[]> { Saved(document) };
            var kept = new List<CadDocument.KeptState> { document.NewestKept };

            foreach (Func<CadDocument, CadEditResult> edit in Edits())
            {
                Assert.True(edit(document).Succeeded);
                expected.Add(Saved(document));
                kept.Add(document.NewestKept);
            }

            // Read last, all together: a state that shares the bytes of the drawing would show an edit made after it.
            for (int i = 0; i < kept.Count; i++)
            {
                byte[] unpacked = kept[i].Bytes.Unpack();
                Assert.Equal(expected[i].Length, unpacked.Length);
                Assert.True(
                    expected[i].SequenceEqual(unpacked),
                    "the state of step " + i + " is not what was saved then"
                );
                Assert.Equal(expected[i].Length, kept[i].Length);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UndoAndRedoThroughEveryStep_GiveBackTheDrawingByteForByte(bool large)
        {
            CadDocument document = Open(3000);

            if (large)
            {
                document.LargeDrawingLimit = 1;
            }

            var saved = new List<byte[]> { Saved(document) };

            foreach (Func<CadDocument, CadEditResult> edit in Edits())
            {
                Assert.True(edit(document).Succeeded);
                saved.Add(Saved(document));
            }

            for (int step = saved.Count - 2; step >= 0; step--)
            {
                Assert.True(document.Undo());
                Assert.True(saved[step].SequenceEqual(Saved(document)), "undo to step " + step);
            }

            for (int step = 1; step < saved.Count; step++)
            {
                Assert.True(document.Redo());
                Assert.True(saved[step].SequenceEqual(Saved(document)), "redo to step " + step);
            }

            // An edit after an undo goes on from the drawing read back, and its state is the bytes saved then too.
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(AddLine(document, -300).Succeeded);
            Assert.True(Saved(document).SequenceEqual(document.NewestKept.Bytes.Unpack()));
            Assert.True(document.Undo());
            Assert.True(saved[saved.Count - 3].SequenceEqual(Saved(document)));
        }

        /// <summary>
        /// A step of a drawing of 100 000 entities (7 MB as text) allocates no copy of the drawing: the thread of the edit
        /// allocated over 7 MB at the step before (the buffer the drawing was saved into), and the edit now allocates a small
        /// part of the drawing. Counted in bytes, so that a busy machine does not change it.
        /// </summary>
        [Fact]
        public void AStepOfALargeDrawing_AllocatesNoCopyOfTheDrawing()
        {
            CadDocument document = Open(100000);
            Assert.True(AddLine(document, -100).Succeeded);
            Assert.True(Move(document, HandleOf(10), 1).Succeeded);
            int size = document.NewestKept.Length;
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Assert.True(Move(document, HandleOf(11), 1).Succeeded);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            _output.WriteLine("a move of one entity in " + size + " bytes of text allocated " + allocated + " bytes");
            Assert.True(allocated < size / 8, allocated + " bytes allocated for a drawing of " + size + " bytes");
        }

        /// <summary>
        /// A thousand LIST commands that Esc ended, in a drawing of 100 000 entities, are a thousand steps of no edits (AutoCAD 2021
        /// makes one of every command) that keep no drawing: the state kept and the number of states held stay as they were, and
        /// the steps allocate less than one copy of the drawing's text between them, counted in bytes so that a busy machine does
        /// not change it. Measured: 1 000 LIST and Esc in 100 000 lines allocate 1.5 MB (this test, 1.5 KB a step); 1 000 LIST of a
        /// selected object in 300 000 lines take 0.05 to 0.08 ms each, as without the steps, and 2 to 9 KB each; the first step of the
        /// session keeps the drawing as it stood once, about 30 MB there, as the first edit does.
        /// </summary>
        [Fact]
        public void AThousandCommandsThatChangedNothing_KeepNoDrawing_AndAllocateLessThanOneCopyOfIt()
        {
            CadDocument document = Open(100000);
            var session = new CadCommandSession(document);
            Assert.True(AddLine(document, -100).Succeeded);
            session.Feed("LIST");
            session.Escape();
            CadDocument.KeptState kept = document.NewestKept;
            int held = document.KeptStateCount;
            int position = document.UndoPosition;
            int size = kept.Length;
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 1000; i++)
            {
                session.Feed("LIST");
                session.Escape();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            _output.WriteLine("1 000 LIST and Esc in " + size + " bytes of text allocated " + allocated + " bytes");
            Assert.Equal(position + 1000, document.UndoPosition);
            Assert.Same(kept, document.NewestKept);
            Assert.Equal(held, document.KeptStateCount);
            Assert.True(allocated < size, allocated + " bytes allocated for a drawing of " + size + " bytes");
        }

        private static double TwentyMoves(CadDocument document)
        {
            Assert.True(Move(document, HandleOf(1), 1).Succeeded);
            GC.Collect();
            var watch = System.Diagnostics.Stopwatch.StartNew();

            for (int i = 0; i < 20; i++)
            {
                Assert.True(Move(document, HandleOf(100 + i), 1).Succeeded);
            }

            return watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// Twenty edits of one entity each in a drawing of 200 000 entities (15 MB as text) take about as long as in one of 2 000:
        /// what a step costs beyond its own change is no longer the writing of the whole drawing (5 ms a step at 200 000 against
        /// 0.3 at 2 000 before, 90 to 190 ms a step in the maintainer's 185 MB DWG). The limit is four times the small drawing's
        /// time and 30 ms, best of three runs.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void TwentyEditsOfOneEntityEachInADrawingOfTwoHundredThousand_TakeAboutAsLongAsInOneOfTwoThousand()
        {
            var large = new List<double>();
            var small = new List<double>();

            for (int run = 0; run < 3; run++)
            {
                small.Add(TwentyMoves(Open(2000)));
                large.Add(TwentyMoves(Open(200000)));
            }

            _output.WriteLine(
                "20 edits in 2 000: "
                    + small.Min().ToString("0.0")
                    + " ms, in 200 000: "
                    + large.Min().ToString("0.0")
                    + " ms"
            );
            Assert.True(
                large.Min() < small.Min() * 4 + 30,
                "20 edits in 200 000 entities took "
                    + SpeedGuard.Describe(large)
                    + ", in 2 000 "
                    + SpeedGuard.Describe(small)
            );
        }

        /// <summary>
        /// The state of the second step of a drawing of 200 000 entities (15 MB as text) is packed in a small part of the time the
        /// first took: the drawing is packed once, in blocks, and the step has the blocks of the step before except for what it
        /// wrote anew (before, every step packed the whole drawing: 1.1 CPU-seconds on the maintainer's 185 MB DWG). The limit is
        /// a quarter of the first and 5 ms, best of three runs.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void TheSecondStepOfALargeDrawing_IsPackedInAQuarterOfTheTimeTheFirstTook()
        {
            var first = new List<double>();
            var second = new List<double>();

            for (int run = 0; run < 3; run++)
            {
                CadDocument document = Open(200000);
                Assert.NotNull(document.FindEntity(HandleOf(1)));
                GC.Collect();
                Assert.True(Move(document, HandleOf(1), 1).Succeeded);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                Assert.NotNull(document.NewestKept.Bytes);
                first.Add(watch.Elapsed.TotalMilliseconds);
                Assert.True(Move(document, HandleOf(2), 1).Succeeded);
                watch.Restart();
                Assert.NotNull(document.NewestKept.Bytes);
                second.Add(watch.Elapsed.TotalMilliseconds);
            }

            _output.WriteLine(
                "waiting for the first state "
                    + first.Min().ToString("0.0")
                    + " ms, the second "
                    + second.Min().ToString("0.0")
                    + " ms"
            );
            Assert.True(
                second.Min() < first.Min() / 4 + 5,
                "the second state waited " + SpeedGuard.Describe(second) + ", the first " + SpeedGuard.Describe(first)
            );
        }

        /// <summary>
        /// A save writes one run of the array between each pair of records edited since the array was read, so that after scattered
        /// edits one packed block has many parts: it is inflated once for all of them, not once for each (a reviewer's probe: 64 MB
        /// with a record of 200 bytes at every 65 KB inflated 4 156 MB and took 752 ms where the one run took 17 ms).
        /// </summary>
        [Fact]
        public void AStateWithManyRunsOfOneBlock_InflatesTheBlockOnce_AndUnpacksToTheBytesSaved()
        {
            var array = new byte[9 * 1024 * 1024 + 321];
            var random = new Random(11);

            for (int i = 0; i < array.Length; i++)
            {
                array[i] = (byte)(random.Next(3) + (i >> 10));
            }

            const int runs = 64;
            int step = array.Length / runs;
            var saved = new SavedSlices();
            var expected = new List<byte>();

            for (int r = 0; r < runs; r++)
            {
                int from = r * step;
                int count = r == runs - 1 ? array.Length - from : step;
                saved.Write(array, from, count);
                expected.AddRange(array.Skip(from).Take(count));
                var record = new byte[200];
                random.NextBytes(record);
                saved.Write(record, 0, record.Length);
                expected.AddRange(record);
            }

            saved.Complete();
            PackedDrawing packed = PackedDrawing.Pack(saved, false);
            int before = packed.BlocksInflated;
            byte[] unpacked = packed.Unpack();
            int inflated = packed.BlocksInflated - before;

            Assert.True(expected.SequenceEqual(unpacked));

            // The three blocks of the array, and the 64 records each packed for itself.
            Assert.Equal(3 + runs, inflated);
        }

        /// <summary>
        /// 160 entities moved at once, one in 1 200 of a drawing of 200 000 (15 MB as text, 90 KB between two of them), leave a
        /// state with 160 runs of the array between the records written anew, some 40 in each block of 4 MB: unpacking it takes
        /// about as long as unpacking the state before the move (every block inflated once), where each run inflated its block
        /// again (0.7 GB of it). The limit is three times the time of the state before and 30 ms, best of three runs.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void AStateAfter160ScatteredMoves_IsUnpackedInAboutTheTimeOfOneBeforeThem()
        {
            var before = new List<double>();
            var after = new List<double>();

            for (int run = 0; run < 3; run++)
            {
                CadDocument document = Open(200000);
                Assert.True(Move(document, HandleOf(1), 1).Succeeded);
                CadDocument.KeptState plain = document.NewestKept;
                Assert.NotNull(plain.Bytes);
                var records = Enumerable
                    .Range(0, 160)
                    .Select(i => new CadEditRecord(CadEditRecordKind.Transformed, HandleOf(2 + i * 1200), "Move"))
                    .ToArray();
                Assert.True(
                    document
                        .ApplyEdit("MOVE", records, s =>
                        {
                            foreach (CadEditRecord record in records)
                            {
                                s.Document.FindEntity(record.Handle)
                                    .TransformBy(GeoTransform3.Translation(new GeoVector3(1, 0, 0)));
                            }
                        })
                        .Succeeded
                );
                CadDocument.KeptState scattered = document.NewestKept;
                Assert.NotNull(scattered.Bytes);
                GC.Collect();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                byte[] one = plain.Bytes.Unpack();
                before.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart();
                byte[] two = scattered.Bytes.Unpack();
                after.Add(watch.Elapsed.TotalMilliseconds);
                Assert.True(one.Length > 0 && two.Length > 0);
            }

            _output.WriteLine(
                "unpacking the state before "
                    + before.Min().ToString("0.0")
                    + " ms, after 160 scattered moves "
                    + after.Min().ToString("0.0")
                    + " ms"
            );
            Assert.True(
                after.Min() < before.Min() * 3 + 30,
                "after the moves " + SpeedGuard.Describe(after) + ", before them " + SpeedGuard.Describe(before)
            );
        }
    }
}
