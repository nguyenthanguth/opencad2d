using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The two text editors in place under a TCVN font, .VnTimeH: the font has no U+00B7, the code B7 is its ã and it keeps
    /// the glyph at U+2219, and WPF draws an empty box for a letter a symbol font lacks. The workspace is hosted in a window
    /// of messages that is never shown.
    /// </summary>
    public sealed class TcvnFontEditorTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        [InstalledFontFact(".VnTimeH")]
        public void TheBoxOfATextShowsTheBulletOperator_AndKeepsTheMiddleDotInTheText()
        {
            OnSta(() =>
            {
                var text = new DxfDBText
                {
                    TextString = "M\u00B7",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 10.0,
                    TextStyleName = "VN",
                };
                MainViewModel model = Model(text);
                var workspace = new CadWorkspace { DataContext = model };
                model.StubDialogs();

                using (HwndSource source = Host(workspace))
                {
                    Settle(workspace);
                    Assert.True(model.EditTextAt(text.Handle));
                    Settle(workspace);

                    var box = (TextBox)workspace.FindName("InPlaceTextBox");
                    Assert.Equal("M\u2219", box.Text);

                    // Typed as Unikey gives ã for a TCVN font: U+00B7, over the words selected.
                    box.SelectAll();
                    Type(box, "\u00B7");
                    Assert.Equal("\u2219", box.Text);
                    Assert.Equal(1, box.CaretIndex);
                    Assert.Equal(0, box.SelectionLength);

                    // Then in the middle: the caret is right after it, and one Undo takes that letter alone away.
                    Type(box, "n");
                    box.CaretIndex = 1;
                    Type(box, "\u00B7");
                    Assert.Equal("\u2219\u2219n", box.Text);
                    Assert.Equal(2, box.CaretIndex);
                    Assert.True(box.Undo());
                    Assert.Equal("\u2219n", box.Text);

                    // Pasted the same: what goes into the box holds the bullet operator.
                    var pasted = new DataObject(DataFormats.UnicodeText, "a\u00B7");
                    var paste = new DataObjectPastingEventArgs(pasted, false, DataFormats.UnicodeText);
                    box.RaiseEvent(paste);
                    Assert.Equal("a\u2219", paste.DataObject.GetData(DataFormats.UnicodeText));

                    // What leaves the box, by Copy, Cut or a drag, is the text's own code. The copy is cancelled: the clipboard
                    // is never written.
                    var copied = new DataObject(DataFormats.UnicodeText, "\u2219n");
                    var copy = new DataObjectCopyingEventArgs(copied, false);
                    box.RaiseEvent(copy);
                    copy.CancelCommand();
                    Assert.Equal("\u00B7n", copied.GetData(DataFormats.UnicodeText));
                    Assert.Equal("\u00B7n", copied.GetData(DataFormats.Text));

                    // With Insert on, the letter typed takes the place of the one after the caret.
                    box.RaiseEvent(
                        new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Insert)
                        {
                            RoutedEvent = Keyboard.PreviewKeyDownEvent,
                        }
                    );
                    box.CaretIndex = 1;
                    Type(box, "\u00B7");
                    Assert.Equal("\u2219\u2219", box.Text);
                    Assert.Equal(2, box.CaretIndex);
                    Assert.True(box.Undo());
                    Assert.Equal("\u2219n", box.Text);

                    Enter(box, source);
                    Settle(workspace);

                    Assert.Equal("\u00B7n", text.TextString);
                }
            });
        }

        [InstalledFontFact(".VnTimeH")]
        public void TheFrameOfAnMTextDrawsTheMiddleDotAsTheBulletOperator()
        {
            OnSta(() => Assert.Equal(Frame("M\u2219"), Frame("M\u00B7")));
        }

        private byte[] Frame(string words)
        {
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 0, 0),
                TextHeight = 10.0,
                Width = 100.0,
                Contents = words,
                TextStyleName = "VN",
            };
            MainViewModel model = Model(mtext);
            Assert.True(model.EditTextAt(mtext.Handle));
            var box = new CadMTextEditBox
            {
                Document = model.Document,
                Model = model.TextEditor,
                PixelsPerUnit = 4.0,
            };
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            box.Arrange(new Rect(box.DesiredSize));
            box.UpdateLayout();
            var picture = new RenderTargetBitmap(
                (int)box.DesiredSize.Width,
                (int)box.DesiredSize.Height,
                96,
                96,
                PixelFormats.Pbgra32
            );
            picture.Render(box);
            var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
            picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
            return pixels;
        }

        private MainViewModel Model(DxfEntity entity)
        {
            var database = new DxfDatabase("AC1027");
            var style = new DxfTextStyleTableRecord { Name = "VN", FileName = "VHTIME.TTF" };
            style.Font = new DxfFontDescriptor(".VnTimeH", false, false, 0, 34);
            database.TextStyleTable.Add(style);
            database.ModelSpace.AppendEntity(entity);
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            model.OpenDocument(CadDocument.From(database, "words.dxf"), "words.dxf");
            return model;
        }

        // What the keyboard sends for some letters: the preview, and the input itself where nothing took it.
        private static void Type(TextBox box, string text)
        {
            var typed = new TextCompositionEventArgs(
                Keyboard.PrimaryDevice,
                new TextComposition(InputManager.Current, box, text)
            )
            {
                RoutedEvent = UIElement.PreviewTextInputEvent,
            };
            box.RaiseEvent(typed);

            if (!typed.Handled)
            {
                typed.RoutedEvent = UIElement.TextInputEvent;
                box.RaiseEvent(typed);
            }
        }

        private static void Enter(TextBox box, PresentationSource source) =>
            box.RaiseEvent(
                new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter)
                {
                    RoutedEvent = Keyboard.PreviewKeyDownEvent,
                }
            );

        private static void Settle(CadWorkspace workspace)
        {
            workspace.UpdateLayout();
            workspace.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            workspace.UpdateLayout();
        }

        private static HwndSource Host(CadWorkspace workspace)
        {
            var source = new HwndSource(
                new HwndSourceParameters("TcvnFontEditorTests")
                {
                    ParentWindow = new IntPtr(-3),
                    WindowStyle = 0,
                    Width = 1600,
                    Height = 960,
                }
            )
            {
                RootVisual = workspace,
            };
            workspace.Measure(new Size(1600, 960));
            workspace.Arrange(new Rect(0, 0, 1600, 960));
            workspace.UpdateLayout();
            return source;
        }

        private static void OnSta(Action test)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    _ = PackUriHelper.UriSchemePack;
                    test();
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "The test did not finish in 120 s.");
            Assert.Null(failure);
        }
    }
}
