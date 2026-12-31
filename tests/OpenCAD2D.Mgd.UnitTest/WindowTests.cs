using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A command of plain code in the window's loop: a real dispatcher, its windows none and never shown.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class WindowTests
    {
        private sealed class Calls : CadDispatcherLoop.IWindowCalls
        {
            public readonly List<string> Said = new List<string>();
            public readonly HashSet<IntPtr> Disabled = new HashSet<IntPtr>();

            public bool IsEnabled(IntPtr window) => !Disabled.Contains(window);

            public bool IsVisible(IntPtr window) => true;

            public void Enable(IntPtr window, bool enabled)
            {
                Said.Add("enable " + window + " " + enabled);

                if (enabled)
                {
                    Disabled.Remove(window);
                }
                else
                {
                    Disabled.Add(window);
                }
            }

            public void Show(IntPtr window, bool shown) => Said.Add("show " + window + " " + shown);
        }

        // Runs what the user does, one step after another, each once what the one before started has run or is waiting.
        internal static void InWindow(params Action[] steps) => InWindow(IntPtr.Zero, new Calls(), steps);

        // A test of hundreds of steps says how far it got and waits longer: on a machine with every core taken they take
        // many times their usual 20 s (the Mgd suite's own time varies from 1 to 3 minutes with what else runs).
        internal static void InWindow(TimeSpan limit, params Action[] steps) =>
            InWindow(IntPtr.Zero, new Calls(), limit, steps);

        private static void InWindow(IntPtr main, Calls calls, params Action[] steps) =>
            InWindow(main, calls, TimeSpan.FromSeconds(60), steps);

        private static void InWindow(IntPtr main, Calls calls, TimeSpan limit, Action[] steps)
        {
            ExceptionDispatchInfo failure = null;
            int next = 0;
            var thread = new Thread(() =>
            {
                Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
                CadCodeHost.Loop = new CadDispatcherLoop(() => main, () => new[] { main, (IntPtr)2 }, calls);
                var all = new DispatcherFrame();

                void Step()
                {
                    if (next == steps.Length || failure != null)
                    {
                        all.Continue = false;
                        return;
                    }

                    Action step = steps[next++];
                    dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, (Action)Step);

                    try
                    {
                        step();
                    }
                    catch (System.Exception exception)
                    {
                        failure = ExceptionDispatchInfo.Capture(exception);
                    }
                }

                dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, (Action)Step);
                Dispatcher.PushFrame(all);
                CadCodeHost.Loop = null;
                dispatcher.InvokeShutdown();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(limit), "the window's thread did not end: at step " + next + " of " + steps.Length);
            failure?.Throw();
        }

        [Fact]
        public void ATypedCommand_RunsOnTheWindowsThreadAndWaitsInItsLoop()
        {
            CadCommandSession session = null;
            int window = 0;

            InWindow(
                () =>
                {
                    session = Tool.Session();
                    window = Environment.CurrentManagedThreadId;
                    session.Feed("TT");

                    // The call that typed it has returned before the code runs.
                    Assert.True(session.Prompt.IsWaiting);
                    Assert.Equal(0, CadCodeRun.Waits);
                },
                () =>
                {
                    Assert.Equal("First point:", session.Prompt.Text);
                    Assert.Equal(1, CadCodeRun.Waits);
                    Assert.Equal(0, CadCodeRun.Threads);
                    session.Feed("1,2");
                },
                () =>
                {
                    Assert.False(session.IsRunning);
                    Assert.Equal(0, CadCodeRun.Waits);
                    Assert.Equal(window, SampleTool.Commands.LastThread);
                    Assert.Contains("Got (1,2,0)", session.History.Last());
                }
            );
        }

        [Fact]
        public void EscAndAnotherCommand_EndTheWait()
        {
            CadCommandSession session = null;

            InWindow(
                () =>
                {
                    session = Tool.Session();
                    session.Feed("TT");
                },
                () => session.Escape(),
                () =>
                {
                    Assert.Contains(session.History, line => line.Contains("status=Cancel"));
                    Assert.False(session.IsRunning);
                    session.Feed("STUBBORN");
                },
                () => session.Start("LINE"),
                () =>
                {
                    Assert.Equal("LINE", session.Current.Name);
                    Assert.Equal(0, CadCodeRun.Waits);
                    session.Escape();
                }
            );
        }

        [Fact]
        public void ASecondDrawing_IsAnsweredWhileTheFirstWaitsAndTheFirstAfterIt()
        {
            CadCommandSession one = null;
            CadCommandSession two = null;

            InWindow(
                () =>
                {
                    one = Tool.Session();
                    two = Tool.Session();
                    one.Feed("TT");
                },
                () => two.Feed("TT"),
                () =>
                {
                    Assert.Equal(1, CadCodeRun.Waits);
                    Assert.Equal(1, CadCodeRun.Threads);
                    one.Feed("1,1");
                },
                () =>
                {
                    // The first goes on at once, though the second still waits.
                    Assert.False(one.IsRunning);
                    Assert.True(two.IsRunning);
                    two.Feed("2,2");
                },
                () => Tool.AssertEnded(two)
            );
        }

        [Fact]
        public void AToolThatThrowsOrADrawingThatCloses_EndsTheWait()
        {
            CadCommandSession session = null;

            InWindow(
                () =>
                {
                    session = Tool.Session();
                    session.Feed("BOOM");
                },
                () => session.Feed("x"),
                () =>
                {
                    Assert.Contains(session.History, line => line.Contains("*Error* BOOM"));
                    Assert.False(session.IsRunning);
                    session.Feed("STUBBORN");
                },
                () =>
                {
                    // As the window ends the commands of a drawing it closes.
                    session.AbortLisp();
                    session.Escape();
                },
                () =>
                {
                    Assert.False(session.IsRunning);
                    Assert.Equal(0, CadCodeRun.Waits);
                }
            );
        }

        [Fact]
        public void ALineWithItsAnswers_RunsOnAThread()
        {
            InWindow(() =>
            {
                CadCommandSession session = Tool.Session();

                session.FeedLine("TT 1,2");

                Assert.Contains("Got (1,2,0)", session.History.Last());
                Tool.AssertEnded(session);
            });
        }

        [Fact]
        public void AButtonOfAToolsWindow_AsksWithNoCommand_AndInsideOne()
        {
            CadCommandSession session = null;
            PromptPointResult first = null;
            PromptPointResult second = null;

            InWindow(
                () =>
                {
                    session = Tool.Session();
                    var editor = new ApplicationServices.Document(session).Editor;
                    first = editor.GetPoint("\nFrom the palette: ");
                },
                () =>
                {
                    Assert.Equal("From the palette:", session.Prompt.Text);
                    session.Feed("3,4");
                },
                () =>
                {
                    Assert.Equal(PromptStatus.OK, first.Status);
                    Assert.False(session.IsRunning);
                    session.Start("LINE");
                },
                () =>
                {
                    second = new ApplicationServices.Document(session).Editor.GetPoint("\nMeanwhile: ");
                },
                () =>
                {
                    Assert.Equal("Meanwhile:", session.Prompt.Text);
                    session.Escape();
                },
                () =>
                {
                    Assert.Equal(PromptStatus.Cancel, second.Status);
                    Assert.Equal("LINE", session.Current.Name);
                    Assert.Equal("Specify first point:", session.Prompt.Text);
                    Assert.Equal(0, CadCodeRun.Waits);
                    session.Escape();
                }
            );
        }

        [Fact]
        public void AButtonWithNoWindow_IsToldSo()
        {
            var editor = new ApplicationServices.Document(Tool.Session()).Editor;

            Assert.Throws<InvalidOperationException>(() => editor.GetPoint("\nPoint: "));
        }

        [Fact]
        public void AModalDialog_StepsAsideWhileTheQuestionWaits()
        {
            var calls = new Calls();
            calls.Disabled.Add((IntPtr)1);
            CadCommandSession session = null;

            InWindow(
                (IntPtr)1,
                calls,
                () =>
                {
                    session = Tool.Session();
                    session.Feed("TT");
                },
                () =>
                {
                    Assert.Equal(new[] { "enable 1 True", "show 2 False" }, calls.Said);
                    session.Feed("1,1");
                },
                () =>
                    Assert.Equal(new[] { "enable 1 True", "show 2 False", "enable 1 False", "show 2 True" }, calls.Said)
            );
        }
    }
}
