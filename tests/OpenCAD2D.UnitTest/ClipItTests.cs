using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>CLIPIT, the Express Tools command: a block or an image clipped by a curve or a text.</summary>
    public partial class ExpressToolsTests
    {
        private static DxfBlockReference Plate(CadDocument document) =>
            Add(
                document,
                new DxfBlockReference(
                    new GeoPoint3(100, 100, 0),
                    Block(document, "PLATE", Line(-30, -30, 30, 30), Line(-30, 30, 30, -30))
                )
            );

        [Fact]
        public void ClipIt_ACircle_ClipsABlockByAPolygonWithinTheError_OneUndoStep()
        {
            CadDocument document = Blank();
            DxfBlockReference plate = Plate(document);
            DxfCircle circle = Add(document, new DxfCircle(new GeoPoint3(100, 100, 0), GeoVector3.ZAxis, 10.0));
            CadCommandSession session = Session(document);

            Run(session, "CLIPIT");
            Assert.Equal(
                "Pick a POLYLINE, CIRCLE, ARC, ELLIPSE, or TEXT object for clipping edge:",
                session.PromptText
            );
            Run(session, P(110, 100));
            Assert.Equal("Pick an IMAGE, a WIPEOUT, or an XREF/BLOCK to clip:", session.PromptText);
            Run(session, P(70, 70));
            Assert.StartsWith(
                "Enter maximum allowable error distance for resolution of arc segments <",
                session.PromptText
            );
            Run(session, "0.1");

            Assert.False(session.IsRunning);
            DxfSpatialFilter filter = plate.SpatialFilter;
            Assert.NotNull(filter);
            Assert.Equal(32, filter.Points.Count);
            Assert.All(filter.Points, p =>
                Assert.Equal(10.0, p.DistanceTo(new GeoPoint2(circle.Center.X, circle.Center.Y)), 6)
            );
            Assert.Equal("CLIPIT", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Null(((DxfBlockReference)document.FindEntity(plate.Handle)).SpatialFilter);
            Assert.True(document.Redo());
            AssertReopens(document);
        }

        [Fact]
        public void ClipIt_AClosedPolyline_GivesItsCorners_ALockedBlockIsLeft_AndEsc()
        {
            CadDocument document = Blank();
            DxfBlockReference plate = Plate(document);
            DxfPolyline frame = Add(document, Outline(true, 90, 90, 115, 90, 115, 105, 90, 105));
            CadCommandSession session = Session(document);

            Run(session, "CLIPIT", P(90, 95), P(70, 70), Esc);
            Assert.False(session.IsRunning);
            Assert.Null(plate.SpatialFilter);

            Run(session, "CLIPIT", P(90, 95), P(70, 70), Enter);
            Assert.Equal(4, plate.SpatialFilter.Points.Count);

            DxfBlockReference held = Add(
                document,
                new DxfBlockReference(new GeoPoint3(300, 100, 0), plate.BlockTableRecord)
            );
            Lock(document, "HELD", held);
            session = Session(document);
            Run(session, "CLIPIT", P(90, 95), P(270, 70));
            Assert.Contains(session.History, line => line.Contains("locked"));
            Run(session, Esc);
            Assert.Null(held.SpatialFilter);
        }

        [Fact]
        public void ClipIt_AnImage_IsClippedInsideItsFrame()
        {
            CadDocument document = Blank();
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(document.Database);
            var definition = new DxfRasterImageDef("photo.png", new GeoVector2(200, 100));
            images.SetAt("photo", definition);
            var image = new DxfRasterImage(definition);
            image.SetOrientation(new GeoPoint3(0, 0, 0), new GeoVector3(20, 0, 0), new GeoVector3(0, 10, 0));
            Add(document, image);
            Add(document, Outline(true, 10, 2, 30, 2, 30, 8, 10, 8));
            CadCommandSession session = Session(document);

            Run(session, "CLIPIT", P(10, 5), P(0, 0), Enter);

            var clipped = (DxfRasterImage)document.FindEntity(image.Handle);
            Assert.True(clipped.IsClipped);
            // The image is 20 wide of 200 pixels: from x 10 to the right edge, between y 2 and 8.
            Assert.StartsWith(
                "99.5,79.5 199.5,79.5 199.5,19.5 99.5,19.5",
                string.Join(" ", clipped.GetClipBoundary().Select(v => FormattableString.Invariant($"{v.X},{v.Y}")))
            );
            Assert.False(session.IsRunning);
            Assert.Equal("CLIPIT", document.NextUndo.Name);
            AssertReopens(document);
        }
    }
}
