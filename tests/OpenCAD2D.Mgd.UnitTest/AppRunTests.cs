using System;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;
using GeometryHelper.Dxf;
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
        private static void InApp(params Action<MainViewModel>[] steps)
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
