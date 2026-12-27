using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// Composing in the MTEXT editor, fed as an input method's messages: Vietnamese Telex, Japanese and Chinese. The letters
    /// stand at the caret, the candidate list is asked below them, Esc drops them, Enter and a click elsewhere keep them.
    /// </summary>
    public class MTextEditBoxImeTests
    {
        private sealed class Ime : ICadImeContext
        {
            public string Composing = string.Empty;
            public string Result = string.Empty;
            public byte[] Marks = Array.Empty<byte>();
            public int At;
            public int Cancelled;
            public readonly List<(Point Below, Rect Line)> Placed = new List<(Point, Rect)>();

            public string Text(int which) => which == CadImeContext.ResultString ? Result : Composing;

            public byte[] Attributes() => Marks;

            public int Caret() => At;

            public void Place(Point below, Rect line) => Placed.Add((below, line));

            public void Cancel() => Cancelled++;

            public void Show(CadMTextEditBox box, string text, byte mark = 0)
            {
                Composing = text;
                At = text.Length;
                Marks = new byte[text.Length];

                for (int i = 0; i < Marks.Length; i++)
                {
                    Marks[i] = mark;
                }

                Assert.True(box.HandleImeMessage(CadImeContext.Composition, CadImeContext.CompositionString, this));
            }

            public void Finish(CadMTextEditBox box, string text)
            {
                Result = text;
                Assert.True(box.HandleImeMessage(CadImeContext.Composition, CadImeContext.ResultString, this));
                Assert.True(box.HandleImeMessage(CadImeContext.EndComposition, 0, this));
            }
        }

        [Theory]
        [InlineData("việt", "v,vi,vie,viê,việ,việt")]
        [InlineData("面取り", "m,め,めn,めん,めんt,めんと,めんとり,面取り")]
        [InlineData("尺寸", "c,ch,chi,chic,chi c,chi cu,chi cun,尺寸")]
        public void ASequence_StandsAtTheCaret_AndOnlyTheResultIsKept(string result, string shown)
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("2.", out MainViewModel model);
                CadMTextEditor editor = model.TextEditor.Editor;
                box.HandleKey(Key.End, ModifierKeys.Control);
                var ime = new Ime();
                Assert.True(box.HandleImeMessage(CadImeContext.StartComposition, 0, ime));
                double before = box.TextLayout.XOf(editor.Caret);

                foreach (string step in shown.Split(','))
                {
                    ime.Show(box, step);
                    Assert.Equal(step, editor.Composing);
                    Assert.Equal("2.", editor.Contents);
                    Assert.Equal(box.TextLayout.XOf(editor.Caret), before, 9);
                }

                // The list is asked below the line, its left on the first letter composed.
                (Point below, Rect line) = ime.Placed[ime.Placed.Count - 1];
                Assert.Equal(line.Left, below.X, 3);
                Assert.Equal(line.Bottom + 4.0, below.Y, 3);
                Assert.Equal(box.CompositionLine(), line);

                ime.Finish(box, result);
                Assert.Equal("2." + result, editor.Contents);
                Assert.Equal(string.Empty, editor.Composing);
            });
        }

        [Fact]
        public void Esc_DropsTheLetters_AndLeavesTheEditorOpen()
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("AB", out MainViewModel model);
                bool escaped = false;
                box.EscapePressed += (s, e) => escaped = true;
                var ime = new Ime();
                ime.Show(box, "にほん");

                Assert.True(box.HandleKey(Key.Escape, ModifierKeys.None));

                Assert.False(escaped);
                Assert.NotNull(model.TextEditor);
                Assert.Equal(string.Empty, model.TextEditor.Editor.Composing);
                Assert.Equal("AB", model.TextEditor.Editor.Contents);
            });
        }

        [Theory]
        [InlineData(Key.Enter)]
        [InlineData(Key.Tab)]
        public void EnterAndTab_FinishTheLetters_AndDoNotGoToTheNextCell(Key key)
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("AB", out MainViewModel model);
                model.TextEditor.Edit.TableRow = 0;
                model.TextEditor.Edit.TableColumn = 0;
                bool closed = false;
                box.CloseRequested += (s, e) => closed = true;
                box.HandleKey(Key.End, ModifierKeys.Control);
                new Ime().Show(box, "すんぽう");

                Assert.True(box.HandleKey(key, ModifierKeys.None));

                Assert.False(closed);
                Assert.Equal("ABすんぽう", model.TextEditor.Editor.Contents);
            });
        }

        [Fact]
        public void ClosingTheEditor_KeepsTheLettersStillComposed()
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("AB", out MainViewModel model);
                box.HandleKey(Key.End, ModifierKeys.Control);
                new Ime().Show(box, "chữ");

                model.CloseTextEditor(true);

                var mtext = Assert.IsType<DxfMText>(Assert.Single(model.Session.Document.ModelSpace.Block));
                Assert.Equal("ABchữ", mtext.Contents);
            });
        }

        [Fact]
        public void TheClauseBeingConverted_AndTheLettersNotYetConverted_AreShown()
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("{\\fMS Gothic|b0|i0|c128|p49;1. Steel\\P2. }", out _);
                box.HandleKey(Key.End, ModifierKeys.Control);
                var ime = new Ime();
                ime.Show(box, "めんとり", 1);
                Assert.Equal("めんとり", box.Model.Editor.Composing);
                ime.Show(box, "すんぽう");
            });
        }

        // What WPF raises for an input method of the Text Services Framework (the Japanese, Chinese and Telex keyboards of
        // Windows): no WM_IME message reaches the window, the letters composed come as text composition events.
        private sealed class Framework : TextComposition
        {
            private readonly CadMTextEditBox _box;

            public Framework(CadMTextEditBox box)
                : base(InputManager.Current, box, string.Empty, TextCompositionAutoComplete.Off) => _box = box;

            public int Completed;

            public void Start(string composing) =>
                Raise(TextCompositionManager.TextInputStartEvent, composing, string.Empty);

            public void Update(string composing) =>
                Raise(TextCompositionManager.TextInputUpdateEvent, composing, string.Empty);

            public void Finish(string result) => Raise(TextCompositionManager.TextInputEvent, string.Empty, result);

            // As the framework's own composition does when told to finish: the result is typed, at once or later.
            public override void Complete() => Completed++;

            private void Raise(RoutedEvent routed, string composing, string result)
            {
                CompositionText = composing;
                Text = result;
                _box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, this) { RoutedEvent = routed });
            }
        }

        [Theory]
        [InlineData("việt", "v,vi,vie,viê,việ,việt")]
        [InlineData("面取り", "め,めん,めんと,めんとり,面取り")]
        public void TextCompositionEvents_ShowTheLettersAtTheCaret_AndOnlyTheResultIsKept(string result, string shown)
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("2.", out MainViewModel model);
                CadMTextEditor editor = model.TextEditor.Editor;
                box.HandleKey(Key.End, ModifierKeys.Control);
                var composition = new Framework(box);
                string[] steps = shown.Split(',');
                composition.Start(steps[0]);

                foreach (string step in steps)
                {
                    composition.Update(step);
                    Assert.Equal(step, editor.Composing);
                    Assert.Equal("2.", editor.Contents);
                }

                composition.Finish(result);
                Assert.Equal("2." + result, editor.Contents);
                Assert.Equal(string.Empty, editor.Composing);
            });
        }

        [Fact]
        public void TextCompositionEvents_EmptiedByTheInputMethod_DropTheLetters()
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("AB", out MainViewModel model);
                var composition = new Framework(box);
                composition.Start("に");
                composition.Finish(string.Empty);

                Assert.Equal(string.Empty, model.TextEditor.Editor.Composing);
                Assert.Equal("AB", model.TextEditor.Editor.Contents);
            });
        }

        [Theory]
        [InlineData(Key.Enter, "ABにほん")]
        [InlineData(Key.Escape, "AB")]
        public void ACompositionTheEditorEnds_IsNotTypedAgainWhenTheInputMethodEndsIt(Key key, string kept)
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("AB", out MainViewModel model);
                box.HandleKey(Key.End, ModifierKeys.Control);
                var composition = new Framework(box);
                composition.Start("にほん");

                Assert.True(box.HandleKey(key, ModifierKeys.None));
                Assert.Equal(1, composition.Completed);
                composition.Finish("にほん");

                Assert.Equal(kept, model.TextEditor.Editor.Contents);
                Assert.Equal(string.Empty, model.TextEditor.Editor.Composing);

                // The next composition is typed as ever.
                var next = new Framework(box);
                next.Start("ご");
                next.Finish("語");
                Assert.Equal(kept + "語", model.TextEditor.Editor.Contents);
            });
        }

        [Fact]
        public void AKeyboardThatSendsBackspacesAndLetters_TypesAsBefore()
        {
            Sta(() =>
            {
                CadMTextEditBox box = Opened("2.", out MainViewModel model);
                box.HandleKey(Key.End, ModifierKeys.Control);

                // Unikey in its usual mode types "tiết": each letter it changes is taken back and typed again.
                foreach (string step in "t,i,e,\b,ê,t,\b,\b,ế,t".Split(','))
                {
                    if (step == "\b")
                    {
                        box.HandleKey(Key.Back, ModifierKeys.None);
                    }
                    else
                    {
                        var typed = new TextComposition(InputManager.Current, box, step);
                        box.RaiseEvent(
                            new TextCompositionEventArgs(Keyboard.PrimaryDevice, typed)
                            {
                                RoutedEvent = TextCompositionManager.TextInputEvent,
                            }
                        );
                    }

                    Assert.Equal(string.Empty, model.TextEditor.Editor.Composing);
                }

                Assert.Equal("2.tiết", model.TextEditor.Editor.Contents);
            });
        }

        private static CadMTextEditBox Opened(string contents, out MainViewModel model)
        {
            var database = new DxfDatabase("AC1027");
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 2.5,
                Width = 60.0,
                Contents = contents,
            };
            database.ModelSpace.AppendEntity(mtext);
            CadDocument document = CadDocument.From(database, "ime.dxf");
            model = new MainViewModel();
            model.OpenDocument(document, "ime.dxf");
            Assert.True(model.EditTextAt(mtext.Handle));
            var box = new CadMTextEditBox
            {
                Document = document,
                Model = model.TextEditor,
                PixelsPerUnit = 6.0,
            };
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return box;
        }

        private static void Sta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            WpfTestSync.JoinOrFail(thread);
            Assert.True(failure == null, failure?.ToString());
        }
    }
}
