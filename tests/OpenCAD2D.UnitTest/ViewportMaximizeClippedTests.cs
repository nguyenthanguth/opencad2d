using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// VPMAX and VPMIN on a viewport clipped by VPCLIP, as AutoCAD 2021 runs them: the clipped viewport is maximized like any
    /// other and the others of the layout go off; VPMIN gives back the layout as it was, the clip and its frame included. A
    /// rectangle from (0, 0) to (2 000, 1 000) in model space; on Layout1 a viewport 200 by 100 about (110, 60) clipped to an L
    /// (the box 160 by 60 about (110, 60)) and a viewport 60 by 60 about (300, 60); a canvas of 1 000 by 600 pixels over the sheet.
    /// </summary>
    public sealed class ViewportMaximizeClippedTests
    {
        private static CadDocument WithClippedViewport(
            out CadCommandSession session,
            out string clipped,
            out string other
        )
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "REC", P(0, 0), P(2000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            Run(session, "MV", P(270, 30), P(330, 90));
            var viewports = All<DxfViewport>(document.CurrentSpace);
            clipped = viewports[viewports.Count - 2].Handle;
            other = viewports[viewports.Count - 1].Handle;
            Run(session, "VPCLIP", new[] { clipped }, Enter);
            Run(session, P(30, 30), P(190, 30), P(190, 60), P(110, 60), P(110, 90), P(30, 90), Enter);
            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(0, 0, 400, 240), 0.0);
            session.View = view;
            return document;
        }

        private static DxfViewport Viewport(CadDocument document, string handle) =>
            Entity<DxfViewport>(document, handle);

        [Fact]
        public void AClippedViewport_IsMaximized_AndTheOtherGoesOff()
        {
            CadDocument document = WithClippedViewport(
                out CadCommandSession session,
                out string clipped,
                out string other
            );
            DisplayBox shown = session.View.VisibleBox;
            double margin = 10.0 / session.View.PixelsPerUnit;

            Run(session, "VPMAX", (object)new[] { clipped });

            Assert.False(session.IsRunning);
            Assert.True(document.IsViewportMaximized);
            Assert.Equal(clipped, document.MaximizedViewportHandle);
            DxfViewport max = Viewport(document, clipped);
            Assert.Equal(shown.Width - 2 * margin, max.Width, 6);
            Assert.Equal(shown.Height - 2 * margin, max.Height, 6);
            Assert.False(Viewport(document, other).On);
            Assert.Equal("VPMAX", document.NextUndo.Name);
        }

        [Fact]
        public void Vpmin_OnAClippedViewport_GivesBackTheLayoutExactly()
        {
            CadDocument document = WithClippedViewport(
                out CadCommandSession session,
                out string clipped,
                out string other
            );
            string before = document.Database.ToText();
            DxfViewport start = Viewport(document, clipped);
            string clip = start.NonRectClipEntity.Handle;
            Run(session, "VPMAX", (object)new[] { clipped });

            Run(session, "VPMIN");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("No viewport is currently maximized.", session.History);
            Assert.False(document.IsViewportMaximized);
            Assert.True(Viewport(document, other).On);
            DxfViewport back = Viewport(document, clipped);
            Assert.Equal(clip, back.NonRectClipEntity.Handle);
            Assert.True(back.NonRectClipOn);
            Assert.Equal(160.0, back.Width, 9);
            Assert.Equal(60.0, back.Height, 9);
            Assert.Equal(110.0, back.CenterPoint.X, 9);
            Assert.Equal(60.0, back.CenterPoint.Y, 9);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void AZoomWhileAClippedViewportIsMaximized_KeepsItMaximized_AndVpminStillGivesBackTheLayout()
        {
            CadDocument document = WithClippedViewport(
                out CadCommandSession session,
                out string clipped,
                out string other
            );
            string before = document.Database.ToText();
            Run(session, "VPMAX", (object)new[] { clipped });
            DxfViewport max = Viewport(document, clipped);
            double width = max.Width;

            Assert.True(document.SetViewportView(clipped, new GeoPoint2(500, 300), 400.0, "ZOOM").Succeeded);

            Assert.True(document.IsViewportMaximized);
            Assert.Equal(width, Viewport(document, clipped).Width, 9);
            Assert.False(Viewport(document, other).On);

            Run(session, "VPMIN");

            Assert.False(document.IsViewportMaximized);
            Assert.True(Viewport(document, other).On);
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void UndoingAndRedoingVpmaxOnAClippedViewport_FollowsTheMaximizing()
        {
            CadDocument document = WithClippedViewport(
                out CadCommandSession session,
                out string clipped,
                out string other
            );
            Run(session, "VPMAX", (object)new[] { clipped });
            Run(session, "VPMIN");

            Assert.True(document.Undo());
            Assert.True(document.IsViewportMaximized);
            Assert.False(Viewport(document, other).On);

            Assert.True(document.Undo());
            Assert.False(document.IsViewportMaximized);
            Assert.True(Viewport(document, other).On);
        }

        [Fact]
        public void AMaximizedClippedViewport_IsDrawnWithItsWholeFrame_AndItsClipAgainAfterVpmin()
        {
            CadDocument document = WithClippedViewport(out CadCommandSession session, out string clipped, out _);
            DisplayViewport2 Shown() =>
                document
                    .GetDisplay(document.CurrentSpace)
                    .Items.OfType<DisplayViewport2>()
                    .Single(v => v.Handle == clipped);
            Assert.NotNull(Shown().Clip);

            Run(session, "VPMAX", (object)new[] { clipped });
            Assert.Null(Shown().Clip);

            Run(session, "VPMIN");
            Assert.NotNull(Shown().Clip);
        }

        [Fact]
        public void AnOutputOfALayoutWithAMaximizedClippedViewport_SeesBothViewportsAsTheyWereBeforeVpmax()
        {
            CadDocument document = WithClippedViewport(
                out CadCommandSession session,
                out string clipped,
                out string other
            );
            Run(session, "VPMAX", (object)new[] { clipped });

            using (document.MinimizedForOutput())
            {
                Assert.Equal(160.0, Viewport(document, clipped).Width, 9);
                Assert.Equal(60.0, Viewport(document, clipped).Height, 9);
                Assert.True(Viewport(document, other).On);
            }

            Assert.True(document.IsViewportMaximized);
            Assert.False(Viewport(document, other).On);
        }
    }
}
