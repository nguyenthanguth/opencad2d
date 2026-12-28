using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The leaders that come out of a block: their horizontal (211) is a direction from a reference scaled by 2 or by 0.5 too,
    /// as AutoCAD 2021 wrote it in its console.
    /// </summary>
    public sealed class LeaderTiesOfManyAndScaledTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c50-" + Guid.NewGuid().ToString("N"));

        public LeaderTiesOfManyAndScaledTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        // The group 211 and 221 of the one leader of model space, as the DXF of the drawing writes them.
        private string Level(CadDocument document)
        {
            string path = Path.Combine(_folder, "level.dxf");
            document.SaveAs(path);
            string[] lines = File.ReadAllLines(path);
            string handle = document.ModelSpace.Block.OfType<DxfLeader>().Single(l => !l.IsErased).Handle;
            int at = Enumerable
                .Range(0, lines.Length / 2)
                .Select(i => i * 2)
                .Single(i => lines[i].Trim() == "0" && lines[i + 1].Trim() == "LEADER" && Code(i, "5") == handle);

            string Code(int from, string code)
            {
                for (int i = from + 2; i + 1 < lines.Length && lines[i].Trim() != "0"; i += 2)
                {
                    if (lines[i].Trim() == code)
                    {
                        return lines[i + 1].Trim();
                    }
                }

                return null;
            }

            double Number(string code, double fallback) =>
                Code(at, code) is string text ? double.Parse(text, CultureInfo.InvariantCulture) : fallback;

            return FormattableString.Invariant($"{Number("211", 1.0):0.###}, {Number("221", 0.0):0.###}");
        }

        [Theory]
        [InlineData("EXPLODE", "2")]
        [InlineData("EXPLODE", "0.5")]
        [InlineData("INSERT *", "2")]
        public void ABlockNoteLeaderScaled_HasADirectionForItsHorizontal(string how, string scale)
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "leader.dxf"));
            Run(session, "CIRCLE", P(0, 0), "2");
            Run(session, "-BLOCK", "MARK", "0,0", "ALL", Enter);
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, Enter, "Block", "MARK", "25,20", "1", "1", "0");
            Run(session, "-BLOCK", "M", "0,0", "ALL", Enter);

            if (how == "EXPLODE")
            {
                Run(session, "-INSERT", "M", "100,100", scale, scale, "0");
                DxfBlockReference insert = session
                    .Document.ModelSpace.Block.OfType<DxfBlockReference>()
                    .Single(b => !b.IsErased);
                Run(session, "EXPLODE", new[] { insert.Handle }, Enter);
            }
            else
            {
                Run(session, "-INSERT", "*M", "100,100", scale, "0");
            }

            Assert.Equal("1, 0", Level(session.Document));
        }
    }

    /// <summary>Exploding a block of many leaders takes time as their number grows, not as its square.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LeaderTiesOfManySpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static long Exploded(int count)
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "leader.dxf"));
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            string[] pair = session.Document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();
            Run(session, "-ARRAY", pair, Enter, "R", "1", count.ToString(CultureInfo.InvariantCulture), "100");
            Run(session, "-BLOCK", "K", "0,0", "ALL", Enter);
            Run(session, "-INSERT", "K", "0,0", "1", "1", "0");
            DxfBlockReference insert = session
                .Document.ModelSpace.Block.OfType<DxfBlockReference>()
                .Single(b => !b.IsErased);
            var clock = Stopwatch.StartNew();
            Run(session, "EXPLODE", new[] { insert.Handle }, Enter);
            clock.Stop();
            Assert.Equal(
                count,
                session.Document.ModelSpace.Block.OfType<DxfLeader>().Count(l => !l.IsErased && l.Annotation != null)
            );
            return clock.ElapsedMilliseconds;
        }

        // Each leader's note was looked for among all of the block: 1 000 leaders took 0.46 s and 4 000 took 5 s. Placed at
        // once, 4 000 take 1 s.
        [Fact]
        [Trait("Category", "Timing")]
        public void FourTimesTheLeaders_DoNotTakeSixteenTimesTheTime()
        {
            Exploded(250);
            long small = Exploded(1000);
            long large = Exploded(4000);
            Assert.True(large < 7 * Math.Max(small, 150), $"1 000 leaders: {small} ms, 4 000: {large} ms");
        }
    }
}
