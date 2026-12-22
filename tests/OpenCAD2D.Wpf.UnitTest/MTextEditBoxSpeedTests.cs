using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The MTEXT editor's frame lays its words out when they change, not when the caret moves, and draws them from a record
    /// when only the caret did: an arrow key over 10 000 letters in an SHX style cost 30 ms of drawing and now costs 0.5, and a
    /// typed letter lays them out once.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class MTextEditBoxSpeedTests
    {
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the tests with xUnit's output.</summary>
        public MTextEditBoxSpeedTests(ITestOutputHelper output) => _output = output;

        private static void Sta(Action action)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);

            if (failure != null)
            {
                throw new Xunit.Sdk.XunitException(failure.ToString());
            }
        }

        /// <summary>About <paramref name="letters"/> letters of ordinary words, a paragraph break every 400, in an MTEXT 2.5 high and 200 wide.</summary>
        private static string Words(int letters)
        {
            string[] words = { "plate", "beam", "bolt", "weld", "column", "gusset", "anchor", "stiffener" };
            var builder = new StringBuilder();
            int n = 0;

            while (builder.Length < letters)
            {
                builder.Append(words[n % words.Length]);
                builder.Append(n % 70 == 69 ? "\\P" : " ");
                n++;
            }

            return builder.ToString();
        }

        private static CadMTextEditBox Opened(int letters, string style, out MainViewModel model, bool drawn = true)
        {
            var database = new DxfDatabase("AC1027");
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "TT", FileName = "arial.ttf" });
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(100, 50, 0),
                TextStyleName = style,
                TextHeight = 2.5,
                Width = 200.0,
                Contents = Words(letters),
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "notes.dxf");
            model = new MainViewModel();
            model.OpenDocument(document, "notes.dxf");
            Assert.True(model.EditTextAt(mtext.Handle));
            TextEditorViewModel editor = model.TextEditor;
            editor.PropertyChanged += (s, e) =>
            {
                // The ribbon binds IsModified, so every change reads it.
                if (e.PropertyName == nameof(TextEditorViewModel.IsModified))
                {
                    _ = editor.IsModified;
                }
            };
            var box = new CadMTextEditBox
            {
                Document = document,
                Model = model.TextEditor,
                PixelsPerUnit = 2.0,
            };
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

            // With drawn false the words are laid out and measured and no frame has been drawn: the next frame is drawn straight.
            if (drawn)
            {
                Draw(box);
            }

            return box;
        }

        /// <summary>What the window does after a change: measures the frame again if it was invalidated, then arranges it, which draws it.</summary>
        private static void Draw(CadMTextEditBox box)
        {
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            box.Arrange(new Rect(box.DesiredSize));
        }

        private static double Median(List<double> times)
        {
            times.Sort();
            return times[times.Count / 2];
        }

        [Fact]
        public void ArrowKeys_DoNotLayTheWordsOutAgain()
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened(2000, "TT", out MainViewModel model);
                Assert.True(box.HandleKey(Key.End, ModifierKeys.Control));
                Draw(box);
                object parts = box.TextLayout.Parts;
                int caret = model.TextEditor.Editor.Caret;

                Assert.True(box.HandleKey(Key.Left, ModifierKeys.None));
                Draw(box);
                Assert.Equal(caret - 1, model.TextEditor.Editor.Caret);
                Assert.Same(parts, box.TextLayout.Parts);

                // A selection grown with Shift is the caret and the anchor only.
                Assert.True(box.HandleKey(Key.Left, ModifierKeys.Shift));
                Draw(box);
                Assert.Equal(1, model.TextEditor.Editor.SelectionLength);
                Assert.Same(parts, box.TextLayout.Parts);
            });
        }

        private static byte[] Pixels(CadMTextEditBox box)
        {
            Draw(box);
            int width = (int)Math.Ceiling(box.ActualWidth);
            int height = (int)Math.Ceiling(box.ActualHeight);
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(box);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }

        [Theory]
        [InlineData("Standard")]
        [InlineData("TT")]
        public void WordsDrawnFromTheirRecord_AreTheWordsDrawnStraight(string style)
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened(800, style, out MainViewModel model, drawn: false);
                box.HandleKey(Key.End, ModifierKeys.Control);

                // The first frame of a layout is drawn straight, the second records the words, the third draws the record.
                byte[] straight = Pixels(box);
                box.HandleKey(Key.Left, ModifierKeys.None);
                byte[] recorded = Pixels(box);
                box.HandleKey(Key.Left, ModifierKeys.None);
                byte[] fromRecord = Pixels(box);
                Assert.Equal(straight, recorded);
                Assert.Equal(straight, fromRecord);
                Assert.Contains(straight, b => b != 0);

                // A typed letter draws the new words, not the record of the old.
                model.TextEditor.Editor.Type("W");
                Assert.NotEqual(straight, Pixels(box));
            });
        }

        [Theory]
        [InlineData("Standard")]
        [InlineData("TT")]
        public void ASelectionDrawnFromTheRecord_IsTheSelectionDrawnStraightByAFreshFrame(string style)
        {
            Sta(() =>
            {
                CadMTextEditBox recorded = Opened(800, style, out _);
                recorded.HandleKey(Key.End, ModifierKeys.Control);
                Pixels(recorded);

                // Each frame after the first of this layout draws from the record, the selection over it.
                recorded.HandleKey(Key.Left, ModifierKeys.Shift);
                Pixels(recorded);
                recorded.HandleKey(Key.Left, ModifierKeys.Shift);
                recorded.HandleKey(Key.Left, ModifierKeys.Shift);
                byte[] replayed = Pixels(recorded);

                // A box nothing was drawn in yet: the one frame it draws is drawn straight, with the same selection.
                CadMTextEditBox fresh = Opened(800, style, out _, drawn: false);
                fresh.HandleKey(Key.End, ModifierKeys.Control);

                for (int n = 0; n < 3; n++)
                {
                    fresh.HandleKey(Key.Left, ModifierKeys.Shift);
                }

                byte[] straight = Pixels(fresh);
                Assert.Equal(3, recorded.Model.Editor.SelectionLength);
                Assert.Equal(3, fresh.Model.Editor.SelectionLength);
                Assert.Equal(straight, replayed);
            });
        }

        [Fact]
        public void ABackgroundMaskSetInTheEditor_IsShownAtOnce_NotAtTheNextEdit()
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened(300, "TT", out MainViewModel model);
                Assert.DoesNotContain(box.TextLayout.Parts, p => p is DisplayFill2);
                byte[] before = Pixels(box);

                model.ShowBackgroundMask = dialog =>
                {
                    dialog.UseMask = true;
                    dialog.OffsetText = "2";
                    return dialog.Ok();
                };
                Assert.True(model.TextEditor.ShowBackgroundMask());

                // No key was typed, no caret moved: the frame is laid out again for the mask alone.
                Assert.Contains(box.TextLayout.Parts, p => p is DisplayFill2);
                Assert.NotEqual(before, Pixels(box));
            });
        }

        [Fact]
        public void TypedLetter_LaysTheWordsOutOnce_AndDrawingAgainDoesNot()
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened(2000, "TT", out MainViewModel model);
                object before = box.TextLayout.Parts;

                model.TextEditor.Editor.Type("x");
                Draw(box);
                object after = box.TextLayout.Parts;
                Assert.NotSame(before, after);

                Draw(box);
                Draw(box);
                Assert.Same(after, box.TextLayout.Parts);
            });
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void ArrowKey_CostsLessAtTenThousandLetters_TypedLetterOnlyReported()
        {
            Sta(() =>
            {
                double arrow = 0.0;

                // The SHX style of a new drawing draws every letter as strokes; TT is an Arial style.
                foreach (string style in new[] { "Standard", "TT" })
                {
                    foreach (int letters in new[] { 2000, 5000, 10000 })
                    {
                        CadMTextEditBox box = Opened(letters, style, out MainViewModel model);
                        var keys = new List<double>();
                        var moves = new List<double>();
                        box.HandleKey(Key.End, ModifierKeys.Control);
                        Draw(box);

                        for (int n = 0; n < 12; n++)
                        {
                            var watch = Stopwatch.StartNew();
                            box.HandleKey(n % 2 == 0 ? Key.Left : Key.Right, ModifierKeys.None);
                            Draw(box);
                            watch.Stop();
                            moves.Add(watch.Elapsed.TotalMilliseconds);
                        }

                        for (int n = 0; n < 12; n++)
                        {
                            var watch = Stopwatch.StartNew();
                            model.TextEditor.Editor.Type("x");
                            Draw(box);
                            watch.Stop();
                            keys.Add(watch.Elapsed.TotalMilliseconds);
                        }

                        _output.WriteLine(
                            style
                                + ", "
                                + letters.ToString(CultureInfo.InvariantCulture)
                                + " letters: arrow "
                                + Median(moves).ToString("F1", CultureInfo.InvariantCulture)
                                + " ms, typed letter "
                                + Median(keys).ToString("F1", CultureInfo.InvariantCulture)
                                + " ms"
                        );

                        if (style == "Standard" && letters == 10000)
                        {
                            arrow = Median(moves);
                        }
                    }
                }

                // 30 ms an arrow before over the strokes of 10 000 letters; an arrow now draws the record of them. A typed
                // letter still lays out and draws straight (about 30 ms, unchanged), so it is only reported: under load it
                // took 101 ms in a full check, a margin too thin to guard.
                Assert.True(arrow < 12.0, "arrow " + arrow);
            });
        }
    }
}
