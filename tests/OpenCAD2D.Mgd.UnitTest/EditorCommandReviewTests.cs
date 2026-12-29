using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.EditorInput;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Editor.Command and SendStringToExecute ended in every way, in the window's loop and on a tool's thread.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class EditorCommandReviewTests
    {
        private static int Count(CadCommandSession session) =>
            session.Document.Database.ModelSpace.Count(e => !e.IsErased);

        private static void Play(bool window, params Action[] steps)
        {
            if (window)
            {
                WindowTests.InWindow(steps.SelectMany(s => new[] { s, () => { } }).ToArray());
            }
            else
            {
                foreach (Action step in steps)
                {
                    step();
                }
            }
        }

        private static void Ended(CadCommandSession session)
        {
            Assert.False(session.IsRunning, "a command still runs: " + string.Join(" | ", session.History));
            Assert.Equal(0, CadCodeRun.Threads);
            Assert.Equal(0, CadCodeRun.Waits);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EscAtAPause_CancelsTheCommandRun_AndDoesNotEnterIt(bool window)
        {
            CadCommandSession session = null;
            Runtime.Exception broke = null;

            Play(
                window,
                () =>
                {
                    session = CommandRun.Session(ed =>
                    {
                        ed.Command("_.LINE", "0,0", "10,0", "");

                        try
                        {
                            ed.Command("_.ERASE", Editor.PauseToken, Editor.PauseToken, "");
                        }
                        catch (Runtime.Exception exception)
                        {
                            broke = exception;
                        }
                    });
                    session.Feed("Q");
                },
                () => session.Feed("L"),
                () => session.Escape(),
                () =>
                {
                    Ended(session);
                    Assert.Equal(Runtime.ErrorStatus.UserBreak, broke?.ErrorStatus);
                    Assert.Equal(1, Count(session));
                }
            );
        }

        [Theory]
        [InlineData(true, CadEndReason.LayoutTab)]
        [InlineData(false, CadEndReason.LayoutTab)]
        [InlineData(true, CadEndReason.Cancel)]
        [InlineData(false, CadEndReason.Cancel)]
        [InlineData(true, CadEndReason.DrawingClosed)]
        [InlineData(false, CadEndReason.DrawingClosed)]
        [InlineData(true, CadEndReason.AppClosed)]
        [InlineData(true, CadEndReason.WindowAction)]
        [InlineData(true, CadEndReason.NextCommand)]
        [InlineData(false, CadEndReason.NextCommand)]
        internal void ACommandEndedAtAPause_LeavesNothingRunning(bool window, CadEndReason why)
        {
            CadCommandSession session = null;
            bool returned = false;
            int made = -1;

            Play(
                window,
                () =>
                {
                    session = CommandRun.Session(ed =>
                    {
                        try
                        {
                            ed.Command("_.LINE", "0,0", "10,0", Editor.PauseToken, "");
                        }
                        finally
                        {
                            returned = true;
                        }
                    });
                    session.Feed("Q");
                },
                () => session.EndCommands(why),
                () => made = Count(session),
                () =>
                {
                    Ended(session);
                    Assert.True(returned);
                    Assert.Equal(made, Count(session));
                    session.Feed("LINE");
                    Assert.Equal("LINE", session.Current?.Name);
                    session.Escape();
                    Ended(session);
                }
            );
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AfterTheCommandWasEnded_NoCommandIsRun(bool window)
        {
            CadCommandSession session = null;
            Exception refused = null;
            bool returned = false;

            Play(
                window,
                () =>
                {
                    session = CommandRun.Session(ed =>
                    {
                        ed.GetPoint("\nP");

                        try
                        {
                            ed.Command("_.CIRCLE", "0,0", "5");
                        }
                        catch (Exception exception)
                        {
                            refused = exception;
                        }

                        returned = true;
                    });
                    session.Feed("Q");
                },
                () => session.EndCommands(CadEndReason.LayoutTab),
                () =>
                {
                    Ended(session);
                    Assert.True(returned);
                    Assert.IsType<Runtime.Exception>(refused);
                    Assert.Equal(0, Count(session));
                }
            );
        }

        [Fact]
        public void ATextSentByAWindowsButton_WhileNoCommandRuns_IsTypedAtOnce()
        {
            CadCommandSession session = null;
            var document = default(ApplicationServices.Document);

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    document = new ApplicationServices.Document(session);
                    document.SendStringToExecute("_.CIRCLE 0,0 5 ", true, false, true);
                },
                () => { },
                () =>
                {
                    Ended(session);
                    Assert.Equal(1, Count(session));
                }
            );
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ATextSent_AnswersTheQuestionsTheToolAsksNext_AsAutoCad(bool window)
        {
            CadCommandSession session = null;
            int number = 0;
            string word = null;

            Play(
                window,
                () =>
                {
                    session = CommandRun.Session(ed =>
                    {
                        ed.Document.SendStringToExecute("7 abc _.CIRCLE 0,0 5 ", true, false, true);
                        number = ed.GetInteger("\nN").Value;
                        word = ed.GetString("\nS").StringResult;
                    });
                    session.Feed("Q");
                },
                () => { },
                () =>
                {
                    Ended(session);
                    Assert.Equal(7, number);
                    Assert.Equal("abc", word);
                    Assert.Equal(1, Count(session));
                }
            );
        }

        [Fact]
        public void TheDatabaseSaysTheUcsSet_BeforeTheDrawingIsSaved()
        {
            CommandRun.Say(ed =>
            {
                ed.CurrentUserCoordinateSystem = Geometry.Matrix3d.Displacement(new Geometry.Vector3d(10, 20, 0));
                Assert.Equal(new Geometry.Point3d(10, 20, 0), ed.Document.Database.Ucsorg);
                ed.Command("_.UCS", "_O", "1,1");
                Assert.Equal(new Geometry.Point3d(11, 21, 0), ed.Document.Database.Ucsorg);
                Assert.Equal(Geometry.Vector3d.XAxis, ed.Document.Database.Ucsxdir);
            });
        }

        // AutoCAD 2021: every island however deep, clockwise, then the outline counter-clockwise, none in the drawing; on an
        // object and outside, nothing.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TraceBoundaryGivesTheIslandsAndThenTheOutline_AndAddsNothing(bool shown)
        {
            var counts = new List<int>();
            var areas = new List<double>();
            CadCommandSession session = CommandRun.Session(ed =>
            {
                ed.Command("_.RECTANG", "0,0", "100,100");
                ed.Command("_.RECTANG", "10,10", "60,60");
                ed.Command("_.RECTANG", "20,20", "40,40");
                ed.Command("_.CIRCLE", "80,80", "10");

                foreach (bool islands in new[] { true, false })
                {
                    using DatabaseServices.DBObjectCollection found = ed.TraceBoundary(
                        new Geometry.Point3d(5, 5, 0),
                        islands
                    );
                    counts.Add(found.Count);

                    foreach (DatabaseServices.Polyline line in found)
                    {
                        Assert.Null(line.Database);
                        Assert.True(line.Closed);
                        areas.Add(Math.Round(line.Area, 6));
                        line.Dispose();
                    }
                }

                counts.Add(ed.TraceBoundary(new Geometry.Point3d(0, 50, 0), true).Count);
                counts.Add(ed.TraceBoundary(new Geometry.Point3d(900, 900, 0), true).Count);
            });

            if (shown)
            {
                var view = new CadView(1000, 500);
                view.ZoomTo(new DisplayBox(-50, -50, 150, 150), 0);
                session.View = view;
            }

            session.Feed("Q");

            Ended(session);
            Assert.Equal(new[] { 4, 1, 0, 0 }, counts);
            Assert.Equal(10000, areas[3]);
            Assert.Equal(new[] { 314.159265, 400, 2500 }, areas.Take(3).OrderBy(a => a));
            Assert.Equal(10000, areas[4]);
            Assert.Equal(4, Count(session));
            Assert.Contains("Point is directly on an object.", session.History);
            Assert.Contains("Point is outside of boundary.", session.History);
        }

        // AutoCAD 2021's answers to the same questions (M16's review, 200 random options).
        [Fact]
        public void WhatIsTyped_IsTakenAsAutoCadTakesIt()
        {
            string said = CommandRun.Say(
                ed =>
                {
                    var point = new PromptPointOptions("\nP") { AllowArbitraryInput = true };
                    PromptPointResult word = ed.GetPoint(point);
                    Assert.Equal(PromptStatus.Keyword, word.Status);
                    Assert.Equal("5", word.StringResult);

                    var limited = new PromptIntegerOptions("\nI") { AllowArbitraryInput = true };
                    limited.LowerLimit = 1;
                    limited.UpperLimit = 10;
                    PromptIntegerResult over = ed.GetInteger(limited);
                    Assert.Equal(PromptStatus.Keyword, over.Status);
                    Assert.Equal("11", over.StringResult);

                    Assert.Equal("0", ed.GetDistance("\nL").Value.ToString());
                    Assert.Equal("0", ed.GetDouble("\nD").Value.ToString());

                    var yes = new PromptDistanceOptions("\nK");
                    yes.Keywords.Add("Yes", "Oui", "Yes", true, true);
                    yes.Keywords.Default = "Yes";
                    Assert.Equal("Yes", ed.GetDistance(yes).StringResult);

                    var hidden = new PromptAngleOptions("\nA");
                    hidden.Keywords.Add("Alpha", "Alpha", "Alpha", false, true);
                    ed.GetAngle(hidden);
                },
                "5",
                "11",
                "-0",
                "-0",
                "?",
                "",
                "?",
                "0"
            );

            Assert.Contains("K [Yes] <Yes>: ?\nRequires numeric distance, two points, or option keyword.", said);
            Assert.Contains("A: ?\nRequires valid numeric angle, two points, or option keyword.", said);
        }

        // AutoCAD 2021, a keyword matrix in the console (M16's review).
        [Theory]
        [InlineData("aLso Alpha", "al", "Alpha")]
        [InlineData("Alpha aLso", "al", "Alpha")]
        [InlineData("Close CLose2", "cl", "Close")]
        [InlineData("Close CLose2", "clo", "Close")]
        [InlineData("Last LAyer", "la", "Last")]
        [InlineData("LAyer Last", "la", "LAyer")]
        [InlineData("Two TWelve", "tw", "Two")]
        [InlineData("aLso", "l", "aLso")]
        public void AnAnswerThatFitsSeveralKeywords_IsTheOneAutoCadTakes(string words, string typed, string taken) =>
            CommandRun.Say(
                ed =>
                {
                    var options = new PromptKeywordOptions("\nK");

                    foreach (string word in words.Split(' '))
                    {
                        options.Keywords.Add(word);
                    }

                    Assert.Equal(taken, ed.GetKeywords(options).StringResult);
                },
                typed
            );

        // Every question in the window's loop and on a thread, Esc at each; another drawing's editor runs no command.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void EscAtEveryQuestion_IsCancel_AndAnotherDrawingsEditorIsRefused(bool window)
        {
            CadCommandSession session = null;
            var said = new List<PromptStatus>();
            const int questions = 9;

            var steps = new List<Action>
            {
                () =>
                {
                    session = CommandRun.Session(ed =>
                    {
                        var other = new ApplicationServices.Document(Tool.Session());
                        Assert.Throws<Runtime.Exception>(() => other.Editor.Command("_.CIRCLE", "0,0", 1));
                        said.Add(ed.GetPoint("\nP").Status);
                        said.Add(ed.GetCorner("\nC", Geometry.Point3d.Origin).Status);
                        said.Add(ed.GetDistance("\nD").Status);
                        said.Add(ed.GetAngle("\nA").Status);
                        said.Add(ed.GetString("\nS").Status);
                        said.Add(ed.GetInteger("\nI").Status);
                        said.Add(ed.GetDouble("\nF").Status);
                        said.Add(ed.GetKeywords("\nK", "Yes", "No").Status);
                        said.Add(
                            ed.GetFileNameForOpen(new PromptOpenFileOptions("\nN") { PreferCommandLine = true }).Status
                        );
                    });
                    session.Feed("Q");
                },
            };

            for (int i = 0; i < questions; i++)
            {
                steps.Add(() => session.Escape());
            }

            steps.Add(() =>
            {
                Ended(session);
                Assert.Equal(Enumerable.Repeat(PromptStatus.Cancel, questions), said);
            });
            Play(window, steps.ToArray());
        }

        // AutoCAD 2021: a keyword left out of the list is typed, and any by "_" and its global name.
        [Theory]
        [InlineData("_Yes", "Yes")]
        [InlineData("Oui", "Yes")]
        [InlineData("_Hide", "Hide")]
        [InlineData("Cache", "Hide")]
        public void HiddenKeywordsAndGlobalNames_AreTyped(string typed, string taken) =>
            CommandRun.Say(
                ed =>
                {
                    var options = new PromptPointOptions("\nP");
                    options.Keywords.Add("Yes", "Oui");
                    options.Keywords.Add("Hide", "Cache", "Cache", false, true);
                    Assert.Equal(taken, ed.GetPoint(options).StringResult);
                },
                typed
            );

        // Random runs of a tool that runs commands, pauses, asks and sends, ended in every way while it waits.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TwoHundredRandomRuns_EndWithNothingRunning_AndEveryLineHasAStepOfUndo(bool window)
        {
            var wrong = new List<string>();

            for (int seed = 0; seed < 200; seed++)
            {
                RandomRun(window, seed, wrong);
            }

            Assert.True(wrong.Count == 0, wrong.Count + " wrong:\n" + string.Join("\n", wrong.Take(8)));
        }

        private static void RandomRun(bool window, int seed, List<string> wrong)
        {
            var random = new Random(seed);
            var done = new List<string>();
            CadCommandSession session = null;
            int running = 0;

            void Act(Editor ed)
            {
                int y = random.Next(1, 500);
                int what = random.Next(9);
                done.Add("do" + what);

                switch (what)
                {
                    case 0:
                        ed.Command("_.LINE", "0," + y, "10," + y, "");
                        break;
                    case 1:
                        ed.Command("_.LINE", "0," + y, Editor.PauseToken, Editor.PauseToken, "");
                        break;
                    case 2:
                        ed.Command("_.ERASE", Editor.PauseToken, Editor.PauseToken, "");
                        break;
                    case 3:
                        ed.Command("_.CIRCLE", Editor.PauseToken, 2);
                        break;
                    case 4:
                        if (running < 3)
                        {
                            ed.Command("Q");
                        }

                        break;
                    case 5:
                        ed.GetPoint("\nP");
                        break;
                    case 6:
                        ed.Document.SendStringToExecute(
                            "_.LINE 1," + y + " 9," + y + "  ",
                            true,
                            false,
                            random.Next(2) == 0
                        );
                        break;
                    case 7:
                        ed.CommandAsync("_.CIRCLE", "0," + y, 1);
                        break;
                    default:
                        using (var transaction = ed.Document.TransactionManager.StartTransaction())
                        {
                            ed.Command("_.LINE", "0," + y, Editor.PauseToken, "");
                            transaction.Commit();
                        }

                        break;
                }
            }

            void Tool_(Editor ed)
            {
                running++;

                try
                {
                    for (int i = random.Next(1, 5); i > 0; i--)
                    {
                        try
                        {
                            Act(ed);
                        }
                        catch (Runtime.Exception exception)
                        {
                            done.Add(exception.ErrorStatus.ToString());

                            if (random.Next(2) == 0)
                            {
                                break;
                            }
                        }
                    }
                }
                catch (Exception exception)
                {
                    wrong.Add(seed + " threw " + exception);
                }
                finally
                {
                    running--;
                }
            }

            void User()
            {
                if (!session.IsRunning)
                {
                    return;
                }

                int how = random.Next(14);
                done.Add("user" + how);

                switch (how)
                {
                    case 0:
                        session.Escape();
                        break;
                    case 1:
                        session.Enter();
                        break;
                    case 2:
                        session.Feed("L");
                        break;
                    case 3:
                        session.EndCommands(CadEndReason.LayoutTab);
                        break;
                    case 4:
                        session.EndCommands(CadEndReason.Cancel);
                        break;
                    case 5:
                        if (!session.EndCommands(CadEndReason.NextCommand))
                        {
                            session.RunAfterCode(() => session.Feed("REGEN"));
                        }

                        break;
                    case 6:
                        session.Feed("'_.ZOOM");
                        break;
                    default:
                        session.Feed(random.Next(1, 90) + "," + random.Next(1, 90));
                        break;
                }
            }

            var steps = new List<Action>
            {
                () =>
                {
                    session = CommandRun.Session(Tool_);
                    session.Feed("Q");
                },
            };

            for (int i = 0; i < 14; i++)
            {
                steps.Add(User);
            }

            for (int i = 0; i < 40; i++)
            {
                steps.Add(() =>
                {
                    if (session.IsRunning)
                    {
                        session.Escape();
                    }
                });
            }

            steps.Add(() =>
            {
                string said = string.Join(" | ", session.History);

                if (session.IsRunning || CadCodeRun.Threads != 0 || CadCodeRun.Waits != 0)
                {
                    wrong.Add(seed + " still running: " + string.Join(" ", done) + "\n  " + said);
                    return;
                }

                if (session.History.Any(line => line.StartsWith("*Error*", StringComparison.Ordinal)))
                {
                    wrong.Add(seed + " error: " + string.Join(" ", done) + "\n  " + said);
                }

                for (int i = 0; i < 60 && session.Document.CanUndo; i++)
                {
                    session.Feed("U");
                }

                if (Count(session) != 0)
                {
                    wrong.Add(seed + " not undone: " + string.Join(" ", done) + "\n  " + said);
                }
            });

            try
            {
                Play(window, steps.ToArray());
            }
            catch (Exception exception)
            {
                wrong.Add(
                    seed + " " + string.Join(" ", done) + " " + exception.GetType().Name + " " + exception.Message
                );
            }
        }

        // AutoCAD 2021: "Command:", then the prompts, each without what answered it.
        [Fact]
        public void ATextSentWithoutEcho_WritesThePromptsWithoutTheAnswers()
        {
            CadCommandSession session = CommandRun.Session(ed =>
                ed.Document.SendStringToExecute("_.CIRCLE 0,0 5 ", true, false, false)
            );
            session.Feed("Q");

            Ended(session);
            Assert.Equal(1, Count(session));
            Assert.Equal(
                new[]
                {
                    "Command:",
                    "Specify center point for circle or [3P/2P/Ttr (tan tan radius)]:",
                    "Specify radius of circle or [Diameter]:",
                },
                session.History.SkipWhile(line => line != "Command: Q").Skip(1)
            );
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AToolsCommandRunWithTooFewAnswers_AsksTheUser_AsAutoCad(bool window)
        {
            CadCommandSession session = null;
            var words = new List<string>();

            Play(
                window,
                () =>
                {
                    session = CommandRun.Session(ed =>
                    {
                        if (words.Count == 0)
                        {
                            words.Add("outer");
                            ed.Command("Q");
                        }
                        else
                        {
                            words.Add(ed.GetString("\nS").StringResult);
                        }
                    });
                    session.Feed("Q");
                },
                () => session.Feed("typed"),
                () =>
                {
                    Ended(session);
                    Assert.Equal(new[] { "outer", "typed" }, words);
                }
            );
        }

        // AutoCAD 2021: a command run by Command does not take what was sent; the tool's next question does.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ATextSent_IsNotTakenByTheCommandsTheToolRuns(bool window)
        {
            CadCommandSession session = null;
            Geometry.Point3d picked = default;

            Play(
                window,
                () =>
                {
                    session = CommandRun.Session(ed =>
                    {
                        ed.Document.SendStringToExecute("9,9 ", true, false, true);
                        ed.Command("_.POINT", "2,2");
                        picked = ed.GetPoint("\nP").Value;
                    });
                    session.Feed("Q");
                },
                () => { },
                () =>
                {
                    Ended(session);
                    Assert.Equal(new Geometry.Point3d(9, 9, 0), picked);
                    Assert.Equal(1, Count(session));
                }
            );
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheUcsSetByATool_IsSavedWithTheDrawing(bool dwg)
        {
            string file = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "m16-" + Guid.NewGuid().ToString("N") + (dwg ? ".dwg" : ".dxf")
            );

            try
            {
                CommandRun.Say(ed =>
                {
                    ed.CurrentUserCoordinateSystem = Geometry.Matrix3d.Displacement(new Geometry.Vector3d(10, 20, 0));

                    if (dwg)
                    {
                        ed.Document.Database.SaveAs(file, DatabaseServices.DwgVersion.AC1024);
                    }
                    else
                    {
                        ed.Document.Database.DxfOut(file, 16, DatabaseServices.DwgVersion.AC1024);
                    }
                });

                CadDocument back = CadDocument.Open(file);
                Assert.Equal(10, back.Database.Ucsorg.X, 9);
                Assert.Equal(20, back.Database.Ucsorg.Y, 9);
            }
            finally
            {
                System.IO.File.Delete(file);
            }
        }
    }
}
