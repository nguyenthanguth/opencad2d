using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The lines of a large hatch in a display list: kept as the stretches its loops cut rather than as numbers, worked out
    /// when they are read, and the same to the bit as the numbers a list kept before. A square 1000 by 1000 of two families of
    /// dashes 3 long and 2 apart, 5 between lines, has some 80 000 of them.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class DisplayHatchLinesTests
    {
        private static CadDocument Walls(int count, double offset = 0.0)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string folder = Path.Combine(Path.GetTempPath(), "g12-pat");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "G12DASH.pat");

            if (!File.Exists(file))
            {
                File.WriteAllText(file, "*G12DASH, dashes\n45, 0,0, 0,5, 3,-2\n135, 0,0, 0,5, 3,-2\n");
            }

            database.PatternSearchPath = folder;

            for (int i = 0; i < count; i++)
            {
                var hatch = new DxfHatch();
                database.ModelSpace.AppendEntity(hatch);
                hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "G12DASH");
                double x = offset + 1100.0 * i;
                hatch.AppendLoop(
                    DxfHatchLoopTypes.Default,
                    new[]
                    {
                        new GeoPoint2(x, offset),
                        new GeoPoint2(x + 1000, offset),
                        new GeoPoint2(x + 1000, offset + 1000),
                        new GeoPoint2(x, offset + 1000),
                    },
                    new double[4]
                );
            }

            return CadDocument.From(database, "walls.dxf");
        }

        private static DisplaySegments2 First(CadDocument document) =>
            document.GetDisplay(document.ModelSpace).Items.OfType<DisplaySegments2>().First();

        private static long[] Bits(IEnumerable<double> numbers) =>
            numbers.Select(BitConverter.DoubleToInt64Bits).ToArray();

        // The numbers as a list kept them before: the hatch's lines taken to the world, then into the drawing.
        private static double[] Placed(DxfHatch hatch)
        {
            GeoTransform3 ecs = hatch.Ecs;
            double z = hatch.Elevation;

            return hatch
                .GetHatchLinesData()
                .SelectMany(l => new[] { l.StartPoint, l.EndPoint })
                .SelectMany(p =>
                {
                    double wx = ecs[0, 0] * p.X + ecs[0, 1] * p.Y + ecs[0, 2] * z + ecs[0, 3];
                    double wy = ecs[1, 0] * p.X + ecs[1, 1] * p.Y + ecs[1, 2] * z + ecs[1, 3];
                    return new[] { Affine2.Identity.X(wx, wy), Affine2.Identity.Y(wx, wy) };
                })
                .ToArray();
        }

        private static DxfHatch HatchOf(CadDocument document, DisplayItem2 item) =>
            (DxfHatch)document.FindEntity(item.Handle);

        private static object Held(DxfHatch hatch)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            object snapshot = typeof(DxfHatch).GetField("_snapshot", hidden).GetValue(hatch);
            return snapshot.GetType().GetProperty("HatchLines", hidden).GetValue(snapshot);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(1e7)]
        public void ALargeHatchKeepsNoNumbers_AndGivesThoseItKeptBefore(double offset)
        {
            CadDocument document = Walls(1, offset);
            DisplaySegments2 segments = First(document);
            DxfHatch hatch = HatchOf(document, segments);

            Assert.True(segments.Count > 50000);
            Assert.False(segments.HasNumbers);
            Assert.Null(Held(hatch));

            double[] before = Placed(hatch);
            Assert.Equal(before.Length / 4, segments.Count);
            Assert.Equal(Bits(before), Bits(segments.Xy));
            DisplayBox box = new DisplaySegments2(before, segments.Style, "1", "0").Bounds;
            Assert.Equal(box, segments.Bounds);
        }

        [Fact]
        public void ALargeHatchIsTintedAsWithItsNumbers()
        {
            DisplaySegments2 segments = First(Walls(1));
            var kept = new DisplaySegments2(segments.Xy.ToArray(), segments.Style, "1", "0") { Rings = segments.Rings };

            foreach (double zoom in new[] { 0.001, 0.05, 0.3, 0.39, 0.41, 2.0 })
            {
                bool dense = DisplayRules.IsDenseHatch(kept, zoom, 1.0, out double bare);
                Assert.Equal(dense, DisplayRules.IsDenseHatch(segments, zoom, 1.0, out double walked));
                Assert.Equal(bare, walked);
            }
        }

        [Fact]
        public void ASmallHatchKeepsItsNumbers()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var hatch = new DxfHatch();
            database.ModelSpace.AppendEntity(hatch);
            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            hatch.PatternSpace = 5;
            hatch.AppendLoop(
                DxfHatchLoopTypes.Default,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(100, 100) },
                new double[3]
            );
            DisplaySegments2 segments = First(CadDocument.From(database, "small.dxf"));

            Assert.True(segments.HasNumbers);
            Assert.Null(Held(hatch));
        }

        [Fact]
        public void TheLinesStayThoseOfTheListWhenTheDrawingGoesOn()
        {
            CadDocument document = Walls(1);
            DisplaySegments2 segments = First(document);
            long[] drawn = Bits(First(Walls(1)).Xy);

            CadCommandSession session = EditingDrawings.Session(document);
            EditingDrawings.Run(session, "ERASE", new[] { segments.Handle }, EditingDrawings.Enter);
            Assert.Empty(document.GetDisplay(document.ModelSpace).Items.OfType<DisplaySegments2>());
            Assert.Equal(drawn, Bits(segments.Xy));
            GC.Collect();

            Assert.True(document.Undo());
            var xy = new long[4][];
            Parallel.For(0, xy.Length, i => xy[i] = Bits(segments.Xy));
            Assert.All(xy, numbers => Assert.Equal(drawn, numbers));
        }

        [Fact]
        public void AMovedListMovesTheLinesWithNoNumbersMade()
        {
            CadDocument document = Walls(1);
            DisplaySegments2 segments = First(document);
            var moved = (DisplaySegments2)segments.Moved(1234.5, -0.1).Moved(0.3, 7);

            Assert.False(segments.HasNumbers);
            Assert.False(moved.HasNumbers);
            double[] expected = DisplayItem2.Moved(DisplayItem2.Moved(First(Walls(1)).Xy, 1234.5, -0.1), 0.3, 7);
            Assert.Equal(new DisplaySegments2(expected, segments.Style, "1", "0").Bounds, moved.Bounds);
            Assert.Equal(Bits(expected), Bits(moved.Xy));
        }

        [Fact]
        public void PicksSnapsAndTheCanvasAskNoNumbers_AndAnswerAsWithThem()
        {
            CadDocument document = Walls(3);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            List<DisplaySegments2> walls = list.Items.OfType<DisplaySegments2>().ToList();
            string bare = Answers(document, list);
            Assert.All(walls, w => Assert.False(w.HasNumbers));

            // The same asked of the same list with every wall's numbers held.
            List<IReadOnlyList<double>> held = walls.Select(w => w.Xy).ToList();
            Assert.All(walls, w => Assert.True(w.HasNumbers));
            Assert.Equal(bare, Answers(document, list));
            GC.KeepAlive(held);
        }

        private static string Answers(CadDocument document, DisplayList2 list)
        {
            var said = new System.Text.StringBuilder();
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var snap = new ObjectSnap(Tolerance.Default)
            {
                Modes = CadSnapModes.Endpoint | CadSnapModes.Nearest | CadSnapModes.Intersection,
                IsOn = true,
                IgnoreHatchObjects = false,
            };

            for (int i = 0; i < 40; i++)
            {
                var at = new GeoPoint2(400 + i * 17.3, 500 + (i % 7) * 0.9);
                said.Append(string.Join(",", index.Pick(at.X, at.Y, 2.0))).Append(' ');
                CadSnapResult found = snap.Snap(index, at, 3.0);
                said.Append(found.Kind).Append(' ').Append(found.Point.X.ToString("R")).Append(' ');
                said.Append(found.Point.Y.ToString("R")).Append(';');
            }

            foreach (DisplaySegments2 wall in list.Items.OfType<DisplaySegments2>())
            {
                said.Append(wall.Touches(new DisplayBox(10, 10, 11, 11)))
                    .Append(wall.Touches(new DisplayBox(500.1, 500.1, 500.2, 500.2)));
                double near = wall.DistanceWithin(333.3, 444.4, 4.0);
                said.Append(near <= 4.0 ? (near == wall.DistanceTo(333.3, 444.4) ? "=" : near.ToString("R")) : "far");
                said.Append(DisplayRules.IsDenseHatch(wall, 0.01, 1.0, out double bare));
                said.Append(bare.ToString("R"));
            }

            var view = new CadView(400, 300);
            view.ZoomTo(list.Bounds);

            using (var renderer = new SkiaCanvasRenderer())
            using (var bitmap = new SKBitmap(400, 300))
            {
                foreach (double height in new[] { 4000.0, 900.0, 60.0 })
                {
                    view.ZoomToHeight(500, 500, height);

                    using (var canvas = new SKCanvas(bitmap))
                    {
                        renderer.Render(canvas, document, document.ModelSpace, view, new CanvasOptions());
                    }

                    said.Append(
                        Convert.ToBase64String(System.Security.Cryptography.SHA256.Create().ComputeHash(bitmap.Bytes))
                    );
                }
            }

            return said.ToString();
        }

        // Ten such squares are 800 000 lines: 25 MB as numbers, and as many again held by the hatches.
        [Fact]
        public void ADrawingOnlyLookedAtHoldsAFractionOfItsNumbers()
        {
            CadDocument document = Walls(10);
            long before = GC.GetTotalMemory(true);
            DisplayList2 list = document.GetDisplay(document.ModelSpace);
            long held = GC.GetTotalMemory(true) - before;
            long segments = list.Items.OfType<DisplaySegments2>().Sum(s => (long)s.Count);

            Assert.True(segments > 500000);
            Assert.True(held < 32 * segments / 3, held + " bytes held for " + segments + " lines");
        }
    }
}
