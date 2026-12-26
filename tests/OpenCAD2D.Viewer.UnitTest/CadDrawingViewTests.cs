using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Viewer.UnitTest
{
    /// <summary>A part of a drawing drawn by <see cref="CadDrawing"/> where the caller knows its coordinates, its pixels read back.</summary>
    public class CadDrawingViewTests
    {
        private static readonly DisplayStyle Red = new DisplayStyle(0xFF0000, 0.25, null);
        private static readonly DisplayStyle Green = new DisplayStyle(0x00FF00, 0.25, null);

        // The view: 100 wide and 50 high about nothing the drawing would tell.
        private static readonly DisplayBox View = new DisplayBox(1000, 2000, 1100, 2050);

        private static DisplayFill2 Square(double x, double y, double side, DisplayStyle style, string handle) =>
            new DisplayFill2(
                new[] { new[] { x, y, x + side, y, x + side, y + side, x, y + side } },
                false,
                style,
                handle,
                "0"
            );

        private static bool IsRed(int c) => c == 0xFF0000;

        private static bool IsGreen(int c) => c == 0x00FF00;

        // A red square inside the view, a green one half out of it on the left, a text and a line far off.
        private static DisplayList2 Drawing()
        {
            var list = new DisplayList2();
            list.Add(Square(1040, 2010, 20, Red, "A"));
            list.Add(Square(990, 2020, 20, Green, "B"));
            list.Add(new DisplayPolyline2(new[] { 0.0, 0.0, 5000.0, 100.0 }, false, Red, "C", "0"));
            return list;
        }

        private static Picture Shown(DrawingGroup group, double scale = 1.0)
        {
            Assert.True(group.IsFrozen);
            return Picture.Of((int)(100 * scale), (int)(50 * scale), group, scale, 0.0, 0.0, Colors.Black);
        }

        [Fact]
        public void TheCornerOfTheViewIsTheOriginWhateverTheDrawingHolds()
        {
            Sta.Run(() =>
            {
                Picture picture = Shown(CadDrawing.ToWpf(Drawing(), 1.0, Colors.Black, View));

                // x - 1000 and 2050 - y: the red square is 40 to 60 across and 20 to 40 down, the green one 0 to 10 and 10 to 30.
                Assert.Equal(400, picture.Count(IsRed));
                Assert.Equal(400, picture.Count(IsRed, 40, 20, 59, 39));
                Assert.Equal(200, picture.Count(IsGreen));
                Assert.Equal(200, picture.Count(IsGreen, 0, 10, 9, 29));
            });
        }

        [Theory]
        [InlineData(1.0)]
        [InlineData(0.01)]
        [InlineData(1000.0)]
        public void TheBoundsAreTheViewsAtEveryScale(double pixelsPerUnit)
        {
            Sta.Run(() =>
            {
                DisplayList2 rays = Drawing();
                rays.Add(new DisplayRay2(1050, 2025, 1, 1, true, Red, "D", "0"));

                foreach (DisplayList2 list in new[] { Drawing(), rays, new DisplayList2() })
                {
                    Rect bounds = CadDrawing.ToWpf(list, pixelsPerUnit, Colors.Black, View).Bounds;

                    Assert.Equal(0.0, bounds.X, 6);
                    Assert.Equal(0.0, bounds.Y, 6);
                    Assert.Equal(100.0, bounds.Width, 6);
                    Assert.Equal(50.0, bounds.Height, 6);
                }
            });
        }

        // A line a quarter of a pixel beside the view, 8 pixels wide, is seen in it by nearly half its width.
        [Fact]
        public void ALineBesideTheViewReachesIntoIt()
        {
            Sta.Run(() =>
            {
                var wide = new DisplayStyle(0xFF0000, 2.11, null);
                var list = new DisplayList2();
                list.Add(new DisplayPolyline2(new[] { 999.99, 1900.0, 999.99, 2200.0 }, false, wide, "A", "0"));
                DrawingGroup group = CadDrawing.ToWpf(list, 10.0, Colors.Black, View);

                Assert.True(Shown(group, 10.0).Count(IsRed) > 500);
                Assert.Equal(
                    0,
                    Shown(CadDrawing.ToWpf(list, 10.0, Colors.Black, View, null, false), 10.0).Count(IsRed)
                );
            });
        }

        [Fact]
        public void TheItemsTakenAloneAreDrawnInThePlaceTheyHaveAmongAll()
        {
            Sta.Run(() =>
            {
                DrawingGroup faint = CadDrawing.ToWpf(Drawing(), 1.0, Colors.Black, View, item => item.Handle == "B");
                DrawingGroup rest = CadDrawing.ToWpf(Drawing(), 1.0, Colors.Black, View, item => item.Handle != "B");

                Assert.Equal(0, Shown(faint).Count(IsRed));
                Assert.Equal(200, Shown(faint).Count(IsGreen, 0, 10, 9, 29));
                Assert.Equal(400, Shown(rest).Count(IsRed, 40, 20, 59, 39));
                Assert.Equal(0, Shown(rest).Count(IsGreen));

                // As the guide fades some objects: the group that holds them is given the opacity.
                var both = new DrawingGroup
                {
                    Children =
                    {
                        new DrawingGroup { Opacity = 0.5, Children = { faint } },
                        rest,
                    },
                };
                both.Freeze();
                Picture faded = Shown(both);
                Assert.InRange((faded[5, 20] >> 8) & 0xFF, 120, 135);
                Assert.Equal(0xFF0000, faded[50, 30]);
            });
        }

        [Fact]
        public void AViewThatIsNoBoxIsRefused()
        {
            foreach (
                DisplayBox view in new[]
                {
                    DisplayBox.Empty,
                    new DisplayBox(0, 0, 0, 10),
                    new DisplayBox(0, 0, 10, 0),
                    new DisplayBox(0, 0, double.PositiveInfinity, 10),
                    new DisplayBox(double.NaN, 0, 10, 10),
                }
            )
            {
                Assert.Throws<ArgumentException>(() => CadDrawing.ToWpf(new DisplayList2(), 1.0, Colors.Black, view));
            }

            Assert.Throws<ArgumentNullException>(() => CadDrawing.ToWpf(null, 1.0, Colors.Black, View));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                CadDrawing.ToWpf(new DisplayList2(), 0.0, Colors.Black, View)
            );
        }

        // At 1 000 pixels a unit a line 200 000 long reaches 100 million pixels past the view: WPF's single precision lost it.
        [Theory]
        [InlineData(0.0)]
        [InlineData(10000000.0)]
        public void ALineFarLongerThanTheViewLiesWhereItIsAtADeepZoom(double origin)
        {
            Sta.Run(() =>
            {
                double x = origin + 0.1;
                double y = origin + 0.05;
                var list = new DisplayList2();
                list.Add(
                    new DisplayPolyline2(
                        new[] { x - 100000.0, y - 100000.0 / 3.0, x + 100000.0, y + 100000.0 / 3.0 },
                        false,
                        Red,
                        "A",
                        "0"
                    )
                );
                var view = new DisplayBox(origin, origin, origin + 0.2, origin + 0.1);
                DrawingGroup group = CadDrawing.ToWpf(list, 1000.0, Colors.Black, view);
                Picture picture = Picture.Of(200, 100, group, 1000.0, 0.0, 0.0, Colors.Black);

                // A third of a pixel up for each pixel across, through the middle.
                foreach (int column in new[] { 10, 100, 190 })
                {
                    int expected = (int)(50.0 - (column + 0.5 - 100.0) / 3.0);
                    Assert.True(picture.Count(c => (c >> 16) > 0x40, column, expected - 1, column, expected + 1) > 0);
                    Assert.Equal(1, Math.Sign(picture.Count(c => (c >> 16) > 0x40, column, 0, column, 99)));
                }

                Assert.Equal(0.2, group.Bounds.Width, 6);
                Assert.Equal(0.1, group.Bounds.Height, 6);
            });
        }

        [Fact]
        public void ARayBesideTheViewReachesIntoIt()
        {
            Sta.Run(() =>
            {
                var wide = new DisplayStyle(0xFF0000, 2.11, null);
                var list = new DisplayList2();
                list.Add(new DisplayRay2(999.8, 1900.0, 0.0, 1.0, true, wide, "A", "0"));

                Assert.True(Shown(CadDrawing.ToWpf(list, 10.0, Colors.Black, View), 10.0).Count(IsRed) > 500);
            });
        }

        // The guide: a database changed beside the document is shown after Regen.
        [Fact]
        public void ALayerAddedToTheDatabaseIsSeenAfterRegen()
        {
            var database = new DxfDatabase("AC1032");
            CadDocument document = CadDocument.From(database);
            CadDrawing.Prepare(document);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "RED", ColorIndex = 1 });
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "RED" }
            );

            document.Regen();

            DisplayItem2 line = Assert.Single(document.GetDisplay(document.ModelSpace).Items);
            Assert.Equal(0xFF0000, line.Style.Rgb);
        }
    }
}
