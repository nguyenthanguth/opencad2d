using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A stop asked while an old drawing, with no handles of its own, is being opened is heard within half a second.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class StopOfAnOldDrawingSpeedC53Tests
    {
        private const int Lines = 600000;

        // A DXF of R12 with no header, no tables and no handles, as one written by hand.
        private static string Write()
        {
            string path = Path.Combine(Path.GetTempPath(), "c53-r12-" + Guid.NewGuid().ToString("N") + ".dxf");
            var text = new StringBuilder("0\nSECTION\n2\nENTITIES\n");

            for (int i = 0; i < Lines; i++)
            {
                text.Append("0\nLINE\n8\n0\n10\n")
                    .Append(i % 1000)
                    .Append("\n20\n")
                    .Append(i / 1000)
                    .Append("\n30\n0\n11\n")
                    .Append(i % 1000 + 1)
                    .Append("\n21\n")
                    .Append(i / 1000)
                    .Append("\n31\n0\n");
            }

            File.WriteAllText(path, text.Append("0\nENDSEC\n0\nEOF\n").ToString());
            return path;
        }

        [Fact]
        public void AStopAtAnyMomentOfTheOpening_IsHeardAtOnce_AndTheNextOpeningIsWhole()
        {
            string path = Write();

            try
            {
                var clock = Stopwatch.StartNew();
                CadDocument.Open(path, null, CancellationToken.None);
                double whole = clock.Elapsed.TotalMilliseconds;
                double worst = 0.0;

                for (int k = 2; k <= 16; k += 2)
                {
                    GC.Collect();

                    using (var source = new CancellationTokenSource())
                    {
                        double asked = 0.0;
                        var watch = Stopwatch.StartNew();
                        int after = (int)(whole * k / 40);
                        var later = new Thread(() =>
                        {
                            Thread.Sleep(after);
                            asked = watch.Elapsed.TotalMilliseconds;
                            source.Cancel();
                        });
                        later.Start();

                        try
                        {
                            CadDocument.Open(path, null, source.Token);
                        }
                        catch (OperationCanceledException)
                        {
                            worst = Math.Max(worst, watch.Elapsed.TotalMilliseconds - asked);
                        }

                        later.Join();
                    }
                }

                Assert.True(
                    worst < 500.0,
                    "A stop was heard after " + worst + " ms; the opening takes " + whole + " ms."
                );
                CadDocument document = CadDocument.Open(path, null, CancellationToken.None);
                Assert.Equal(Lines, document.ModelSpace.Block.Count);
                Assert.All(document.ModelSpace.Block.Take(10), e => Assert.False(string.IsNullOrEmpty(e.Handle)));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
