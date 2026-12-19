using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// STRETCH over a viewport clipped by a closed polyline, as AutoCAD 2021 does it (probed in accoreconsole on a viewport 100
    /// by 60 about (70, 50) clipped by the pentagon (20, 20), (120, 20), (120, 60), (80, 80), (20, 80), every window displaced by
    /// (10, 5)): the boundary is stretched like any polyline, the viewport takes its frame from the box of the boundary and its
    /// view's centre follows the step of the frame's centre over the scale; a window holding the whole of the pair moves both as
    /// a MOVE does; a window that crosses the viewport's frame and not its boundary, or none of them, changes nothing.
    /// </summary>
    public sealed class ClippedViewportStretchTests
    {
        private static readonly GeoVector3 Shift = new GeoVector3(10, 5, 0);

        /// <summary>A viewport clipped by the pentagon, showing model space about (1 000, 500) at 1:10, 600 high.</summary>
        private static CadDocument Clipped(out CadCommandSession session, out string viewport, out string boundary)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "REC", P(0, 0), P(1000, 1000));
            document.CurrentSpace = document.Spaces[1];
            Run(session, "MV", P(20, 20), P(120, 80));
            DxfViewport made = All<DxfViewport>(document.CurrentSpace).Last();
            made.CustomScale = 0.1;
            made.ViewCenter = new GeoPoint2(1000, 500);
            viewport = made.Handle;
            Run(session, "VPCLIP", new[] { viewport }, Enter);
            Run(session, P(20, 20), P(120, 20), P(120, 60), P(80, 80), P(20, 80), Enter);
            boundary = Entity<DxfViewport>(document, viewport).NonRectClipEntity.Handle;
            return document;
        }

        private static void Stretch(CadCommandSession session, params object[] window) =>
            Run(
                session,
                new object[] { "STRETCH" }
                    .Concat(window)
                    .Concat(new object[] { Enter, P(0, 0), P(10, 5) })
                    .ToArray()
            );

        private static void AssertFrame(
            DxfViewport viewport,
            double x,
            double y,
            double width,
            double height,
            double viewX,
            double viewY,
            double viewHeight
        )
        {
            Near(new GeoPoint3(x, y, 0), viewport.CenterPoint, 1E-6);
            Assert.Equal(width, viewport.Width, 6);
            Assert.Equal(height, viewport.Height, 6);
            Assert.Equal(viewX, viewport.ViewCenter.X, 6);
            Assert.Equal(viewY, viewport.ViewCenter.Y, 6);
            Assert.Equal(viewHeight, viewport.ViewHeight, 6);
        }

        private static GeoPoint3[] Corners(CadDocument document, string boundary)
        {
            DxfPolyline border = Entity<DxfPolyline>(document, boundary);
            return Enumerable.Range(0, border.NumberOfVertices).Select(i => border.GetPoint3dAt(i)).ToArray();
        }

        private static void AssertCorners(CadDocument document, string boundary, params double[] xy)
        {
            GeoPoint3[] corners = Corners(document, boundary);
            Assert.Equal(xy.Length / 2, corners.Length);

            for (int i = 0; i < corners.Length; i++)
            {
                Near(new GeoPoint3(xy[2 * i], xy[2 * i + 1], 0), corners[i], 1E-6);
            }
        }

        [Fact]
        public void AWindowAboutOneCornerOfTheBoundary_StretchesItAndFitsTheViewportToIt()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);

            Stretch(session, "C", P(110, 10), P(130, 40));

            // AutoCAD: the corner (120, 20) goes to (130, 25); the frame is 110 by 60 about (75, 50), its view's centre moved by
            // 5 over the scale, 50 along.
            AssertCorners(document, boundary, 20, 20, 130, 25, 120, 60, 80, 80, 20, 80);
            AssertFrame(Entity<DxfViewport>(document, viewport), 75, 50, 110, 60, 1050, 500, 600);
        }

        [Fact]
        public void AWindowAboutTheLeftSideOfTheBoundary_StretchesItAndFitsTheViewportToIt()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);

            Stretch(session, "C", P(10, 10), P(30, 90));

            AssertCorners(document, boundary, 30, 25, 120, 20, 120, 60, 80, 80, 30, 85);
            AssertFrame(Entity<DxfViewport>(document, viewport), 75, 52.5, 90, 65, 1050, 525, 650);
        }

        [Fact]
        public void AWindowAboutTheCutCornerOfTheBoundary_StretchesItAndFitsTheViewportToIt()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);

            Stretch(session, "C", P(75, 55), P(125, 85));

            AssertCorners(document, boundary, 20, 20, 120, 20, 130, 65, 90, 85, 20, 80);
            AssertFrame(Entity<DxfViewport>(document, viewport), 75, 52.5, 110, 65, 1050, 525, 650);
        }

        [Fact]
        public void ACrossingPolygonAboutOneCornerOfTheBoundary_DoesAsTheWindowDoes()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);

            Stretch(session, "CP", P(110, 10), P(130, 10), P(130, 40), P(110, 40), Enter);

            AssertCorners(document, boundary, 20, 20, 130, 25, 120, 60, 80, 80, 20, 80);
            AssertFrame(Entity<DxfViewport>(document, viewport), 75, 50, 110, 60, 1050, 500, 600);
        }

        [Fact]
        public void AWindowAboutTheWholePair_MovesBothAsAMoveDoes()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);

            Stretch(session, "C", P(0, 0), P(150, 100));

            AssertCorners(document, boundary, 30, 25, 130, 25, 130, 65, 90, 85, 30, 85);
            AssertFrame(Entity<DxfViewport>(document, viewport), 80, 55, 100, 60, 1000, 500, 600);
        }

        [Fact]
        public void AWindowThatCrossesTheFrameAloneOrNothing_ChangesNothing()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);
            string before = document.Database.ToText();

            // The frame's corner (120, 80) lies outside the pentagon: the window holds it and no point of the boundary.
            Stretch(session, "C", P(110, 70), P(130, 90));
            Assert.Equal(before, document.Database.ToText());

            // A window inside the frame that crosses neither.
            Stretch(session, "C", P(60, 40), P(70, 50));
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void APairSelectedBefore_MovesWholeWithItsViewKept()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);
            document.Selection.Set(new[] { viewport, boundary });

            Run(session, "STRETCH", P(0, 0), P(10, 5));

            AssertCorners(document, boundary, 30, 25, 130, 25, 130, 65, 90, 85, 30, 85);
            AssertFrame(Entity<DxfViewport>(document, viewport), 80, 55, 100, 60, 1000, 500, 600);
        }

        [Fact]
        public void AViewportSelectedBeforeWithoutItsBoundary_ChangesNothing()
        {
            CadDocument document = Clipped(out var session, out string viewport, out _);
            string before = document.Database.ToText();
            document.Selection.Set(new[] { viewport });

            Run(session, "STRETCH", P(0, 0), P(10, 5));

            Assert.Equal(before, document.Database.ToText());
        }

        /// <summary>The boxes of the display items of the pair in the current space, as the canvas has them now.</summary>
        private static string Shown(CadDocument document, string viewport, string boundary) =>
            string.Join(
                ";",
                document
                    .GetDisplay(document.CurrentSpace)
                    .Items.Where(i => i.Handle == viewport || i.Handle == boundary)
                    .OrderBy(i => i.Handle, StringComparer.Ordinal)
                    .Select(i =>
                        FormattableString.Invariant(
                            $"{i.Handle}:{i.Bounds.MinX:R},{i.Bounds.MinY:R},{i.Bounds.MaxX:R},{i.Bounds.MaxY:R}"
                        )
                    )
            );

        [Theory]
        [InlineData(110, 10, 130, 40)]
        [InlineData(0, 0, 150, 100)]
        public void ThePairAfterAStretch_IsDrawnInThePatchedDisplay_AsARegenDrawsIt(
            double x1,
            double y1,
            double x2,
            double y2
        )
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);
            string before = Shown(document, viewport, boundary);
            Assert.NotEmpty(before);

            Stretch(session, "C", P(x1, y1), P(x2, y2));

            string patched = Shown(document, viewport, boundary);
            document.Regen();
            Assert.Equal(Shown(document, viewport, boundary), patched);
            Assert.NotEqual(before, patched);
        }

        [Theory]
        [InlineData("MOVE")]
        [InlineData("STRETCH")]
        public void ABoundarySelectedBeforeWithoutItsViewport_MovesAndTheViewportFollowsWithItsViewKept(string command)
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);
            document.Selection.Set(new[] { boundary });

            Run(session, command, P(0, 0), P(10, 5));

            // AutoCAD 2021 (probed: MOVE and STRETCH of the boundary alone): the viewport goes with it, its view's centre kept.
            AssertCorners(document, boundary, 30, 25, 130, 25, 130, 65, 90, 85, 30, 85);
            AssertFrame(Entity<DxfViewport>(document, viewport), 80, 55, 100, 60, 1000, 500, 600);
        }

        [Fact]
        public void ABoundaryMovedAloneWhileTheViewportLayerIsLocked_StillTakesTheViewportWithItsViewKept()
        {
            CadDocument document = Clipped(out var session, out string viewport, out string boundary);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "VP" });
            Entity<DxfViewport>(document, viewport).Layer = "VP";
            Assert.True(CadLayerEditor.SetLocked(document, "VP", true).Succeeded);
            document.Selection.Set(new[] { boundary });

            Run(session, "MOVE", P(0, 0), P(10, 5));

            AssertFrame(Entity<DxfViewport>(document, viewport), 80, 55, 100, 60, 1000, 500, 600);
        }

        [Fact]
        public void AViewportWhoseBoundaryIsItself_IsLeftAloneByAStretch()
        {
            CadDocument made = Clipped(out _, out string viewport, out string boundary);
            string text = made.Database.ToText().Replace("\n340\n" + boundary + "\n", "\n340\n" + viewport + "\n");
            Assert.NotEqual(made.Database.ToText(), text);
            CadDocument document = CadDocument.From(DxfDatabase.Parse(text), "damaged.dxf");
            document.CurrentSpace = document.Spaces[1];
            CadCommandSession session = Session(document);

            Stretch(session, "C", P(0, 0), P(150, 100));

            Assert.NotNull(Entity<DxfViewport>(document, viewport));
        }

        [Theory]
        [InlineData("MOVE")]
        [InlineData("STRETCH")]
        public void APickOnTheFrameOutsideTheBoundary_TakesNothing(string command)
        {
            CadDocument document = Clipped(out var session, out _, out _);
            string before = document.Database.ToText();

            // The corner of the frame at (120, 80) lies outside the pentagon: AutoCAD finds nothing at (120, 70).
            Run(session, command, P(120, 70), Enter, P(0, 0), P(10, 5));

            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void TheStretchOfAWindowAboutACorner_IsUndoneToTheLetter()
        {
            CadDocument document = Clipped(out var session, out _, out _);
            string before = document.Database.ToText();

            Stretch(session, "C", P(110, 10), P(130, 40));
            string after = document.Database.ToText();
            Assert.NotEqual(before, after);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
            Assert.True(document.Redo());
            Assert.Equal(after, document.Database.ToText());
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }
    }
}
