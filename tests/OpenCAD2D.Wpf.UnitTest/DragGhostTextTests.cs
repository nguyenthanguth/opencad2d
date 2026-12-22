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

                    // Reset with the command, the fills go with the paths.
                    fresh.Follow(null);
                    Assert.Empty(fresh.FilledOf(paths));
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
                var tag = new DxfBlockTableRecord { Name = "TAG", Units = DxfUnits.Millimeters };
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
        public void ASelectionWithMoreLettersThanADragCanFollow_GivesThemToTheBiggestTexts_AndTheRestStayBoxes()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                var handles = new List<string>();

                // 200 texts 100 to 299 high, the biggest of them last.
                for (int i = 0; i < 200; i++)
                {
                    DxfDBText words = Words("WWWWWWWWMMMMMMMM", (i % 20) * 190.0, (i / 20) * 190.0, 100 + i);
                    db.ModelSpace.AppendEntity(words);
                    handles.Add(words.Handle);
                }

                MainViewModel model = Open(folder, db);
                CadGhost ghost = Dragging(model, handles.ToArray());
                IReadOnlyList<double[]> paths = ghost.Paths(model.Document, model.Space, 0.5);

                bool[] boxed = BoxedTexts(model, handles, paths);
                int letters = boxed.Count(b => !b);

                // More than a few, fewer than all, within the budget, and every lettered text bigger than every boxed one.
                Assert.InRange(letters, 10, 190);
                Assert.True(paths.Count - boxed.Count(b => b) <= CadGhost.LetterPathsLimit);
                Assert.All(Enumerable.Range(0, 200), i => Assert.Equal(i < 200 - letters, boxed[i]));

                // The same again, from a ghost of its own: the same texts have the letters.
                var again = new CadGhost();
                model.Session.PromptChanged += (s, e) => again.Follow(model.Session);
                again.Follow(model.Session);
                bool[] second = BoxedTexts(model, handles, again.Paths(model.Document, model.Space, 0.5));

                Assert.Equal(boxed, second);
            }
        }

        /// <summary>Whether each text of the handles is a box among the paths: a path that is the box of its bounds.</summary>
        private static bool[] BoxedTexts(MainViewModel model, List<string> handles, IReadOnlyList<double[]> paths) =>
            handles
                .Select(h =>
                {
                    DisplayBox box = TextOf(model, h).Bounds;
                    return paths.Any(p =>
                        IsBox(p) && p[0] == box.MinX && p[1] == box.MinY && p[4] == box.MaxX && p[5] == box.MaxY
                    );
                })
                .ToArray();

        [Fact]
        public void TheTextOfABlockBeingInserted_IsDraggedAsItsStrokes_InTheBlocksOwnCoordinates()
        {
            using (var folder = new TestFolder())
            {
                DxfDatabase db = Room();
                var tag = new DxfBlockTableRecord { Name = "TAG", Units = DxfUnits.Millimeters };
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
            var thread = WpfTestSync.NewThread(() =>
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
            WpfTestSync.JoinOrFail(thread);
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

        [Fact]
        public void TwoTrueTypeTextsAtOnePlace_StayFilledWhileDragged()
        {
            DxfDatabase db = Room();
            DxfDBText one = Words("Hello World", 500, 500, 100, "ARIAL");
            DxfDBText two = Words("Hello World", 500, 500, 100, "ARIAL");
            db.ModelSpace.AppendEntity(one);
            db.ModelSpace.AppendEntity(two);

            OnCanvas(db, (model, canvas) =>
            {
                model.Document.Selection.Set(new[] { one.Handle, two.Handle });
                model.Execute("MOVE");
                model.Execute("0,0");
                DisplayBox box = TextOf(model, one.Handle).Bounds;

                canvas.MoveCursorTo(1500, 1000);
                int ink = GreenInside(canvas, Pixels(canvas), Moved(box, Affine2.Translation(1500, 1000)));

                // Filled by the even-odd rule the two cancel, and the words are gone.
                Assert.True(ink > 60, "ink " + ink);
            });
        }

        /// <summary>The room with a block TAG of a line and the word Hello, 2.5 high unless given, for the drags of an INSERT.</summary>
        private static DxfDatabase WithTag(double height = 2.5)
        {
            DxfDatabase db = Room();
            var tag = new DxfBlockTableRecord { Name = "TAG", Units = DxfUnits.Millimeters };
            db.BlockTable.Add(tag);
            tag.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0)));
            tag.AppendEntity(Words("Hello", 0, 1, height));
            return db;
        }

        /// <summary>The ink of the text of the block TAG dragged by -INSERT with the cursor at a point, in the box it fills.</summary>
        private static int TagInk(MainViewModel model, CadCanvas canvas, GeoPoint2 cursor)
        {
            CadBlockDrag drag = model.Session.Prompt.Drag;
            Assert.NotNull(drag);
            DisplayBox box = drag.Items.OfType<DisplayText2>().Single().Bounds;
            canvas.MoveCursorTo(cursor.X, cursor.Y);
            return GreenInside(canvas, Pixels(canvas), Moved(box, drag.Transform(cursor)));
        }

        /// <summary>
        /// The ink of the word of the block TAG, 10 high, dragged by -INSERT at a scale of 25 at a pixel to the millimetre, the
        /// view's left edge at a millimetre of X: the word is 250 pixels high, the cursor 50 millimetres in and 100 up.
        /// </summary>
        private static int TagInkWithTheViewAt(double x)
        {
            int ink = 0;
            DxfDatabase db = WithTag(10);
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x, 0, 0), new GeoPoint3(x + 4000, 3000, 0)));
            OnCanvas(db, (model, canvas) =>
            {
                model.Snap.Modes = CadSnapModes.None;
                canvas.View.ZoomTo(new DisplayBox(x, 0, x + 800, 600));
                canvas.RenderNow();
                model.Execute("-I");
                model.Execute("TAG");
                model.Execute("S");
                model.Execute("25");
                ink = TagInk(model, canvas, new GeoPoint2(x + 50, 100));
            });
            return ink;
        }

        [Fact]
        public void ABlockInsertedFarFromTheOrigin_IsDraggedAsAtTheOrigin_NotCollapsed()
        {
            int near = TagInkWithTheViewAt(0);
            int far = TagInkWithTheViewAt(1E9);

            Assert.True(near > 200, "ink near the origin " + near);

            // WPF takes a transformation in single precision: geometry made in the block's units at a billion pixels from
            // the origin has 64 pixels to a step there, and the letters collapse (in a window the same shows from 10 million).
            Assert.True(far > 0.8 * near, "ink far " + far + ", near " + near);
        }

        [Fact]
        public void ATextOfABlockInsertedLarge_IsDraggedAsLetters_ByItsSizeOnTheScreen()
        {
            DxfDatabase db = WithTag();

            OnCanvas(db, (model, canvas) =>
            {
                model.Snap.Modes = CadSnapModes.None;
                canvas.View.ZoomTo(new DisplayBox(0, 0, 800, 600));
                canvas.RenderNow();
                model.Execute("-I");
                model.Execute("TAG");
                model.Execute("S");
                model.Execute("100");

                // 2.5 high in the block, 250 millimetres at 100, 250 pixels: letters, where 2.5 pixels would be a box.
                int ink = TagInk(model, canvas, new GeoPoint2(50, 100));

                Assert.True(ink > 60, "ink " + ink);
            });
        }

        [Fact]
        public void TheGeometryOfADrag_IsReleased_WhenTheCommandEnds()
        {
            DxfDatabase db = Room();
            DxfDBText words = Words("Hello World", 500, 500, 100);
            db.ModelSpace.AppendEntity(words);

            OnCanvas(db, (model, canvas) =>
            {
                model.Document.Selection.Set(new[] { words.Handle });
                model.Execute("MOVE");
                model.Execute("0,0");
                canvas.MoveCursorTo(1500, 1000);
                Pixels(canvas);

                Assert.True(canvas.HoldsDragGeometry);

                model.Escape();
                canvas.RenderNow();
                Pixels(canvas);

                Assert.False(canvas.HoldsDragGeometry);
            });
        }

        [Fact]
        public void TheOutlinesOfAPreviewedDrag_AreReleased_WhenTheCommandEnds()
        {
            DxfDatabase db = Room();
            DxfDBText words = Words("Hello World", 500, 500, 100);
            db.ModelSpace.AppendEntity(words);

            OnCanvas(db, (model, canvas) =>
            {
                // ALIGN's destination is drawn from a preview of its own: the moved outlines, not the ghost's.
                model.Document.Selection.Set(new[] { words.Handle });
                model.Execute("ALIGN");
                model.Execute("0,0");
                canvas.MoveCursorTo(1500, 1000);
                Pixels(canvas);

                Assert.True(canvas.HoldsDragGeometry);

                model.Escape();
                canvas.RenderNow();
                Pixels(canvas);

                Assert.False(canvas.HoldsDragGeometry);
            });
        }

        /// <summary>The count of pixels of a row and the rows beside it, between two columns, that are green.</summary>
        private static int GreenOnRow(int[] pixels, int row, int from, int to)
        {
            int count = 0;

            for (int y = row - 1; y <= row + 1; y++)
            {
                for (int x = from; x <= to; x++)
                {
                    int rgb = pixels[y * Width + x];

                    if (((rgb >> 8) & 0xFF) >= 120 && ((rgb >> 16) & 0xFF) <= 90 && (rgb & 0xFF) <= 90)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        [Fact]
        public void AGhostFarFromTheOrigin_StaysUnderTheCursor_WhenTheViewIsPanned()
        {
            const double Y = 1.2E9;
            DxfDatabase db = Room();
            var line = new DxfLine(new GeoPoint3(1000, Y, 0), new GeoPoint3(1040, Y, 0)) { ColorIndex = 3 };
            db.ModelSpace.AppendEntity(line);

            OnCanvas(db, (model, canvas) =>
            {
                model.Snap.Modes = CadSnapModes.None;
                canvas.View.ZoomTo(new DisplayBox(980, Y - 30, 1100, Y + 30));
                canvas.RenderNow();
                model.Document.Selection.Set(new[] { line.Handle });
                model.Execute("MOVE");
                model.Execute("1000,1200000000");
                canvas.MoveCursorTo(1030, Y + 10);
                Pixels(canvas);

                // 10 pixels along the screen, as the wheel or the middle button would move the view while the command waits.
                canvas.View.Pan(0, 10);
                int[] pixels = Pixels(canvas);

                // The line moved by (30, 10) is 40 millimetres long, 260 pixels: its middle stays on its row.
                canvas.View.DrawingToPixel(1040, Y + 10, out double px, out double py);

                Assert.True(GreenOnRow(pixels, (int)Math.Round(py), (int)px - 30, (int)px + 30) > 30);
            });
        }

        /// <summary>
        /// How wide in pixels the red line of the circle the column of the room becomes is on its row near a pixel: the redness
        /// of the pixels added up over the redness of the reddest, a line a pixel wide being about 1 whatever it falls across,
        /// and one 3.9 wide about 3.9.
        /// </summary>
        private static double RedWidth(int[] pixels, double px, double py)
        {
            int row = (int)Math.Round(py);
            double sum = 0.0;
            double peak = 0.0;

            for (int x = (int)px - 12; x <= (int)px + 12; x++)
            {
                int rgb = pixels[row * Width + x];
                double red = Math.Max(0, ((rgb >> 16) & 0xFF) - Math.Max((rgb >> 8) & 0xFF, rgb & 0xFF));
                sum += red;
                peak = Math.Max(peak, red);
            }

            return peak > 0.0 ? sum / peak : 0.0;
        }

        [Fact]
        public void ScaleKeepsALineOnePixelWide_WhenTheFactorGrowsOnTheGeometryMadeAtTheFirst_AndAfterARebuild()
        {
            OnCanvas(Room(), (model, canvas) =>
            {
                // The column of radius 100 about (2 000, 1 500), scaled about (1 900, 1 500): the right edge of the circle is at
                // 1 900 + 200 f, on the row of 1 500.
                string column = model.Document.ModelSpace.Block.OfType<DxfCircle>().Single().Handle;
                model.Document.Selection.Set(new[] { column });
                model.Execute("SCALE");
                model.Snap.Modes = CadSnapModes.None;
                model.Execute("1900,1500");

                // The geometry is made at the factor 1, then carried by 3.9, then made again at 9: a pen left at one pixel
                // under a carry of 3.9 is 3.9 pixels wide.
                canvas.MoveCursorTo(1901, 1500);
                Pixels(canvas);
                canvas.MoveCursorTo(1903.9, 1500);
                int[] carried = Pixels(canvas);
                canvas.View.DrawingToPixel(1900 + 200 * 3.9, 1500, out double cx, out double cy);

                Assert.InRange(RedWidth(carried, cx, cy), 0.5, 2.0);

                canvas.MoveCursorTo(1909, 1500);
                int[] rebuilt = Pixels(canvas);
                canvas.View.DrawingToPixel(1900 + 200 * 9, 1500, out double rx, out double ry);

                Assert.InRange(RedWidth(rebuilt, rx, ry), 0.5, 2.0);
            });
        }
    }
}
