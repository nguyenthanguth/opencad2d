using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What a plot of a layout to SVG (SVGOUT), EPS (PSOUT) and WMF (WMFOUT) draws of its viewports, as AutoCAD 2021 plots them: the
    /// frame, and the model space through it, cut to the frame or to the outline VPCLIP gave, with the layers frozen in the viewport
    /// left out, the view turned by its twist, and the patterns laid out at the length they have in the viewport (PSLTSCALE). The
    /// dashes are compared with the canvas, which the PDF writer draws with.
    /// </summary>
    public class VectorViewportTests
    {
        private static readonly string[] Linetypes = { "DASHED", "CENTER", "DASHDOT", "GAS_LINE" };

        /// <summary>One viewport of a layout: its frame on the sheet, the scale and twist of the view of model space it shows (about the model origin) and the layer it is on.</summary>
        private sealed class Port
        {
            public double Cx = 150.0;
            public double Cy = 100.0;
            public double Width = 200.0;
            public double Height = 120.0;
            public double Scale = 0.5;
            public double Twist;
            public string Layer;
        }

        /// <summary>A layout with its viewports, which show the model space of <see cref="Document"/>.</summary>
        private sealed class Sheet
        {
            public CadDocument Document;
            public CadSpace Layout;
            public List<DxfViewport> Viewports = new List<DxfViewport>();

            public CadVectorPicture Picture() => CadVectorPicture.Of(Document, Layout, null, DisplayBox.Empty);
        }

        private static DxfEntity Dressed(DxfEntity entity, string linetype, string layer = null)
        {
            entity.Linetype = linetype;
            entity.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);

            if (layer != null)
            {
                entity.Layer = layer;
            }

            return entity;
        }

        /// <summary>
        /// A layout of viewports at <paramref name="ports"/>, with PSLTSCALE <paramref name="pslt"/>, over a model space of the
        /// entities <paramref name="model"/> and a paper space of <paramref name="paper"/>.
        /// </summary>
        private static Sheet Build(
            int pslt,
            IEnumerable<DxfEntity> model,
            IEnumerable<DxfEntity> paper,
            params Port[] ports
        )
        {
            CadDocument document = Par2DashPlacementTests.Document(1.0, Linetypes);
            CadAnnotationScale.EnsureList(document.Database);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "KEEP", ColorIndex = 1 });
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "GONE", ColorIndex = 1 });
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            var sheet = new Sheet { Document = document, Layout = layout };

            CadCommandSession session = Session(document);
            Run(session, "TILEMODE", "0");

            document.ApplyEdit("setup", null, s =>
            {
                foreach (DxfEntity entity in model)
                {
                    s.Append(document.ModelSpace, entity);
                }

                foreach (DxfEntity entity in paper)
                {
                    s.Append(layout, entity);
                }

                foreach (Port port in ports)
                {
                    var viewport = new DxfViewport();
                    viewport.SetDatabaseDefaults(s.Database);

                    if (port.Layer != null)
                    {
                        viewport.Layer = port.Layer;
                    }

                    s.Append(layout, viewport);
                    viewport.CenterPoint = new GeoPoint3(port.Cx, port.Cy, 0);
                    viewport.Width = port.Width;
                    viewport.Height = port.Height;
                    viewport.ViewCenter = new GeoPoint2(0, 0);
                    viewport.ViewHeight = port.Height / port.Scale;
                    viewport.TwistAngle = port.Twist;
                    viewport.On = true;
                    sheet.Viewports.Add(viewport);
                }
            });
            Run(session, "PSLTSCALE", pslt.ToString(CultureInfo.InvariantCulture));
            return sheet;
        }

        private static DxfLine Line(double x0, double y0, double x1, double y1) =>
            Par2DashPlacementTests.Line(x0, y0, x1, y1);

        /// <summary>
        /// Model space of five things for a viewport 200 by 120 about (150, 100): a DASHED line, a CENTER line and a DASHDOT line
        /// across it, a DASHED circle of 25 and a CENTER rectangle with PLINEGEN on, standing 10 mm apart on the sheet at the scale
        /// given (a point of the sheet, counted from the middle of the frame, is the model point divided by the scale).
        /// </summary>
        private static List<DxfEntity> FiveThings(double scale)
        {
            double[] square = { 10, -50, 90, -50, 90, -10, 10, -10 };

            return new List<DxfEntity>
            {
                Dressed(Line(-90 / scale, 45 / scale, 90 / scale, 45 / scale), "DASHED"),
                Dressed(Line(-90 / scale, 35 / scale, 90 / scale, 35 / scale), "CENTER"),
                Dressed(Line(-90 / scale, 25 / scale, 90 / scale, 25 / scale), "DASHDOT"),
                Dressed(
                    new DxfCircle(new GeoPoint3(-45 / scale, -20 / scale, 0), GeoVector3.ZAxis, 25 / scale),
                    "DASHED"
                ),
                Dressed(Par2DashPlacementTests.Polyline(true, true, square.Select(v => v / scale).ToArray()), "CENTER"),
            };
        }

        // The dashes, against the canvas

        private static bool Red(SKColor c) => c.Red >= 64 && c.Green < 32 && c.Blue < 32;

        /// <summary>The sheet (0, 0) to (300, 200) drawn by the canvas at 6 pixels to the millimetre, and what takes a point of it to its pixel.</summary>
        private static SKBitmap Canvas(Sheet sheet, out CadView view)
        {
            view = new CadView(1800, 1200);
            view.ZoomTo(new DisplayBox(0.0, 0.0, 300.0, 200.0), 0.0);
            var bitmap = new SKBitmap(1800, 1200, SKColorType.Rgba8888, SKAlphaType.Premul);

            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                canvas.Clear(SKColors.Black);
                renderer.Render(
                    canvas,
                    sheet.Document,
                    sheet.Layout,
                    view,
                    new CanvasOptions { Background = 0x000000, Paper = 0x000000 }
                );
            }

            return bitmap;
        }

        private static bool InkedNear(SKBitmap bitmap, CadView view, double x, double y)
        {
            int px = (int)Math.Round(view.DrawingToScreen.X(x, y));
            int py = (int)Math.Round(view.DrawingToScreen.Y(x, y));

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (
                        px + dx >= 0
                        && py + dy >= 0
                        && px + dx < bitmap.Width
                        && py + dy < bitmap.Height
                        && Red(bitmap.GetPixel(px + dx, py + dy))
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>The length of a line of straight pieces, the closing piece counted where it is closed.</summary>
        private static double LengthOf(double[] xy, bool closed)
        {
            double sum = 0.0;
            int count = xy.Length / 2;

            for (int i = 0; i + 1 < (closed ? count + 1 : count); i++)
            {
                int j = (i + 1) % count;
                sum += Math.Sqrt(Math.Pow(xy[2 * j] - xy[2 * i], 2) + Math.Pow(xy[2 * j + 1] - xy[2 * i + 1], 2));
            }

            return sum;
        }

        /// <summary>The point of a line of straight pieces that lies a distance from its first vertex.</summary>
        private static (double X, double Y) PointAt(double[] xy, bool closed, double distance)
        {
            int count = xy.Length / 2;
            int pieces = closed ? count : count - 1;
            double at = 0.0;

            for (int i = 0; i < pieces; i++)
            {
                int j = (i + 1) % count;
                double dx = xy[2 * j] - xy[2 * i];
                double dy = xy[2 * j + 1] - xy[2 * i + 1];
                double piece = Math.Sqrt(dx * dx + dy * dy);

                if (distance <= at + piece || i + 1 == pieces)
                {
                    double t = piece > 0.0 ? Math.Min(1.0, Math.Max(0.0, (distance - at) / piece)) : 0.0;
                    return (xy[2 * i] + dx * t, xy[2 * i + 1] + dy * t);
                }

                at += piece;
            }

            return (xy[0], xy[1]);
        }

        /// <summary>The stretches along a stroke that its dashes draw and leave, as the dash offset of an SVG and the phase of the canvas read them.</summary>
        private static void Stretches(
            CadVectorStroke stroke,
            List<(double From, double To)> on,
            List<(double From, double To)> off
        )
        {
            double length = LengthOf(stroke.Xy, stroke.Closed);

            if (stroke.Dashes == null)
            {
                on.Add((0.0, length));
                return;
            }

            double at = -stroke.DashPhase;
            int k = 0;

            while (at < length)
            {
                double next = at + stroke.Dashes[k % stroke.Dashes.Length];
                (k % 2 == 0 ? on : off).Add((Math.Max(at, 0.0), Math.Min(next, length)));
                at = next;
                k++;
            }
        }

        /// <summary>
        /// Checks the dashes of the picture of a sheet against the canvas: the middle of every dash the picture draws (of 0.8 mm or
        /// more) is inked on the canvas, and the middle of every gap it leaves (of 0.8 mm or more, and 0.8 mm from anything else the
        /// picture draws) is not. Only the places 1 mm inside the frame of the viewport are looked at. Gives how many it looked at.
        /// </summary>
        private static int CompareWithTheCanvas(Sheet sheet, Port port)
        {
            CadVectorPicture picture = sheet.Picture();
            CadVectorStroke[] strokes = picture.Items.OfType<CadVectorStroke>().Where(s => s.Clip != null).ToArray();
            var drawn = new List<(double X, double Y)>();
            var gaps = new List<(double X, double Y)>();
            var dashes = new List<(double X, double Y)>();

            foreach (CadVectorStroke stroke in strokes)
            {
                var on = new List<(double From, double To)>();
                var off = new List<(double From, double To)>();
                Stretches(stroke, on, off);

                foreach ((double from, double to) in on)
                {
                    for (double d = from; d <= to; d += 0.5)
                    {
                        drawn.Add(PointAt(stroke.Xy, stroke.Closed, d));
                    }

                    if (stroke.Dashes != null && to - from >= 0.8)
                    {
                        dashes.Add(PointAt(stroke.Xy, stroke.Closed, (from + to) / 2.0));
                    }
                }

                foreach ((double from, double to) in off)
                {
                    if (to - from >= 0.8)
                    {
                        gaps.Add(PointAt(stroke.Xy, stroke.Closed, (from + to) / 2.0));
                    }
                }
            }

            bool Inside((double X, double Y) p) =>
                Math.Abs(p.X - port.Cx) < port.Width / 2.0 - 1.0 && Math.Abs(p.Y - port.Cy) < port.Height / 2.0 - 1.0;

            int looked = 0;

            using (SKBitmap bitmap = Canvas(sheet, out CadView view))
            {
                foreach ((double x, double y) in dashes.Where(Inside))
                {
                    Assert.True(
                        InkedNear(bitmap, view, x, y),
                        "a dash of the picture is bare on the canvas at " + x + ", " + y
                    );
                    looked++;
                }

                foreach ((double x, double y) in gaps.Where(Inside))
                {
                    if (drawn.Any(p => Math.Abs(p.X - x) < 0.8 && Math.Abs(p.Y - y) < 0.8))
                    {
                        continue;
                    }

                    Assert.False(
                        InkedNear(bitmap, view, x, y),
                        "a gap of the picture is inked on the canvas at " + x + ", " + y
                    );
                    looked++;
                }
            }

            return looked;
        }

        [Theory]
        [InlineData(0.02, 1, 0.0)]
        [InlineData(0.5, 1, 0.0)]
        [InlineData(2.0, 1, 0.0)]
        [InlineData(0.5, 0, 0.0)]
        [InlineData(2.0, 0, 0.0)]
        [InlineData(0.02, 1, 0.7)]
        [InlineData(0.5, 0, 0.7)]
        public void TheDashesOfAViewport_AreTheOnesTheCanvasDraws_AtTheScaleAndWithOrWithoutPsltscale(
            double scale,
            int pslt,
            double twist
        )
        {
            var port = new Port { Scale = scale, Twist = twist };
            Sheet sheet = Build(pslt, FiveThings(scale), new DxfEntity[0], port);

            int looked = CompareWithTheCanvas(sheet, port);

            Assert.True(looked >= 40, "only " + looked + " dashes and gaps were looked at");
        }

        [Fact]
        public void ADashedLineThroughAViewport_HasThePatternAsLongOnTheSheetWithPsltscaleOn_AndAsLongInModelUnitsWithItOff()
        {
            // DASHED is 12.7 on and 6.35 off. With PSLTSCALE 1 that is so on the sheet whatever the scale of the viewport; with 0 it is
            // so in model units, which at 1:50 are 0.254 and 0.127 on the sheet and at 2:1 are 25.4 and 12.7.
            foreach (
                (double scale, int pslt, double on) in new[]
                {
                    (0.02, 1, 12.7),
                    (0.02, 0, 0.254),
                    (2.0, 1, 12.7),
                    (2.0, 0, 25.4),
                }
            )
            {
                Sheet sheet = Build(
                    pslt,
                    new[] { Dressed(Line(-60 / scale, 0, 60 / scale, 0), "DASHED") },
                    new DxfEntity[0],
                    new Port { Scale = scale }
                );

                CadVectorStroke line = Assert.Single(sheet.Picture().Items.OfType<CadVectorStroke>(), s =>
                    s.Dashes != null
                );

                Assert.Equal(2, line.Dashes.Length);
                Assert.Equal(on, line.Dashes[0], 9);
                Assert.Equal(on / 2.0, line.Dashes[1], 9);
                Assert.Equal(120.0, LengthOf(line.Xy, false), 6);
            }
        }

        // What is put in the picture

        [Fact]
        public void TheFrameOfAViewport_IsAHairlineRectangle_AndItsModelSpaceIsCutToIt()
        {
            Sheet sheet = Build(1, FiveThings(0.5), new DxfEntity[0], new Port());
            CadVectorPicture picture = sheet.Picture();

            CadVectorStroke frame = Assert.Single(picture.Items.OfType<CadVectorStroke>(), s => s.Clip == null);
            Assert.True(frame.Closed);
            Assert.Equal(0.0, frame.Weight);
            Assert.Null(frame.Dashes);
            Assert.Equal(new double[] { 50, 40, 250, 40, 250, 160, 50, 160 }, frame.Xy);
            Assert.Equal(50.0, picture.Box.MinX, 9);
            Assert.Equal(250.0, picture.Box.MaxX, 9);

            CadVectorClip clip = picture.Items.First(i => i.Clip != null).Clip;
            Assert.True(clip.IsRectangle);
            Assert.Equal(50.0, clip.Box.MinX, 9);
            Assert.Equal(160.0, clip.Box.MaxY, 9);
            Assert.All(picture.Items.Where(i => i != frame), i => Assert.Same(clip, i.Clip));
            Assert.Equal(0, picture.Skipped);
        }

        [Fact]
        public void TheFrameOfAViewportOnALayerThatIsNotPlotted_IsLeftOut_AndTheModelSpaceItShowsIsNot()
        {
            Sheet sheet = Build(1, FiveThings(0.5), new DxfEntity[0], new Port { Layer = "Defpoints" });
            CadVectorPicture picture = sheet.Picture();

            Assert.DoesNotContain(picture.Items, i => i.Clip == null);
            Assert.Equal(5, picture.Items.OfType<CadVectorStroke>().Count(s => s.Dashes != null));
        }

        [Fact]
        public void ALayoutOfOnlyAViewport_IsNotEmpty_AndItsBoxIsTheFrame()
        {
            Sheet sheet = Build(1, new[] { Dressed(Line(0, 0, 50, 0), "DASHED") }, new DxfEntity[0], new Port());
            CadVectorPicture picture = sheet.Picture();

            Assert.False(picture.IsEmpty);
            Assert.Equal(50.0, picture.Box.MinX, 9);
            Assert.Equal(40.0, picture.Box.MinY, 9);
            Assert.Equal(250.0, picture.Box.MaxX, 9);
            Assert.Equal(160.0, picture.Box.MaxY, 9);
        }

        [Fact]
        public void AViewportsModelLine_IsPutOnTheSheetThroughItsScaleAndTwist()
        {
            // A model line from (0, 0) to (1000, 0) at 1:50 with the view about (0, 0) is 20 long from the middle of the frame, (150, 100);
            // with the view turned a quarter it runs up the sheet, and turned a fifth of a half turn it runs at 36 degrees.
            double fifth = Math.PI / 5.0;

            foreach (
                (double twist, double dx, double dy) in new[]
                {
                    (0.0, 20.0, 0.0),
                    (Math.PI / 2.0, 0.0, 20.0),
                    (fifth, 20.0 * Math.Cos(fifth), 20.0 * Math.Sin(fifth)),
                }
            )
            {
                Sheet sheet = Build(
                    0,
                    new[] { Dressed(Line(0, 0, 1000, 0), "DASHED") },
                    new DxfEntity[0],
                    new Port { Scale = 0.02, Twist = twist }
                );

                CadVectorStroke line = Assert.Single(sheet.Picture().Items.OfType<CadVectorStroke>(), s =>
                    s.Clip != null
                );

                Assert.Equal(150.0, line.Xy[0], 6);
                Assert.Equal(100.0, line.Xy[1], 6);
                Assert.Equal(150.0 + dx, line.Xy[2], 6);
                Assert.Equal(100.0 + dy, line.Xy[3], 6);
            }
        }

        [Fact]
        public void AWordOfAViewport_IsAsHighAsTheScaleMakesItAndTurnedWithTheView()
        {
            // 100 high at 1:50 is 2 high on the sheet; the view turned a quarter turns the words a quarter.
            var text = new DxfDBText
            {
                TextString = "word",
                Height = 100.0,
                Position = new GeoPoint3(0, 0, 0),
                TextStyleName = "Standard",
            };
            Sheet sheet = Build(
                0,
                new DxfEntity[] { text },
                new DxfEntity[0],
                new Port { Scale = 0.02, Twist = Math.PI / 2.0 }
            );

            CadVectorText word = Assert.Single(sheet.Picture().Items.OfType<CadVectorText>());

            Assert.Equal("word", word.Text);
            Assert.Equal(2.0, word.Height, 9);
            Assert.Equal(Math.PI / 2.0, word.Rotation, 9);
            Assert.Equal(150.0, word.X, 6);
            Assert.Equal(100.0, word.Y, 6);
        }

        [Fact]
        public void TheWordsOfAComplexLinetype_InAViewportAt2To1_AreSetAtTheLengthOfThePatternThere()
        {
            // GAS_LINE is 24.13 long with its GAS 2.54 high. A line 60 long in a viewport at 2:1 is 120 on the sheet: with PSLTSCALE 1 the
            // pattern is as long on the sheet as outside a viewport (24.13), so its words are half the height in model units and 2.54 on the
            // sheet, as many as the pattern goes into 120; with 0 the pattern is as long as in model space, 48.26 on the sheet, and its
            // GAS is 5.08 high.
            foreach ((int pslt, double height, int least, int most) in new[] { (1, 2.54, 4, 5), (0, 5.08, 2, 3) })
            {
                Sheet sheet = Build(
                    pslt,
                    new[] { Dressed(Line(0, 0, 60, 0), "GAS_LINE") },
                    new DxfEntity[0],
                    new Port
                    {
                        Scale = 2.0,
                        Cx = 150,
                        Cy = 100,
                    }
                );

                CadVectorText[] words = sheet.Picture().Items.OfType<CadVectorText>().ToArray();

                Assert.InRange(words.Length, least, most);
                Assert.All(words, w => Assert.Equal("GAS", w.Text));
                Assert.All(words, w => Assert.Equal(height, w.Height, 6));
                Assert.All(words, w => Assert.InRange(w.X, 150.0, 270.0));
            }
        }

        [Fact]
        public void ALayerFrozenInAViewport_IsLeftOutOfWhatItShows_AndNotOutOfAnother()
        {
            var first = new Port
            {
                Cx = 80,
                Width = 140,
                Scale = 1.0,
            };
            var second = new Port
            {
                Cx = 230,
                Width = 140,
                Scale = 1.0,
            };
            Sheet sheet = Build(
                0,
                new[]
                {
                    Dressed(Line(-40, 10, 40, 10), "DASHED", "KEEP"),
                    Dressed(Line(-40, -10, 40, -10), "DASHED", "GONE"),
                },
                new DxfEntity[0],
                first,
                second
            );
            Assert.True(
                CadViewportLayerEditor
                    .SetFrozen(sheet.Document, new[] { sheet.Viewports[0].Handle }, new[] { "GONE" }, true)
                    .Succeeded
            );

            CadVectorStroke[] lines = sheet
                .Picture()
                .Items.OfType<CadVectorStroke>()
                .Where(s => s.Clip != null)
                .ToArray();
            CadVectorClip clipOfFirst = lines.Select(s => s.Clip).First(c => Math.Abs(c.Box.MinX - 10.0) < 1E-9);

            Assert.Equal(1, lines.Count(s => ReferenceEquals(s.Clip, clipOfFirst)));
            Assert.Equal(2, lines.Count(s => !ReferenceEquals(s.Clip, clipOfFirst)));
            Assert.Equal(110.0, lines.Single(s => ReferenceEquals(s.Clip, clipOfFirst)).Xy[1], 6);
        }

        [Fact]
        public void TwoViewportsOfOneModelSpace_ShowItEachAtItsOwnScaleAndPlace()
        {
            Sheet sheet = Build(
                1,
                new[] { Dressed(Line(0, 0, 400, 0), "DASHED") },
                new DxfEntity[0],
                new Port
                {
                    Cx = 80,
                    Width = 140,
                    Scale = 0.1,
                },
                new Port
                {
                    Cx = 230,
                    Width = 140,
                    Scale = 0.2,
                }
            );

            CadVectorStroke[] lines = sheet
                .Picture()
                .Items.OfType<CadVectorStroke>()
                .Where(s => s.Clip != null)
                .OrderBy(s => s.Xy[0])
                .ToArray();

            Assert.Equal(2, lines.Length);
            Assert.Equal(40.0, LengthOf(lines[0].Xy, false), 6);
            Assert.Equal(80.0, LengthOf(lines[1].Xy, false), 6);
            Assert.Equal(80.0, lines[0].Xy[0], 6);
            Assert.Equal(230.0, lines[1].Xy[0], 6);
        }

        [Fact]
        public void ARayInAViewport_RunsAsFarAsTheModelSpaceThatCanShowThroughTheFrame_PutOnTheSheet()
        {
            // The frame 200 by 120 at 1:50 reaches half its diagonal, 116.6 on the sheet and 5 831 in model units, about the view's centre.
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
            Sheet sheet = Build(0, new[] { Dressed(ray, "DASHED") }, new DxfEntity[0], new Port { Scale = 0.02 });

            CadVectorStroke line = Assert.Single(sheet.Picture().Items.OfType<CadVectorStroke>(), s => s.Clip != null);

            double reach = Math.Sqrt(100.0 * 100.0 + 60.0 * 60.0);
            Assert.Equal(150.0, line.Xy[0], 6);
            Assert.Equal(100.0, line.Xy[1], 6);
            Assert.Equal(150.0 + reach, line.Xy[2], 6);
            Assert.Equal(100.0, line.Xy[3], 6);
            Assert.Equal(0.254, line.Dashes[0], 9);
        }

        private static DxfSolid Square(double x, double y, double side) =>
            new DxfSolid(
                new GeoPoint3(x, y, 0),
                new GeoPoint3(x + side, y, 0),
                new GeoPoint3(x, y + side, 0),
                new GeoPoint3(x + side, y + side, 0)
            )
            {
                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 5),
            };

        [Fact]
        public void ARayInAViewport_IsDrawnWhereItStandsInTheDrawingOrder_UnderALaterFillAndUnderWhatTheSheetPutsAfter()
        {
            // In model space a ray comes first and a solid after it; on the sheet a solid is put after the viewport. The picture draws them
            // in that order: the ray, the solid it is under, and then the solid of the sheet, with the items of the viewport in one run
            // (a clip left and opened again would write a second group).
            var ray = new DxfRay { BasePoint = new GeoPoint3(0, 0, 0), UnitDir = new GeoVector3(1, 0, 0) };
            Sheet sheet = Build(
                0,
                new DxfEntity[]
                {
                    Dressed(ray, "DASHED"),
                    Square(100, -100, 200),
                    Dressed(Line(0, 50, 400, 50), "DASHED"),
                },
                new DxfEntity[0],
                new Port { Scale = 0.1 }
            );
            sheet.Document.ApplyEdit("over", null, s => s.Append(sheet.Layout, Square(120, 80, 20)));

            IReadOnlyList<CadVectorItem> items = sheet.Picture().Items;

            int rayAt = items
                .ToList()
                .FindIndex(i => i is CadVectorStroke s && s.Clip != null && Math.Abs(s.Xy[1] - 100.0) < 1E-6);
            int modelFill = items.ToList().FindIndex(i => i is CadVectorFill f && f.Clip != null);
            int line = items
                .ToList()
                .FindIndex(i => i is CadVectorStroke s && s.Clip != null && Math.Abs(s.Xy[1] - 105.0) < 1E-6);
            int sheetFill = items.ToList().FindIndex(i => i is CadVectorFill f && f.Clip == null);
            int[] inside = Enumerable.Range(0, items.Count).Where(k => items[k].Clip != null).ToArray();

            Assert.True(
                rayAt >= 0 && modelFill >= 0 && line >= 0 && sheetFill >= 0,
                rayAt + " " + modelFill + " " + line + " " + sheetFill
            );
            Assert.True(rayAt < modelFill, "the ray is drawn over the solid after it");
            Assert.True(modelFill < line);
            Assert.True(line < sheetFill, "the solid of the sheet is under the items of the viewport");
            Assert.Equal(inside.Length, inside[inside.Length - 1] - inside[0] + 1);
        }

        [Fact]
        public void ADashedLineShorterThanOnePatternInAViewport_IsContinuous()
        {
            // 8 long on the sheet is under one pattern of DASHED (19.05), which AutoCAD draws as a continuous line.
            Sheet sheet = Build(
                1,
                new[] { Dressed(Line(0, 0, 16, 0), "DASHED") },
                new DxfEntity[0],
                new Port { Scale = 0.5 }
            );

            CadVectorStroke line = Assert.Single(sheet.Picture().Items.OfType<CadVectorStroke>(), s => s.Clip != null);

            Assert.Null(line.Dashes);
        }

        // The writers

        /// <summary>
        /// A layout whose viewport (200 by 120 at 1:50) shows a DASHED line that runs 160 each way of the middle of its frame, past
        /// it, and a paper-space line along the bottom of the sheet from 10 to 290. With <paramref name="outline"/> the viewport is
        /// clipped to a triangle with corners (100, 60), (200, 60) and (150, 140), 50 wide at the height of the line.
        /// </summary>
        private static Sheet LineThroughAFrame(bool outline)
        {
            DxfEntity model = Dressed(Line(-8000, 0, 8000, 0), "DASHED");
            Sheet sheet = Build(
                1,
                new[] { model },
                new DxfEntity[] { Line(10, 10, 290, 10) },
                new Port { Scale = 0.02 }
            );

            if (outline)
            {
                DxfPolyline triangle = Par2DashPlacementTests.Polyline(
                    true,
                    false,
                    new double[] { 100, 60, 200, 60, 150, 140 }
                );
                sheet.Document.ApplyEdit("outline", null, s => s.Append(sheet.Layout, triangle));
                CadCommandSession session = Session(sheet.Document);
                sheet.Document.CurrentSpace = sheet.Layout;
                Run(session, "VPCLIP", new[] { sheet.Viewports[0].Handle }, new[] { triangle.Handle });
            }

            return sheet;
        }

        [Fact]
        public void AViewportClippedByAnOutline_CarriesTheOutlineAsTheClipOfItsItems_AndHasNoFrame()
        {
            Sheet sheet = LineThroughAFrame(true);
            CadVectorPicture picture = sheet.Picture();

            CadVectorStroke dashed = Assert.Single(picture.Items.OfType<CadVectorStroke>(), s => s.Dashes != null);

            Assert.False(dashed.Clip.IsRectangle);
            Assert.Equal(100.0, dashed.Clip.Box.MinX, 6);
            Assert.Equal(200.0, dashed.Clip.Box.MaxX, 6);
            Assert.Single(dashed.Clip.Rings);
            Assert.Equal(3, dashed.Clip.Rings[0].Length / 2);
            Assert.DoesNotContain(picture.Items.OfType<CadVectorStroke>(), s =>
                s.Closed && s.Weight == 0.0 && s.Clip == null && s.Xy.Length == 8
            );
        }

        [Fact]
        public void TheClipOfAnOutline_CutsALineWhereItCrossesAnEdge()
        {
            // The triangle (100, 60), (200, 60), (150, 140) is 50 wide at the height 100, from 125 to 175.
            Sheet sheet = LineThroughAFrame(true);
            CadVectorStroke dashed = Assert.Single(sheet.Picture().Items.OfType<CadVectorStroke>(), s =>
                s.Dashes != null
            );

            IReadOnlyList<double[]> cut = dashed.Clip.Cut(new[] { -10.0, 100.0, 310.0, 100.0 }, false);

            double[] piece = Assert.Single(cut);
            Assert.Equal(new[] { 125.0, 100.0, 175.0, 100.0 }, piece.Select(v => Math.Round(v, 6)).ToArray());
            Assert.True(dashed.Clip.Contains(150.0, 100.0));
            Assert.False(dashed.Clip.Contains(110.0, 100.0));
        }

        private static string Svg(CadVectorPicture picture) => Encoding.UTF8.GetString(CadSvgWriter.Write(picture));

        private static double[] Numbers(string text) =>
            text.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => double.Parse(t, CultureInfo.InvariantCulture))
                .ToArray();

        [Fact]
        public void TheSvgOfAViewport_PutsItsModelSpaceInAGroupOfTheClipOfItsFrame_WithTheDashesOfThePicture()
        {
            Sheet sheet = LineThroughAFrame(false);
            CadVectorPicture picture = sheet.Picture();
            XDocument svg = XDocument.Parse(Svg(picture));
            XNamespace ns = "http://www.w3.org/2000/svg";

            XElement clip = Assert.Single(svg.Descendants(ns + "clipPath"));
            XElement rect = Assert.Single(clip.Elements(ns + "rect"));
            XElement group = Assert.Single(svg.Descendants(ns + "g"));
            Assert.Equal("url(#" + clip.Attribute("id").Value + ")", group.Attribute("clip-path").Value);

            // The picture's box is the paper line's, 10 to 290 across and 10 to 160 up, y turned down from 160: the frame is at x 40, y 0,
            // 200 by 120.
            Assert.Equal(40.0, double.Parse(rect.Attribute("x").Value, CultureInfo.InvariantCulture), 3);
            Assert.Equal(0.0, double.Parse(rect.Attribute("y").Value, CultureInfo.InvariantCulture), 3);
            Assert.Equal(200.0, double.Parse(rect.Attribute("width").Value, CultureInfo.InvariantCulture), 3);
            Assert.Equal(120.0, double.Parse(rect.Attribute("height").Value, CultureInfo.InvariantCulture), 3);

            XElement line = Assert.Single(group.Elements(ns + "polyline"), e =>
                e.Attribute("stroke-dasharray") != null
            );
            CadVectorStroke stroke = Assert.Single(picture.Items.OfType<CadVectorStroke>(), s => s.Dashes != null);
            Assert.Equal(stroke.Dashes, Numbers(line.Attribute("stroke-dasharray").Value));
            Assert.Equal(
                stroke.DashPhase,
                double.Parse(line.Attribute("stroke-dashoffset").Value, CultureInfo.InvariantCulture),
                3
            );
            Assert.Equal(12.7, stroke.Dashes[0], 9);
            Assert.Equal(6.35, stroke.Dashes[1], 9);

            // The paper line and the frame are outside the group.
            Assert.Equal(2, svg.Root.Elements(ns + "polyline").Count() + svg.Root.Elements(ns + "polygon").Count());
        }

        [Fact]
        public void TheSvgOfAClippedViewport_HasTheOutlineAsAPathOfTheEvenOddRule()
        {
            Sheet sheet = LineThroughAFrame(true);
            XDocument svg = XDocument.Parse(Svg(sheet.Picture()));
            XNamespace ns = "http://www.w3.org/2000/svg";

            XElement path = Assert.Single(svg.Descendants(ns + "clipPath").Elements(ns + "path"));

            Assert.Equal("evenodd", path.Attribute("clip-rule").Value);
            Assert.Equal(3, Regex.Matches(path.Attribute("d").Value, "[ML]").Count);
        }

        private static string Eps(CadVectorPicture picture) =>
            Encoding.ASCII.GetString(
                CadEpsWriter.Write(picture, picture.Box, 1.0, picture.Box.Width, picture.Box.Height, "t")
            );

        [Fact]
        public void TheEpsOfAViewport_CutsItsModelSpaceToTheFrameInAGsave_WithTheDashesOfThePicture()
        {
            Sheet sheet = LineThroughAFrame(false);
            CadVectorPicture picture = sheet.Picture();

            string eps = Eps(picture);

            Assert.Single(Regex.Matches(eps, "eoclip"));
            Assert.Equal(Regex.Matches(eps, "gsave").Count, Regex.Matches(eps, "grestore").Count);
            CadVectorStroke stroke = Assert.Single(picture.Items.OfType<CadVectorStroke>(), s => s.Dashes != null);
            Match dash = Regex.Match(eps, @"\[12\.7 6\.35\] ([0-9.]+) setdash");
            Assert.True(dash.Success, eps);
            Assert.Equal(stroke.DashPhase, double.Parse(dash.Groups[1].Value, CultureInfo.InvariantCulture), 3);

            // The clip is the frame, 200 by 120, in a page whose box starts at (10, 10): from (40, 30), and it comes before the dashed line.
            Assert.True(eps.IndexOf("eoclip", StringComparison.Ordinal) < dash.Index);
            Assert.Contains("40 30 m 240 30 l 240 150 l 40 150 l c", eps);
        }

        [Fact]
        public void TheEpsOfAViewportClippedByAnOutline_CutsToTheOutline()
        {
            Sheet sheet = LineThroughAFrame(true);

            string eps = Eps(sheet.Picture());

            Assert.Equal(Regex.Matches(eps, "gsave").Count, Regex.Matches(eps, "grestore").Count);
            Assert.Contains("eoclip", eps);
            Assert.Equal(2, Regex.Matches(eps, "90 50 m 190 50 l 140 130 l c").Count);
        }

        /// <summary>The WMF of a picture read back by WMFIN's reader.</summary>
        private static CadWmfPicture WmfOf(CadVectorPicture picture) => CadWmf.Read(CadWmfWriter.Write(picture));

        /// <summary>The lines of a metafile read back, their points in the logical units of its window.</summary>
        private static CadWmfShape[] LinesOf(CadWmfPicture wmf) =>
            wmf.Shapes.Where(s => s.Points.Count >= 2 && s.Text == null).ToArray();

        /// <summary>The records of a metafile of the writer: the function and the words of each, after the placeable header (22 bytes) and the header (18).</summary>
        private static List<(int Function, int[] Words)> Records(byte[] bytes)
        {
            var records = new List<(int, int[])>();

            for (int at = 40; at + 6 <= bytes.Length; )
            {
                int words = BitConverter.ToInt32(bytes, at);
                var values = new int[Math.Max(0, words - 3)];

                for (int i = 0; i < values.Length; i++)
                {
                    values[i] = BitConverter.ToInt16(bytes, at + 6 + 2 * i);
                }

                records.Add((BitConverter.ToUInt16(bytes, at + 4), values));

                if (words <= 0)
                {
                    break;
                }

                at += words * 2;
            }

            return records;
        }

        [Fact]
        public void TheWmfOfAViewport_HasASaveDcAndARestoreDcAroundItsModelSpace_AndTheClipRectangleOfItsFrame()
        {
            Sheet sheet = LineThroughAFrame(false);
            CadVectorPicture picture = sheet.Picture();

            List<(int Function, int[] Words)> records = Records(CadWmfWriter.Write(picture));

            // The picture is 280 across from 10, 150 up from 10, at 20 000 units to the 280: 71.43 to the millimetre, y down from 160. The
            // frame, 50 to 250 across and 40 to 160 up, is left 2857, top 0, right 17143 and bottom 8571, written bottom first.
            int save = records.FindIndex(r => r.Function == 0x001E);
            int clip = records.FindIndex(r => r.Function == 0x0416);
            int restore = records.FindIndex(r => r.Function == 0x0127);
            Assert.Equal(1, records.Count(r => r.Function == 0x001E));
            Assert.Equal(1, records.Count(r => r.Function == 0x0127));
            Assert.True(save < clip && clip < restore);
            Assert.Equal(new[] { 8571, 17143, 0, 2857 }, records[clip].Words);
            Assert.Equal(new[] { -1 }, records[restore].Words);
            Assert.Equal(0, records[records.Count - 1].Function);

            // The model line and its two ends are the polylines between them; the paper line before the viewport and the frame after its
            // model space are the two outside.
            Assert.Equal(3, records.Skip(save).Take(restore - save).Count(r => r.Function == 0x0325));
            Assert.Equal(5, records.Count(r => r.Function == 0x0325));
        }

        [Fact]
        public void TheWmfOfAViewportClippedByAnOutline_CutsALineWhereItCrossesTheOutline()
        {
            Sheet sheet = LineThroughAFrame(true);
            CadVectorPicture picture = sheet.Picture();
            CadWmfPicture wmf = WmfOf(picture);

            // The box of the picture is 10 to 290 across and 10 to 140 up (the triangle's top), 20 000 units to the 280, y down from 140. The
            // line at the height 100 runs in the triangle from x = 125 to 175.
            double unit = 20000.0 / 280.0;
            CadWmfShape model = LinesOf(wmf)
                .Single(s => Math.Abs(s.Points[0][1] - (140.0 - 100.0) * unit) < 2.0 && s.Points.Count == 2);

            Assert.Equal((125.0 - 10.0) * unit, model.Points.Min(p => p[0]), 0);
            Assert.Equal((175.0 - 10.0) * unit, model.Points.Max(p => p[0]), 0);
        }

        /// <summary>The metafile of a picture played by GDI+ onto a white bitmap 4 pixels to the millimetre of the picture's box.</summary>
        private static System.Drawing.Bitmap Played(CadVectorPicture picture)
        {
            var bitmap = new System.Drawing.Bitmap(
                (int)Math.Round(picture.Box.Width * 4.0),
                (int)Math.Round(picture.Box.Height * 4.0)
            );

            using (var memory = new System.IO.MemoryStream(CadWmfWriter.Write(picture)))
            using (var metafile = new System.Drawing.Imaging.Metafile(memory))
            using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(bitmap))
            {
                graphics.Clear(System.Drawing.Color.White);
                graphics.DrawImage(metafile, 0, 0, bitmap.Width, bitmap.Height);
            }

            return bitmap;
        }

        /// <summary>How many pixels of a band of rows, from column <paramref name="from"/> to <paramref name="to"/>, are of a colour.</summary>
        private static int Inked(
            System.Drawing.Bitmap bitmap,
            int row,
            int from,
            int to,
            Func<System.Drawing.Color, bool> ink
        )
        {
            int count = 0;

            for (int y = Math.Max(0, row - 3); y <= Math.Min(bitmap.Height - 1, row + 3); y++)
            {
                for (int x = Math.Max(0, from); x <= Math.Min(bitmap.Width - 1, to); x++)
                {
                    if (ink(bitmap.GetPixel(x, y)))
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        [Fact]
        public void TheWmfOfAViewport_PlayedByGdiPlus_ShowsTheModelLineOnlyInsideTheFrame_AndKeepsDrawingAfterwards()
        {
            Sheet sheet = LineThroughAFrame(false);
            sheet.Document.ApplyEdit("over", null, s => s.Append(sheet.Layout, Line(10, 20, 290, 20)));
            CadVectorPicture picture = sheet.Picture();

            // 4 pixels to the millimetre from (10, 160): the model line at 100 is on the row 240, the frame from column 160 to 960, and a
            // paper line drawn after the viewport at 20 is on the row 560.
            using (System.Drawing.Bitmap bitmap = Played(picture))
            {
                Func<System.Drawing.Color, bool> red = c => c.R > 160 && c.G < 90 && c.B < 90;
                Func<System.Drawing.Color, bool> black = c => c.R < 200 && c.G < 200 && c.B < 200;

                Assert.Equal(0, Inked(bitmap, 240, 5, 150, red));
                Assert.True(Inked(bitmap, 240, 175, 945, red) > 200, "the model line is not shown inside the frame");
                Assert.Equal(0, Inked(bitmap, 240, 970, bitmap.Width, red));
                Assert.True(
                    Inked(bitmap, 560, 5, bitmap.Width - 5, black) > 1000,
                    "the paper line after the viewport is lost"
                );
            }
        }

        [Fact]
        public void TheWmfOfAViewportClippedByAnOutline_PlayedByGdiPlus_ShowsTheModelLineOnlyInsideTheOutline()
        {
            Sheet sheet = LineThroughAFrame(true);
            CadVectorPicture picture = sheet.Picture();

            // 4 pixels to the millimetre from (10, 140): the line at 100 is on the row 160; the triangle is 50 wide there, from column 460 to 660.
            using (System.Drawing.Bitmap bitmap = Played(picture))
            {
                Func<System.Drawing.Color, bool> red = c => c.R > 160 && c.G < 90 && c.B < 90;

                Assert.Equal(0, Inked(bitmap, 160, 5, 440, red));
                Assert.True(Inked(bitmap, 160, 470, 650, red) > 100, "the model line is not shown inside the outline");
                Assert.Equal(0, Inked(bitmap, 160, 680, bitmap.Width, red));
            }
        }

        [Fact]
        public void TheCutOfAnOutline_GivesWholeTheLinesWellInsideIt_NoneOfThoseOutside_AndPiecesOfThoseThatCrossIt()
        {
            // A round outline of radius 50 about (150, 100), from two vertices with the bulge 1, flattened.
            var outline = new DisplayClip2(new double[] { 100, 100, 200, 100 }, new double[] { 1, 1 });
            var clip = new CadVectorClip(outline.FlattenAll(0.002), new DisplayBox(100, 50, 200, 150), false);

            // Well inside: whole, the first vertex again at the end of a closed one. Outside the box: none. Inside the box and outside the
            // circle (a corner of the box): none. Across it: a piece from the left edge to the right edge, 100 long.
            double[] inside = clip.Cut(new double[] { 140, 95, 160, 95, 150, 110 }, true).Single();
            Assert.Equal(new double[] { 140, 95, 160, 95, 150, 110, 140, 95 }, inside);
            Assert.Empty(clip.Cut(new double[] { 300, 300, 310, 310 }, false));
            Assert.Empty(clip.Cut(new double[] { 101, 51, 105, 52 }, false));
            double[] across = clip.Cut(new double[] { 90, 100, 210, 100 }, false).Single();
            Assert.Equal(100.0, across[across.Length - 2] - across[0], 2);
        }

        /// <summary>The time a metafile takes of a layout whose viewport is clipped by a round outline over a great many shapes.</summary>
        [Collection(ViewerSpeedCollection.Name)]
        public class Speed
        {
            [Fact]
            [Trait("Category", "Timing")]
            public void FiftyThousandCirclesThroughARoundVpclip_AreCutAndWrittenToAMetafileInSeconds()
            {
                // The circles are 2 across, spread over 2 000 by 1 000: nearly all of them lie well inside the box of the outline's circle
                // or well outside it, and the cut of each used to look at every edge of the outline (about 350) for every piece of its own.
                var rnd = new Random(7);
                var circles = new List<DxfEntity>();

                for (int i = 0; i < 50000; i++)
                {
                    circles.Add(
                        new DxfCircle(
                            new GeoPoint3(rnd.NextDouble() * 2000.0, rnd.NextDouble() * 1000.0, 0),
                            GeoVector3.ZAxis,
                            2.0
                        )
                    );
                }

                Sheet sheet = Build(0, circles, new DxfEntity[0], new Port { Scale = 0.1 });
                DxfPolyline round = Par2DashPlacementTests.Polyline(
                    true,
                    false,
                    new double[] { 100, 100, 200, 100 },
                    new double[] { 1, 1 }
                );
                sheet.Document.ApplyEdit("outline", null, s => s.Append(sheet.Layout, round));
                CadCommandSession session = Session(sheet.Document);
                sheet.Document.CurrentSpace = sheet.Layout;
                Run(session, "VPCLIP", new[] { sheet.Viewports[0].Handle }, new[] { round.Handle });

                SpeedGuard.AssertWithin(15.0, () => CadWmfWriter.Write(sheet.Picture()), 2);
            }
        }
    }
}
