using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Plugins;
using OpenCAD2D.Windows;
using OpenCAD2D.Wpf;
using Xunit;
using AcApp = OpenCAD2D.ApplicationServices.Core.Application;
using AcStatus = OpenCAD2D.ApplicationServices.Application;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What a tool does in the app's window that a session with no window does not show: found with the tools run in the real
    /// window.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class AppRunTests
    {
        // The view model with one drawing open and the sample tool loaded, wired as the app's host wires them.
        private static void InApp(params Action<MainViewModel>[] steps) => InApp(TimeSpan.FromSeconds(60), steps);

        private static void InApp(TimeSpan limit, params Action<MainViewModel>[] steps)
        {
            string folder = Path.Combine(Path.GetTempPath(), "mgd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "tool.dxf");
            new DxfDatabase("AC1032").Save(file);
            MainViewModel model = null;
            Action open = () =>
            {
                Hosting.MgdHost.Register();
                model = new MainViewModel
                {
                    SettingsPath = Path.Combine(folder, "settings.json"),
                    ShowMissingShx = null,
                };
                CadCodeHost.ActiveSession = () => model.Session;
                CadCodeHost.Documents = () => model.PluginDocuments;
                model.Open(file);
                CadPlugin
                    .FromAssemblies("Sample", new[] { typeof(SampleTool.Commands).Assembly })
                    .AddTo(model.Session.Registry);
            };

            try
            {
                WindowTests.InWindow(
                    limit,
                    steps
                        .Select(step => (Action)(() => step(model)))
                        .Prepend(open)
                        .Append(() =>
                        {
                            CadCodeHost.ActiveSession = null;
                            CadCodeHost.Documents = null;
                        })
                        .ToArray()
                );
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        private static void Type(MainViewModel model, string line)
        {
            model.CommandText = line;
            model.SubmitCommand();
        }

        [Fact]
        public void AToolCommandAutoLispNames_HasRunBeforeTheExpressionGoesOn()
        {
            InApp(
                model => Type(model, "(progn (command \"COUNT\") (princ \"AFTER\") (princ))"),
                model => { },
                model =>
                {
                    string said = string.Join("\n", model.Session.History);
                    int ran = said.IndexOf("runs=1", StringComparison.Ordinal);
                    int after = said.LastIndexOf("AFTER", StringComparison.Ordinal);
                    Assert.True(ran >= 0 && ran < after, said);
                    Tool.AssertEnded(model.Session);
                }
            );
        }

        // What AutoLISP's command drew is there for the expression, and U takes the whole of the expression back.
        [Fact]
        public void WhatAToolCommandOfAutoLispDrew_IsThereForTheExpression_AndUTakesItBack()
        {
            int Lines(MainViewModel model) =>
                model.Document.Database.ModelSpace.OfType<DxfLine>().Count(l => !l.IsErased);
            InApp(
                model =>
                    Type(
                        model,
                        "(progn (command \"WONE\") (princ (strcat \"COUNT \" (itoa (sslength (ssget \"_X\"))))) (princ))"
                    ),
                model => { },
                model =>
                {
                    Assert.Contains(model.Session.History, line => line.Contains("COUNT 1"));
                    Assert.Equal(1, Lines(model));
                    Type(model, "U");
                },
                model =>
                {
                    Assert.Equal(0, Lines(model));
                    Type(model, "REDO");
                },
                model => Assert.Equal(1, Lines(model))
            );
        }

        [Theory]
        [InlineData("\nFrom a window\n")]
        [InlineData("\nFrom a window")]
        public void TextWrittenWithNoCommandRunning_IsShownAtOnce(string text)
        {
            InApp(
                model =>
                {
                    Assert.False(model.Session.IsRunning);
                    AcApp.DocumentManager.MdiActiveDocument.Editor.WriteMessage(text);
                },
                model => Assert.Contains(model.History, line => line.Contains("From a window"))
            );
        }

        // Waits out what was posted to the window's loop, then what the user types next.
        private static Action<MainViewModel>[] Then(params string[] lines) =>
            lines.SelectMany(line => new Action<MainViewModel>[] { m => Type(m, line), m => { }, m => { } }).ToArray();

        // AutoLISP's command waits in the window's loop while the tool's command runs there: the windows the command shows
        // are the app's and stay. Run on a thread of its own, a WPF palette was refused and a modeless window went.
        [Fact]
        public void AToolCommandOfAutoLisp_RunsOnTheWindowsThread()
        {
            int window = 0;
            int threads = -1;
            int waits = -1;
            InApp(
                Then("(progn (command \"TT\") (princ \"AFTER\") (princ))")
                    .Append(model =>
                    {
                        window = Environment.CurrentManagedThreadId;
                        (threads, waits) = (CadCodeRun.Threads, CadCodeRun.Waits);
                        Assert.False(model.Session.IsLispWaiting);
                        Assert.Equal("First point:", model.Session.Prompt.Text);
                    })
                    .Concat(Then("1,1"))
                    .Append(model => Tool.AssertEnded(model.Session))
                    .ToArray()
            );
            Assert.Equal((0, 1, window), (threads, waits, SampleTool.Commands.LastThread));
        }

        // What the command line shows is what it shows where the command runs on a thread of its own, line for line.
        [Theory]
        [InlineData("(progn (command \"COUNT\") (princ \"AFTER\") (princ))")]
        [InlineData("(command \"COUNT\")")]
        [InlineData("(progn (command \"TWO\" \"1,1\" \"2,2\") (princ \"AFTER\") (princ))")]
        [InlineData("(progn (command \"TWO\") (command \"1,1\") (command \"2,2\") (princ \"AFTER\") (princ))")]
        [InlineData("(progn (command-s \"TWO\" \"1,1\" \"2,2\") (princ \"AFTER\") (princ))")]
        [InlineData("(progn (vl-cmdf \"TWO\" \"1,1\" \"2,2\") (princ \"AFTER\") (princ))")]
        [InlineData("(progn (command \"TWO\" \"1,1\" PAUSE) (princ \"AFTER\") (princ))", "2,2")]
        [InlineData("(command \"TWO\" \"1,1\")", "2,2")]
        [InlineData("(command \"TWO\")", "1,1", "2,2")]
        [InlineData("(command \"TWO\")", Tool.Esc)]
        [InlineData("(command-s \"TWO\")", "1,1", "2,2")]
        [InlineData("(progn (command \"COUNT\") (command \"_.LINE\" \"0,0\" \"5,5\" \"\") (command \"COUNT\"))")]
        [InlineData("(defun c:qq () (command \"COUNT\") (princ \"IN QQ\") (princ))", "QQ")]
        [InlineData("(progn (command \"BOOM\" \"x\") (princ \"AFTER\") (princ))")]
        [InlineData("(progn (command \"BOOM\") (princ \"AFTER\") (princ))", "x")]
        [InlineData("(progn (vl-catch-all-apply 'command (list \"COUNT\")) (princ \"AFTER\") (princ))")]
        [InlineData("(foreach n '(1 2 3) (command \"COUNT\"))")]
        [InlineData("(progn (command \"WONE\") (command \"_.CIRCLE\" \"50,25\" \"10\"))", "U", "REDO")]
        [InlineData("(progn (command \"_.CIRCLE\" \"50,25\" \"10\") (command \"WONE\"))", "U", "REDO")]
        [InlineData("(defun c:qq () (command \"WONE\") (command \"_.CIRCLE\" \"50,25\" \"10\") (princ))", "QQ", "U")]
        [InlineData(
            "(progn (vl-load-com) (defun f (r a) (princ (strcat \"ENDED \" (car a)))) (vlr-command-reactor nil '((:vlr-commandended . f))) (princ))",
            "(progn (command \"COUNT\") (princ \"AFTER\") (princ))"
        )]
        public void AToolCommandOfAutoLisp_WritesTheSameLinesInTheWindow(params string[] typed)
        {
            CadCommandSession bare = Tool.Session();
            int start = bare.History.Count;

            foreach (string line in typed)
            {
                Tool.Type(bare, line);
            }

            string Left(CadDocument drawing) =>
                string.Join(",", drawing.Database.ModelSpace.Where(e => !e.IsErased).Select(e => e.GetType().Name));
            string expected = string.Join("\n", bare.History.Skip(start)) + "\n" + Left(bare.Document);
            string shown = null;
            int from = 0;
            InApp(
                new Action<MainViewModel>[] { m => from = m.Session.History.Count }
                    .Concat(
                        typed.SelectMany(line => new Action<MainViewModel>[] { m => In(m, line), m => { }, m => { } })
                    )
                    .Append(model =>
                    {
                        shown = string.Join("\n", model.Session.History.Skip(from)) + "\n" + Left(model.Document);
                        Tool.AssertEnded(model.Session);
                    })
                    .ToArray()
            );
            Assert.True(expected == shown, "bare:\n" + expected + "\n---- window:\n" + shown);
        }

        private static void In(MainViewModel model, string line)
        {
            if (line == Tool.Esc)
            {
                model.Escape();
            }
            else
            {
                Type(model, line);
            }
        }

        // Each wait ends before the next command starts: a loop of commands does not go deeper with each.
        [Fact]
        public void TwoThousandCommandsOfAutoLisp_AllRunInTheWindow()
        {
            InApp(
                TimeSpan.FromMinutes(8),
                Then("(repeat 2000 (command \"COUNT\"))")
                    .Append(model =>
                    {
                        Assert.Contains(model.Session.History, line => line.Contains("runs=2000"));
                        Assert.False(model.Session.IsLispWaiting);
                        Tool.AssertEnded(model.Session);
                    })
                    .ToArray()
            );
        }

        // Application.Invoke and the loading of a file take the value at once: nothing there waits for the window.
        [Fact]
        public void ALoadedFileThatNamesAToolCommand_HasRunAsTheLoadReturns()
        {
            string file = Path.Combine(Path.GetTempPath(), "mgd-" + Guid.NewGuid().ToString("N") + ".lsp");
            File.WriteAllText(file, "(command \"COUNT\")\n(princ \"LOADED\")\n(princ)\n");

            try
            {
                InApp(model =>
                {
                    model.Session.Lisp.MayLoad = _ => true;
                    Assert.True(model.Session.LoadLisp(file), string.Join("\n", model.Session.History));
                    Assert.False(model.Session.IsLispWaiting);
                    string said = string.Join("\n", model.Session.History);
                    Assert.True(said.IndexOf("runs=1", StringComparison.Ordinal) >= 0, said);
                    Assert.Contains("successfully loaded", said);
                });
            }
            finally
            {
                File.Delete(file);
            }
        }

        // A command that sends itself, or a reaction that sends a command at each end, is stopped as it is where the command
        // runs on its own thread: run from the window's loop each send came of a text that had already been typed.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACommandThatSendsItself_IsStopped(bool byReaction)
        {
            int runs = 0;
            CommandEventHandler ended = null;
            InApp(
                model =>
                {
                    ApplicationServices.Document document = AcApp.DocumentManager.MdiActiveDocument;
                    model.Session.Registry.Add(new CadCommand("AGAIN", context => CadCodeRun.Body(context, () =>
                            {
                                // Ends by itself where nothing stops it, so that the test does.
                                if (++runs < 1000 && !byReaction)
                                {
                                    document.SendStringToExecute("AGAIN ", true, false, false);
                                }
                            })));

                    if (byReaction)
                    {
                        ended = (s, e) =>
                        {
                            if (e.GlobalCommandName == "AGAIN" && runs < 1000)
                            {
                                document.SendStringToExecute("AGAIN ", true, false, false);
                            }
                        };
                        document.CommandEnded += ended;
                    }

                    Type(model, "AGAIN");
                },
                model => { },
                model =>
                {
                    AcApp.DocumentManager.MdiActiveDocument.CommandEnded -= ended;
                    Assert.Contains(model.Session.History, line => line.Contains("SendCommand stopped"));
                    Assert.InRange(runs, 100, 103);
                    Tool.AssertEnded(model.Session);
                }
            );
        }

        // What is sent time after time by the user's clicks is no such chain.
        [Fact]
        public void TwoHundredSendsOfAButton_AllRun()
        {
            var steps = new List<Action<MainViewModel>>();

            for (int i = 0; i < 200; i++)
            {
                steps.Add(m =>
                    AcApp.DocumentManager.MdiActiveDocument.SendStringToExecute("COUNT ", true, false, true)
                );
                steps.Add(m => { });
            }

            steps.Add(model =>
            {
                Assert.Contains(model.Session.History, line => line.Contains("runs=200"));
                Tool.AssertEnded(model.Session);
            });
            InApp(TimeSpan.FromMinutes(8), steps.ToArray());
        }

        // A ribbon or menu item of a tool sends its command: run on a thread of its own, its dialog had no owner while the
        // app's window stood blocked, and its palette went as the command ended.
        [Fact]
        public void ACommandSentAsTheLastWords_RunsOnTheWindowsThread()
        {
            int threads = -1;
            int waits = -1;
            InApp(
                model => AcApp.DocumentManager.MdiActiveDocument.SendStringToExecute("TT ", true, false, true),
                model => { },
                model =>
                {
                    Assert.Equal("First point:", model.Session.Prompt.Text);
                    (threads, waits) = (CadCodeRun.Threads, CadCodeRun.Waits);
                    model.Escape();
                },
                model => { },
                model => Tool.AssertEnded(model.Session)
            );
            Assert.Equal((0, 1), (threads, waits));
        }

        [Theory]
        [InlineData("TWO 1,1 2,2 ")]
        [InlineData("TWO\n1,1\n2,2\n")]
        public void WhatFollowsASentCommand_StillAnswersIt(string sent)
        {
            InApp(
                model => AcApp.DocumentManager.MdiActiveDocument.SendStringToExecute(sent, true, false, true),
                model => { },
                model =>
                {
                    Assert.Contains("value=(2,2,0)", string.Join("\n", model.Session.History));
                    Tool.AssertEnded(model.Session);
                }
            );
        }

        // Two texts sent one after the other: the second is typed once the first command has had its turn.
        [Fact]
        public void TwoCommandsSentOneAfterTheOther_BothRun()
        {
            InApp(
                model =>
                {
                    AcApp.DocumentManager.MdiActiveDocument.SendStringToExecute("COUNT ", true, false, true);
                    AcApp.DocumentManager.MdiActiveDocument.SendStringToExecute("COUNT ", true, false, true);
                },
                model => { },
                model => { },
                model =>
                {
                    string said = string.Join("\n", model.Session.History);
                    Assert.True(said.Contains("runs=1") && said.Contains("runs=2"), said);
                    Tool.AssertEnded(model.Session);
                }
            );
        }

        // The app's window has gone when its plugins are unloaded, which takes their panes away: drawing the status bar then
        // ended the process (RenderData.ReleaseOnChannel, "Unrecoverable system error").
        [Fact]
        public void APaneTakenAwayAfterTheWindowsThreadHasEnded_IsNotDrawn()
        {
            int before = 0;
            int after = 0;
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                var pane = new Pane { Text = "Plates" };

                try
                {
                    Hosting.MgdHost.Register();
                    var workspace = new CadWorkspace();
                    AcStatus.StatusBar.Panes.Add(pane);
                    workspace.AttachToolStatus();
                    var shown = (System.Windows.Controls.Panel)workspace.StatusControls.Children[0];
                    before = shown.Children.Count;
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                    AcStatus.StatusBar.Panes.Remove(pane);
                    after = shown.Children.Count;
                }
                catch (System.Exception exception)
                {
                    failure = ExceptionDispatchInfo.Capture(exception);
                }
                finally
                {
                    AcStatus.StatusBar.Panes.Remove(pane);
                    CadCodeHost.StatusChanged = null;
                    CadCodeHost.ShowBubble = null;
                    CadCodeHost.CloseBubbles = null;
                    CadCodeHost.StatusOrigin = null;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "the window's thread did not end");
            failure?.Throw();

            Assert.Equal(1, before);
            Assert.Equal(1, after);
        }
    }
}
