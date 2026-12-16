using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The ghost STRETCH draws for the objects it moves whole, as the click leaves a viewport clipped by a boundary: a viewport
    /// moved without its boundary is refitted to the boundary where it stands (the click's viewport clip follow), so the ghost
    /// draws it nowhere; moved with its boundary, it goes with it.
    /// </summary>
    public class StretchViewportGhostTests
    {
        private static CadDocument Clipped(out string viewport, out string boundary)
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "clipped.dxf");
            var session = new CadCommandSession(document) { PickAperture = 1.0 };
            document.CurrentSpace = document.Spaces[1];
            session.Feed("MV");
            session.Feed(new GeoPoint2(10, 10));
            session.Feed(new GeoPoint2(110, 110));
            viewport = document.CurrentSpace.Block.OfType<DxfViewport>().Last().Handle;
            session.Feed("VPCLIP");
            session.FeedSelection(new[] { viewport });
            session.Enter();

            foreach (
                GeoPoint2 corner in new[]
                {
                    new GeoPoint2(20, 20),
                    new GeoPoint2(100, 20),
                    new GeoPoint2(100, 80),
                    new GeoPoint2(20, 80),
                }
            )
            {
                session.Feed(corner);
            }

            session.Enter();
            boundary = ((DxfViewport)document.FindEntity(viewport)).NonRectClipEntity.Handle;
            return document;
        }

        private static int ViewportsOf(CadDocument document, params string[] handles)
        {
            var ghost = new CadGhost();
            ghost.Paths(document, document.CurrentSpace, handles, 0.1);
            return ghost.MovedViewports(Affine2.Translation(25, 15)).Count;
        }

        [Fact]
        public void AClippedViewportMovedWithoutItsBoundary_IsDrawnNowhere()
        {
            CadDocument document = Clipped(out string viewport, out _);

            Assert.Equal(0, ViewportsOf(document, viewport));
        }

        [Fact]
        public void AClippedViewportMovedWithItsBoundary_IsDrawnOnce()
        {
            CadDocument document = Clipped(out string viewport, out string boundary);

            Assert.Equal(1, ViewportsOf(document, viewport, boundary));
        }
    }
}
