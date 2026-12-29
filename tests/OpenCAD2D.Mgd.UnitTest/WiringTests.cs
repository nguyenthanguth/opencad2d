using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A tool's command writing through transactions: typed in the window, where it runs on the window's thread, and fed by
    /// a program, where it runs on a thread of its own.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class WiringTests
    {
        private static double[] Drawn(CadCommandSession session) =>
            session
                .Document.Database.ModelSpace.OfType<DxfLine>()
                .Where(l => !l.IsErased)
                .Select(l => l.StartPoint.Y)
                .OrderBy(y => y)
                .ToArray();

        // Runs the command, then the step, in the window or on a thread; and gives the session.
        private static CadCommandSession Run(bool window, string command, params Action<CadCommandSession>[] steps)
        {
            CadCommandSession session = null;

            if (window)
            {
                var all = new List<Action>
                {
                    () =>
                    {
                        session = Tool.Session();
                        session.Feed(command);
                    },
                };
                all.AddRange(steps.Select(step => (Action)(() => step(session))));
                WindowTests.InWindow(all.ToArray());
            }
            else
            {
                session = Tool.Session();
                session.Feed(command);

                foreach (Action<CadCommandSession> step in steps)
                {
                    step(session);
                }
            }

            return session;
        }

        private static void Ended(CadCommandSession session)
        {
            Assert.False(session.IsRunning, string.Join(" | ", session.History));
            Assert.Equal(0, CadCodeRun.Threads);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WhatACommandCommits_IsOneStepOfUndo(bool window)
        {
            CadCommandSession session = Run(window, "WONE", _ => { });

            Ended(session);
            Assert.Equal(new double[] { 1 }, Drawn(session));
            Tool.Type(session, "U");
            Assert.Empty(Drawn(session));
            Tool.Type(session, "REDO");
            Assert.Equal(new double[] { 1 }, Drawn(session));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AToolThatThrows_KeepsWhatItCommitted_AndNothingOfTheTransactionLeftOpen(bool window)
        {
            CadCommandSession session = Run(window, "WFAIL", _ => { });

            Ended(session);
            Assert.Contains(session.History, line => line.Contains("boom"));
            Assert.Equal(new double[] { 1 }, Drawn(session));
            Tool.Type(session, "U");
            Assert.Empty(Drawn(session));
        }

        [Fact]
        public void TenThousandWrites_OfACommandAutoLispStarted_AreMadeOnTheCallersThread()
        {
            CadCommandSession session = Tool.Session();
            var told = new HashSet<int>();
            session.Document.Changed += (s, e) => told.Add(Environment.CurrentManagedThreadId);

            Tool.Type(session, "(command \"WMANY\")");

            Ended(session);
            Assert.Equal(SampleTool.Writing.Many, Drawn(session).Length);
            Assert.Equal(new[] { Environment.CurrentManagedThreadId }, told);
            Tool.Type(session, "U");
            Assert.Empty(Drawn(session));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Escape_WithATransactionOpen_AnswersCancel_AndTheToolStillCommits(bool window)
        {
            CadCommandSession session = Run(window, "WWAIT", s => s.Escape(), _ => { });

            Ended(session);
            Assert.Equal("OK Cancel", SampleTool.Writing.Committed);
            Assert.Equal(new double[] { 1, 2 }, Drawn(session));
            Tool.Type(session, "U");
            Assert.Empty(Drawn(session));
        }

        // As a click on a layout tab, or Remote's cancel: the command is ended under the code.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ACommandEndedUnderItsCode_HasItsTransactionAborted_AndTheCommitRefused(bool window)
        {
            CadCommandSession session = Run(window, "WWAIT", s => s.EndCommands(CadEndReason.Cancel), _ => { });

            Ended(session);
            Assert.Equal("NotOpenForWrite Cancel", SampleTool.Writing.Committed);
            Assert.Empty(Drawn(session));
        }

        // AutoCAD hands the tool Cancel before the next command starts, and the tool goes on.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnotherCommandStarted_LetsTheToolCommit_ThenStarts(bool window)
        {
            CadCommandSession session = Run(window, "WWAIT", s => s.Start("LINE"), _ => { }, s => s.Escape());

            Ended(session);
            Assert.Equal("OK Cancel", SampleTool.Writing.Committed);
            Assert.Equal(new double[] { 1, 2 }, Drawn(session));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ADrawingClosed_WithATransactionOpen_KeepsNothingOfIt(bool window)
        {
            CadCommandSession session = Run(
                window,
                "WWAIT",
                s =>
                {
                    // As the window closes a drawing.
                    s.AbortLisp();
                    s.Escape();
                    CadCodeHost.DocumentClosed?.Invoke(s.Document);
                },
                _ => { }
            );

            Ended(session);
            Assert.Equal("NotOpenForWrite Cancel", SampleTool.Writing.Committed);
            Assert.Empty(Drawn(session));
        }

        // The window ends the commands of a drawing this way on a layout tab too, where nothing runs: that is over with it.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AfterTheCommandsWereEnded_EscapeStillAnswersTheNextToolCancel(bool window)
        {
            CadCommandSession session = Run(
                window,
                "REDRAW",
                s =>
                {
                    s.AbortLisp();
                    s.Feed("WWAIT");
                },
                s => s.Escape(),
                _ => { }
            );

            Ended(session);
            Assert.Equal("OK Cancel", SampleTool.Writing.Committed);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TwoDrawings_EachWaitingWithATransactionOpen_KeepTheirOwn(bool firstAnsweredFirst)
        {
            CadCommandSession one = Tool.Session();
            CadCommandSession two = Tool.Session();

            one.Feed("WWAIT");
            two.Feed("WWAIT");
            Assert.Equal(2, CadCodeRun.Threads);
            Action first = () => one.Feed("0,3");
            Action second = () => two.Feed("0,4");
            (firstAnsweredFirst ? first : second)();
            (firstAnsweredFirst ? second : first)();

            Ended(one);
            Ended(two);
            Assert.Equal(new double[] { 1, 3 }, Drawn(one));
            Assert.Equal(new double[] { 1, 4 }, Drawn(two));
            Tool.Type(one, "U");
            Assert.Empty(Drawn(one));
            Assert.Equal(new double[] { 1, 4 }, Drawn(two));
        }

        [Fact]
        public void AThreadOfTheToolsOwn_IsRefusedTheDrawing()
        {
            CadCommandSession session = Run(false, "WTHREAD", _ => { });

            Ended(session);
            Assert.Equal("InvalidOperationException", SampleTool.Writing.Elsewhere);
        }

        // The question is a command of its own, which must not make a step of what the button's transaction has written.
        [Fact]
        public void AQuestionAskedFromAToolsWindow_LeavesTheTransactionToAbort()
        {
            CadCommandSession session = null;

            WindowTests.InWindow(
                () =>
                {
                    session = Tool.Session();
                    CadCodeHost.ActiveSession = () => session;
                    SampleTool.Writing.WriteAskAndAbort();
                },
                () => session.Feed("1,1"),
                () =>
                {
                    CadCodeHost.ActiveSession = null;
                    Assert.False(session.IsRunning);
                    Assert.Empty(Drawn(session));
                    Assert.False(session.Document.CanUndo);
                }
            );
        }
    }
}
