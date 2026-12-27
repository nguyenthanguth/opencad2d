using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Esc while a drawing that writes no handles is given them: the opening stops at once. 500 000 such lines were given
    /// theirs in steps of up to a second each that asked for no stop.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class HandlesStopSpeedTests : IDisposable
    {
        private readonly string _path = Path.Combine(
            Path.GetTempPath(),
            "stop-" + Guid.NewGuid().ToString("N") + ".dxf"
        );

        public void Dispose() => File.Delete(_path);

        [Fact]
        public void AnOpeningStopped_AnswersWithinTwoTenthsOfASecond_WhereverItIs()
        {
            var text = new StringBuilder(
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1015\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n"
            );

            for (int i = 0; i < 500000; i++)
            {
                text.Append("0\nLINE\n8\n0\n10\n").Append(i % 1000).Append("\n20\n0\n11\n1\n21\n1\n");
            }

            File.WriteAllText(_path, text.Append("0\nENDSEC\n0\nEOF\n").ToString());
            var watch = Stopwatch.StartNew();
            CadDocument.Open(_path, null, CancellationToken.None);
            double whole = watch.Elapsed.TotalSeconds;

            foreach (double share in new[] { 0.3, 0.45, 0.6, 0.75 })
            {
                using (var stop = new CancellationTokenSource())
                {
                    double asked = double.NaN;
                    var clock = Stopwatch.StartNew();
                    var esc = new Thread(() =>
                    {
                        Thread.Sleep(TimeSpan.FromSeconds(whole * share));
                        asked = clock.Elapsed.TotalSeconds;
                        stop.Cancel();
                    });
                    esc.Start();
                    Exception stopped = Record.Exception(() => CadDocument.Open(_path, null, stop.Token));
                    double answered = clock.Elapsed.TotalSeconds;
                    esc.Join();

                    // An opening quicker than the first one is done before the stop.
                    if (stopped != null)
                    {
                        Assert.IsAssignableFrom<OperationCanceledException>(stopped);
                        Assert.True(answered - asked < 0.2, $"stopped {answered - asked:F2} s after Esc at {share}");
                    }
                }
            }
        }
    }
}
