using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Commands ended in every way with transactions open, and code that runs beside a tool that waits.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class EndingReviewTests
    {
        private static double[] Drawn(CadCommandSession session) =>
            session
                .Document.Database.ModelSpace.OfType<DxfLine>()
                .Where(l => !l.IsErased)
                .Select(l => l.StartPoint.Y)
                .OrderBy(y => y)
                .ToArray();

        private static void Tab(CadCommandSession session) => session.EndCommands(CadEndReason.LayoutTab);

        private static void Cancel(CadCommandSession session) => session.EndCommands(CadEndReason.Cancel);

        private static void Close(CadCommandSession session)
        {
            Tab(session);
            CadCodeHost.DocumentClosed?.Invoke(session.Document);
        }

        // A transaction of code that is no part of the command, held across its end: a tool's window keeps a drawing opened
        // in the background.
        [Fact]
        public void ATransactionOfOtherCode_HeldWhileAToolWaits_IsNotTheCommandsToAbort()
        {
            CadCommandSession session = null;
            Database other = null;
            Transaction held = null;

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    session.Feed("WWAIT");
                },
                () =>
                {
                    other = new Database(true, true);
                    held = other.TransactionManager.StartTransaction();
                    SampleTool.Looping.Draw(other, held, 5);
                },
                () => Tab(session),
                () => { },
                () =>
                {
                    held.Commit();
                    held.Dispose();
                    other.Dispose();
                    Assert.Null(ToolRun.Current);
                }
            );
        }

        // The tool's own run is found again after a question, so that ending the command aborts what it started either side.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TransactionsStartedBeforeAndAfterAQuestion_AreAbortedWithTheCommand(bool window)
        {
            CadCommandSession session = null;
            var steps = new List<Action>
            {
                () =>
                {
                    session = Tool.Session();
                    session.Feed("WLOOP");
                },
                () => session.Feed("B"),
                () => session.Feed("D1"),
                () => session.Feed("B"),
                () => session.Feed("D2"),
                () => Tab(session),
                () => { },
                () =>
                {
                    Assert.False(session.IsRunning);
                    Assert.Equal(0, CadCodeRun.Threads);
                    Assert.Empty(Drawn(session));
                    Assert.Equal(
                        0,
                        DatabaseServices.Database.Of(session.Document).TransactionManager.NumberOfActiveTransactions
                    );
                },
            };
            Play(window, steps);
        }

        private static void Play(bool window, List<Action> steps)
        {
            if (window)
            {
                WindowTests.InWindow(steps.ToArray());
            }
            else
            {
                steps.ForEach(step => step());
            }
        }

        // A transaction left open joins the command's step; U takes it back with what was written into it later.
        [Theory]
        [InlineData(true, "B|L|U")]
        [InlineData(true, "B|L|button|U")]
        [InlineData(true, "D|button|B|L|button|esc|U")]
        [InlineData(true, "B|D|L|U")]
        [InlineData(true, "B|B|D|L|U")]
        [InlineData(false, "B|B|D|L|U")]
        public void WhatIsLeftOpen_CanStillBeUndone(bool window, string what)
        {
            CadCommandSession session = null;
            var steps = new List<Action>
            {
                () =>
                {
                    session = Tool.Session();
                    CadCodeHost.ActiveSession = () => session;
                    session.Feed("WLOOP");
                },
            };
            double y = 1;

            foreach (string word in what.Split('|'))
            {
                string typed = word == "D" ? "D" + y++ : word;
                double at = word == "button" ? y++ : 0;
                steps.Add(() =>
                {
                    if (word == "button")
                    {
                        SampleTool.Looping.Button(at);
                    }
                    else if (word == "esc")
                    {
                        session.Escape();
                    }
                    else if (word != "U")
                    {
                        session.Feed(typed);
                    }
                });
                steps.Add(() => { });
            }

            steps.Add(() =>
            {
                CadCodeHost.ActiveSession = null;

                // CanUndo says no until a command starts where a transaction was left open: U is typed whatever it says.
                for (int i = 0; i == 0 || (i < 10 && session.Document.CanUndo); i++)
                {
                    session.Feed("U");
                }

                Assert.True(Drawn(session).Length == 0, string.Join(" | ", session.History));
                Assert.False(session.Document.CanUndo);
            });
            Play(window, steps);
        }

        // Other code's transaction started inside the tool's goes with it, and says why as the tool's own does.
        [Fact]
        public void ATransactionNestedInTheOnesEnded_IsToldWhy()
        {
            CadCommandSession session = null;
            Transaction inner = null;

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    CadCodeHost.ActiveSession = () => session;
                    session.Feed("WLOOP");
                },
                () => session.Feed("B"),
                () => inner = DatabaseServices.Database.Of(session.Document).TransactionManager.StartTransaction(),
                () => Tab(session),
                () => { },
                () =>
                {
                    CadCodeHost.ActiveSession = null;
                    var refused = Assert.Throws<Runtime.Exception>(() => inner.Commit());
                    Assert.Equal(Runtime.ErrorStatus.NotOpenForWrite, refused.ErrorStatus);
                    inner.Dispose();
                }
            );
        }

        // What an object's events will be raised through: on the thread that made the call, once it has crossed back.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WhatIsToldDuringAChange_IsRaisedOnTheToolsThread_BeforeTheCallReturns(bool window)
        {
            var said = new List<string>();
            CadCommandSession session = null;
            SampleTool.Looping.Hook = () =>
            {
                Database db = ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument.Database;
                int tool = Environment.CurrentManagedThreadId;
                string Here() => Environment.CurrentManagedThreadId == tool ? "tool" : "other";
                db.Tell(() => said.Add("outside " + Here()));
                db.OnOwner(() =>
                {
                    db.OnOwner(() => db.Tell(() => said.Add("told " + Here())));
                    said.Add("changed");
                });
                said.Add("returned");
            };
            Play(
                window,
                new List<Action>
                {
                    () =>
                    {
                        session = Tool.Session();
                        session.Feed("WHOOK");
                    },
                    () => { },
                    () =>
                    {
                        Assert.False(session.IsRunning, string.Join(" | ", session.History));
                        Assert.Equal(new[] { "outside tool", "changed", "told tool", "returned" }, said);
                    },
                }
            );
        }

        // What a drawing should show: the lines committed, and those of each transaction open.
        private sealed class Expected
        {
            public readonly List<double> Kept = new List<double>();
            public readonly Stack<List<double>> Open = new Stack<List<double>>();
            public bool Running;
            public bool Closed;

            public void Add(double y) => (Open.Count > 0 ? Open.Peek() : Kept).Add(y);

            public void Commit()
            {
                List<double> done = Open.Pop();
                (Open.Count > 0 ? Open.Peek() : Kept).AddRange(done);
            }

            // Those of the command alone: what an earlier one left open stays under them.
            public int Floor;

            public void CommitAll()
            {
                while (Open.Count > Floor)
                {
                    Commit();
                }
            }

            public void AbortAll()
            {
                while (Open.Count > Floor)
                {
                    Open.Pop();
                }
            }

            public double[] Seen() => Kept.Concat(Open.SelectMany(f => f)).OrderBy(y => y).ToArray();
        }

        [Fact]
        public void TwoHundredRandomRuns_LoseNothing_WriteNothingTwice_AndEveryLineHasAStepOfUndo()
        {
            var failed = new List<string>();

            for (int seed = 0; seed < 200 && failed.Count < 5; seed++)
            {
                var log = new List<string>();

                try
                {
                    OneRun(seed, log);
                }
                catch (System.Exception exception)
                {
                    failed.Add(
                        "seed "
                            + seed
                            + ": "
                            + string.Join(" ", log)
                            + "\n"
                            + exception.Message
                            + "\n"
                            + string.Join(
                                "\n",
                                exception.StackTrace.Split((char)10).Where(l => l.Contains("EndingReviewTests.cs"))
                            )
                    );
                    CadCodeHost.ActiveSession = null;
                }
            }

            Assert.True(failed.Count == 0, string.Join("\n\n", failed));
        }

        private static void OneRun(int seed, List<string> log)
        {
            var random = new Random(seed);
            bool window = seed % 2 == 0;
            var sessions = new CadCommandSession[2];
            var expected = new[] { new Expected(), new Expected() };
            double next = 1;
            var steps = new List<Action>
            {
                () =>
                {
                    sessions[0] = Tool.Session();
                    sessions[1] = Tool.Session();
                },
            };
            int drawings = seed % 3 == 0 ? 2 : 1;

            void Step(Action step) => steps.Add(step);

            void Check(int d) =>
                Step(() =>
                {
                    Assert.Equal(expected[d].Seen(), Drawn(sessions[d]));
                    Assert.Equal(expected[d].Running, sessions[d].IsRunning);
                });

            void Do(int d, string what)
            {
                Step(() =>
                {
                    Expected e = expected[d];
                    CadCommandSession s = sessions[d];
                    CadCodeHost.ActiveSession = () => s;

                    if (e.Closed)
                    {
                        return;
                    }

                    log.Add(d + ":" + what);

                    switch (what)
                    {
                        case "button":
                            double y = next++;
                            SampleTool.Looping.Button(y);
                            e.Add(y);
                            break;
                        case "tab":
                        case "cancel":
                        case "close":
                            e.AbortAll();
                            e.Running = false;
                            e.Closed = what == "close";

                            // A closed drawing keeps nothing of what any transaction holds.
                            if (e.Closed)
                            {
                                e.Open.Clear();
                            }

                            (
                                what == "tab" ? Tab
                                : what == "cancel" ? Cancel
                                : (Action<CadCommandSession>)Close
                            )(s);
                            break;
                        case "esc":
                        case "next":
                            if (e.Running)
                            {
                                e.CommitAll();
                                e.Running = false;
                            }

                            if (what == "esc")
                            {
                                s.Escape();
                            }
                            else
                            {
                                s.Start("LINE");
                            }

                            break;
                        default:
                            if (!e.Running)
                            {
                                e.Running = true;
                                e.Floor = e.Open.Count;
                                s.Feed("WLOOP");
                                break;
                            }

                            string word = what;

                            if (word == "B")
                            {
                                e.Open.Push(new List<double>());
                            }
                            else if (word == "D" && e.Open.Count > e.Floor)
                            {
                                word = "D" + next;
                                e.Add(next++);
                            }
                            else if (word == "C" && e.Open.Count > e.Floor)
                            {
                                e.Commit();
                            }
                            else if (word == "A" && e.Open.Count > e.Floor)
                            {
                                e.Open.Pop();
                            }
                            else if (word == "Q")
                            {
                                e.CommitAll();
                                e.Running = false;
                            }
                            else if (word == "L")
                            {
                                e.Running = false;
                            }
                            else if (word == "T")
                            {
                                e.AbortAll();
                                e.Running = false;
                            }

                            s.Feed(word);
                            break;
                    }
                });

                if (what == "next")
                {
                    // LINE has started once the tool's code returned; Esc ends it.
                    Step(() =>
                    {
                        if (!expected[d].Closed)
                        {
                            sessions[d].Escape();
                        }
                    });
                }

                Step(() => { });
                Check(d);
            }

            string[] words =
            {
                "B",
                "B",
                "D",
                "D",
                "D",
                "C",
                "C",
                "A",
                "button",
                "button",
                "esc",
                "next",
                "tab",
                "cancel",
            };
            string[] rare = { "close", "Q", "L", "T" };
            int length = 6 + random.Next(20);

            for (int i = 0; i < length; i++)
            {
                int d = random.Next(drawings);
                Do(d, random.Next(8) == 0 ? rare[random.Next(rare.Length)] : words[random.Next(words.Length)]);
            }

            for (int d = 0; d < drawings; d++)
            {
                int drawing = d;
                Step(() =>
                {
                    Expected e = expected[drawing];
                    CadCommandSession s = sessions[drawing];

                    if (e.Running)
                    {
                        e.CommitAll();
                        e.Running = false;
                        s.Feed("Q");
                    }
                });
                Step(() => { });
                Step(() =>
                {
                    Expected e = expected[drawing];
                    CadCommandSession s = sessions[drawing];
                    log.Add(drawing + ":undo");
                    Assert.Equal(e.Seen(), Drawn(s));

                    if (e.Closed)
                    {
                        return;
                    }

                    double[] all = Drawn(s);
                    int taken = 0;

                    while (taken == 0 || (s.Document.CanUndo && taken < 100))
                    {
                        s.Feed("U");
                        taken++;
                    }

                    Assert.Empty(Drawn(s));

                    while (s.Document.CanRedo)
                    {
                        s.Document.Redo();
                    }

                    Assert.Equal(all, Drawn(s));
                });
            }

            Step(() =>
            {
                CadCodeHost.ActiveSession = null;
                Assert.Equal(0, CadCodeRun.Threads);
            });
            Play(window, steps);
        }
    }
}
