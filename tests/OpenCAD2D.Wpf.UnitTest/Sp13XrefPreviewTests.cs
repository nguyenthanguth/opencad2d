using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The preview of the External References palette: a drawing referenced was read from disk and drawn again each time its row
    /// was selected, on the thread of the window. A file that was read and has not been written since now gives the picture it gave
    /// (the very picture, kept), a file written since is read again, and where the palette is in a window the file is read and
    /// drawn on another thread and the palette is told when the picture is made. In every case the picture is the one
    /// <see cref="ExternalReferencesViewModel.PreviewOf"/> gives.
    /// </summary>
    public sealed class Sp13XrefPreviewTests
    {
        internal static void OnSta(Action action)
        {
            Exception failure = null;
            var thread = WpfTestSync.NewThread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    failure = exception;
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

        internal static byte[] Pixels(ImageSource picture)
        {
            var source = (BitmapSource)picture;
            var bytes = new byte[source.PixelHeight * source.PixelWidth * 4];
            new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0).CopyPixels(bytes, source.PixelWidth * 4, 0);
            return bytes;
        }

        /// <summary>A drawing of <paramref name="lines"/> lines, a diagonal row of them, and a circle of the radius given, saved as xref\<paramref name="name"/> (big.dxf unless another name is given).</summary>
        internal static string Big(TestFolder folder, int lines, double radius, string name = "big.dxf")
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int i = 0; i < lines; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3((i % 500) * 10.0, (i / 500) * 10.0, 0),
                        new GeoPoint3((i % 500) * 10.0 + 8.0, (i / 500) * 10.0 + 3.0, 0)
                    )
                );
            }

            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), radius));
            Directory.CreateDirectory(Path.Combine(folder.FullPath, "xref"));
            return folder.Write(Path.Combine("xref", name), database);
        }

        /// <summary>The palette over a drawing with the file <paramref name="path"/> attached and, after it, the drawing's own row and a second file attached.</summary>
        internal static ExternalReferencesViewModel PaletteOver(TestFolder folder, string path)
        {
            string other = folder.Write("small.dxf", CadTemplate.CreateMetric());
            var model = new MainViewModel();
            Assert.True(model.Open(folder.Write("plan.dxf", CadTemplate.CreateMetric())));

            foreach (string file in new[] { path, other })
            {
                model.Execute("-XREF");
                model.Execute("A");
                model.Execute(file);
                model.Execute("0,0");
                model.Execute(string.Empty);
                model.Execute(string.Empty);
                model.Execute(string.Empty);
            }

            ExternalReferencesViewModel palette = null;
            model.ShowExternalReferences = shown => palette = shown;
            model.Execute("ER");
            Assert.NotNull(palette);
            palette.IsPreview = true;
            return palette;
        }

        private static ReferenceRowViewModel Row(ExternalReferencesViewModel palette, string name) =>
            palette.Rows.Single(r => r.Name == name);

        [Fact]
        public void AFileReadBeforeAndNotWrittenSince_GivesTheSamePicture_AndItIsThePictureOfTheFile()
        {
            using (var folder = new TestFolder())
            {
                string path = Big(folder, 50, 30.0);
                ExternalReferencesViewModel palette = PaletteOver(folder, path);

                palette.Selected = Row(palette, "big");
                ImageSource first = palette.Preview;
                Assert.NotNull(first);
                palette.Selected = Row(palette, "small");
                Assert.NotNull(palette.Preview);
                palette.Selected = Row(palette, "big");

                Assert.Same(first, palette.Preview);
                Assert.Equal(
                    Pixels(ExternalReferencesViewModel.PreviewOf(path, false, palette.Document.Fonts, 420, 240)),
                    Pixels(first)
                );
            }
        }

        [Fact]
        public void AFileWrittenSinceItWasRead_IsReadAgain()
        {
            using (var folder = new TestFolder())
            {
                string path = Big(folder, 50, 30.0);
                ExternalReferencesViewModel palette = PaletteOver(folder, path);
                palette.Selected = Row(palette, "big");
                ImageSource first = palette.Preview;
                palette.Selected = Row(palette, "small");
                Assert.NotNull(palette.Preview);

                Big(folder, 50, 400.0);
                File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(5));
                palette.Selected = Row(palette, "big");
                ImageSource second = palette.Preview;

                Assert.NotSame(first, second);
                Assert.NotEqual(Pixels(first), Pixels(second));
                Assert.Equal(
                    Pixels(ExternalReferencesViewModel.PreviewOf(path, false, palette.Document.Fonts, 420, 240)),
                    Pixels(second)
                );
            }
        }

        [Fact]
        public void InAWindow_TheDrawingIsReadOffTheThreadOfTheWindow_AndThePaletteIsToldWhenThePictureIsMade()
        {
            OnSta(() =>
            {
                _ = PackUriHelper.UriSchemePack;

                using (var folder = new TestFolder())
                {
                    string path = Big(folder, 50, 30.0);
                    ExternalReferencesViewModel palette = PaletteOver(folder, path);
                    palette.PreviewDispatcher = Dispatcher.CurrentDispatcher;
                    bool told = false;
                    var frame = new DispatcherFrame();
                    palette.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(ExternalReferencesViewModel.Preview) && palette.Preview != null)
                        {
                            told = true;
                            frame.Continue = false;
                        }
                    };

                    palette.Selected = Row(palette, "big");
                    Assert.Null(palette.Preview);
                    var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
                    timeout.Tick += (_, __) => frame.Continue = false;
                    timeout.Start();
                    Dispatcher.PushFrame(frame);
                    timeout.Stop();

                    Assert.True(told, "the palette was not told that the picture was made");
                    ImageSource made = palette.Preview;
                    Assert.NotNull(made);
                    Assert.Equal(
                        Pixels(ExternalReferencesViewModel.PreviewOf(path, false, palette.Document.Fonts, 420, 240)),
                        Pixels(made)
                    );

                    // Another row and back: the picture is kept, so that no thread is needed.
                    palette.Selected = Row(palette, "small");
                    palette.Selected = Row(palette, "big");
                    Assert.Same(made, palette.Preview);
                }
            });
        }

        [Fact]
        public void ThePictureKept_DoesNotHoldTheFontsOfADrawingThatIsClosed()
        {
            OnSta(() =>
            {
                using (var folder = new TestFolder())
                {
                    string path = folder.WriteText("a.dxf", "0\nEOF\n");
                    WeakReference fonts = Kept(path);
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();

                    Assert.False(fonts.IsAlive);
                    object other = new object();
                    Assert.Null(XrefPreviewCache.Find(XrefPreviewCache.KeyOf(path, 0, other, 420, 240)));
                }
            });
        }

        /// <summary>Keeps a picture under the fonts of a drawing, which no one holds when this returns.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static WeakReference Kept(string path)
        {
            var fonts = new object();
            var picture = new WriteableBitmap(1, 1, 96, 96, PixelFormats.Pbgra32, null);
            picture.Freeze();
            XrefPreviewCache.Key key = XrefPreviewCache.KeyOf(path, 0, fonts, 420, 240);
            XrefPreviewCache.Add(key, picture);
            Assert.Same(picture, XrefPreviewCache.Find(XrefPreviewCache.KeyOf(path, 0, fonts, 420, 240)));
            return new WeakReference(fonts);
        }
    }
}
