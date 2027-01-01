using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What it costs to remember where a line of the command line came from: nothing of it in the weak table, and still every
    /// line of a history, the prompt that waits and a text shown once follow a change of language.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LanguageMemoryTests
    {
        private static CadLanguage Marked()
        {
            LanguageCommandTests.Values(string.Empty); // Loads the marked words of the commands.
            return CadLanguage.Find("zh-CN");
        }

        private static CadCommandSession Session() =>
            new CadCommandSession(Blank(), CadCommandRegistry.CreateDefault());

        // A circle drawn and a few refusals: prompts, answers joined to them and messages.
        private static void Commands(CadCommandSession session)
        {
            session.Start("CIRCLE");
            session.Feed("0,0");
            session.Feed("abc");
            session.Feed("5");
            session.Start("MOVE");
            session.Escape();
            session.Start("NOSUCHCOMMAND");
        }

        // Texts of the command line that nobody holds, as previews and a long script make them.
        private static void Churn(int count)
        {
            for (int i = 0; i < count; i++)
            {
                CadTexts.Format("cmd.common.unknown-command", i);
            }
        }

        private static bool InTheWeakTable(string text)
        {
            object table = typeof(CadTexts)
                .GetField("Sources", BindingFlags.NonPublic | BindingFlags.Static)
                .GetValue(null);
            return (bool)table.GetType().GetMethod("TryGetValue").Invoke(table, new object[] { text, null });
        }

        [Fact]
        public void NoLineOfACommandIsAnEntryOfTheWeakTable()
        {
            CadCommandSession session = Session();
            Commands(session);
            session.Start("LINE");

            Assert.Contains(session.History, CadTexts.HasSource);
            Assert.DoesNotContain(session.History.Concat(new[] { session.PromptText }), InTheWeakTable);
        }

        [Fact]
        public void TheHistoryAndThePromptThatWaitsFollowAChangeAfterAHundredThousandOtherTexts()
        {
            CadLanguage marked = Marked();
            CadCommandSession session = Session();
            Commands(session);
            session.Start("LINE");
            // Those the marked words change: the marks are on the commands' own sentences.
            string[] said = session.History.Where(line => CadTexts.In(line, marked).Contains("⟦")).ToArray();

            Churn(100_000);

            // The window asks the session for the prompt again at a change of language.
            Assert.True(said.Length >= 5);
            Assert.All(said, line => Assert.Contains("⟦", CadTexts.In(line, marked)));
            Assert.Contains("⟦", CadTexts.In(session.PromptText, marked));
            Assert.All(said, line => Assert.Same(line, CadTexts.In(line, CadLanguage.English)));
        }

        [Fact]
        public void ATextShownOnceFollowsAChangeAfterAHundredThousandLines()
        {
            CadLanguage marked = Marked();
            string label = CadTexts.Format("cmd.common.unknown-command", "X");
            Assert.Same(label, CadTexts.In(label, CadLanguage.English));

            Churn(100_000);

            Assert.Contains("⟦", CadTexts.In(label, marked));
        }

        [Fact]
        public void APromptShownInADrawingLeftForAnotherIsStillTranslated()
        {
            CadLanguage marked = Marked();
            CadCommandSession left = Session();
            left.Start("LINE");
            string prompt = left.PromptText;
            Assert.Same(prompt, CadTexts.In(prompt, CadLanguage.English)); // The screen shows it.

            CadCommandSession other = Session();

            for (int i = 0; i < 20; i++)
            {
                Commands(other);
            }

            Churn(100_000);

            Assert.Contains("⟦", CadTexts.In(left.PromptText, marked));
        }

        [Fact]
        public void AnAnswerGivenLongAfterItsPromptStillFollowsAChange()
        {
            CadLanguage marked = Marked();
            CadCommandSession session = Session();
            session.Start("LINE");

            // Another drawing's prompts and texts nobody holds, as while this one is left waiting.
            CadCommandSession other = Session();

            for (int i = 0; i < 20; i++)
            {
                Commands(other);
            }

            Churn(100_000);
            Assert.True(session.Feed("0,0"));

            Assert.Contains("⟦", CadTexts.In(session.History[session.History.Count - 1], marked));
        }

        [Fact]
        public async Task LinesClaimedFromManyThreadsAtOnceAreTheirOwnInEveryLanguage()
        {
            CadLanguage marked = Marked();
            int english = 0;
            Task[] tasks = Enumerable
                .Range(0, 8)
                .Select(t =>
                    Task.Run(() =>
                    {
                        for (int i = 0; i < 5000; i++)
                        {
                            string said = "T" + t + "N" + i + "E";
                            string line = CadTexts.Keep(
                                CadTexts.Join(CadTexts.Format("cmd.common.unknown-command", said), " ", "x")
                            );
                            string shown = CadTexts.In(line, marked);
                            Assert.Contains(said, shown);
                            Assert.EndsWith(" x", shown);

                            if (!shown.Contains("⟦"))
                            {
                                Interlocked.Increment(ref english);
                            }
                        }
                    })
                )
                .ToArray();

            await Task.WhenAll(tasks);

            // A thread put aside between making a line and claiming it may lose it to the others: it stays English.
            Assert.InRange(english, 0, 400);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference[] ClaimAndDrop(int count)
        {
            var first = new WeakReference[2];

            for (int i = 0; i < count; i++)
            {
                string line = CadTexts.Keep(CadTexts.Format("cmd.common.unknown-command", i));

                if (i < 2)
                {
                    first[i] = new WeakReference(line);
                }
            }

            return first;
        }

        private static long Settled()
        {
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            return GC.GetTotalMemory(true);
        }

        [Fact]
        public void AMillionLinesClaimedLeaveOnlyTheLastOfThemBehind()
        {
            ClaimAndDrop(CadTexts.LinesHeld * 2);
            long before = Settled();
            WeakReference[] first = ClaimAndDrop(1_000_000);
            long after = Settled();

            Assert.False(first[0].IsAlive);
            Assert.False(first[1].IsAlive);

            // A line held costs more than 100 bytes, a million 100 MB.
            Assert.InRange(after - before, long.MinValue, 10_000_000);
        }

        [Fact]
        public void AWindowThatKeepsMoreLinesHasMoreOfThemHeld()
        {
            CadLanguage marked = Marked();
            int held = CadTexts.LinesHeld;
            string old = CadTexts.Keep(CadTexts.Format("cmd.common.unknown-command", "OLD"));

            CadTexts.LinesHeld = held + 1000;
            CadTexts.LinesHeld = 10; // It only grows.

            for (int i = 0; i < held + 500; i++)
            {
                CadTexts.Keep(CadTexts.Format("cmd.common.unknown-command", i));
            }

            Assert.Equal(held + 1000, CadTexts.LinesHeld);
            Assert.Contains("⟦", CadTexts.In(old, marked));
        }

        [Fact]
        public void ClaimedLinesAreHeldInTurnTheLastOfThemAndNoMore()
        {
            CadLanguage marked = Marked();
            string first = CadTexts.Keep(CadTexts.Format("cmd.common.unknown-command", "FIRST"));
            Assert.Contains("⟦", CadTexts.In(first, marked));

            for (int i = 1; i < CadTexts.LinesHeld; i++)
            {
                CadTexts.Keep(CadTexts.Format("cmd.common.unknown-command", i));
            }

            Churn(100_000);
            Assert.Contains("⟦", CadTexts.In(first, marked));

            CadTexts.Keep(CadTexts.Format("cmd.common.unknown-command", "LAST"));
            Assert.Same(first, CadTexts.In(first, marked));
        }

        // The whole of a list kept, as a history keeps its lines: the time of one run in milliseconds.
        private static double Kept(Func<int, string> line)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            var kept = new List<string>();
            var timer = Stopwatch.StartNew();

            for (int i = 0; i < 100_000; i++)
            {
                kept.Add(line(i));
            }

            timer.Stop();
            GC.KeepAlive(kept);
            return timer.Elapsed.TotalMilliseconds;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AHundredThousandLinesOfFormatCostLittleMoreThanStringFormat()
        {
            var made = new List<double>();
            var plain = new List<double>();

            for (int run = 0; run < 9; run++)
            {
                plain.Add(Kept(i => string.Format(CultureInfo.InvariantCulture, "X = {0}  Y = {1:0.0000}", i, 2.5)));
                made.Add(Kept(i => CadTexts.Format("cmd.test.point", i, 2.5)));
            }

            double ratio = made.OrderBy(t => t).ElementAt(4) / plain.OrderBy(t => t).ElementAt(4);

            Assert.True(
                ratio < RatioLimit,
                "Format took "
                    + ratio.ToString("0.00", CultureInfo.InvariantCulture)
                    + " times string.Format ("
                    + SpeedGuard.Describe(made)
                    + " for "
                    + SpeedGuard.Describe(plain)
                    + ")."
            );
        }

        private const double RatioLimit = 1.5;
    }
}
