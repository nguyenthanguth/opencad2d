using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>PDFIMPORT's dialogs Import PDF and PDF Import Settings, and what the window does with their answers.</summary>
    public sealed class PdfImportWindowTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "oc2d-piw-" + Guid.NewGuid().ToString("N"));

        public PdfImportWindowTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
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
                catch (Exception e)
                {
                    failure = e;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            if (failure != null)
            {
                throw new InvalidOperationException(failure.ToString(), failure);
            }
        }

        // A floor of a house: walls, a door's swing, a dimension, a fill, a dashed axis and the title in Arial.
        private static string Plan()
        {
            var s = new StringBuilder(
                "2 w 60 60 520 320 re S 1 w 70 70 500 300 re S 250 370 m 250 240 l S 250 200 m 250 70 l S "
            );
            s.Append("250 240 m 272 240 290 222 290 200 c S 250 200 m 290 200 l S ");
            s.Append("0.8 g 400 120 80 50 re f 0 g 0.5 w 70 40 m 570 40 l S 70 32 m 70 48 l S 570 32 m 570 48 l S ");

            for (int x = 40; x < 600; x += 18)
            {
                s.Append(x).Append(" 220 m ").Append(x + 10).Append(" 220 l S ");
            }

            s.Append("1 0 0 RG 130 130 30 30 re S 0 G BT /F1 20 Tf 100 330 Td (Living room) Tj ET ");
            s.Append("BT /F1 14 Tf 300 330 Td (Kitchen 12.5 m2) Tj ET BT /F1 12 Tf 290 48 Td (5 000) Tj ET ");
            return s.ToString();
        }

        private string Pdf(string name, int pages)
        {
            var objects = new List<string> { "<< /Type /Catalog /Pages 2 0 R >>", null };
            string content = Plan();
            var kids = new StringBuilder();

            for (int i = 0; i < pages; i++)
            {
                int page = objects.Count + 1;
                objects.Add(
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 640 420] /Resources << /Font << /F1 << /Type /Font "
                        + "/Subtype /TrueType /BaseFont /ArialMT >> >> >> /Contents "
                        + (page + 1)
                        + " 0 R >>"
                );
                objects.Add("<< /Length " + content.Length + " >>\nstream\n" + content + "\nendstream");
                kids.Append(page).Append(" 0 R ");
            }

            objects[1] = "<< /Type /Pages /Kids [" + kids + "] /Count " + pages + " >>";
            var file = new StringBuilder("%PDF-1.7\n");
            var offsets = new List<int>();

            for (int i = 0; i < objects.Count; i++)
            {
                offsets.Add(file.Length);
                file.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
            }

            int table = file.Length;
            file.Append("xref\n0 ").Append(objects.Count + 1).Append("\n0000000000 65535 f \n");

            foreach (int offset in offsets)
            {
                file.Append(offset.ToString("D10")).Append(" 00000 n \n");
            }

            file.Append("trailer\n<< /Size ").Append(objects.Count + 1).Append(" /Root 1 0 R >>\nstartxref\n");
            file.Append(table).Append("\n%%EOF");
            string path = Path.Combine(_folder, name);
            File.WriteAllBytes(path, Encoding.ASCII.GetBytes(file.ToString()));
            return path;
        }

        private MainViewModel Model()
        {
            var model = new MainViewModel();
            string path = Path.Combine(_folder, "host.dxf");
            CadTemplate.CreateMetric().Save(path);
            Assert.True(model.Open(path));
            return model;
        }

        private static void Pump(Func<bool> done)
        {
            var clock = Stopwatch.StartNew();

            while (!done() && clock.Elapsed.TotalSeconds < 30)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new Action(() => frame.Continue = false)
                );
                Dispatcher.PushFrame(frame);
                Thread.Sleep(5);
            }

            Assert.True(done(), "The dialog's pictures did not come.");
        }

        // Lays a dialog out with no window shown and, where PI1_SHOTS names a folder, writes its picture there.
        private static void LayOut(Window window, FrameworkElement body, string name)
        {
            var size = new Size(window.Width, window.Height);
            body.Measure(size);
            body.Arrange(new Rect(size));
            body.UpdateLayout();
            Save(body, (int)size.Width, (int)size.Height, name);
        }

        private static void Save(Visual visual, int width, int height, string name)
        {
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            Save(bitmap, name);
        }

        private static void Save(BitmapSource bitmap, string name)
        {
            string shots = Environment.GetEnvironmentVariable("PI1_SHOTS");

            if (string.IsNullOrEmpty(shots))
            {
                return;
            }

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));

            using (FileStream stream = File.Create(Path.Combine(shots, name + ".png")))
            {
                encoder.Save(stream);
            }
        }

        [Fact]
        public void PdfImport_WithItsDialog_ImportsWhatItsOkAsks_AndKeepsTheChoices()
        {
            string pdf = Pdf("Ground floor.pdf", 3);
            OnSta(() =>
            {
                MainViewModel model = Model();
                model.ShowImportPdf = dialog =>
                {
                    var window = new ImportPdfWindow(dialog);
                    dialog.Open(pdf);
                    Pump(() => dialog.Picture != null && dialog.Pages.All(p => p.Thumbnail != null));
                    Assert.Equal("of 3", dialog.OfPages);
                    Assert.StartsWith("226 x 148 mm. ", dialog.Summary);
                    Assert.EndsWith("3 texts, 0 images", dialog.Summary);
                    Assert.Equal("1 mm of paper = 0.0394", dialog.ScaleNote);
                    LayOut(window, window.Body, "import-pdf");
                    dialog.ScaleText = "0";
                    Assert.False(dialog.Accept());
                    Assert.Equal("Value must be positive and nonzero.", dialog.Error);
                    dialog.ScaleText = "2";
                    dialog.PageText = "2";
                    dialog.SpecifyPointOnScreen = false;
                    dialog.Choices.Hatches = true;
                    Assert.True(dialog.Accept());
                    window.Close();
                    return true;
                };
                model.Execute("PDFIMPORT");
                model.Execute(string.Empty);
                CadDocument document = model.Document;
                Assert.NotEmpty(document.ModelSpace.Block.OfType<DxfMText>());
                Assert.NotEmpty(document.ModelSpace.Block.OfType<DxfHatch>());
                Assert.Equal(14, model.Session.Editor.GetVariable("PDFIMPORTMODE"));
            });
        }

        [Fact]
        public void APreviewThatFails_SaysSoInTheDialog()
        {
            string pdf = Pdf("one.pdf", 1);
            OnSta(() =>
            {
                MainViewModel model = Model();
                model.ShowImportPdf = dialog =>
                {
                    dialog.Previewer = (document, file, number, stop) =>
                        throw new InvalidOperationException("a page no preview can be made of");
                    dialog.Open(pdf);
                    Pump(() => dialog.Summary != "Reading the page...");
                    Assert.Equal("The page could not be read.", dialog.Summary);
                    return false;
                };
                model.Execute("PDFIMPORT");
                model.Execute(string.Empty);
            });
        }

        [Fact]
        public void PdfImportSettings_ShowsTheChoices_AndSetsThem()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                model.ShowPdfImportSettings = chosen =>
                {
                    var window = new PdfImportSettingsWindow(chosen);
                    LayOut(window, window.Body, "pdf-import-settings");
                    var choices = new PdfImportChoices(chosen);
                    Assert.True(choices.Vector && choices.Fills && choices.Text && choices.Join && choices.Lineweights);
                    Assert.False(choices.Images || choices.AsBlock || choices.Hatches || choices.Linetypes);
                    choices.IsCurrentLayer = true;
                    choices.Images = true;
                    window.Close();
                    return true;
                };
                string pdf = Pdf("one.pdf", 1);
                model.Execute("-PDFATTACH");
                model.Execute(pdf);
                model.Execute("1");
                model.Execute("0,0");
                model.Execute("1");
                model.Execute("0");
                DxfPdfUnderlay underlay = model.Document.ModelSpace.Block.OfType<DxfPdfUnderlay>().Single();
                model.Execute("PDFIMPORT");
                model.Session.FeedSelection(new[] { underlay.Handle });
                model.Execute("S");
                Assert.Equal(2, model.Session.Editor.GetVariable("PDFIMPORTLAYERS"));
                Assert.Equal(0, model.Session.Editor.GetVariable("PDFIMPORTFILTER"));
                model.Session.Escape();
            });
        }

        [Fact]
        public void TheImportedPage_LiesAsTheUnderlayShowsIt()
        {
            OnSta(() =>
            {
                MainViewModel model = Model();
                string pdf = Pdf("plan.pdf", 1);

                foreach (string answer in new[] { "-PDFATTACH", pdf, "1", "0,0", "1", "0" })
                {
                    model.Execute(answer);
                }

                // Beside the underlay: at scale 1 each takes an inch of the page for a unit.
                foreach (string answer in new[] { "-PDFIMPORT", string.Empty, pdf, "1", "10,0", "1", "0" })
                {
                    model.Execute(answer);
                }

                CadDocument document = model.Document;
                Assert.NotEmpty(document.ModelSpace.Block.OfType<DxfPolyline>());
                Assert.NotEmpty(document.ModelSpace.Block.OfType<DxfArc>());

                var view = new CadView(1400, 500);
                view.ZoomTo(document.GetDisplay(document.ModelSpace).Bounds, 0.04);
                var bitmap = new WriteableBitmap(1400, 500, 96, 96, PixelFormats.Pbgra32, null);
                bitmap.Lock();

                try
                {
                    var info = new SkiaSharp.SKImageInfo(
                        1400,
                        500,
                        SkiaSharp.SKColorType.Bgra8888,
                        SkiaSharp.SKAlphaType.Premul
                    );

                    using (var surface = SkiaSharp.SKSurface.Create(info, bitmap.BackBuffer, bitmap.BackBufferStride))
                    using (var renderer = new SkiaCanvasRenderer())
                    {
                        renderer.Render(surface.Canvas, document, document.ModelSpace, view, new CanvasOptions());
                        surface.Canvas.Flush();
                    }

                    bitmap.AddDirtyRect(new Int32Rect(0, 0, 1400, 500));
                }
                finally
                {
                    bitmap.Unlock();
                }

                Save(bitmap, "imported-beside-underlay");
            });
        }
    }
}
