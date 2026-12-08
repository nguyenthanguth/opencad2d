using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for CMD-14 (UNDO Back without a mark requires Yes or No) and CMD-13 (ZOOM through an unlocked
    /// viewport offers Center, Scale and Object, and both ZOOM paths refuse bad text with AutoCAD's words and ask again).
    /// </summary>
    public sealed class EditAndZoomFixTests
    {
        private const string ZoomPrompt =
            "Specify corner of window, enter a scale factor (nX or nXP), or\n[All/Center/Dynamic/Extents/Previous/Scale/Window/Object] <real time>:";

        private static DxfViewport Viewport(CadDocument document, string handle) =>
            (DxfViewport)document.FindEntity(handle);

        private static CadDocument WithViewport(out CadCommandSession session, out string handle, out CadView paper)
        {
            CadDocument document = Blank();
            session = Session(document);
            session.Tolerance = Tolerance.Default;

            // Model space extents (0, 0) to (2000, 1000) so a 200x100 viewport fits at ViewHeight = 1000, ViewCenter = (1000, 500).
            Run(session, "LINE", P(0, 0), P(2000, 1000), Enter);

            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            handle = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;

            paper = new CadView(800, 600);
            paper.ZoomTo(new DisplayBox(0, 0, 420, 297));
            session.View = paper;
            return document;
        }

        [Fact]
        public void UndoBack_WithNoMark_RefusesNonYesNoTextAndAsksAgainWithoutUndoing()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());

            Run(session, "UNDO", "Back");
            Assert.True(session.IsRunning);
            Assert.Equal("This will undo everything. OK? <Y>", session.PromptText);

            // AutoCAD 2021: "cancel" or "0" is refused with "Yes or No, please." and asked again; nothing is undone.
            Run(session, "cancel");
            Assert.True(session.IsRunning);
            Assert.Equal("Yes or No, please.", session.History.Last());
            Assert.Equal("This will undo everything. OK? <Y>", session.PromptText);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());

            Run(session, "0");
            Assert.True(session.IsRunning);
            Assert.Equal("Yes or No, please.", session.History.Last());
            Assert.Equal("This will undo everything. OK? <Y>", session.PromptText);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());

            // Answering N ends the command without undoing anything.
            Run(session, "N");
            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());
        }

        [Fact]
        public void UndoBack_WithNoMark_AcceptsEnterAndYesAfterRefusal_AndEscLeavesDrawingIntact()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);

            Run(session, "UNDO", "Back", "foo", Esc);
            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count());

            Run(session, "UNDO", "Back", "foo");
            Assert.True(session.IsRunning);
            Assert.Equal("Yes or No, please.", session.History.Last());

            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal("Everything has been undone", session.History.Last());
        }

        [Fact]
        public void ZoomInModelSpace_RefusesBadTextWithAutoCadWords_AndAsksAgain()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var view = new CadView(1000, 500);
            session.View = view;

            Run(session, "ZOOM", "foo");
            Assert.True(session.IsRunning);
            Assert.Equal("ZOOM", session.Current.Name);
            Assert.Equal("Requires a distance, numberX, or option keyword.", session.History.Last());
            Assert.Equal(ZoomPrompt, session.PromptText);

            // AutoCAD 2021 (accoreconsole): non-numeric text and fractions with non-positive denominators get the keyword refusal.
            foreach (string bad in new[] { "fooXP", "1/0", "1/-2", "-1/-50XP" })
            {
                Run(session, bad);
                Assert.True(session.IsRunning);
                Assert.Equal("Requires a distance, numberX, or option keyword.", session.History.Last());
                Assert.Equal(ZoomPrompt, session.PromptText);
            }

            // AutoCAD 2021 (accoreconsole): valid numbers <= 0 (plain, nX, nXP, or fractions) get "Value must be positive and nonzero.".
            foreach (string nonPositive in new[] { "0", "-2", "-2X", "0XP", "-1/2", "0/2", "-1/50XP" })
            {
                Run(session, nonPositive);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal(ZoomPrompt, session.PromptText);
            }

            // A valid option after the refusals runs and ends ZOOM.
            Run(session, "E");
            Assert.False(session.IsRunning);
            Assert.Equal(255, view.CenterX, 6);
        }

        [Fact]
        public void ZoomInModelSpace_FractionsAndSubPromptRefusals_MatchAutoCad2021()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);
            var view = new CadView(1000, 500);
            session.View = view;

            Run(session, "ZOOM", "E");

            // Fractions work at the main ZOOM prompt (1/2 scales limits keeping VIEWCTR, 1/2X halves the current magnification).
            double limitsPpu = view.Height / 297.0;
            Run(session, "ZOOM", "1/2");
            Assert.False(session.IsRunning);
            Assert.Equal(0.5 * limitsPpu, view.PixelsPerUnit, 9);

            Run(session, "ZOOM", "1/2X");
            Assert.False(session.IsRunning);
            Assert.Equal(0.25 * limitsPpu, view.PixelsPerUnit, 9);

            // ZOOM Scale: bad nXP re-asks with AutoCAD's words (not the paper-scale note); fractions work.
            Run(session, "ZOOM", "S", "fooXP");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires a distance (or numberX).", session.History.Last());
            Assert.Equal("Enter a scale factor (nX or nXP):", session.PromptText);

            foreach (string nonPositive in new[] { "0XP", "0", "-2", "-2X" })
            {
                Run(session, nonPositive);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal("Enter a scale factor (nX or nXP):", session.PromptText);
            }

            Run(session, "1/2");
            Assert.False(session.IsRunning);
            Assert.Equal(0.5 * limitsPpu, view.PixelsPerUnit, 9);

            // ZOOM Center in model space: nXP scales relative to the current view (AutoCAD 2021 probe3), invalid text re-asks, <= 0 says positive/nonzero, fractions work.
            double heightBeforeCenter = view.Height / view.PixelsPerUnit;
            Run(session, "ZOOM", "C", "50,60", "2XP");
            Assert.False(session.IsRunning);
            Assert.Equal(50.0, view.CenterX, 6);
            Assert.Equal(60.0, view.CenterY, 6);
            Assert.Equal(heightBeforeCenter / 2.0, view.Height / view.PixelsPerUnit, 6);

            Run(session, "ZOOM", "C", "50,60", "fooXP");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires a distance (or numberX).", session.History.Last());

            foreach (string nonPositive in new[] { "0XP", "0", "-2", "-2X" })
            {
                Run(session, nonPositive);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            }

            Run(session, "1/2");
            Assert.False(session.IsRunning);
            Assert.Equal(50.0, view.CenterX, 6);
            Assert.Equal(60.0, view.CenterY, 6);
            Assert.Equal(0.5, view.Height / view.PixelsPerUnit, 6);

            Run(session, "ZOOM", "C", "0,0", "1/2X");
            Assert.False(session.IsRunning);
            Assert.Equal(0.0, view.CenterX, 6);
            Assert.Equal(0.0, view.CenterY, 6);
            Assert.Equal(1.0, view.Height / view.PixelsPerUnit, 6);
        }

        [Fact]
        public void ZoomThroughViewport_OffersAllOptions_RefusesBadTextAndAsksAgain()
        {
            CadDocument document = WithViewport(out CadCommandSession session, out string handle, out CadView paper);
            double paperZoom = paper.PixelsPerUnit;
            Assert.True(document.EnterViewport(handle));

            Run(session, "ZOOM");
            Assert.True(session.IsRunning);
            Assert.Equal(ZoomPrompt, session.PromptText);

            foreach (string bad in new[] { "foo", "fooXP", "-1/-50XP" })
            {
                Run(session, bad);
                Assert.True(session.IsRunning);
                Assert.Equal("Requires a distance, numberX, or option keyword.", session.History.Last());
                Assert.Equal(ZoomPrompt, session.PromptText);
            }

            foreach (string nonPositive in new[] { "0XP", "-2XP", "0", "-2", "-2X" })
            {
                Run(session, nonPositive);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal(ZoomPrompt, session.PromptText);
            }

            Run(session, "2X");
            Assert.False(session.IsRunning);
            Assert.Equal(500, Viewport(document, handle).ViewHeight, 9);
            Assert.Equal(paperZoom, paper.PixelsPerUnit);
            Assert.Equal("ZOOM", document.NextUndo.Name);
        }

        [Fact]
        public void ZoomThroughViewport_Center_SetsCenterAndHeightOrMagnificationOrPaperScale()
        {
            CadDocument document = WithViewport(out CadCommandSession session, out string handle, out CadView paper);
            double paperZoom = paper.PixelsPerUnit;
            Assert.True(document.EnterViewport(handle));

            Run(session, "ZOOM", "C");
            Assert.Equal("Specify center point:", session.PromptText);
            Run(session, "250,150");
            Assert.Equal("Enter magnification or height <1000.0000>:", session.PromptText);

            Run(session, "fooXP");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires a distance (or numberX).", session.History.Last());
            Assert.Equal("Enter magnification or height <1000.0000>:", session.PromptText);

            foreach (string nonPositive in new[] { "0XP", "0", "-2" })
            {
                Run(session, nonPositive);
                Assert.True(session.IsRunning);
                Assert.Equal("Value must be positive and nonzero.", session.History.Last());
                Assert.Equal("Enter magnification or height <1000.0000>:", session.PromptText);
            }

            Run(session, "400");
            Assert.False(session.IsRunning);
            Near(P(250, 150), Viewport(document, handle).ViewCenter);
            Assert.Equal(400, Viewport(document, handle).ViewHeight, 9);
            Assert.Equal(paperZoom, paper.PixelsPerUnit);
            Assert.Equal("ZOOM", document.NextUndo.Name);

            Run(session, "ZOOM", "C", "250,150", "2X");
            Assert.False(session.IsRunning);
            Near(P(250, 150), Viewport(document, handle).ViewCenter);
            Assert.Equal(200, Viewport(document, handle).ViewHeight, 9);

            Run(session, "ZOOM", "C", "300,200", Enter);
            Assert.False(session.IsRunning);
            Near(P(300, 200), Viewport(document, handle).ViewCenter);
            Assert.Equal(200, Viewport(document, handle).ViewHeight, 9);

            Run(session, "ZOOM", "C", "100,100", "1/50XP");
            Assert.False(session.IsRunning);
            Near(P(100, 100), Viewport(document, handle).ViewCenter);
            Assert.Equal(5000, Viewport(document, handle).ViewHeight, 9);
            Assert.Equal(0.02, Viewport(document, handle).CustomScale, 12);

            // Twisted viewport: Center converts the model point into the viewport's view coordinates.
            Viewport(document, handle).TwistAngle = Math.PI / 2.0;
            Run(session, "ZOOM", "C", "100,50", "250");
            Assert.False(session.IsRunning);
            DxfViewport twisted = Viewport(document, handle);
            Near(P(100, 50), CadViewports.FromView(twisted, twisted.ViewCenter));
            Assert.Equal(250, twisted.ViewHeight, 9);
        }

        [Fact]
        public void ZoomThroughViewport_Scale_SupportsPlainRelativeAndPaperScaleFactors()
        {
            CadDocument document = WithViewport(out CadCommandSession session, out string handle, out CadView paper);
            double paperZoom = paper.PixelsPerUnit;
            Assert.True(document.EnterViewport(handle));

            Run(session, "ZOOM", "S");
            Assert.Equal("Enter a scale factor (nX or nXP):", session.PromptText);

            Run(session, "fooXP");
            Assert.True(session.IsRunning);
            Assert.Equal("Requires a distance (or numberX).", session.History.Last());
            Assert.Equal("Enter a scale factor (nX or nXP):", session.PromptText);

            Run(session, "0XP");
            Assert.True(session.IsRunning);
            Assert.Equal("Value must be positive and nonzero.", session.History.Last());
            Assert.Equal("Enter a scale factor (nX or nXP):", session.PromptText);

            Run(session, "2X");
            Assert.False(session.IsRunning);
            Assert.Equal(500, Viewport(document, handle).ViewHeight, 9);
            Assert.Equal(paperZoom, paper.PixelsPerUnit);

            Run(session, "ZOOM", "S", "1/50XP");
            Assert.False(session.IsRunning);
            Assert.Equal(5000, Viewport(document, handle).ViewHeight, 9);
            Assert.Equal(0.02, Viewport(document, handle).CustomScale, 12);

            Run(session, "ZOOM", "S", "2");
            Assert.False(session.IsRunning);
            // AutoCAD 2021: plain 2 scales model limits height (297 / 2 = 148.5) keeping center.
            Assert.Equal(148.5, Viewport(document, handle).ViewHeight, 9);

            // Previous goes back through the viewport's own view history.
            Run(session, "ZOOM", "P");
            Assert.Equal(5000, Viewport(document, handle).ViewHeight, 9);
            Run(session, "ZOOM", "P");
            Assert.Equal(500, Viewport(document, handle).ViewHeight, 9);
        }

        [Fact]
        public void ZoomThroughViewport_Object_FitsSelectedObjects_AndRefusesTransparently()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "LINE", P(0, 0), P(200, 0), Enter);
            string a = All<DxfLine>(document.ModelSpace).Last().Handle;
            Run(session, "LINE", P(1000, 500), P(1200, 600), Enter);
            string b = All<DxfLine>(document.ModelSpace).Last().Handle;

            document.CurrentSpace = document.Spaces[1];
            Run(session, "MVIEW", P(10, 10), P(210, 110));
            string handle = All<DxfViewport>(document.CurrentSpace).Last(v => v.Number != 1).Handle;
            var paper = new CadView(800, 600);
            paper.ZoomTo(new DisplayBox(0, 0, 420, 297));
            session.View = paper;
            double paperZoom = paper.PixelsPerUnit;

            Assert.True(document.EnterViewport(handle));

            // ZOOM Object fits the selected model line inside the 200x100 viewport without touching paper view.
            Run(session, "ZOOM", "O");
            Assert.Equal("Select objects:", session.PromptText);
            session.FeedSelection(new[] { b });
            session.Enter();

            Assert.False(session.IsRunning);
            Near(P(1100, 550), Viewport(document, handle).ViewCenter);
            Assert.Equal(100, Viewport(document, handle).ViewHeight, 9);
            Assert.Equal(paperZoom, paper.PixelsPerUnit);
            Assert.Equal("ZOOM", document.NextUndo.Name);

            // Empty selection leaves the viewport view as it was.
            Run(session, "ZOOM", "O", Enter);
            Assert.False(session.IsRunning);
            Near(P(1100, 550), Viewport(document, handle).ViewCenter);
            Assert.Equal(100, Viewport(document, handle).ViewHeight, 9);

            // Transparent 'ZOOM Object during MOVE through the viewport keeps the AutoCAD refusal and preserves MOVE's gathering.
            Run(session, "MOVE");
            session.FeedSelection(new[] { a });
            Assert.Equal(new[] { a }, session.Gathering);

            Run(session, "'ZOOM", "O");
            Assert.True(session.IsTransparent);
            Assert.Equal(">>Select objects:", session.PromptText);
            Assert.Empty(session.Gathering);
            session.FeedSelection(new[] { b });
            session.Enter();

            Assert.Equal("** Requires a regen, cannot be transparent.", session.History[session.History.Count - 2]);
            Assert.Equal("Resuming MOVE command.", session.History.Last());
            Assert.Equal("MOVE", session.Current.Name);
            Assert.Equal(new[] { a }, session.Gathering);
            Near(P(1100, 550), Viewport(document, handle).ViewCenter);
            Assert.Equal(100, Viewport(document, handle).ViewHeight, 9);

            Run(session, Enter, "0,0", "0,25");
            Assert.False(session.IsRunning);
            Near(new GeoPoint3(0, 25, 0), Entity<DxfLine>(document, a).StartPoint);
            Near(new GeoPoint3(1000, 500, 0), Entity<DxfLine>(document, b).StartPoint);
        }
    }
}
