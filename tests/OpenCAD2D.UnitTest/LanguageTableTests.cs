using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The tables that remember where a line came from, taken hard: many threads at once, what they hold on to, the lines of
    /// a prompt of several lines, and texts held long that must still follow a change of language.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LanguageTableTests
    {
        public LanguageTableTests()
        {
            LanguageTables.Add();
            CadTexts.Add("en", LanguageTables.Bytes("{\"test.two-lines\":\"One {0}\\nTwo {0}\"}"));
            CadTexts.Add("vi", LanguageTables.Bytes("{\"test.two-lines\":\"Một {0}\\nHai {0}\"}"));
        }

        private static readonly CadLanguage Vietnamese = CadLanguage.Find("vi");

        private static CadLanguage Marked()
        {
            LanguageCommandTests.Values(string.Empty); // Loads the marked words of the commands.
            return CadLanguage.Find("zh-CN");
        }

        private static CadCommandSession Session(CadDocument document = null) =>
            new CadCommandSession(document ?? Blank(), CadCommandRegistry.CreateDefault());

        // Lines written in some history, which push older ones out of the lines held.
        private static void Written(int count)
        {
            for (int i = 0; i < count; i++)
            {
                CadTexts.Keep(CadTexts.Format("cmd.common.unknown-command", i));
            }
        }

        private static void Collect()
        {
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }

        [Fact]
        public void TheLinesOfAPromptOfSeveralLinesEachFollowAChange()
        {
            string prompt = CadTexts.Join(CadTexts.Get("test.first"), "\n [Undo]:");
            string[] lines = CadTexts.SplitLines(prompt);

            Assert.Equal(new[] { "Specify first point", " [Undo]:" }, lines);
            Assert.Equal("Chỉ điểm đầu", CadTexts.In(lines[0], Vietnamese));
            Assert.Equal(" [Undo]:", CadTexts.In(lines[1], Vietnamese));
            Assert.Same(lines[0], CadTexts.In(lines[0], CadLanguage.English));

            // A sentence of two lines of its own.
            string[] two = CadTexts.SplitLines(CadTexts.Format("test.two-lines", 7));
            Assert.Equal("Một 7", CadTexts.In(two[0], Vietnamese));
            Assert.Equal("Hai 7", CadTexts.In(two[1], Vietnamese));

            // A line put into another sentence, or joined to, is its words and not what remembers them.
            Assert.Equal("Two 7 in Layer", CadTexts.Format("test.in", two[1], "Layer"));
            Assert.Equal("Hai 7 5,5", CadTexts.In(CadTexts.Join(two[1], " 5,5"), Vietnamese));
            Assert.Equal(
                "Layer chứa Hai 7",
                CadTexts.In(CadTexts.Format("test.in", two[1], "Layer"), Vietnamese).Replace("Lớp", "Layer")
            );
        }

        // The tail of a routine's line split again and again, as (command ...) and (princ "a\nb") in a loop make it.
        private static string Split(int times)
        {
            string tail = CadTexts.Join(CadTexts.Get("test.first"), " ");

            for (int i = 0; i < times; i++)
            {
                string[] lines = CadTexts.SplitLines(CadTexts.Join(tail, "a\nb"));
                tail = lines[lines.Length - 1];
            }

            return tail;
        }

        [Fact]
        public void LinesSplitOnAndOnHoldNoEarlierLines()
        {
            Split(2000);
            Collect();
            long before = GC.GetTotalMemory(true);
            string tail = Split(100_000);
            Collect();
            long held = GC.GetTotalMemory(true) - before;

            Assert.InRange(held, long.MinValue, 5_000_000);
            Assert.Same(tail, CadTexts.In(tail, CadLanguage.English));
            Assert.Equal("b", CadTexts.In(tail, Vietnamese));
        }

        private readonly struct Holding
        {
            public Holding(object held) => Held = held;

            public readonly object Held;

            public override string ToString() => "held";
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference[] MadeOfAStruct()
        {
            var first = new object();
            var second = new object();
            string one = CadTexts.Keep(CadTexts.Format("cmd.common.unknown-command", new Holding(first)));
            string two = CadTexts.Keep(
                CadTexts.Format("cmd.common.unknown-command", new KeyValuePair<string, object>("a", second))
            );
            Assert.Contains("held", one);
            return new[] { new WeakReference(first), new WeakReference(second) };
        }

        [Fact]
        public void AStructPutIntoASentenceIsNotHeld()
        {
            WeakReference[] held = MadeOfAStruct();
            Collect();

            Assert.False(held[0].IsAlive);
            Assert.False(held[1].IsAlive);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference[] DrawnAndClosed()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            foreach (string input in new[] { "0,0", "10,0", "10,10", "" })
            {
                if (!session.IsRunning)
                {
                    session.Start("LINE");
                }

                session.Feed(input);
            }

            session.Start("CIRCLE");
            session.Feed("0,0");
            session.Feed("5");
            session.Start("ERASE");
            session.Feed("ALL");
            session.Feed("");
            session.Start("LINE"); // A prompt left waiting.
            CadTexts.In(session.PromptText, CadLanguage.English); // Shown on the screen.

            foreach (string line in session.History)
            {
                CadTexts.In(line, CadLanguage.English);
            }

            return new[] { new WeakReference(document), new WeakReference(session) };
        }

        [Fact]
        public void ADrawingClosedIsNotHeldByWhatItsLinesRemember()
        {
            WeakReference[] held = DrawnAndClosed();
            Collect();

            Assert.False(held[0].IsAlive);
            Assert.False(held[1].IsAlive);
        }

        [Fact]
        public void TheHistoryOfASecondDrawingFollowsAChangeAfterThePromptsOfTheFirst()
        {
            CadLanguage marked = Marked();
            CadCommandSession second = Session();
            second.Start("CIRCLE");
            second.Feed("abc");
            second.Escape();
            CadCommandSession first = Session();

            for (int i = 0; i < 100; i++)
            {
                first.Start("CIRCLE");
                first.Feed("abc");
                first.Escape();
            }

            Assert.All(second.History.Where(l => l.Length > 0), line =>
                Assert.Contains("⟦", CadTexts.In(line, marked))
            );
        }

        [Fact]
        public void AMessageOfADialogFollowsAChangeAfterAHundredThousandLines()
        {
            CadLanguage marked = Marked();
            string message = CadTexts.Format("cmd.common.unknown-command", "DIALOG");
            Assert.Same(message, CadTexts.In(message, CadLanguage.English));

            Written(100_000);

            Assert.Contains("⟦", CadTexts.In(message, marked));
        }

        [Fact]
        public void TheRowOfAllTheSelectedFollowsAChangeAfterAHundredThousandLines()
        {
            CadLanguage marked = Marked();
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Start("LINE");
            session.Feed("0,0");
            session.Feed("10,0");
            session.Feed("");
            session.Start("CIRCLE");
            session.Feed("0,0");
            session.Feed("5");
            string[] handles = document.Database.ModelSpace.Cast<DxfEntity>().Select(e => e.Handle).ToArray();
            string all = CadProperties.Kinds(document, handles)[0].Label;
            Assert.StartsWith("All", all);

            // The list is dropped down only later.
            Written(100_000);

            Assert.Contains("⟦", CadTexts.In(all, marked));
        }

        [Fact]
        public void WhatWasLostInReadingFollowsAChangeAfterAHundredThousandLines()
        {
            CadLanguage marked = Marked();
            var words = new StringBuilder("{");

            foreach (string key in new[] { "objects-of-could-not-be-read", "objects-lost-on-save" })
            {
                words.Append("\"error.read-loss." + key + ".one\":\"⟦{0} {1} {2}⟧\",");
                words.Append("\"error.read-loss." + key + ".other\":\"⟦{0} {1} {2}⟧\",");
            }

            words.Append("\"error.read-loss.the-solids-of\":\"⟦{0}⟧\"}");
            CadTexts.Add("zh-CN", LanguageTables.Bytes(words.ToString()));

            IReadOnlyList<string> lost = CadReadLoss.Sentences(
                new[] { ("ACDSDATA", ""), ("THING", "its type is not read yet") },
                2,
                "a.dwg"
            );
            Assert.NotEmpty(lost);

            // The drawing holds them; RECOVER and a host ask for them later.
            Written(100_000);

            Assert.All(lost, line => Assert.Contains("⟦", CadTexts.In(line, marked)));
        }

        private static readonly Regex Ids = new Regex("T[0-9]+N[0-9]+E", RegexOptions.CultureInvariant);

        [Fact]
        [Trait("Category", "Timing")]
        public void ThreadsThatMakeClaimAskAndChangeTheLanguageNeverMixTexts()
        {
            CadLanguage marked = Marked();
            CadLanguage[] languages = { CadLanguage.English, marked, Vietnamese };
            var made = new (string Id, string Line)[512];
            var failures = new List<string>();
            var time = Stopwatch.StartNew();
            CadLanguage screen = CadTexts.Screen;
            int shown = 0;

            void Fail(string what)
            {
                lock (failures)
                {
                    failures.Add(what);
                }
            }

            // Every id in the text shown is the id the line was made with.
            void Check(string id, string line, CadLanguage language)
            {
                string said = CadTexts.In(line, language);
                Interlocked.Increment(ref shown);
                MatchCollection found = Ids.Matches(said);

                if (found.Count == 0 || found.Cast<Match>().Any(m => m.Value != id))
                {
                    Fail(id + " in " + language.Tag + ": " + said);
                }
            }

            void Make(int thread)
            {
                var random = new Random(thread);

                for (int i = 0; time.Elapsed.TotalSeconds < 4; i++)
                {
                    string id = "T" + thread + "N" + i + "E";
                    string line;

                    switch (random.Next(6))
                    {
                        case 0:
                            line = CadTexts.Format("cmd.common.unknown-command", id);
                            break;
                        case 1:
                            line = CadTexts.Join(CadTexts.Format("cmd.common.unknown-command", id), " ", "x");
                            break;
                        case 2:
                            line = CadTexts.Plural("test.found", 2 + random.Next(3), id);
                            break;
                        case 3:
                            line = CadTexts.Prompt("test.zoom", "[" + id + "]", "<1>");
                            break;
                        case 4:
                            string[] lines = CadTexts.SplitLines(CadTexts.Format("test.two-lines", id));
                            line = lines[random.Next(2)];
                            break;
                        default:
                            // A text of a window: the weak table.
                            line = CadTexts.Format("test.in", id, CadTexts.Get("test.plain"));
                            break;
                    }

                    if (random.Next(2) == 0)
                    {
                        CadTexts.Keep(line);
                    }

                    Check(id, line, languages[random.Next(languages.Length)]);
                    made[random.Next(made.Length)] = (id, line);
                }
            }

            void Ask(int thread)
            {
                var random = new Random(thread);

                while (time.Elapsed.TotalSeconds < 4)
                {
                    (string Id, string Line) one = made[random.Next(made.Length)];
                    // A tuple may be read while it is written: its line says its own id.
                    string line = one.Line;

                    if (line == null)
                    {
                        continue;
                    }

                    Check(Ids.Match(line).Value, line, languages[random.Next(languages.Length)]);
                    object words = CadTexts.SourceOf(line);
                    CadTexts.Recall(words);

                    if (random.Next(100) == 0)
                    {
                        CadTexts.Lasting(line);
                    }
                }
            }

            void Change()
            {
                int held = CadTexts.LinesHeld;

                for (int i = 0; time.Elapsed.TotalSeconds < 4; i++)
                {
                    CadTexts.Screen = languages[i % languages.Length];
                    CadTexts.Line("test.number", 1.0);

                    if (i % 20 == 0 && i < 400)
                    {
                        CadTexts.LinesHeld = held + i;
                    }

                    Thread.Sleep(5);
                }
            }

            var threads = new List<Thread>();

            for (int t = 0; t < 4; t++)
            {
                int thread = t;
                threads.Add(new Thread(() => Guarded(() => Make(thread))));
                threads.Add(new Thread(() => Guarded(() => Ask(thread + 100))));
            }

            threads.Add(new Thread(() => Guarded(Change)));

            void Guarded(Action work)
            {
                try
                {
                    work();
                }
                catch (Exception exception)
                {
                    Fail(exception.ToString());
                }
            }

            try
            {
                threads.ForEach(t => t.Start());
                Assert.All(threads, t => Assert.True(t.Join(TimeSpan.FromSeconds(60)), "A thread never ended."));
            }
            finally
            {
                CadTexts.Screen = screen;
            }

            Assert.Empty(failures.Take(5));
            Assert.True(shown > 1000, shown.ToString());
        }
    }
}
