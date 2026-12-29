using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Runtime;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;
using Polyline = OpenCAD2D.DatabaseServices.Polyline;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The shapes a tool draws, asked of an overrule of a line at the origin (m23/ACAD.md).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ShapeTests : Drawings
    {
        private sealed class Draws : DrawableOverrule
        {
            public Action<Drawable, WorldDraw> Shapes { get; set; }

            public override bool WorldDraw(Drawable drawable, WorldDraw wd)
            {
                Shapes(drawable, wd);
                return true;
            }
        }

        private readonly Draws _overrule = new();
        private bool _added;

        public override void Dispose()
        {
            if (_added)
            {
                Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), _overrule);
            }

            base.Dispose();
        }

        private IReadOnlyList<DisplayItem2> Drawn(Action<Geometry2, SubEntityTraits> shapes)
        {
            Append(Db, NewLine(0));
            return Of((d, wd) => shapes(new Geometry2(wd), wd.SubEntityTraits));
        }

        private IReadOnlyList<DisplayItem2> Of(Action<Drawable, WorldDraw> shapes)
        {
            _overrule.Shapes = shapes;
            Overrule.AddOverrule(RXObject.GetClass(typeof(Line)), _overrule, false);
            _added = true;
            return Document.GetShownDisplay(Document.ModelSpace).Items.ToList();
        }

        // What draws, with the context a text style asks.
        private sealed class Geometry2
        {
            public Geometry2(WorldDraw draw) => Draw = draw;

            public WorldDraw Draw { get; }

            public WorldGeometry G => Draw.Geometry;
        }

        private DisplayBox Box => Document.GetShownDisplay(Document.ModelSpace).Bounds;

        private static void Near(double expected, double actual, double within = 0.01) =>
            Assert.InRange(actual, expected - within, expected + within);

        [Fact]
        public void AnEllipticalArcStartsAtTheTiltedLongAxis_AsAutoCadDrawsIt()
        {
            // AutoCAD 2021: from (16.97, 14.01) for centre (10, 10), axes 8 and 4, 0 to pi, tilted pi / 6.
            Drawn(
                (g, _) =>
                    g.G.EllipticalArc(
                        new Point3d(10, 10, 0),
                        Vector3d.ZAxis,
                        8,
                        4,
                        0,
                        Math.PI,
                        Math.PI / 6,
                        ArcType.ArcChord
                    )
            );

            // The box of the upper half reaches the ellipse's own extreme left of it, sqrt(48 + 4) from the centre.
            Near(10 - Math.Sqrt(52), Box.MinX, 0.1);
            Near(10 + (8 * Math.Cos(Math.PI / 6)), Box.MaxX, 0.1);
            Near(10 + Math.Sqrt(28), Box.MaxY, 0.1);
            Assert.InRange(Box.MinY, 5.9, 6.1);
        }

        [Fact]
        public void ARayAnXlineAndDotsAreDrawn()
        {
            IReadOnlyList<DisplayItem2> items = Drawn(
                (g, _) =>
                {
                    g.G.Ray(new Point3d(70, 0, 0), new Point3d(70, 5, 0));
                    g.G.Xline(new Point3d(80, 0, 0), new Point3d(81, 0, 0));
                    g.G.RowOfDots(4, new Point3d(90, 0, 0), new Vector3d(2, 0, 0));
                    g.G.Polypoint(new Point3dCollection { new Point3d(95, 5, 0) }, null, null);
                }
            );

            Assert.Equal(2, items.OfType<DisplayRay2>().Count());
            Assert.Equal(7, items.Count);
            Near(96, Box.MaxX);
        }

        [Fact]
        public void FillAlwaysFillsPolygonsAndCircles_AndNoOutline()
        {
            IReadOnlyList<DisplayItem2> items = Drawn(
                (g, t) =>
                {
                    t.FillType = FillType.FillAlways;
                    t.Color = 1;
                    g.G.Polygon(
                        new Point3dCollection { new Point3d(30, 0, 0), new Point3d(40, 0, 0), new Point3d(40, 10, 0) }
                    );
                    g.G.Circle(new Point3d(60, 5, 0), 5, Vector3d.ZAxis);
                }
            );

            Assert.Equal(2, items.OfType<DisplayFill2>().Count());
            Assert.Equal(2, items.Count);
            Assert.All(items, i => Assert.Equal(0xFF0000, i.Style.Rgb));
            Near(65, Box.MaxX);
        }

        [Fact]
        public void APolylineKeepsItsWidths_AndSegmentsOfItAreDrawn()
        {
            var wide = new Polyline();
            wide.AddVertexAt(0, new Point2d(0, 50), 0, 2, 2);
            wide.AddVertexAt(1, new Point2d(20, 50), 1, 0, 0);
            wide.AddVertexAt(2, new Point2d(30, 50), 0, 0, 0);
            Drawn((g, _) => g.G.Polyline(wide, 0, 1));

            Near(49, Box.MinY);
            Near(51, Box.MaxY);
            Near(20, Box.MaxX);
        }

        [Fact]
        public void TransformsStack_AndANormalIsItsPlane()
        {
            var seen = new List<Matrix3d>();
            Drawn(
                (g, _) =>
                {
                    g.G.PushModelTransform(new Vector3d(1, 0, 0));
                    seen.Add(g.G.ModelToWorldTransform);
                    g.G.PopModelTransform();
                    g.G.PushModelTransform(Matrix3d.Displacement(new Vector3d(1, 2, 0)));
                    g.G.PushModelTransform(Matrix3d.Scaling(2, Point3d.Origin));
                    g.G.WorldLine(Point3d.Origin, new Point3d(5, 0, 0));
                }
            );

            Assert.Equal(Matrix3d.PlaneToWorld(new Vector3d(1, 0, 0)), seen[0]);
            Near(1, Box.MinX);
            Near(11, Box.MaxX);
            Near(2, Box.MinY);
        }

        [Fact]
        public void AClipBoundaryOfTwoPointsClipsToTheirRectangle_UntilPopped()
        {
            var clip = new ClipBoundary();
            clip.SetAptPoints(new Point2dCollection { new Point2d(0, 30), new Point2d(50, 45) });
            var clipping = new List<bool>();
            IReadOnlyList<DisplayItem2> items = Drawn(
                (g, _) =>
                {
                    g.G.PushClipBoundary(clip);
                    clipping.Add(g.Draw.Context.IsBoundaryClipping);
                    g.G.WorldLine(new Point3d(-20, 35, 0), new Point3d(120, 35, 0));
                    g.G.PopClipBoundary();
                    clipping.Add(g.Draw.Context.IsBoundaryClipping);
                    g.G.WorldLine(new Point3d(-20, 40, 0), new Point3d(120, 40, 0));
                }
            );

            Assert.Equal(new[] { true, false }, clipping);
            Assert.NotNull(items[0].BlockClip);
            Near(0, items[0].BlockClip.Bounds.MinX);
            Near(50, items[0].BlockClip.Bounds.MaxX);
            Assert.Null(items[1].BlockClip);
        }

        [Fact]
        public void TextsAreReadForTheirCodes_AsWrittenWhereRaw_AndMeasuredAsAutoCadDoes()
        {
            var sizes = new List<(double, double)>();
            var style = new OpenCAD2D.GraphicsInterface.TextStyle();
            Assert.Equal((2.5, 1.0, 1.0), (style.TextSize, style.XScale, style.TrackingPercent));
            IReadOnlyList<DisplayItem2> items = Drawn(
                (g, _) =>
                {
                    style.FromTextStyleTableRecord("Standard");
                    Assert.Equal(("Standard", "txt", 2.5), (style.StyleName, style.FileName, style.TextSize));
                    style.TextSize = 5;
                    g.G.Text(Point3d.Origin, Vector3d.ZAxis, Vector3d.XAxis, "A%%dB", false, style);
                    g.G.Text(new Point3d(0, 10, 0), Vector3d.ZAxis, Vector3d.XAxis, "A%%dB", true, style);
                    g.G.Text(new Point3d(0, 20, 0), Vector3d.ZAxis, Vector3d.XAxis, 5, 1, 0, "x%%d");

                    foreach (bool raw in new[] { false, true })
                    {
                        Extents2d box = style.ExtentsBox("A%%dB", true, raw, g.Draw);
                        sizes.Add((box.MaxPoint.X - box.MinPoint.X, box.MaxPoint.Y - box.MinPoint.Y));
                    }
                }
            );

            Assert.DoesNotContain(Session.History, l => l.Contains("error", StringComparison.Ordinal));
            Assert.Equal(new[] { "A°B", "A%%dB", "x°" }, items.OfType<DisplayText2>().Select(t => t.Text));
            // The width is that the words are drawn with, so it follows the fonts found (AutoCAD 2021 with txt: 13.33, and
            // 25 raw); the codes kept as written are wider.
            Assert.True(sizes[0].Item1 > 5);
            Assert.True(sizes[1].Item1 > 1.5 * sizes[0].Item1);
            Near(5, sizes[0].Item2);
            var missing = Assert.Throws<OpenCAD2D.Runtime.Exception>(() => style.FromTextStyleTableRecord("Nope"));
            Assert.Equal(ErrorStatus.KeyNotFound, missing.ErrorStatus);
        }

        [Fact]
        public void APixelOfOneNumberHasBlueInItsHighestByte()
        {
            var pixel = new PixelBGRA32(0x04030201);
            Assert.Equal((4, 3, 2, 1), ((int)pixel.Blue, (int)pixel.Green, (int)pixel.Red, (int)pixel.Alpha));
        }

        [Fact]
        public void APictureOfPlainPixelsIsDrawnWhereItsCornerAndSidesSay()
        {
            byte[] pixels = { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 0 };
            GCHandle pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);

            try
            {
                using var image = new ImageBGRA32(2, 2, pinned.AddrOfPinnedObject());
                IReadOnlyList<DisplayItem2> items = Drawn(
                    (g, _) =>
                    {
                        g.G.PushModelTransform(Matrix3d.Displacement(new Vector3d(10, 0, 0)));
                        g.G.Image(image, Point3d.Origin, new Vector3d(40, 0, 0), new Vector3d(0, 20, 0));
                        g.G.PopModelTransform();
                    }
                );

                var picture = Assert.IsType<DisplayImage2>(Assert.Single(items));
                Assert.Equal((10.0, 0.0, 40.0, 20.0), (picture.X, picture.Y, picture.Ux, picture.Vy));
                Assert.Equal(new byte[] { 137, 80, 78, 71 }, picture.Picture.Take(4));

                // The first row of the pixels is the bottom one, as AutoCAD 2021 plots them; a PNG begins at the top.
                int length =
                    (picture.Picture[33] << 24)
                    | (picture.Picture[34] << 16)
                    | (picture.Picture[35] << 8)
                    | picture.Picture[36];
                using var rows = new MemoryStream();
                using (var packed = new MemoryStream(picture.Picture, 41, length))
                using (var zlib = new ZLibStream(packed, CompressionMode.Decompress))
                {
                    zlib.CopyTo(rows);
                }

                Assert.Equal(
                    new byte[] { 0, 0, 0, 255, 255, 255, 255, 255, 0, 0, 255, 0, 0, 255, 0, 255, 0, 255 },
                    rows.ToArray()
                );
            }
            finally
            {
                pinned.Free();
            }
        }

        [Fact]
        public void LayerLinetypeWeightAndScaleOfTheTraitsGoOnTheShapes()
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
                var layer = new LayerTableRecord
                {
                    Name = "MARKS",
                    Color = OpenCAD2D.Colors.Color.FromColorIndex(OpenCAD2D.Colors.ColorMethod.ByAci, 2),
                };
                layers.Add(layer);
                tr.AddNewlyCreatedDBObject(layer, true);
                tr.Commit();
            }

            IReadOnlyList<DisplayItem2> items = Drawn(
                (g, t) =>
                {
                    using Transaction tr = Db.TransactionManager.StartTransaction();
                    var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForRead);
                    t.Layer = layers["MARKS"];
                    t.LineWeight = LineWeight.LineWeight050;
                    g.G.WorldLine(Point3d.Origin, new Point3d(5, 0, 0));
                }
            );

            DisplayItem2 line = Assert.Single(items);
            Assert.Equal(("MARKS", 0xFFFF00, 0.5), (line.Layer, line.Style.Rgb, line.Style.LineWeight));
        }

        [Fact]
        public void TheObjectDrawnByItsOwnWorldDrawStands_AndAgainMoved()
        {
            Append(Db, NewLine(0));
            IReadOnlyList<DisplayItem2> items = Of(
                (d, wd) =>
                {
                    d.WorldDraw(wd);
                    wd.Geometry.PushModelTransform(Matrix3d.Displacement(new Vector3d(0, 30, 0)));
                    wd.Geometry.Draw(d);
                    wd.Geometry.PopModelTransform();
                }
            );

            Assert.Equal(new[] { 0.0, 30.0 }, items.Select(i => i.Bounds.MinY));
        }
    }
}
