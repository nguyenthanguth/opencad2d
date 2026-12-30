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
    /// Transients of several colours, linetypes and lineweights each, drawn together: each keeps the order its own lines lie
    /// in, so the picture is the one of one by one, at 96 to 192 dots per inch and far from the origin.
    /// </summary>
    public class TransientsOfManyColoursTests
    {
        private const int Width = 400;
        private const int Height = 300;

        private static DxfDatabase Database()
        {
            var db = new DxfDatabase("AC1032");
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "W",
                    ColorIndex = 2,
                    LineWeight = DxfLineWeight.LineWeight100,
                }
            );
            db.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = "H",
                    ColorIndex = 4,
                    LineWeight = DxfLineWeight.LineWeight030,
                }
            );
            return db;
        }

        // The display items of the entities, one list for each, in the order given.
        private static List<DisplayItem2> Items(IEnumerable<DxfEntity> entities)
        {
            var items = new List<DisplayItem2>();

            foreach (DxfEntity entity in entities)
            {
                DxfDatabase db = Database();

                if (entity.Layer != "0")
                {
                    Assert.True(db.LayerTable.Has(entity.Layer));
                }

                db.ModelSpace.AppendEntity(entity);
                CadDocument document = CadDocument.From(db, "t.dxf");
                items.AddRange(document.GetDisplay(document.ModelSpace).Items);
            }

            return items;
        }

        private static DxfEntity Line(double x0, double y0, double x1, double y1, int color, string layer = "0") =>
            new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0)) { ColorIndex = color, Layer = layer };

        private static CadTransient Transient(params DxfEntity[] entities) =>
            new CadTransient { Items = Items(entities) };

        private static DxfEntity Random(Random random, double left, double bottom)
        {
            var at = new GeoPoint3(left + random.NextDouble() * 380, bottom + random.NextDouble() * 280, 0);
            double size = 4 + random.NextDouble() * (random.Next(8) == 0 ? 120 : 24);
            DxfEntity entity;

            switch (random.Next(7))
            {
                case 0:
                    entity = new DxfCircle(at, new GeoVector3(0, 0, 1), size / 3);
                    break;
                case 1:
                    entity = new DxfSolid(
                        at,
                        new GeoPoint3(at.X + size, at.Y, 0),
                        new GeoPoint3(at.X, at.Y + size / 2, 0)
                    );
                    break;
                case 2:
                    entity = new DxfDBText
                    {
                        Position = at,
                        Height = 7,
                        TextString = "Ab g",
                    };
                    break;
                case 3:
                    var chain = new DxfPolyline();
                    chain.AddVertexAt(0, new GeoPoint2(at.X, at.Y), 0, 0, 0);
                    chain.AddVertexAt(1, new GeoPoint2(at.X + size, at.Y + 1), 0, 0, 0);
                    chain.AddVertexAt(2, new GeoPoint2(at.X, at.Y + 2), 0, 0, 0);
                    entity = chain;
                    break;
                default:
                    entity = new DxfLine(at, new GeoPoint3(at.X + size, at.Y + size / 3, 0));
                    break;
            }

            entity.ColorIndex = 1 + random.Next(4);
            entity.Layer =
                random.Next(6) == 0 ? "W"
                : random.Next(5) == 0 ? "H"
                : "0";
            return entity;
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

        private static byte[] Picture(CadCanvas canvas, double dpi)
        {
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            int width = (int)(Width * dpi / 96.0);
            int height = (int)(Height * dpi / 96.0);
            var picture = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
            picture.Render(canvas);
            var pixels = new byte[width * height * 4];
            picture.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        // The number of pixels that differ between the transients drawn together and one by one.
        private static int Differ(List<CadTransient> shown, double left, double bottom, double dpi)
        {
            int differ = 0;
            CadDocument empty = CadDocument.From(new DxfDatabase("AC1032"), "e.dxf");
            var view = new CadView(Width, Height);
            view.ZoomTo(new DisplayBox(left, bottom, left + Width, bottom + Height), 0.0);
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
                byte[] together = Picture(canvas, dpi);
                canvas.DrawsTransientsOneByOne = true;
                byte[] oneByOne = Picture(canvas, dpi);
                Assert.Contains(oneByOne, b => b > 100);

                for (int i = 0; i < oneByOne.Length; i += 4)
                {
                    if (
                        together[i] != oneByOne[i]
                        || together[i + 1] != oneByOne[i + 1]
                        || together[i + 2] != oneByOne[i + 2]
                        || together[i + 3] != oneByOne[i + 3]
                    )
                    {
                        differ++;
                    }
                }
            }
            finally
            {
                CadTransients.Shown = was;
                canvas.Dispose();
            }

            return differ;
        }

        [Theory]
        [InlineData("0", "0")]
        [InlineData("W", "H")]
        public void ATransientOfTwoColours_KeepsWhichLiesOnWhich(string first, string second)
        {
            OnSta(() =>
            {
                // The first transient holds red then blue, apart; the second holds blue then red, crossing.
                var shown = new List<CadTransient>
                {
                    Transient(Line(20, 20, 80, 20, 1, first), Line(20, 60, 80, 60, 5, second)),
                    Transient(Line(200, 100, 260, 160, 5, second), Line(200, 160, 260, 100, 1, first)),
                };

                Assert.Equal(0, Differ(shown, 0, 0, 96));
            });
        }

        [Fact]
        public void ATransientOfTwoLooksOfOneColour_KeepsWhichLiesOnWhich()
        {
            OnSta(() =>
            {
                var shown = new List<CadTransient>
                {
                    Transient(Line(20, 20, 80, 20, 1, "W"), Line(20, 60, 80, 60, 1, "H")),
                    Transient(Line(200, 100, 260, 160, 1, "H"), Line(200, 160, 260, 100, 1, "W")),
                };

                Assert.Equal(0, Differ(shown, 0, 0, 96));
            });
        }

        [Theory]
        [InlineData(0, 96.0)]
        [InlineData(100, 120.0)]
        [InlineData(200, 144.0)]
        [InlineData(300, 192.0)]
        public void RandomScenes_AreTheSameToThePixel(int first, double dpi)
        {
            OnSta(() =>
            {
                var bad = new List<string>();
                // 300 scenes at 96 dots per inch, 40 at each of the others; some a hundred kilometres from the origin.
                int count = dpi > 96.0 ? 40 : 100;

                for (int seed = first; seed < first + (dpi > 96.0 ? count : 3 * count); seed += dpi > 96.0 ? 1 : 3)
                {
                    var random = new Random(seed);
                    double left = seed % 5 == 0 ? 1e8 : 0;
                    double bottom = seed % 5 == 0 ? -1e8 : 0;
                    var shown = new List<CadTransient>();
                    int transients = 3 + random.Next(30);

                    for (int i = 0; i < transients; i++)
                    {
                        var entities = new DxfEntity[1 + random.Next(random.Next(3) == 0 ? 4 : 1)];

                        for (int k = 0; k < entities.Length; k++)
                        {
                            entities[k] = Random(random, left, bottom);
                        }

                        shown.Add(new CadTransient { Items = Items(entities), Highlight = random.Next(15) == 0 });
                    }

                    int differ = Differ(shown, left, bottom, dpi);

                    if (differ > 0)
                    {
                        bad.Add(seed + ":" + differ);
                    }
                }

                Assert.Empty(bad);
            });
        }
    }
}
