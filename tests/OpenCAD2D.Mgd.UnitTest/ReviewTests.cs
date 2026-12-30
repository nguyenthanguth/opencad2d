using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Interop;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What a tool does that the first tests did not: awaits, threads of its own, another command meanwhile.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ReviewTests
    {
        private static int Place(CadCommandSession session, string part) =>
            session.History.ToList().FindIndex(line => line.Contains(part));

        [Fact]
        public void AnAsyncCommandFedByAProgram_GoesOnAndAsksOnItsOwnThread()
        {
            CadCommandSession session = Tool.Session();

            session.Feed("LATERASK");
            Assert.Equal("Late point:", session.Prompt.Text);
            string said = Tool.Type(session, "1,2");

            Assert.Contains("value=(1,2,0)", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AnAsyncCommandThatThrowsLate_StopsItsCommandOnly()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "LATERBOOM");

            Assert.Contains("*Error* late boom", said.Replace("LATERBOOM of the plugin Sample failed: ", string.Empty));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AThreadOfTheToolsOwn_IsToldTheEditorIsNotForIt()
        {
            CadCommandSession session = Tool.Session();

            Tool.Type(session, "ELSEWHERE");

            Assert.StartsWith("InvalidOperationException: The editor is used on", SampleTool.Commands.Elsewhere);
            Assert.DoesNotContain(session.History, line => line.Contains("from elsewhere"));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AClassThatCannotBeMade_SaysItsOwnWords()
        {
            CadCommandSession session = Tool.Session();

            string said = Tool.Type(session, "BROKEN");

            Assert.Contains("no settings file", said);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void AToolBuiltForAutoCad_IsToldWhatToChange()
        {
            string words = MgdCommandReader.Words("Old", new[] { "acdbmgd", "acmgd" }, false);

            Assert.Contains("acdbmgd, acmgd", words);
            Assert.Contains("OpenCAD2D.Mgd.dll", words);
            Assert.Null(MgdCommandReader.Words("Mine", Array.Empty<string>(), false));
            Assert.Null(MgdCommandReader.Words("Both", new[] { "acmgd" }, true));
        }

        [Fact]
        public void WhatACommandCommittedBeforeItThrew_Stays()
        {
            CadCommandSession session = Tool.Session();
            var command = new CadCommand("K", c => CadCodeRun.Body(c, () =>
                {
                    c.Apply(null, s => s.Append(c.Space, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0))));
                    throw new InvalidOperationException("after the line");
                }));
            int before = session.Document.Database.ModelSpace.Count();

            session.Start(command);

            Assert.Contains(session.History, line => line.Contains("*Error* after the line"));
            Assert.Equal(before + 1, session.Document.Database.ModelSpace.Count());
            Tool.Type(session, "U");
            Assert.Equal(before, session.Document.Database.ModelSpace.Count());
            Tool.Type(session, "REDO");
            Assert.Equal(before + 1, session.Document.Database.ModelSpace.Count());
        }

        [Fact]
        public void AnotherCommandStarted_StartsOnceTheToolsCodeHasItsCancel()
        {
            CadCommandSession session = null;

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    session.Feed("TT");
                },
                () => Assert.True(session.Start("LINE")),
                () =>
                {
                    Assert.Equal("LINE", session.Current.Name);
                    Assert.InRange(Place(session, "status=Cancel"), 0, Place(session, "Command: LINE") - 1);
                    session.Escape();
                }
            );
        }

        [Fact]
        public void AMacroThatCancels_StartsItsCommandAfterTheToolsCode()
        {
            CadCommandSession session = null;

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    session.Feed("TT");
                },
                () => session.RunMacro("^C^CLINE 1,1 2,2 ;", "test", session.FeedTyped),
                () =>
                {
                    Assert.False(session.IsRunning);
                    Assert.InRange(Place(session, "status=Cancel"), 0, Place(session, "Command: LINE") - 1);
                    Assert.Single(session.Document.Database.ModelSpace.OfType<DxfLine>());
                    Assert.Equal(0, CadCodeRun.Waits);
                }
            );
        }

        [Theory]
        [InlineData("macro")]
        [InlineData("script")]
        [InlineData("words")]
        public void SeveralAnswersToAWaitingTool_AreEachTaken(string how)
        {
            CadCommandSession session = null;

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    session.Feed("TWO");
                },
                () =>
                {
                    switch (how)
                    {
                        case "macro":
                            session.RunMacro("3,3 4,4 ", "test", session.FeedTyped);
                            break;
                        case "script":
                            session.QueueScript(new List<string> { "3,3 4,4" });
                            session.Feed("'REDRAW");
                            break;
                        default:
                            using (session.FeedingMore())
                            {
                                session.FeedTyped("3,3");
                                session.FeedTyped("4,4");
                            }

                            break;
                    }
                },
                () => { },
                () =>
                {
                    Assert.Contains(session.History, line => line.Contains("value=(3,3,0)"));
                    Assert.Contains(session.History, line => line.Contains("value=(4,4,0)"));
                    Assert.False(session.IsRunning);
                    Assert.Equal(0, CadCodeRun.Waits);
                }
            );
        }

        // Words that follow a command's name answer it before the call returns, in the window too.
        [Theory]
        [InlineData("macro")]
        [InlineData("button with options")]
        [InlineData("name and words")]
        [InlineData("a button's line")]
        public void ACommandStartedWithItsAnswers_IsDoneWhenTheCallReturns(string how)
        {
            WindowTests.InWindow(() =>
            {
                Hosting.MgdHost.Register();
                var model = new MainViewModel
                {
                    SettingsPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N")),
                };
                model.NewDrawing();
                Plugins
                    .CadPlugin.FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly })
                    .AddTo(model.Session.Registry);

                switch (how)
                {
                    case "macro":
                        model.Session.RunMacro("PICK Alpha ", "test", model.Session.FeedTyped);
                        break;
                    case "a button's line":
                        model.RunCommandLine("PICK Alpha");
                        break;
                    case "button with options":
                        model.StartButtonCommand("PICK Alpha");
                        break;
                    default:
                        model.StartCommand("PICK Alpha");
                        break;
                }

                Assert.Contains(model.Session.History, line => line.Contains("string=[Alpha]"));
                Assert.False(model.Session.IsRunning);
                Assert.Equal(0, CadCodeRun.Threads);
            });
        }

        [Fact]
        public void AButtonsOptions_AnswerTheCommandThatWaitsInTheWindow()
        {
            MainViewModel model = null;

            WindowTests.InWindow(
                () =>
                {
                    Hosting.MgdHost.Register();
                    model = new MainViewModel
                    {
                        SettingsPath = System.IO.Path.Combine(
                            System.IO.Path.GetTempPath(),
                            Guid.NewGuid().ToString("N")
                        ),
                    };
                    model.NewDrawing();
                    Plugins
                        .CadPlugin.FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly })
                        .AddTo(model.Session.Registry);
                    model.StartCommandWithOption("PICK Alpha");
                },
                () => { },
                () =>
                {
                    Assert.Contains(model.Session.History, line => line.Contains("string=[Alpha]"));
                    Assert.False(model.Session.IsRunning);
                }
            );
        }

        [Fact]
        public void FiveHundredCommandsInARow_LeaveNoThreadAndNoWait()
        {
            CadCommandSession fed = Tool.Session();

            for (int i = 0; i < 500; i++)
            {
                fed.Feed("TT");
                fed.Feed("1,1");
            }

            Tool.AssertEnded(fed);
            CadCommandSession typed = null;
            var steps = new List<Action> { () => typed = Tool.Session() };

            for (int i = 0; i < 500; i++)
            {
                steps.Add(() => typed.Feed("TT"));
                steps.Add(() => typed.Feed("1,1"));
            }

            steps.Add(() =>
            {
                Assert.False(typed.IsRunning);
                Assert.Equal(0, CadCodeRun.Waits);
                Assert.Equal(500, typed.History.Count(line => line.Contains("Got (1,1,0)")));
            });
            WindowTests.InWindow(steps.ToArray());
        }

        [Fact]
        public void GetString_WithoutAllowSpaces_EndsAtASpaceTyped()
        {
            CadCommandSession session = Tool.Session();

            session.Feed("INNER");

            Assert.True(session.Prompt.EndsAtSpaceWhenTyped);
            session.Escape();
            Tool.AssertEnded(session);
        }

        [Fact]
        public void EscDuringATransparentCommand_GivesTheToolCancel()
        {
            // The tool that asks again shows that its code went on: the command was not ended under it.
            CadCommandSession session = null;

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    session.Feed("STUBBORN");
                },
                () => session.Feed("'ZOOM"),
                () => session.Escape(),
                () => { },
                () =>
                {
                    Assert.Contains(session.History, line => line.Contains("Again."));
                    Assert.Equal("Stubborn:", session.Prompt.Text);
                    session.Start("LINE");
                },
                () =>
                {
                    Assert.Equal("LINE", session.Current.Name);
                    Assert.Equal(0, CadCodeRun.Waits);
                    session.Escape();
                }
            );
        }

        [Theory]
        [InlineData("STUBBORN")]
        [InlineData("TT")]
        public void TheAppClosingWhileAToolAsks_EndsTheThread(string name)
        {
            WindowTests.InWindow(
                () => Tool.Session().Feed(name),
                () => Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Send)
            );
        }

        [Fact]
        public void AToolThatSwallowsTheStop_LeavesTheWindowAlive()
        {
            CadCommandSession session = null;

            SampleTool.Commands.StopDeaf = false;

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    session.Feed("DEAF");
                },
                () => session.Start("LINE"),
                () =>
                {
                    // Reached at all: the window's thread is not held by the tool, which asks the user again.
                    Assert.Equal("Deaf:", session.Prompt.Text);
                    SampleTool.Commands.StopDeaf = true;
                    session.Escape();
                },
                () => { },
                () =>
                {
                    Assert.Equal(0, CadCodeRun.Waits);
                    session.Escape();
                }
            );
            SampleTool.Commands.StopDeaf = false;
        }

        [Fact]
        public void AWindowThatIsNotWpfs_IsAmongTheThreadsWindows()
        {
            WindowTests.InWindow(() =>
            {
                // A window Windows is asked for, off the screen: no test shows anything to the user.
                using var other = new HwndSource(
                    new HwndSourceParameters("a dialog of the tool") { PositionX = 30000, PositionY = 30000 }
                );

                Assert.Contains(other.Handle, CadDispatcherLoop.ThreadWindows());
            });
        }
    }
}
