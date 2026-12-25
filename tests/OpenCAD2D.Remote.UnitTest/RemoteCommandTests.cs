using System;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    [Collection(ViewerSpeedCollection.Name)]
    public class RemoteCommandTests
    {
        private static CadDocument Blank(string name) => CadDocument.From(new DxfDatabase("AC1027"), name);

        [Fact]
        public void ACommandTyped_RunsOnTheDrawingsSession_AndReturnsWhenItEnds()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();

                CadRemoteCommandResult result = drawing.SendCommand("LINE 0,0 100,0\n\n");

                Assert.True(result.Completed);
                DxfLine line = Assert.IsType<DxfLine>(Assert.Single(document.Database.ModelSpace));
                Assert.Equal(100.0, line.EndPoint.X, 9);
                Assert.Contains(result.Output, l => l.IndexOf("LINE", StringComparison.OrdinalIgnoreCase) >= 0);
                Assert.Equal("LINE", document.NextUndo.Name);
            }
        }

        [Fact]
        public void ACommandAProgramTypedThatChangedNothing_MakesNoUndoStep()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();
                drawing.SendCommand("LINE 0,0 100,0\n\n");

                // AutoCAD 2021 makes a step of every command a user types, DIST included; what a program types keeps leaving a step
                // only for what it changed, so that an agent's undo takes back the last change and not an inquiry.
                CadRemoteCommandResult result = drawing.SendCommand("DIST 0,0 30,40\n");

                Assert.True(result.Completed);
                Assert.Equal("LINE", document.NextUndo.Name);
                Assert.False(document.NextUndo.IsEmpty);
            }
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ACommandThatWaitsForTheUser_ReturnsAtTheTimeout_WithItsPromptAndStaysRunning()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();
                var clock = Stopwatch.StartNew();

                CadRemoteCommandResult result = drawing.SendCommand("LINE 0,0", TimeSpan.FromMilliseconds(300));

                Assert.False(result.Completed);
                Assert.InRange(clock.ElapsedMilliseconds, 250, 5000);
                Assert.Contains(result.Output, l => l.IndexOf("next point", StringComparison.OrdinalIgnoreCase) >= 0);
                Assert.True(host.SessionOf(document).IsRunning);

                // Typed again, the rest of the line is the command's answer; Enter ends it.
                CadRemoteCommandResult rest = drawing.SendCommand("50,0\n\n");

                Assert.True(rest.Completed);
                Assert.Equal(50.0, ((DxfLine)document.Database.ModelSpace.Single()).EndPoint.X, 9);
            }
        }

        [Fact]
        public void AStrictScriptThatStartsACommand_IsRefusedWhileACommandRuns_AndTypesNothing()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();
                drawing.SendCommand("LINE 0,0", TimeSpan.Zero);
                Assert.True(host.SessionOf(document).IsRunning);
                int history = host.SessionOf(document).History.Count;

                // The look that found no command running was a request ago: the server looks again where it types.
                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                    drawing.TypeScript("CIRCLE\n", false)
                );

                Assert.Contains("command is running", refused.Message);
                Assert.Equal(history, host.SessionOf(document).History.Count);
                Assert.True(host.SessionOf(document).IsRunning);

                // A script that goes on with the command running is allowed to answer it.
                CadRemoteTyped answered = drawing.TypeScript("50,0\n\n", true);
                Assert.True(answered.Completed);
                Assert.Equal(50.0, ((DxfLine)document.Database.ModelSpace.Single()).EndPoint.X, 9);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACommandOfTheUserWaitingInADrawingNotShown_IsNotTypedInto_AndTheDrawingIsNotShown(bool strict)
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument first = host.Add(Blank("A-101.dxf"));
                CadDocument second = host.Add(Blank("B-202.dxf"));
                CadCommandSession waiting = host.SessionOf(first);
                waiting.Feed("LINE");
                waiting.Feed("0,0");
                int history = waiting.History.Count;
                harness.Serve(host);
                CadRemoteDocument other = harness.Connect().Documents.Get("A-101.dxf");

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() =>
                {
                    if (strict)
                    {
                        other.TypeScript("CIRCLE\n", false);
                    }
                    else
                    {
                        other.SendCommand("100,0\n\n");
                    }
                });

                Assert.Contains("A command is running", refused.Message);
                Assert.Same(second, host.ActiveDocument);
                Assert.Equal(history, waiting.History.Count);
                Assert.True(waiting.IsRunning);
                Assert.Empty(first.Database.ModelSpace);
            }
        }

        [Fact]
        public void ACommandAProgramLeftWaiting_IsAnsweredByItAfterAnotherDrawingIsShown_UntilTheUserAnswersIt()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument first = host.Add(Blank("A-101.dxf"));
                CadDocument second = host.Add(Blank("B-202.dxf"));
                harness.Serve(host);
                CadRemoteDocument other = harness.Connect().Documents.Get("A-101.dxf");
                other.SendCommand("LINE 0,0", TimeSpan.FromMilliseconds(100));
                host.Activate(second);

                Assert.False(other.SendCommand("50,0\n", TimeSpan.FromMilliseconds(100)).Completed);
                Assert.Same(first, host.ActiveDocument);
                Assert.Single(first.Database.ModelSpace);

                // The user answers the prompt in the window: the command is theirs from then on.
                host.SessionOf(first).Feed("50,50");
                host.Activate(second);
                Assert.Throws<CadRemoteException>(() => other.SendCommand("0,50\n"));
                Assert.Same(second, host.ActiveDocument);
                Assert.Equal(2, first.Database.ModelSpace.Count());

                // Esc is how a program ends it all the same.
                Assert.True(other.SendCommand("\u001b\n").Completed);
                Assert.False(host.SessionOf(first).IsRunning);
            }
        }

        [Fact]
        public void TheAnswerOfAScriptThatShowsAnotherDrawing_HoldsWhatIsWrittenThere()
        {
            string script = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".scr");
            System.IO.File.WriteAllText(script, "LINE 0,0 1,0 \nCIRCLE 5,5 2\nLINE 0,1 1,1 \n");

            try
            {
                using (var harness = new Harness())
                {
                    var host = new TestHost();
                    CadDocument first = host.Add(Blank("A-101.dxf"));
                    CadDocument second = host.Add(Blank("B-202.dxf"));
                    host.Activate(first);
                    // As the window does for OPEN in a script: the lines left are read in the drawing then shown.
                    host.SessionOf(first).ScriptStepped = () =>
                    {
                        host.Activate(second);
                        return host.SessionOf(second);
                    };
                    harness.Serve(host);
                    CadRemoteDocument drawing = harness.Connect().Documents.Get("A-101.dxf");

                    CadRemoteCommandResult result = drawing.SendCommand("SCRIPT\n" + script + "\n");

                    Assert.Single(second.Database.ModelSpace.OfType<DxfCircle>());
                    Assert.Contains(result.Output, l => l.IndexOf("CIRCLE", StringComparison.Ordinal) >= 0);
                    Assert.True(result.Completed);
                    Assert.Single(second.Database.ModelSpace.OfType<DxfLine>());
                }
            }
            finally
            {
                System.IO.File.Delete(script);
            }
        }

        [Fact]
        public void ACommandForADrawingThatIsNotActive_ShowsItFirst_AndRunsOnIt()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument first = host.Add(Blank("A-101.dxf"));
                CadDocument second = host.Add(Blank("B-202.dxf"));
                host.Activate(first);
                harness.Serve(host);
                CadRemoteDocument other = harness.Connect().Documents.Get("B-202.dxf");

                other.SendCommand("LINE 1,1 2,2\n\n");

                Assert.Same(second, host.ActiveDocument);
                Assert.Single(second.Database.ModelSpace);
                Assert.Empty(first.Database.ModelSpace);
            }
        }

        [Fact]
        public void WhatACommandTypedByAProgramAnswers_IsNotKeptAsRecentInput_ButWhatTheUserTypesAfterIsKept()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();

                // Two points typed through the command op, the one the MCP run_command and Python command use.
                drawing.SendCommand("LINE\n10,10\n60,10\n\n");

                CadCommandSession session = host.SessionOf(document);
                Assert.Single(document.Database.ModelSpace);
                Assert.Empty(session.RecentInput);

                // The user, at the keyboard, answers a command: that is kept, as before.
                drawing.SendCommand("LINE 0,0", TimeSpan.Zero);
                Assert.Empty(session.RecentInput);
                session.Feed("30,30");
                Assert.Single(session.RecentInput);
            }
        }

        [Fact]
        public void AnUnknownCommand_IsAnsweredOnTheCommandLine_AndNothingIsLeftRunning()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                host.Add(Blank("A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();

                CadRemoteCommandResult result = drawing.SendCommand("NOSUCHCOMMAND");

                Assert.True(result.Completed);
                Assert.NotEmpty(result.Output);
                Assert.Throws<ArgumentNullException>(() => drawing.SendCommand(null));
                Assert.Throws<ArgumentOutOfRangeException>(() => drawing.SendCommand("LINE", TimeSpan.FromSeconds(-1)));
            }
        }
    }
}
