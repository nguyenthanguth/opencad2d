using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using GeometryHelper;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Writes the image of PNGOUT, JPGOUT and BMPOUT (<see cref="CadImageJob"/>): the view drawn by
    /// <see cref="SkiaCanvasRenderer"/> at the view's size in pixels, on the canvas's background, with no cursor, grips or
    /// highlight, then a PNG of 8-bit red, green and blue, a JPEG at a quality of 90, or a bitmap of 24 bits a pixel. The same
    /// view gives the same bytes each time. The canvas writes what it shows, its grid included; this writes a view with no
    /// canvas, as a test or a host with no window does. A view of 1 920 by 1 080 pixels of a drawing of 100 000 entities is
    /// a PNG of 1.2 MB, written in 0.25 s.
    /// </summary>
    public static class CadRasterWriter
    {
        /// <summary>The quality JPGOUT writes at, out of 100.</summary>
        internal const int JpegQuality = 90;

        /// <summary>Draws the job's view of its space and writes it to its file, the objects selected alone where it has some.</summary>
        /// <param name="document">The document.</param>
        /// <param name="job">The image: its view, its file and the objects selected.</param>
        /// <param name="options">The colours and font it is drawn with, the canvas's; those of a new <see cref="CanvasOptions"/> where null.</param>
        /// <exception cref="ArgumentNullException">Thrown when the document or the job is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the job names no file.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
        public static void Write(CadDocument document, CadImageJob job, CanvasOptions options = null)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            document.ThrowIfDryRun();

            if (job == null)
            {
                throw new ArgumentNullException(nameof(job));
            }

            if (string.IsNullOrEmpty(job.FileName))
            {
                throw new ArgumentException("The image names no file.", nameof(job));
            }

            CadProgressMeter stop = CadProgressMeter.Current;

            using (SKBitmap picture = Draw(document, job.Space, job.View, options, job.Handles, stop))
            {
                byte[] encoded = Encode(picture, job.Format);
                stop?.ThrowIfCancelled();
                CadSettingsFile.ReplacingBytes(CadRender.LongPath(job.FileName), encoded);
            }
        }

        /// <summary>
        /// Writes a plot of a space to an image, as PLOT and -PLOT do with OpenCAD2D PNG or JPG: the image as large as
        /// the settings' size in pixels, on white, the plot laid on it as on a sheet whose units are pixels, colours through
        /// the plot style table (colour 7 black), each line at its lineweight as at 96 dots an inch. A PNG is lossless, a JPEG
        /// of quality 90. Model space fitted to 1920 by 1080 pixels is a PNG of exactly that size. A plot stamp the settings
        /// carry is drawn in its corner as on a PDF, 0.2 inch letters 19.2 pixels high, turned with a plot upside down, and its
        /// line added to the stamp's log file.
        /// </summary>
        /// <param name="path">The file, replaced where there is one.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space plotted.</param>
        /// <param name="settings">How it is plotted: a raster device and a size in pixels.</param>
        /// <param name="display">What the view shows, in drawing units, for a plot of the display; empty for the extents.</param>
        /// <returns>The plot as it was laid on the image.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the settings are not of a raster device in pixels.</exception>
        /// <exception cref="InvalidOperationException">Thrown when there is nothing to plot.</exception>
        /// <exception cref="IOException">Thrown when the file cannot be written.</exception>
        public static CadPlotPage WritePlot(
            string path,
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            document?.ThrowIfDryRun();

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (!settings.IsRaster || !settings.Paper.IsPixels)
            {
                throw new ArgumentException(
                    "An image is plotted by "
                        + CadPlotSettings.PngDevice
                        + " or "
                        + CadPlotSettings.JpgDevice
                        + " on a size in pixels.",
                    nameof(settings)
                );
            }

            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (space == null)
            {
                throw new ArgumentNullException(nameof(space));
            }

            // A viewport VPMAX has maximized is plotted as the layout was before it: the maximizing is a view.
            using CadPlotListening.Told told = CadPlotListening.File(
                new[] { document },
                new[] { new CadPlotJob(space, settings, display, path) },
                path
            );
            told?.Page(0);

            using (document.MinimizedForOutput())
            {
                CadPlotPage page = WritePlotHeld(path, document, space, settings, display);

                if (told != null)
                {
                    told.Written = true;
                }

                return page;
            }
        }

        private static CadPlotPage WritePlotHeld(
            string path,
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display
        )
        {
            CadPlotPage page = CadPlotPage.Compute(document, space, settings, display);

            if (page.IsEmpty)
            {
                throw new InvalidOperationException(
                    CadTexts.Format("cmd.raster-writer.nothing-to-plot-the-plot-area", space.Name)
                );
            }

            ValidateSize(page.SheetWidth, page.SheetHeight, out int width, out int height);
            IReadOnlyList<string> stamped = Array.Empty<string>();
            bool jpeg = string.Equals(
                settings.DeviceName,
                CadPlotSettings.JpgDevice,
                StringComparison.OrdinalIgnoreCase
            );

            using (var picture = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul)))
            {
                using (SKSurface surface = SKSurface.Create(picture.Info, picture.GetPixels(), picture.RowBytes))
                using (var renderer = new SkiaCanvasRenderer { Stop = CadProgressMeter.Current })
                {
                    if (surface == null)
                    {
                        throw new InvalidOperationException(
                            CadTexts.Get("cmd.raster-writer.skiasharp-could-not-create-a-raster")
                        );
                    }

                    surface.Canvas.Clear(SKColors.White);

                    // The sheet's pixels, Y upward from its lower left corner, to the image's rows from the top.
                    var sheetToImage = new Affine2(1.0, 0.0, 0.0, -1.0, 0.0, height);
                    renderer.RenderPlot(surface.Canvas, document, space, page, settings, sheetToImage, 96.0 / 25.4);

                    // The stamp in its corner, its sizes in millimetres taken at 96 pixels to the inch, as the lines are.
                    if (settings.PlotStamp != null)
                    {
                        stamped = settings.PlotStamp.Lines(
                            document,
                            space,
                            settings,
                            page,
                            DateTime.Now,
                            Environment.UserName
                        );
                        CadPlotStampPainter.Draw(
                            surface.Canvas,
                            settings.PlotStamp,
                            stamped,
                            page,
                            sheetToImage,
                            settings.UpsideDown,
                            96.0 / 25.4
                        );
                    }

                    surface.Canvas.Flush();
                }

                byte[] encoded = Encode(picture, jpeg ? CadImageFormat.Jpeg : CadImageFormat.Png);
                CadProgressMeter.Current?.ThrowIfCancelled();
                CadSettingsFile.ReplacingBytes(CadRender.LongPath(path), encoded);
            }

            CadPdfWriter.LogStamp(settings.PlotStamp, stamped, path);

            GeometryHelperLog.Info(
                "CadRasterWriter: "
                    + space.Name
                    + " plotted to "
                    + path
                    + ", "
                    + width.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " by "
                    + height.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " pixels."
            );
            return page;
        }

        /// <summary>
        /// A view drawn into a new picture of its size, as the canvas keeps its scene: blue, green, red and alpha, every pixel
        /// opaque. With handles, only their entities are drawn.
        /// </summary>
        internal static SKBitmap Draw(
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            IReadOnlyCollection<string> handles,
            CadProgressMeter stop = null
        ) => RenderBitmap(view.Width, view.Height, (canvas, _, renderer) =>
            {
                renderer.Stop = stop;

                if (handles == null)
                {
                    renderer.RenderScene(canvas, document, space, view, options);
                }
                else
                {
                    renderer.RenderOnly(canvas, document, space, view, options, handles);
                }
            });

        /// <summary>
        /// A view drawn as <see cref="Draw"/> draws it, the entities selected drawn highlighted over it as the canvas draws its
        /// selection (<see cref="SkiaCanvasRenderer.RenderHighlight"/>): the picture of a tile of model space the canvas is not
        /// laid over. Its grips are not drawn.
        /// </summary>
        internal static SKBitmap DrawSelected(
            CadDocument document,
            CadSpace space,
            CadView view,
            CanvasOptions options,
            IReadOnlyCollection<string> selected
        )
        {
            options = options ?? new CanvasOptions();
            return RenderBitmap(view.Width, view.Height, (canvas, pixels, renderer) =>
            {
                renderer.RenderScene(canvas, document, space, view, options);
                renderer.RenderHighlight(canvas, document, space, view, options, selected, false, pixels);
            });
        }

        /// <summary>Allocates a BGRA8888 bitmap within the pixel caps, draws onto its surface and disposes it on fault.</summary>
        private static SKBitmap RenderBitmap(
            double rawWidth,
            double rawHeight,
            Action<SKCanvas, SKPixmap, SkiaCanvasRenderer> render
        )
        {
            ValidateSize(rawWidth, rawHeight, out int width, out int height);
            var picture = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));

            try
            {
                using (SKSurface surface = SKSurface.Create(picture.Info, picture.GetPixels(), picture.RowBytes))
                using (SKPixmap pixels = picture.PeekPixels())
                using (var renderer = new SkiaCanvasRenderer())
                {
                    if (surface == null)
                    {
                        throw new InvalidOperationException(
                            CadTexts.Get("cmd.raster-writer.skiasharp-could-not-create-a-raster")
                        );
                    }

                    render(surface.Canvas, pixels, renderer);
                    surface.Canvas.Flush();
                }

                return picture;
            }
            catch
            {
                picture.Dispose();
                throw;
            }
        }

        /// <summary>Validates raster image dimensions against finite bounds and the pixel caps shared with <see cref="CadRender"/>.</summary>
        private static void ValidateSize(double rawWidth, double rawHeight, out int width, out int height)
        {
            if (!CadRender.IsFinite(rawWidth) || !CadRender.IsFinite(rawHeight))
            {
                throw new ArgumentException("A picture must have finite dimensions.");
            }

            double rw = Math.Max(1.0, Math.Round(rawWidth));
            double rh = Math.Max(1.0, Math.Round(rawHeight));

            if (rw > CadRender.MostSide || rh > CadRender.MostSide || rw * rh > CadRender.MostPixels)
            {
                throw new ArgumentException(
                    "A picture of "
                        + rw.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                        + " by "
                        + rh.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                        + " pixels is over the most, "
                        + CadRender.MostSide
                        + " a side or "
                        + CadRender.MostPixels
                        + " pixels in all."
                );
            }

            width = (int)rw;
            height = (int)rh;
        }

        /// <summary>The bytes of the file of a picture whose every pixel is opaque.</summary>
        internal static byte[] Encode(SKBitmap picture, CadImageFormat format)
        {
            if (format == CadImageFormat.Bmp)
            {
                return Bitmap(picture);
            }

            // Read as opaque, the encoders write no alpha: a PNG of colour type 2, as AutoCAD's.
            var opaque = new SKPixmap(
                picture.Info.WithAlphaType(SKAlphaType.Opaque),
                picture.GetPixels(),
                picture.RowBytes
            );

            using (opaque)
            using (SKImage image = SKImage.FromPixels(opaque))
            using (
                SKData data = image.Encode(
                    format == CadImageFormat.Png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg,
                    format == CadImageFormat.Png ? 100 : JpegQuality
                )
            )
            {
                return data.ToArray();
            }
        }

        /// <summary>
        /// A bitmap of 24 bits a pixel as BMPOUT writes it: the file header and the 40-byte information header, no resolution
        /// given, then the rows from the bottom up, each blue, green and red per pixel and padded to 4 bytes.
        /// </summary>
        private static byte[] Bitmap(SKBitmap picture)
        {
            int width = picture.Width;
            int height = picture.Height;

            if (width <= 0 || height <= 0)
            {
                throw new ArgumentException("A bitmap must have positive dimensions.", nameof(picture));
            }

            long rowLong = ((long)width * 3 + 3) & ~3L;
            long imageLong = rowLong * height;
            long srcLong = (long)picture.RowBytes * height;

            if (rowLong > int.MaxValue || imageLong > int.MaxValue - 54 || srcLong > int.MaxValue)
            {
                throw new ArgumentException("A bitmap of these dimensions exceeds the maximum size.", nameof(picture));
            }

            int row = (int)rowLong;
            int image = (int)imageLong;
            var bytes = new byte[54 + image];
            var pixels = new byte[(int)srcLong];
            Marshal.Copy(picture.GetPixels(), pixels, 0, pixels.Length);
            bytes[0] = (byte)'B';
            bytes[1] = (byte)'M';
            Put(bytes, 2, bytes.Length);
            Put(bytes, 10, 54);
            Put(bytes, 14, 40);
            Put(bytes, 18, width);
            Put(bytes, 22, height);
            bytes[26] = 1;
            bytes[28] = 24;
            Put(bytes, 34, image);

            for (int y = 0; y < height; y++)
            {
                int from = (height - 1 - y) * picture.RowBytes;
                int to = 54 + y * row;

                for (int x = 0; x < width; x++)
                {
                    bytes[to + 3 * x] = pixels[from + 4 * x];
                    bytes[to + 3 * x + 1] = pixels[from + 4 * x + 1];
                    bytes[to + 3 * x + 2] = pixels[from + 4 * x + 2];
                }
            }

            return bytes;
        }

        /// <summary>A 32-bit number written little-endian.</summary>
        private static void Put(byte[] bytes, int at, int value)
        {
            bytes[at] = (byte)value;
            bytes[at + 1] = (byte)(value >> 8);
            bytes[at + 2] = (byte)(value >> 16);
            bytes[at + 3] = (byte)(value >> 24);
        }
    }
}
