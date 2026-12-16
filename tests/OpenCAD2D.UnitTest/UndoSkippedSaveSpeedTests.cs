using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An edit of a drawing opened from a DWG, with pointers to what the reader left out, kept for undo (fault und2): saving it
    /// for the undo list looked at every record of the drawing for those pointers, and the reading ahead that each edit asked
    /// for made an array of the whole drawing at once. In the DWG of 46 MB (185 MB as text) one line added took 82 ms and 200
    /// added one after the other 17.2 s and 14.7 GB (Append edits; through the MCP server's <c>add_line</c> 18.0 s and 36.8 GB);
    /// they take 1 ms each and 0.16 s and 0.1 GB now. The tests here time on the clock, so they run alone after the others.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class UndoSkippedSaveSpeedTests
    {
        private const int Edits = 50;
        private readonly ITestOutputHelper _output;

        public UndoSkippedSaveSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>
        /// Fifty lines added to a drawing of 200 000 entities (30 MB, with a dictionary that points at two objects left out) one
        /// after the other, each with the undo step it keeps and the drawing it reads ahead. The limit, 0.5 s, is each edit at
        /// 10 ms: with the base of this fault the 50 took 0.85 s (17 ms each) in every attempt, and they take 0.04 s now, at the
        /// best of three drawings.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void FiftyEditsOfALargeDrawingWithPointersToWhatTheDwgLeftOut_TakeUnderHalfASecond()
        {
            var runs = new List<double>();

            for (int attempt = 0; attempt < 3; attempt++)
            {
                CadDocument document = UndoSkippedSaveTests.Drawing(200000);
                Assert.True(UndoSkippedSaveTests.AddLine(document, -1).Succeeded);
                UndoSkippedSaveTests.WaitForReadAhead(document);
                GC.Collect();
                var watch = Stopwatch.StartNew();

                for (int i = 0; i < Edits; i++)
                {
                    Assert.True(UndoSkippedSaveTests.AddLine(document, i).Succeeded);
                }

                double seconds = watch.Elapsed.TotalSeconds;
                runs.Add(seconds);
                _output.WriteLine(
                    Edits + " edits took " + seconds.ToString("0.000", CultureInfo.InvariantCulture) + " s"
                );

                if (seconds < 0.5)
                {
                    return;
                }
            }

            Assert.Fail(
                Edits
                    + " edits of a drawing with skipped handles took "
                    + string.Join(", ", runs.ConvertAll(r => r.ToString("0.00", CultureInfo.InvariantCulture)))
                    + " s, the limit being 0.5 s"
            );
        }

        /// <summary>
        /// Ten edits a few milliseconds apart, as a script or the MCP makes them: the reading ahead of each is asked for, and the
        /// next edit comes before its 75 ms of quiet are over, so it does not begin. Before, each began at once and made an array
        /// of the whole drawing (8 of 9 steps were read, 20 000 entities). A pause of the machine of 75 ms or more between two edits
        /// lets the reading of the edit before it begin, as it should, so the readings allowed are the gaps of that length that
        /// were measured, and one more for the last edit, whose reading is made.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void TenEditsAFewMillisecondsApart_BeginNoReadingAheadButTheLast()
        {
            CadDocument document = UndoSkippedSaveTests.Drawing(20000);
            Assert.True(UndoSkippedSaveTests.AddLine(document, -1).Succeeded);
            UndoSkippedSaveTests.WaitForReadAhead(document);
            var clock = Stopwatch.StartNew();
            var at = new List<long>();

            for (int i = 0; i < 10; i++)
            {
                at.Add(clock.ElapsedMilliseconds);
                Assert.True(UndoSkippedSaveTests.AddLine(document, i).Succeeded);
                Thread.Sleep(5);
            }

            int allowed = 1;

            for (int i = 1; i < at.Count; i++)
            {
                if (at[i] - at[i - 1] >= 70)
                {
                    allowed++;
                }
            }

            UndoSkippedSaveTests.WaitForReadAhead(document);

            // The reading of an edit is for the step before it.
            var states = (List<CadDocument.KeptState>)UndoSkippedSaveTests.Field(document, "_states");
            int read = 0;

            for (int i = 2; i < states.Count - 1; i++)
            {
                if (states[i].Bytes.BlocksInflated > 0)
                {
                    read++;
                }
            }

            Assert.True(
                read <= allowed,
                read + " of " + (states.Count - 3) + " steps were read ahead, " + allowed + " allowed"
            );
        }

        /// <summary>
        /// An undo straight after an edit reads the drawing itself at once, and is not kept waiting for the quiet spell of the
        /// reading ahead (75 ms) or for a reading not begun. It guards that wait; it is not red on the base of this fault, where
        /// the reading began at once. The limit, 50 ms for a drawing of 2 000 entities, is at the best of three tries.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void AnUndoStraightAfterAnEdit_IsNotKeptWaitingForTheReadingAhead()
        {
            CadDocument document = UndoSkippedSaveTests.Drawing(2000);
            Assert.True(UndoSkippedSaveTests.AddLine(document, -1).Succeeded);
            UndoSkippedSaveTests.WaitForReadAhead(document);
            byte[] before = UndoSkippedSaveTests.Saved(document);
            double best = double.MaxValue;

            for (int attempt = 0; attempt < 3 && best >= 50; attempt++)
            {
                Assert.True(UndoSkippedSaveTests.AddLine(document, attempt).Succeeded);
                var watch = Stopwatch.StartNew();
                Assert.True(document.Undo());
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
                Assert.True(System.Linq.Enumerable.SequenceEqual(before, UndoSkippedSaveTests.Saved(document)));
            }

            Assert.True(best < 50, "the undo took " + best + " ms at its best of three");
        }
    }
}
