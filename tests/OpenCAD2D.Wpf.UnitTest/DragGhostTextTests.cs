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
    /// What a command drags of a text, as AutoCAD 2021 drags the words themselves and not their box: the ghost of MOVE, COPY,
    /// ROTATE, SCALE and MIRROR draws a SHX text as its strokes, a TrueType text as its filled letters, each run of an MTEXT
    /// in its own colour, the text of an attribute or a dimension the same; a text too small to read, or a selection with
    /// more letters than a drag can follow, stays its box. The room (4 000 by 3 000) is shown at 0.18 pixels to the unit, so
    /// that words 100 high stand 18 pixels high.
    /// </summary>
    public class DragGhostTextTests
    {
        private const int Width = 800;
        private const int Height = 600;

        /// <summary>The room with its style Standard in the built-in SHX font and ARIAL in Arial, its texts added after.</summary>
        private static DxfDatabase Room()
        {
            DxfDatabase db = TestFiles.Room(out _, out _);
            db.TextStyleTable["Standard"].FileName = "opencad2d.shx";
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "ARIAL", FileName = "arial.ttf" });
            return db;
        }

        private static DxfDBText Words(string text, double x, double y, double height, string style = null) =>
            new DxfDBText
            {
                Position = new GeoPoint3(x, y, 0),
                Height = height,
                TextString = text,
                TextStyleName = style ?? "Standard",
                ColorIndex = 3,
            };

        /// <summary>A model with a drawing of the room and the entities added, opened from a file as the app opens one.</summary>
        private static MainViewModel Open(TestFolder folder, DxfDatabase db)
        {
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("ghost.dxf", db)));
            return model;
        }

        /// <summary>The ghost of the entity taken by MOVE, its base point given, as the canvas keeps it.</summary>
        private static CadGhost Dragging(MainViewModel model, params string[] handles)
        {
            model.Document.Selection.Set(handles);
            var ghost = new CadGhost();
            model.Session.PromptChanged += (s, e) => ghost.Follow(model.Session);
            model.Execute("MOVE");
            model.Execute("0,0");
            return ghost;
        }

        private static DisplayText2 TextOf(MainViewModel model, string handle) =>
            model.Document.GetDisplay(model.Space).Items.OfType<DisplayText2>().Single(t => t.Handle == handle);

        private static bool IsBox(double[] path) =>
            path.Length == 10 && path[0] == path[8] && path[1] == path[9] && path[0] != path[2];

        private static void AssertInside(IEnumerable<double[]> paths, DisplayBox box, double slack)
        {
            foreach (double[] path in paths)
            {
                for (int i = 0; i + 1 < path.Length; i += 2)
                {
                    Assert.InRange(path[i], box.MinX - slack, box.MaxX + slack);
                    Assert.InRange(path[i + 1], box.MinY - slack, box.MaxY + slack);
                }
            }
        }

        [Fact]
        public void TheGhostOfAShxText_IsItsStrokes_NotItsBox()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                DxfDBText words = Words("Hello", 500, 500, 100);
                db.ModelSpace.AppendEntity(words);
                MainViewModel model = Open(folder, db);
                CadGhost ghost = Dragging(model, words.Handle);
                DisplayText2 text = TextOf(model, words.Handle);

                Assert.NotNull(text.Strokes);
                IReadOnlyList<double[]> paths = ghost.Paths(model.Document, model.Space, 0.5);

                Assert.Equal(text.Strokes.Count, paths.Count);
                Assert.DoesNotContain(paths, IsBox);
                Assert.True(paths.Sum(p => p.Length / 2) > 10, "points: " + paths.Sum(p => p.Length / 2));
                AssertInside(paths, text.Bounds, 1E-6);
                Assert.All(ghost.ColoursOf(paths), rgb => Assert.Equal(text.Style.Rgb, rgb));
                Assert.All(ghost.FilledOf(paths), filled => Assert.False(filled));
            }
        }

        [Fact]
        public void TheGhostOfATrueTypeText_IsItsFilledLetters_WhereTheCanvasOutlinesThem()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                DxfDBText words = Words("Hello", 500, 500, 100, "ARIAL");
                db.ModelSpace.AppendEntity(words);
                MainViewModel model = Open(folder, db);
                CadGhost ghost = Dragging(model, words.Handle);
                DisplayText2 text = TextOf(model, words.Handle);
                Assert.Null(text.Strokes);

                // Without the letters the ghost has only the box to give; with them, the rings of H, e, l, l and o.
                Assert.All(ghost.Paths(model.Document, model.Space, 0.5), p => Assert.True(IsBox(p)));

                using (var renderer = new SkiaCanvasRenderer())
                {
                    var fresh = new CadGhost { Letters = t => renderer.LetterRings(t, new CanvasOptions()) };
                    model.Session.PromptChanged += (s, e) => fresh.Follow(model.Session);
                    fresh.Follow(model.Session);
                    IReadOnlyList<double[]> paths = fresh.Paths(model.Document, model.Space, 0.5);

                    Assert.True(paths.Count >= 5, "rings: " + paths.Count);
                    Assert.DoesNotContain(paths, IsBox);
                    Assert.All(fresh.FilledOf(paths), filled => Assert.True(filled));
                    AssertInside(paths, text.Bounds, 0.25 * text.Height);
                }
            }
        }

        [Fact]
        public void TheGhostOfAnMText_DrawsEachRunInItsOwnColour()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                var words = new DxfMText
                {
                    Location = new GeoPoint3(500, 500, 0),
                    TextHeight = 100,
                    Contents = "AB{\\C1;CD}",
                    ColorIndex = 3,
                };
                db.ModelSpace.AppendEntity(words);
                MainViewModel model = Open(folder, db);
                CadGhost ghost = Dragging(model, words.Handle);

                IReadOnlyList<double[]> paths = ghost.Paths(model.Document, model.Space, 0.5);
                IReadOnlyList<int> colours = ghost.ColoursOf(paths);

                Assert.DoesNotContain(paths, IsBox);
                Assert.Contains(0x00FF00, colours);
                Assert.Contains(0xFF0000, colours);
                Assert.Equal(paths.Count, colours.Count);
            }
        }

        [Fact]
        public void TheTextOfAnAttribute_IsDraggedWithItsInsert_AsItsStrokes()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                var tag = new DxfBlockTableRecord { Name = "TAG" };
                db.BlockTable.Add(tag);
                tag.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(200, 0, 0)));
                tag.AppendEntity(new DxfAttributeDefinition(new GeoPoint3(0, 50, 0), "A", "TAG1", "Prompt", null));
                var insert = new DxfBlockReference(new GeoPoint3(500, 500, 0), tag);
                db.ModelSpace.AppendEntity(insert);
                var value = new DxfAttributeReference(new GeoPoint3(500, 550, 0), "VAL1", "TAG1", null) { Height = 80 };
                insert.AttributeCollection.AppendAttribute(value);
                MainViewModel model = Open(folder, db);
                CadGhost ghost = Dragging(model, insert.Handle);

                IReadOnlyList<double[]> paths = ghost.Paths(model.Document, model.Space, 0.5);

                // The wall of the block, and the strokes of "VAL1"; no box among them.
                Assert.DoesNotContain(paths, IsBox);
                Assert.True(paths.Count >= 5, "paths: " + paths.Count);
            }
        }

        [Fact]
        public void ATextTooSmallToRead_StaysItsBox_ForTheGhost()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                DxfDBText words = Words("Hello", 500, 500, 10);
                db.ModelSpace.AppendEntity(words);
                MainViewModel model = Open(folder, db);
                CadGhost ghost = Dragging(model, words.Handle);

                // A tolerance of 2 units is half a pixel at half a pixel to the unit: the text is 5 pixels high at 0.5, 2.5 here.
                IReadOnlyList<double[]> small = ghost.Paths(model.Document, model.Space, 4.0);

                Assert.True(IsBox(Assert.Single(small)));

                IReadOnlyList<double[]> readable = ghost.Paths(model.Document, model.Space, 0.5);

                Assert.DoesNotContain(readable, IsBox);
            }
        }

        [Fact]
        public void ASelectionWithMoreLettersThanADragCanFollow_DragsItsTextsAsBoxes()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                var handles = new List<string>();

                for (int i = 0; i < 300; i++)
                {
                    DxfDBText words = Words("WWWWWWWWMMMMMMMM", (i % 20) * 190.0, (i / 20) * 190.0, 100);
                    db.ModelSpace.AppendEntity(words);
                    handles.Add(words.Handle);
                }

                MainViewModel model = Open(folder, db);
                CadGhost ghost = Dragging(model, handles.ToArray());

                IReadOnlyList<double[]> paths = ghost.Paths(model.Document, model.Space, 0.5);

                Assert.Equal(300, paths.Count);
                Assert.All(paths, p => Assert.True(IsBox(p)));

                // Twenty of them are letters.
                ghost.Follow(null);
                model.Escape();
                CadGhost few = Dragging(model, handles.Take(20).ToArray());
                IReadOnlyList<double[]> some = few.Paths(model.Document, model.Space, 0.5);

                Assert.True(some.Count > 20);
                Assert.DoesNotContain(some, IsBox);
                Assert.InRange(some.Count, 1, CadGhost.LetterPathsLimit);
            }
        }

        [Fact]
        public void TheTextOfABlockBeingInserted_IsDraggedAsItsStrokes_InTheBlocksOwnCoordinates()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                var tag = new DxfBlockTableRecord { Name = "TAG" };
                db.BlockTable.Add(tag);
                tag.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(200, 0, 0)));
                tag.AppendEntity(Words("Hello", 0, 20, 100));
                MainViewModel model = Open(folder, db);
                model.Execute("-I");
                model.Execute("TAG");

                CadBlockDrag drag = model.Session.Prompt.Drag;
                Assert.NotNull(drag);
                IReadOnlyList<double[]> paths = new CadGhost().Paths(drag, 0.5);

                Assert.DoesNotContain(paths, IsBox);
                Assert.True(paths.Count >= 6, "paths: " + paths.Count);
                AssertInside(paths, new DisplayBox(-1, -1, 400, 150), 0.0);
            }
        }

        [Fact]
        public void ADimensionsWords_AreDraggedAsLetters_NotAsTheirBox()
        {
            using (var folder = new TestFolder())
            {
                MainViewModel model = Open(folder, Room());
                model.Document.Database.Dimscale = 40.0;

                foreach (string step in "DIMLINEAR|0,500|4000,500|2000,1200".Split('|'))
                {
                    model.Execute(step);
                }

                DxfEntity dimension = model.Document.ModelSpace.Block.OfType<DxfDimension>().Single();
                CadGhost ghost = Dragging(model, dimension.Handle);
                DisplayText2 text = model
                    .Document.GetDisplay(model.Space)
                    .Items.OfType<DisplayText2>()
                    .Single(t => t.Handle == dimension.Handle);
                IReadOnlyList<double[]> paths = ghost.Paths(model.Document, model.Space, 0.5);

                Assert.DoesNotContain(paths, p => IsBox(p) && p[0] == text.Bounds.MinX && p[1] == text.Bounds.MinY);
                Assert.True(paths.Count > 10, "paths: " + paths.Count);
            }
        }

        // ---- on the canvas

        private static void OnCanvas(DxfDatabase db, Action<MainViewModel, CadCanvas> test)
        {
            Exception failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    using (var folder = new TestFolder())
                    {
                        MainViewModel model = Open(folder, db);
                        var canvas = new CadCanvas
                        {
                            Document = model.Document,
                            Space = model.Space,
                            View = model.View,
                            Session = model.Session,
                            Snap = model.Snap,
                        };
                        canvas.PixelSizeChanged += (s, e) => model.SetCanvasSize(canvas.PixelWidth, canvas.PixelHeight);
                        canvas.Measure(new Size(Width, Height));
                        canvas.Arrange(new Rect(0, 0, Width, Height));
                        canvas.RenderNow();
                        test(model, canvas);
                        canvas.Dispose();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(failure);
        }

        private static int[] Pixels(CadCanvas canvas)
        {
            canvas.InvalidateVisual();
            canvas.UpdateLayout();
            var bitmap = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(canvas);
            var pixels = new int[Width * Height];
            bitmap.CopyPixels(pixels, Width * 4, 0);

            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] &= 0xFFFFFF;
            }

            return pixels;
        }

        /// <summary>The pixels inside a box of the drawing, drawn in from its sides by 3 pixels, that are green (colour 3).</summary>
        private static int GreenInside(CadCanvas canvas, int[] pixels, DisplayBox box)
        {
            canvas.View.DrawingToPixel(box.MinX, box.MaxY, out double left, out double top);
            canvas.View.DrawingToPixel(box.MaxX, box.MinY, out double right, out double bottom);
            int ink = 0;

            for (int y = (int)Math.Ceiling(top) + 3; y <= (int)bottom - 3; y++)
            {
                for (int x = (int)Math.Ceiling(left) + 3; x <= (int)right - 3; x++)
                {
                    int rgb = pixels[y * Width + x];

                    if (((rgb >> 8) & 0xFF) >= 120 && ((rgb >> 16) & 0xFF) <= 90 && (rgb & 0xFF) <= 90)
                    {
                        ink++;
                    }
                }
            }

            return ink;
        }

        private static DisplayBox Moved(DisplayBox box, Affine2 m)
        {
            DisplayBox result = DisplayBox.Empty;

            foreach (
                double[] corner in new[]
                {
                    new[] { box.MinX, box.MinY },
                    new[] { box.MaxX, box.MinY },
                    new[] { box.MaxX, box.MaxY },
                    new[] { box.MinX, box.MaxY },
                }
            )
            {
                result = result.Add(m.X(corner[0], corner[1]), m.Y(corner[0], corner[1]));
            }

            return result;
        }

        [Theory]
        [InlineData("opencad2d.shx", "Standard")]
        [InlineData("arial.ttf", "ARIAL")]
        public void MoveDragsTheWordsToTheCursor_AsInkInsideTheirBox(string font, string style)
        {
            DxfDatabase db = Room();
            DxfDBText words = Words("Hello World", 500, 500, 100, style);
            db.ModelSpace.AppendEntity(words);

            OnCanvas(db, (model, canvas) =>
            {
                model.Document.Selection.Set(new[] { words.Handle });
                model.Execute("MOVE");
                model.Execute("0,0");
                DisplayBox box = TextOf(model, words.Handle).Bounds;
                var move = Affine2.Translation(1500, 1000);

                canvas.MoveCursorTo(1500, 1000);
                int[] pixels = Pixels(canvas);

                // A box ghost has no ink inside its frame; the letters of "Hello World" have a good many pixels.
                int ink = GreenInside(canvas, pixels, Moved(box, move));
                Assert.True(ink > 60, font + ": ink " + ink);

                // The ghost follows the cursor: the same words at the next place.
                canvas.MoveCursorTo(2000, 400);
                pixels = Pixels(canvas);
                Assert.True(
                    GreenInside(canvas, pixels, Moved(box, Affine2.Translation(2000, 400))) > 60,
                    font + " after the cursor moved"
                );
                Assert.True(GreenInside(canvas, pixels, Moved(box, move)) < 5, font + " left behind");
            });
        }

        [Fact]
        public void RotateDragsTheWordsTurned_AsInkInsideTheirTurnedBox()
        {
            DxfDatabase db = Room();
            DxfDBText words = Words("Hello World", 1200, 500, 100, "ARIAL");
            db.ModelSpace.AppendEntity(words);

            OnCanvas(db, (model, canvas) =>
            {
                model.Document.Selection.Set(new[] { words.Handle });
                model.Execute("ROTATE");
                model.Execute("1000,500");
                DisplayBox box = TextOf(model, words.Handle).Bounds;

                // A quarter turn about (1000, 500): (x, y) goes to (1000 - (y - 500), 500 + (x - 1000)).
                canvas.MoveCursorTo(1000, 1500);
                int[] pixels = Pixels(canvas);
                var turn = new Affine2(0, 1, -1, 0, 1500, -500);

                Assert.True(GreenInside(canvas, pixels, Moved(box, turn)) > 30);
            });
        }

        [Fact]
        public void ScaleDragsLinesOnePixelWide_HoweverFarTheyAreScaled()
        {
            DxfDatabase db = Room();
            OnCanvas(db, (model, canvas) =>
            {
                // The column of radius 100 about (2 000, 1 500), scaled by 8 about (1 900, 1 500): a circle of radius 800 about (2 700, 1 500), red.
                string column = model.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle;
                model.Document.Selection.Set(new[] { column });
                model.Execute("SCALE");
                model.Snap.Modes = CadSnapModes.None;
                model.Execute("1900,1500");
                canvas.MoveCursorTo(1908, 1500);
                int[] pixels = Pixels(canvas);

                // Along the row of the centre, the scaled circle crosses x = 3 500: a red line a pixel or two across.
                canvas.View.DrawingToPixel(3500, 1500, out double px, out double py);
                int row = (int)Math.Round(py);
                int red = 0;

                for (int x = (int)px - 12; x <= (int)px + 12; x++)
                {
                    int rgb = pixels[row * Width + x];

                    if (((rgb >> 16) & 0xFF) >= 120 && ((rgb >> 8) & 0xFF) <= 90 && (rgb & 0xFF) <= 90)
                    {
                        red++;
                    }
                }

                Assert.InRange(red, 1, 3);
            });
        }
    }
}
