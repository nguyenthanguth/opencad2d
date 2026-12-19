using System.Linq;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// PAN, 'PAN and ZOOM's Enter (<c>&lt;real time&gt;</c>) as AutoCAD 2021 runs them where a window shows the drawing: the
    /// command line says "Press ESC or ENTER to exit, or right-click to display shortcut menu." and the window moves the view
    /// (the prompt's <see cref="CadPrompt.Realtime"/>) until Esc, Enter or Space. -PAN, a script, AutoLISP's <c>command</c>
    /// and a program get the two-point PAN (AutoCAD's console, probed: <c>(command "_.PAN")</c> asks "Specify base point or
    /// displacement:", and typed at its prompt PAN and ZOOM's Enter show the line above). The plan has the line A1 from (0, 0)
    /// to (100, 0) and the circle A3 of radius 10 about (200, 0), its extents centred on x = 255.
    /// </summary>
    public class RealtimePanZoomTests
    {
        private const string RealtimeText = "Press ESC or ENTER to exit, or right-click to display shortcut menu.";

        private static CadCommandSession Viewed(CadDocument document, out CadView view)
        {
            CadCommandSession session = Session(document);
            view = new CadView(1000, 500);
            view.ZoomTo(new DisplayBox(0, 0, 100, 50));
            session.View = view;
            return session;
        }

        [Fact]
        public void PanWithAWindow_AsksForRealtimePan_NotABasePoint()
        {
            CadCommandSession session = Viewed(Plan(), out _);

            Run(session, "PAN");

            Assert.True(session.IsRunning);
            Assert.Equal(RealtimeText, session.PromptText);
            Assert.Equal(CadRealtimeMode.Pan, session.Prompt.Realtime);
        }

        [Fact]
        public void MinusPan_StillAsksTwoPoints_WithAWindow()
        {
            CadCommandSession session = Viewed(Plan(), out _);

            Run(session, "-PAN");

            Assert.Equal("Specify base point or displacement:", session.PromptText);
            Assert.Equal(CadRealtimeMode.None, session.Prompt.Realtime);
        }

        [Fact]
        public void PanWithNoWindow_StillAsksTwoPoints()
        {
            CadCommandSession session = Session(Plan());

            Run(session, "PAN");

            Assert.Equal("Specify base point or displacement:", session.PromptText);
        }

        [Fact]
        public void PanRunByAutoLisp_AsksTwoPoints_AsAutoCADsCommandDoes()
        {
            CadCommandSession session = Viewed(Plan(), out CadView view);

            Run(session, "(command \"_.PAN\")");

            Assert.Equal("Specify base point or displacement:", session.PromptText);

            Run(session, P(0, 0), P(10, 0));

            Assert.False(session.IsRunning);
            Assert.NotEqual(50.0, view.CenterX);
        }

        [Fact]
        public void PanFedByAProgram_AsksTwoPoints()
        {
            CadCommandSession session = Viewed(Plan(), out _);

            Assert.True(session.FeedForProgram(() => session.Feed("PAN")));

            Assert.Equal("Specify base point or displacement:", session.PromptText);
        }

        [Theory]
        [InlineData("enter")]
        [InlineData("escape")]
        [InlineData("space")]
        public void RealtimePan_EndsAtEnterEscAndSpace_WithNoCancelLine(string key)
        {
            CadCommandSession session = Viewed(Plan(), out _);
            Run(session, "PAN");

            if (key == "enter")
            {
                Run(session, Enter);
            }
            else if (key == "escape")
            {
                Run(session, Esc);
            }
            else
            {
                session.Feed(" ");
            }

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, line => line.Contains("*Cancel*"));
        }

        [Fact]
        public void EnterAtZoomsFirstPrompt_AsksForRealtimeZoom()
        {
            CadCommandSession session = Viewed(Plan(), out _);

            Run(session, "ZOOM", Enter);

            Assert.True(session.IsRunning);
            Assert.Equal(RealtimeText, session.PromptText);
            Assert.Equal(CadRealtimeMode.Zoom, session.Prompt.Realtime);

            Run(session, Enter);

            Assert.False(session.IsRunning);
        }

        [Fact]
        public void EnterAtZoomsFirstPrompt_WithNoWindow_LeavesTheViewAsItWas_AndSaysSo()
        {
            CadCommandSession session = Session(Plan());

            Run(session, "ZOOM", Enter);

            Assert.False(session.IsRunning);
            Assert.Equal("Real-time zoom is the mouse wheel's: the view is as it was.", session.History.Last());
        }

        [Fact]
        public void TransparentPan_IsRealtime_AndResumesTheCommandAtEnter()
        {
            CadCommandSession session = Viewed(Plan(), out _);

            Run(session, "LINE", "0,0", "'PAN");

            Assert.Equal(">>" + RealtimeText, session.PromptText);
            Assert.Equal(CadRealtimeMode.Pan, session.Prompt.Realtime);

            Run(session, Enter);

            Assert.Equal("Resuming LINE command.", session.History.Last());
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);
        }

        [Fact]
        public void PanAndZoomKeywords_SwitchTheMode_AndLeaveNoLineInTheHistory()
        {
            CadCommandSession session = Viewed(Plan(), out _);
            Run(session, "PAN");
            int lines = session.History.Count;

            Run(session, "Zoom");

            Assert.Equal(CadRealtimeMode.Zoom, session.Prompt.Realtime);
            Assert.Equal(RealtimeText, session.PromptText);
            Assert.Equal(lines, session.History.Count);

            Run(session, "Pan");

            Assert.Equal(CadRealtimeMode.Pan, session.Prompt.Realtime);
        }

        [Fact]
        public void TheWholeSession_IsOneViewChange_OneUndoStepAndOneZoomPreviousEntry()
        {
            CadDocument document = Plan();
            CadCommandSession session = Viewed(document, out CadView view);
            double startX = view.CenterX;
            double startScale = view.PixelsPerUnit;
            Run(session, "PAN");

            // The window pans with the mouse, then zooms, as the keywords of its menu switch the mode.
            view.Pan(40.0, 10.0);
            Run(session, "Zoom");
            view.ZoomAt(500.0, 250.0, 2.0);
            Run(session, "Pan");
            view.Pan(-5.0, 0.0);
            double endX = view.CenterX;
            double endScale = view.PixelsPerUnit;
            Run(session, Enter);

            Assert.NotEqual(startX, endX);
            Assert.Equal(startScale * 2.0, endScale, 9);
            Assert.Equal("PAN", document.NextUndo.Name);

            // ZOOM Previous restores the view before the whole session, in one step.
            Run(session, "ZOOM", "P");
            Assert.Equal(startX, view.CenterX, 9);
            Assert.Equal(startScale, view.PixelsPerUnit, 9);

            // And U undoes ZOOM Previous, then the session as one.
            Run(session, "U");
            Assert.Equal(endX, view.CenterX, 9);
            Run(session, "U");
            Assert.Equal(startX, view.CenterX, 9);
            Assert.Equal(startScale, view.PixelsPerUnit, 9);
        }

        [Fact]
        public void OriginalKeyword_PutsTheViewBackAsTheSessionFoundIt_AndTheSessionGoesOn()
        {
            CadCommandSession session = Viewed(Plan(), out CadView view);
            double startX = view.CenterX;
            double startScale = view.PixelsPerUnit;
            Run(session, "ZOOM", Enter);
            view.ZoomAt(500.0, 250.0, 4.0);
            view.Pan(30.0, 0.0);

            Run(session, "Original");

            Assert.Equal(startX, view.CenterX, 6);
            Assert.Equal(startScale, view.PixelsPerUnit, 9);
            Assert.True(session.IsRunning);
            Assert.Equal(CadRealtimeMode.Zoom, session.Prompt.Realtime);
        }

        [Fact]
        public void ZoomExtentsInsideRealtime_RunsAndReturnsToTheMode_InZoomToo()
        {
            CadCommandSession session = Viewed(Plan(), out CadView view);
            Run(session, "ZOOM", Enter);

            Run(session, "'ZOOM", "E");

            Assert.Equal(255, view.CenterX, 6);
            Assert.Equal("Resuming ZOOM command.", session.History.Last());
            Assert.Equal(CadRealtimeMode.Zoom, session.Prompt.Realtime);
        }

        [Fact]
        public void ASessionCancelledInsideItsZoomWindow_StillRecordsItsViewChange()
        {
            CadDocument document = Plan();
            CadCommandSession session = Viewed(document, out CadView view);
            double x = view.CenterX;
            double scale = view.PixelsPerUnit;
            Run(session, "ZOOM", Enter);
            view.ZoomAt(500.0, 250.0, 2.0);

            // Zoom Window of the menu, then Esc at its first corner: the cancel goes on to end real-time zoom too.
            Run(session, "'ZOOM", "W", Esc);

            Assert.False(session.IsRunning);
            Assert.Equal(scale * 2.0, view.PixelsPerUnit, 9);
            Assert.Equal("ZOOM", document.NextUndo.Name);

            Run(session, "ZOOM", "P");

            Assert.Equal(scale, view.PixelsPerUnit, 9);
            Assert.Equal(x, view.CenterX, 9);
        }

        [Fact]
        public void ASessionThatRanZoomExtents_IsOneUndoStepAndOneZoomPreviousEntry()
        {
            CadDocument document = Plan();
            CadCommandSession session = Viewed(document, out CadView view);
            double x = view.CenterX;
            double scale = view.PixelsPerUnit;
            Run(session, "PAN");
            view.Pan(40.0, 10.0);
            Run(session, "'ZOOM", "E");
            view.Pan(-5.0, 0.0);
            double endX = view.CenterX;
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(endX, view.CenterX, 9);

            // ZOOM Previous once: the view before the session, and nothing before that.
            Run(session, "ZOOM", "P");
            Assert.Equal(x, view.CenterX, 9);
            Assert.Equal(scale, view.PixelsPerUnit, 9);
            Run(session, "ZOOM", "P");
            Assert.Equal("No previous view saved.", session.History.Last());

            // U takes the ZOOM Previous that found nothing back, a step of no edits (AutoCAD 2021 makes one of every command), then the
            // ZOOM Previous, and then the session in one step, to the view before it.
            Run(session, "U");
            Assert.Equal(x, view.CenterX, 9);
            Run(session, "U");
            Assert.Equal(endX, view.CenterX, 9);
            Run(session, "U");
            Assert.Equal(x, view.CenterX, 9);
            Assert.Equal(scale, view.PixelsPerUnit, 9);
        }

        [Fact]
        public void UAfterASessionThatRanZoomExtents_GoesBackToTheViewBeforeIt()
        {
            CadDocument document = Plan();
            CadCommandSession session = Viewed(document, out CadView view);
            double x = view.CenterX;
            double scale = view.PixelsPerUnit;
            CadUndoStep start = document.NextUndo;
            Run(session, "PAN");
            view.Pan(40.0, 10.0);
            Run(session, "'ZOOM", "E");
            view.Pan(-5.0, 0.0);
            Run(session, Enter);

            Run(session, "U");

            Assert.Equal(x, view.CenterX, 9);
            Assert.Equal(scale, view.PixelsPerUnit, 9);
            Assert.Same(start, document.NextUndo);
        }

        [Fact]
        public void ZoomOutsideRealtimeZoom_IsStillRefusedAtZoomsOwnPrompt()
        {
            CadCommandSession session = Viewed(Plan(), out _);

            Run(session, "ZOOM", "'ZOOM");

            Assert.Contains(CadCommands.ZoomRefusal, session.History);
        }
    }
}
