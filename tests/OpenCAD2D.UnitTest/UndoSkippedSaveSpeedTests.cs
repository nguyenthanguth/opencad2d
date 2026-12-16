using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An edit of a drawing opened from a DWG, with pointers to what the reader left out, kept for undo (fault und2): saving it
    /// for the undo list looked at every record of the drawing for those pointers, and the reading ahead that each edit asked
    /// for made an array of the whole drawing at once, so that 200 edits one after the other of the maintainer's 185 MB drawing
    /// took 17 s and allocated 14.7 GB; each takes a few milliseconds now.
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
        /// Fifty lines added to a drawing of 200 000 entities (30 MB) one after the other, each with the undo step it keeps and
        /// the drawing it reads ahead. The limit, 0.5 s, is each edit at 10 ms: it took 2.3 s before (45 ms each), and 0.12 s now,
        /// at the best of three drawings.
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
    }
}
