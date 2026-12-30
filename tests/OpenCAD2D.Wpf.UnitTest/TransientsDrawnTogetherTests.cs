using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Many transients of a tool drawn together where their pixels do not meet: the picture is the one they give drawn one by
    /// one, to the pixel. 1,000 short lines apart are one figure.
    /// </summary>
    public class TransientsDrawnTogetherTests
    {
        private const int Width = 800;
        private const int Height = 600;

        private static DxfEntity Thing(Random random, int i, double size)
        {
            var at = new GeoPoint3(random.NextDouble() * 780, random.NextDouble() * 580, 0);
            DxfEntity entity;

            switch (random.Next(6))
            {
                case 0:
                    entity = new DxfCircle(at, new GeoVector3(0, 0, 1), size / 3);
                    break;
                case 1:
                    entity = new DxfSolid(
                        at,
                        new GeoPoint3(at.X + size / 2, at.Y, 0),
                        new GeoPoint3(at.X, at.Y + size / 3, 0)
                    );
                    break;
                case 2:
                    entity = new DxfDBText
                    {
                        Position = at,
                        Height = 6,
                        TextString = "Ab g" + i,
                    };
                    break;
                default:
                    entity = new DxfLine(at, new GeoPoint3(at.X + size, at.Y + size / 3, 0));
                    break;
            }

            entity.ColorIndex = 1 + random.Next(4);
            return entity;
        }

        private static List<CadTransient> Transients(int count, double size, bool apart)
        {
            var random = new Random(5);
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "W",
                    ColorIndex = 2,
                    LineWeight = DxfLineWeight.LineWeight050,
                }
            );

            for (int i = 0; i < count; i++)
            {
                double x = (i % 40) * 20.0;
                double y = (i / 40) * 24.0;
                DxfEntity entity = apart
                    ? new DxfLine(new GeoPoint3(x + 2, y + 2, 0), new GeoPoint3(x + 10, y + 12, 0))
                    : Thing(random, i, size);

                if (!apart && i % 11 == 0)
                {
                    entity.Layer = "W";
                }

                db.ModelSpace.AppendEntity(entity);
            }

            CadDocument document = CadDocument.From(db, "t.dxf");
            return document
                .GetDisplay(document.ModelSpace)
                .Items.Select(item => new CadTransient
                {
                    Items = new[] { item },
                    Highlight = !apart && random.Next(20) == 0,
                })
                .ToList();
        }

        private static void OnSta(Action body)
        {
            Exception failed = null;
            Thread thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    body();
                }
                catch (Exception exception)
                {
                    failed = exception;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.Null(failed);
        }

        // Runs with a canvas of an empty drawing that shows the transients, 800 by 600 of them in view.
        private static void WithCanvas(List<CadTransient> shown, Action<CadCanvas, CadView> body) =>
            OnSta(() =>
            {
                CadDocument empty = CadDocument.From(new DxfDatabase("AC1032"), "e.dxf");
                var view = new CadView(Width, Height);
                view.ZoomTo(new DisplayBox(0, 0, Width, Height), 0.0);
                var canvas = new CadCanvas
                {
                    Document = empty,
                    Space = empty.ModelSpace,
                    View = view,
                };
                Func<CadDocument, IReadOnlyList<CadTransient>> was = CadTransients.Shown;
                CadTransients.Shown = d => d == empty ? shown : null;

                try
                {
                    canvas.Measure(new Size(Width, Height));
                    canvas.Arrange(new Rect(0, 0, Width, Height));
                    canvas.RenderNow();
                    body(canvas, view);
                }
                finally
                {
                    CadTransients.Shown = was;
                    canvas.Dispose();
                }
            });

        private static byte[] Picture(CadCanvas canvas)
        {
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            var picture = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            picture.Render(canvas);
            var pixels = new byte[Width * Height * 4];
            picture.CopyPixels(pixels, Width * 4, 0);
            return pixels;
        }

        [Theory]
        [InlineData(300, 12.0)]
        [InlineData(1000, 60.0)]
        public void TransientsThatMeet_AreDrawnAsOneByOne_ToThePixel(int count, double size)
        {
            WithCanvas(Transients(count, size, apart: false), (canvas, view) =>
            {
                byte[] together = Picture(canvas);
                canvas.DrawsTransientsOneByOne = true;
                byte[] oneByOne = Picture(canvas);

                Assert.Contains(oneByOne, b => b > 100);
                Assert.Equal(oneByOne, together);
            });
        }

        [Fact]
        public void AThousandTransientsApart_AreOneFigure()
        {
            List<CadTransient> shown = Transients(1000, 0, apart: true);

            Assert.Equal(1000, shown.Count);
            WithCanvas(shown, (canvas, view) => Assert.Equal(1, canvas.TransientDraws(shown, view)));
        }
    }
}
