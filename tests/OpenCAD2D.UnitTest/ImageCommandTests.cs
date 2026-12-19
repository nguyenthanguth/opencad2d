using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Images of C18b: a PNG, JPEG or BMP attached by IMAGEATTACH and -IMAGE at the size AutoCAD 2021 gives it, drawn as its
    /// picture with its frame, clipped by IMAGECLIP, its frames switched by IMAGEFRAME, its transparency by TRANSPARENCY,
    /// unloaded, reloaded, listed and detached in AutoCAD's words.
    /// </summary>
    public class ImageCommandTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "image-" + Guid.NewGuid().ToString("N")
        );

        public ImageCommandTests()
        {
            Directory.CreateDirectory(_folder);
        }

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

        /// <summary>
        /// A PNG of 40 by 30 pixels, transparent but for a red disc 20 across at its centre, saved at 3 779 pixels a metre as
        /// Windows saves one of 96 dots an inch, or with no resolution.
        /// </summary>
        private string Png(string name, bool resolution = true)
        {
            string path = Path.Combine(_folder, name);

            using (var bitmap = new SKBitmap(new SKImageInfo(40, 30, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                bitmap.Erase(SKColors.Transparent);

                using (var canvas = new SKCanvas(bitmap))
                using (var red = new SKPaint { Color = SKColors.Red, IsAntialias = false })
                {
                    canvas.DrawCircle(20, 15, 10, red);
                }

                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                {
                    byte[] bytes = data.ToArray();
                    File.WriteAllBytes(path, resolution ? WithResolution(bytes, 3779) : bytes);
                }
            }

            return path;
        }

        /// <summary>A PNG with a pHYs chunk of a number of pixels a metre put after its IHDR.</summary>
        private static byte[] WithResolution(byte[] png, int perMetre)
        {
            var chunk = new List<byte> { 0, 0, 0, 9, (byte)'p', (byte)'H', (byte)'Y', (byte)'s' };
            byte[] value = { (byte)(perMetre >> 24), (byte)(perMetre >> 16), (byte)(perMetre >> 8), (byte)perMetre };
            chunk.AddRange(value);
            chunk.AddRange(value);
            chunk.Add(1);
            uint crc = Crc(chunk.Skip(4).ToArray());
            chunk.AddRange(new[] { (byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc });
            int afterHeader = 8 + 25;
            return png.Take(afterHeader).Concat(chunk).Concat(png.Skip(afterHeader)).ToArray();
        }

        private static uint Crc(byte[] bytes)
        {
            uint crc = 0xFFFFFFFF;

            foreach (byte b in bytes)
            {
                crc ^= b;

                for (int k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
                }
            }

            return crc ^ 0xFFFFFFFF;
        }

        /// <summary>A metric drawing saved in the folder as host.dxf and opened.</summary>
        private CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        private static List<T> Items<T>(CadDocument document)
            where T : DisplayItem2 => document.GetDisplay(document.ModelSpace).Items.OfType<T>().ToList();

        /// <summary>The logo attached at (10, 20) by -IMAGE, scale and rotation taken as offered.</summary>
        private CadDocument WithLogo(out CadCommandSession session)
        {
            string png = Png("logo.png");
            CadDocument document = Host();
            session = Session(document);
            Run(session, "-IMAGE", "A", png, "10,20", Enter, Enter);
            return document;
        }

        [Fact]
        public void APictureAttachedByTheTypedImage_IsSizedByItsResolution_AsAutoCadSizesIt_AndDrawnWithItsFrame()
        {
            CadDocument document = WithLogo(out CadCommandSession session);

            Assert.Contains("Enter image option [?/Detach/Path/Reload/Unload/Attach] <Attach>: A", session.History);
            Assert.Contains("Base image size: Width: 10.584811, Height: 7.938608, Millimeters", session.History);
            Assert.Contains("Specify scale factor or [Unit] <1>:", session.History);
            Assert.Contains("Specify rotation angle <0>:", session.History);

            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(".\\logo.png", image.ImageDef.SourceFileName);
            Assert.Equal(40.0, image.ImageWidth);
            Assert.Equal(30.0, image.ImageHeight);
            Assert.Equal(10.584811, image.Width, 6);
            Assert.Equal(7.938608, image.Height, 6);

            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));
            Assert.Equal(10.0, picture.X, 9);
            Assert.Equal(20.0, picture.Y, 9);
            Assert.Equal(10.584811, picture.Ux, 6);
            Assert.Equal(7.938608, picture.Vy, 6);
            Assert.Equal(Path.Combine(_folder, "logo.png"), picture.FilePath);
            Assert.Equal(image.Handle, picture.Handle);
            Assert.Single(Items<DisplayPolyline2>(document), p => p.Handle == image.Handle);

            CadExternalReference row = Assert.Single(document.Xrefs.GetReferences());
            Assert.True(row.IsImage);
            Assert.Equal("PNG", row.TypeName);
            Assert.Equal(CadReferenceStatus.Loaded, row.Status);

            Assert.Equal("-IMAGE", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Empty(All<DxfRasterImage>(document.ModelSpace));
            AssertReopens(document);
        }

        [Fact]
        public void APictureOfNoResolution_IsOneUnitWide_AndAPictureOfANameTaken_IsRefusedInAutoCadsWords()
        {
            string plain = Png("plain.png", false);
            string other = Png("other.png");
            CadDocument document = Host();
            CadCommandSession session = Session(document);

            Run(session, "-IMAGE", "A", plain, Enter, "2", "90");

            Assert.Contains("Base image size: Width: 1, Height: 0.75, Millimeters", session.History);
            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));
            Assert.Equal(0.0, picture.X, 9);
            Assert.Equal(0.0, picture.Ux, 9);
            Assert.Equal(2.0, picture.Uy, 9);
            Assert.Equal(-1.5, picture.Vx, 9);

            Run(session, "-IMAGE", "A", "plain=" + other);
            Assert.Contains(
                "Warning: The image name plain is already in use. Use the syntax <imagename>=<filename>.",
                session.History
            );
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));
        }

        [Fact]
        public void TheImageDialog_AttachesAtThePointAndScaleGiven_AndReadsThePicturesSize()
        {
            string png = Png("logo.png");
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "IMAGEATTACH")
                {
                    var request = (CadAttachRequest)e.Payload;
                    Assert.Equal(CadAttachKind.Image, request.Kind);
                    request.FileName = png;
                    Assert.Equal("logo", request.Name);
                    Assert.Equal(40, request.PixelWidth);
                    Assert.Equal(30, request.PixelHeight);
                    Assert.True(request.HasResolution);
                    Assert.Equal(".\\logo.png", request.SavedPath);
                    request.SpecifyPointOnScreen = false;
                    request.Point = new GeoPoint3(100, 100, 0);
                    request.Scale = new GeoVector3(2, 2, 2);
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "IAT");

            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));
            Assert.Equal(100.0, picture.X, 9);
            Assert.Equal(2 * 10.584811, picture.Ux, 5);
            DxfRasterImage attached = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(DxfUnit.Centimeter, attached.ImageDef.ResolutionUnits);
            Assert.Equal(1000.0 / 3779.0, attached.ImageDef.ResolutionMMPerPixel.X, 6);
            Assert.Equal("2.0000", ShownProperty(document, attached.Handle, "Scale"));
        }

        [Fact]
        public void TheImagesListed_AreThoseAutoCadLists_ThenUnloadedReloadedAndDetached()
        {
            CadDocument document = WithLogo(out CadCommandSession session);

            Run(session, "-IMAGE", "?", Enter);
            int at = session.History.ToList().LastIndexOf("Image Name                       Instances  Path");
            Assert.True(at > 0);
            Assert.Equal("----------------                 ---------  ----------", session.History[at + 1]);
            Assert.Equal("logo                                     1  .\\logo.png", session.History[at + 2]);
            Assert.Equal("Total image definitions: 1", session.History[at + 3]);
            Assert.Equal("Total image instances: 1", session.History[at + 4]);

            Run(session, "-IMAGE", "U", "logo");
            Assert.Null(Assert.Single(Items<DisplayImage2>(document)).FilePath);
            Assert.Equal(CadReferenceStatus.Unloaded, Assert.Single(document.Xrefs.GetReferences()).Status);
            Assert.Single(Items<DisplayPolyline2>(document));

            Run(session, "-IMAGE", "R", "logo");
            Assert.Contains("logo loaded and relinked.", session.History);
            Assert.NotNull(Assert.Single(Items<DisplayImage2>(document)).FilePath);

            Run(session, "-IMAGE", "P", "logo", "logo.png");
            Assert.Contains("Old path:   .\\logo.png", session.History);
            Assert.Equal("logo.png", Assert.Single(All<DxfRasterImage>(document.ModelSpace)).ImageDef.SourceFileName);
            Assert.NotNull(Assert.Single(Items<DisplayImage2>(document)).FilePath);

            Run(session, "-IMAGE", "D", "logo");
            Assert.Empty(All<DxfRasterImage>(document.ModelSpace));
            Assert.Empty(document.Xrefs.GetReferences());
            Assert.True(document.Undo());
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));
        }

        [Fact]
        public void ADrawingWithNoImage_SaysSoAtTheOption_AndAsksNoNames_AsAutoCad2021DoesForEveryOptionButAttach()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            foreach (string option in new[] { "?", "D", "P", "R", "U" })
            {
                Run(session, "-IMAGE", option);

                Assert.Equal("No images in current drawing.", session.History.Last());
                Assert.False(session.IsRunning);
            }

            // Every one of the five commands left a step of no edits, and none an edit.
            UndoSteps.AssertOnlyEmptyStepsSince(document, null);
        }

        [Fact]
        public void ANameNoImageHas_SaysNoMatchingImageNames_ButTheListPrintsItsTotalsAtNought()
        {
            CadDocument document = WithLogo(out CadCommandSession session);
            CadUndoStep attached = document.NextUndo;

            foreach (string option in new[] { "U", "R", "D", "P" })
            {
                Run(session, "-IMAGE", option, "nope");

                Assert.Equal("No matching image names found.", session.History.Last());
                Assert.False(session.IsRunning);
            }

            Run(session, "-IMAGE", "?", "nope");
            Assert.Equal(
                new[]
                {
                    "Image Name                       Instances  Path",
                    "----------------                 ---------  ----------",
                    "Total image definitions: 0",
                    "Total image instances: 0",
                },
                session.History.Skip(session.History.Count - 4)
            );
            UndoSteps.AssertOnlyEmptyStepsSince(document, attached);
        }

        [Fact]
        public void APictureNotFound_IsItsFrameWithItsFilesName_AsAutoCadShowsIt()
        {
            CadDocument document = WithLogo(out _);
            File.Delete(Path.Combine(_folder, "logo.png"));
            document.Regen();

            Assert.Null(Assert.Single(Items<DisplayImage2>(document)).FilePath);
            Assert.Single(Items<DisplayPolyline2>(document));
            DisplayText2 name = Assert.Single(Items<DisplayText2>(document));
            Assert.Equal(".\\logo.png", name.Text);
            Assert.Equal(CadReferenceStatus.NotFound, Assert.Single(document.Xrefs.GetReferences()).Status);
        }

        [Fact]
        public void ImageClip_ClipsByARectangleOrAPolygon_InvertsAndDeletes_EachOneUndoStep()
        {
            CadDocument document = WithLogo(out CadCommandSession session);
            string handle = Assert.Single(All<DxfRasterImage>(document.ModelSpace)).Handle;

            Run(session, "ICL", new[] { handle }, Enter, Enter, P(12, 22), P(18, 26));

            Assert.Contains("Enter image clipping option [ON/OFF/Delete/New boundary] <New>:", session.History);
            Assert.Contains("Outside mode - Objects outside boundary will be hidden.", session.History);
            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));
            double[] ring = Assert.Single(picture.Clip);
            Assert.Equal(12.0, ring.Where((v, i) => i % 2 == 0).Min(), 6);
            Assert.Equal(18.0, ring.Where((v, i) => i % 2 == 0).Max(), 6);
            Assert.Equal(26.0, ring.Where((v, i) => i % 2 == 1).Max(), 6);
            Assert.False(picture.IsClipInverted);
            Assert.Equal(new DisplayBox(12, 22, 18, 26).MaxX, picture.Bounds.MaxX, 6);

            Run(session, "IMAGECLIP", new[] { handle }, "N", "Y", "I", "P", P(11, 21), P(19, 21), P(15, 27), "C");
            Assert.Contains("Inside mode - Objects inside boundary will be hidden.", session.History);
            picture = Assert.Single(Items<DisplayImage2>(document));
            Assert.True(picture.IsClipInverted);
            Assert.Equal(6, Assert.Single(picture.Clip).Length);

            Run(session, "IMAGECLIP", new[] { handle }, "D");
            Assert.Equal(10.584811 + 10.0, Assert.Single(Items<DisplayImage2>(document)).Bounds.MaxX, 6);

            Assert.True(document.Undo());
            Assert.True(Assert.Single(Items<DisplayImage2>(document)).IsClipInverted);
        }

        [Fact]
        public void ImageFrameZero_HidesTheFrames_AndTransparencyOn_LetsWhatIsUnderShow()
        {
            CadDocument document = WithLogo(out CadCommandSession session);
            string handle = Assert.Single(All<DxfRasterImage>(document.ModelSpace)).Handle;

            Run(session, "IMAGEFRAME", "0");
            Assert.Contains("Enter new value for IMAGEFRAME <1>: 0", session.History);
            Assert.Single(Items<DisplayImage2>(document));
            Assert.Empty(Items<DisplayPolyline2>(document));

            Run(session, "IMAGEFRAME", "2");
            Assert.Single(Items<DisplayPolyline2>(document));

            Run(session, "TRANSPARENCY", new[] { handle }, Enter, "ON");
            Assert.True(Assert.Single(Items<DisplayImage2>(document)).IsTransparent);
            Assert.True(document.Undo());
            Assert.False(Assert.Single(Items<DisplayImage2>(document)).IsTransparent);
        }

        [Fact]
        public void APicture_IsDrawnByItsPixels_ItsTransparentPartsShowingTheBackgroundUntilTransparencyIsOn()
        {
            CadDocument document = WithLogo(out CadCommandSession session);
            string handle = Assert.Single(All<DxfRasterImage>(document.ModelSpace)).Handle;
            var view = new CadView(200, 150);
            view.ZoomTo(new DisplayBox(10, 20, 10 + 10.584811, 20 + 7.938608));

            SKColor Pixel(double x, double y, int background)
            {
                using (var bitmap = new SKBitmap(200, 150))
                using (var canvas = new SKCanvas(bitmap))
                using (var renderer = new SkiaCanvasRenderer())
                {
                    renderer.Render(
                        canvas,
                        document,
                        document.ModelSpace,
                        view,
                        new CanvasOptions { Background = background }
                    );
                    return bitmap.GetPixel(
                        (int)Math.Round(view.DrawingToScreen.X(x, y)),
                        (int)Math.Round(view.DrawingToScreen.Y(x, y))
                    );
                }
            }

            double cx = 10 + 10.584811 / 2;
            double cy = 20 + 7.938608 / 2;
            Assert.Equal(SKColors.Red, Pixel(cx, cy, 0x203040));

            // A corner of the picture, transparent in the file, shows the background behind it in either case.
            Assert.Equal(new SKColor(0x20, 0x30, 0x40), Pixel(10.6, 20.6, 0x203040));
            Run(session, "TRANSPARENCY", new[] { handle }, Enter, "ON");
            Assert.Equal(new SKColor(0x20, 0x30, 0x40), Pixel(10.6, 20.6, 0x203040));
            Assert.Equal(SKColors.Red, Pixel(cx, cy, 0x203040));
        }

        [Fact]
        public void UnloadingAndReloadingAnImage_UndoesAndRedoesWithOneU_AndTheUnloadedStateSurvivesSaveAndReopen()
        {
            CadDocument document = WithLogo(out CadCommandSession session);

            // -IMAGE U then U: the image stays and is Loaded again (group 280 back to 1).
            Run(session, "-IMAGE", "U", "logo");
            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.False(image.ImageDef.IsLoaded);
            Assert.Equal(CadReferenceStatus.Unloaded, Assert.Single(document.Xrefs.GetReferences()).Status);
            Assert.Null(Assert.Single(Items<DisplayImage2>(document)).FilePath);

            Run(session, "U");
            image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.True(image.ImageDef.IsLoaded);
            Assert.Equal(CadReferenceStatus.Loaded, Assert.Single(document.Xrefs.GetReferences()).Status);
            Assert.NotNull(Assert.Single(Items<DisplayImage2>(document)).FilePath);

            // REDO unloads it again, and saving as DXF and DWG preserves group 280 = 0 on reopen.
            Run(session, "REDO");
            Assert.False(Assert.Single(All<DxfRasterImage>(document.ModelSpace)).ImageDef.IsLoaded);

            string savedDxf = Path.Combine(_folder, "unloaded.dxf");
            document.SaveAs(savedDxf);
            CadDocument reopenedDxf = CadDocument.Open(savedDxf);
            DxfRasterImage reopenedDxfImage = Assert.Single(All<DxfRasterImage>(reopenedDxf.ModelSpace));
            Assert.False(reopenedDxfImage.ImageDef.IsLoaded);
            Assert.Equal(CadReferenceStatus.Unloaded, Assert.Single(reopenedDxf.Xrefs.GetReferences()).Status);
            Assert.Null(Assert.Single(Items<DisplayImage2>(reopenedDxf)).FilePath);

            string savedDwg = Path.Combine(_folder, "unloaded.dwg");
            document.SaveAs(savedDwg);
            CadDocument reopenedDwg = CadDocument.Open(savedDwg);
            DxfRasterImage reopenedDwgImage = Assert.Single(All<DxfRasterImage>(reopenedDwg.ModelSpace));
            Assert.False(reopenedDwgImage.ImageDef.IsLoaded);
            Assert.Equal(CadReferenceStatus.Unloaded, Assert.Single(reopenedDwg.Xrefs.GetReferences()).Status);
            Assert.Null(Assert.Single(Items<DisplayImage2>(reopenedDwg)).FilePath);

            // -IMAGE R then U puts it back to Unloaded; a second U puts it back to Loaded with the image kept.
            Run(session, "-IMAGE", "R", "logo");
            Assert.True(Assert.Single(All<DxfRasterImage>(document.ModelSpace)).ImageDef.IsLoaded);
            Assert.Equal(CadReferenceStatus.Loaded, Assert.Single(document.Xrefs.GetReferences()).Status);
            Assert.NotNull(Assert.Single(Items<DisplayImage2>(document)).FilePath);

            Run(session, "U");
            Assert.False(Assert.Single(All<DxfRasterImage>(document.ModelSpace)).ImageDef.IsLoaded);
            Assert.Equal(CadReferenceStatus.Unloaded, Assert.Single(document.Xrefs.GetReferences()).Status);
            Assert.Null(Assert.Single(Items<DisplayImage2>(document)).FilePath);

            Run(session, "U");
            Assert.True(Assert.Single(All<DxfRasterImage>(document.ModelSpace)).ImageDef.IsLoaded);
            Assert.Equal(CadReferenceStatus.Loaded, Assert.Single(document.Xrefs.GetReferences()).Status);

            // Reloading an already-loaded image and pressing U keeps the image attached (as AutoCAD 2021 does).
            Run(session, "-IMAGE", "R", "logo");
            Run(session, "U");
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.True(Assert.Single(All<DxfRasterImage>(document.ModelSpace)).ImageDef.IsLoaded);

            // Unloading two images together with -IMAGE U * undoes both in one U.
            string second = Png("second.png");
            Run(session, "-IMAGE", "A", second, "30,20", Enter, Enter);
            Run(session, "-IMAGE", "U", "*");
            Assert.All(document.Xrefs.GetReferences(), r => Assert.Equal(CadReferenceStatus.Unloaded, r.Status));
            Run(session, "U");
            Assert.Equal(2, All<DxfRasterImage>(document.ModelSpace).Count);
            Assert.All(document.Xrefs.GetReferences(), r => Assert.Equal(CadReferenceStatus.Loaded, r.Status));
        }

        /// <summary>A 40 by 30 JPEG with a JFIF density header: units 1 for dots/inch, 2 for dots/cm, 0 for none.</summary>
        private string Jpeg(string name, byte units, ushort densityX, ushort densityY)
        {
            string path = Path.Combine(_folder, name);

            using (var bitmap = new SKBitmap(new SKImageInfo(40, 30, SKColorType.Rgba8888, SKAlphaType.Opaque)))
            {
                bitmap.Erase(SKColors.Red);

                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90))
                {
                    byte[] raw = data.ToArray();
                    int i = 2;

                    while (i + 4 <= raw.Length && raw[i] == 0xFF && (raw[i + 1] == 0xE0 || raw[i + 1] == 0xE1))
                    {
                        int segLen = (raw[i + 2] << 8) | raw[i + 3];
                        i += 2 + segLen;
                    }

                    byte[] jfif =
                    {
                        0xFF,
                        0xD8,
                        0xFF,
                        0xE0,
                        0x00,
                        0x10,
                        (byte)'J',
                        (byte)'F',
                        (byte)'I',
                        (byte)'F',
                        0x00,
                        0x01,
                        0x01,
                        units,
                        (byte)(densityX >> 8),
                        (byte)(densityX & 0xFF),
                        (byte)(densityY >> 8),
                        (byte)(densityY & 0xFF),
                        0x00,
                        0x00,
                    };
                    var output = new byte[jfif.Length + raw.Length - i];
                    Buffer.BlockCopy(jfif, 0, output, 0, jfif.Length);
                    Buffer.BlockCopy(raw, i, output, jfif.Length, raw.Length - i);
                    File.WriteAllBytes(path, output);
                }
            }

            return path;
        }

        private static string ShownProperty(CadDocument document, string handle, string label) =>
            CadProperties
                .Describe(document, null, new[] { handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == label)
                .Value;

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void AttachingImages_WritesImageDefResolutionGroups11And281_SurvivesSaveAndReopen_AndPropertiesShowsScaleOne(
            string extension
        )
        {
            string jpgInch = Jpeg("jpg_in.jpg", 1, 96, 96);
            string jpgCm = Jpeg("jpg_cm.jpg", 2, 100, 100);
            string png = Png("png_res.png", true);
            string pngNoRes = Png("png_nores.png", false);
            string bmp = Path.Combine(_folder, "bmp_res.bmp");
            File.WriteAllBytes(
                bmp,
                RasterFormatTests.Dib(24, 40, 30, (x, y) => 0xFF0000, fileHeader: true, perMetre: 10000)
            );
            byte[] rgba = new byte[40 * 30 * 4];
            string tifInch = Path.Combine(_folder, "tif_in.tif");
            File.WriteAllBytes(
                tifInch,
                RasterFormatTests.Tiff(
                    40,
                    RasterFormatTests.RgbRows(rgba, 40, 30),
                    new RasterFormatTests.TiffOptions { Resolution = 96, ResolutionUnit = 2 }
                )
            );
            string tifCm = Path.Combine(_folder, "tif_cm.tif");
            File.WriteAllBytes(
                tifCm,
                RasterFormatTests.Tiff(
                    40,
                    RasterFormatTests.RgbRows(rgba, 40, 30),
                    new RasterFormatTests.TiffOptions { Resolution = 100, ResolutionUnit = 3 }
                )
            );
            string pcx = Path.Combine(_folder, "pcx_in.pcx");
            File.WriteAllBytes(pcx, RasterFormatTests.Pcx(8, 3, 40, 30, (x, y, p) => 255, dpi: 96));

            CadDocument document = Host();
            CadCommandSession session = Session(document);

            (string Name, string File, double ExpectedMm, DxfUnit ExpectedUnit)[] cases =
            {
                ("jpg_in", jpgInch, 25.4 / 96.0, DxfUnit.Inch),
                ("jpg_cm", jpgCm, 0.1, DxfUnit.Centimeter),
                ("png_res", png, 1000.0 / 3779.0, DxfUnit.Centimeter),
                ("png_nores", pngNoRes, 1.0 / 40.0, DxfUnit.None),
                ("bmp_res", bmp, 0.1, DxfUnit.Centimeter),
                ("tif_in", tifInch, 25.4 / 96.0, DxfUnit.Inch),
                ("tif_cm", tifCm, 0.1, DxfUnit.Centimeter),
                ("pcx_in", pcx, 25.4 / 96.0, DxfUnit.Inch),
            };

            for (int i = 0; i < cases.Length; i++)
            {
                Run(session, "-IMAGE", "A", cases[i].Name + "=" + cases[i].File, (i * 20) + ",0", Enter, Enter);
            }

            void AssertAll(CadDocument target)
            {
                DxfDBDictionary dict = DxfRasterImageDef.GetImageDictionary(target.Database);
                Assert.NotNull(dict);
                List<DxfRasterImage> images = All<DxfRasterImage>(target.ModelSpace);
                Assert.Equal(cases.Length, images.Count);

                foreach ((string name, _, double expectedMm, DxfUnit expectedUnit) in cases)
                {
                    var def = (DxfRasterImageDef)dict.GetAt(name);
                    Assert.Equal(expectedUnit, def.ResolutionUnits);
                    Assert.Equal(expectedMm, def.ResolutionMMPerPixel.X, 6);
                    Assert.Equal(expectedMm, def.ResolutionMMPerPixel.Y, 6);

                    DxfRasterImage img = images.Single(im =>
                        string.Equals(im.ImageDef.Handle, def.Handle, StringComparison.OrdinalIgnoreCase)
                    );
                    Assert.Equal("1.0000", ShownProperty(target, img.Handle, "Scale"));
                }
            }

            AssertAll(document);

            string saved = Path.Combine(_folder, "imagedef-res" + extension);
            document.SaveAs(saved);
            CadDocument reopened = CadDocument.Open(saved);
            AssertAll(reopened);
        }

        [Fact]
        public void AttachingAResolutionImageAtInsunitsZero_UsesBaseWidthOne_WritesRealImageDefResolution_AndMatchesAutoCadScale()
        {
            string jpgInch = Jpeg("dpi96.jpg", 1, 96, 96);
            CadDocument document = Host();
            document.Database.Insunits = DxfUnits.Undefined;
            CadCommandSession session = Session(document);

            // AutoCAD 2021 at INSUNITS 0: Base image size is Width: 1, Height: 0.75, Unitless,
            // while IMAGEDEF still records (11 0.264583 0.264583) and (281 . 5).
            Run(session, "-IMAGE", "A", "u0=" + jpgInch, "0,0", Enter, Enter);
            Assert.Contains("Base image size: Width: 1, Height: 0.75, Unitless", session.History);

            DxfRasterImage img0 = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(1.0, img0.Width, 6);
            Assert.Equal(0.75, img0.Height, 6);
            Assert.Equal(DxfUnit.Inch, img0.ImageDef.ResolutionUnits);
            Assert.Equal(25.4 / 96.0, img0.ImageDef.ResolutionMMPerPixel.X, 6);
            Assert.Equal(25.4 / 96.0, img0.ImageDef.ResolutionMMPerPixel.Y, 6);
            Assert.Equal("1.0000", ShownProperty(document, img0.Handle, "Scale"));

            // At INSUNITS 1 (Inches): base width is 40/96 = 0.416667 and Scale is 1.0000.
            document.Database.Insunits = DxfUnits.Inches;
            Run(session, "-IMAGE", "A", "u1=" + jpgInch, "10,0", Enter, Enter);
            Assert.Contains("Base image size: Width: 0.416667, Height: 0.3125, Inches", session.History);
            DxfRasterImage img1 = All<DxfRasterImage>(document.ModelSpace)
                .Single(i => !string.Equals(i.Handle, img0.Handle, StringComparison.OrdinalIgnoreCase));
            Assert.Equal(40.0 / 96.0, img1.Width, 6);
            Assert.Equal("1.0000", ShownProperty(document, img1.Handle, "Scale"));

            // Switching INSUNITS back to 0 makes AutoCAD LIST report Scale: 0.4167 for the 0.416667-wide image.
            Run(session, "SETVAR", "INSUNITS", "0");
            Assert.Equal("0.4167", ShownProperty(document, img1.Handle, "Scale"));
        }

        [Fact]
        public void AnUnloadedImageAndPdfInsideAnAttachedXref_StayHiddenInTheHost_MatchingAutoCad2021()
        {
            string png = Png("logo.png");
            var pdfFile = new PdfTestFile();
            int pages = pdfFile.Reserve();
            int content = pdfFile.AddStream(string.Empty, "1 0 0 rg 10 10 80 40 re f");
            int page = pdfFile.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 100 60] /Contents " + content + " 0 R >>"
            );
            pdfFile.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = pdfFile.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");
            string pdf = Path.Combine(_folder, "plan.pdf");
            File.WriteAllBytes(pdf, pdfFile.Build(root));

            // Child drawing holding one raster image and one PDF underlay, both loaded first.
            DxfDatabase childDb = CadTemplate.CreateMetric();
            string childPath = Path.Combine(_folder, "child.dxf");
            childDb.Save(childPath);
            CadDocument child = CadDocument.Open(childPath);
            CadCommandSession childSession = Session(child);
            Run(childSession, "-IMAGE", "A", png, "0,0", Enter, Enter);
            Run(childSession, "-PDFATTACH", pdf, "1", "50,0", "25.4", Enter);
            child.Save();

            // Host attaches the loaded child: both image pixels and PDF fill are drawn.
            CadDocument hostLoaded = Host();
            CadCommandSession hostLoadedSession = Session(hostLoaded);
            Run(hostLoadedSession, "-XREF", "A", childPath, "0,0", Enter, Enter, Enter);
            Assert.NotNull(Assert.Single(Items<DisplayImage2>(hostLoaded)).FilePath);
            Assert.Single(Items<DisplayFill2>(hostLoaded));

            // Unload both in the child and save: AutoCAD 2021 hides both inside the attached xref.
            Run(childSession, "-IMAGE", "Unload", "*");
            Run(childSession, "-PDFUNDERLAY", "Unload", "*");
            child.Save();

            CadDocument hostUnloaded = Host();
            CadCommandSession hostUnloadedSession = Session(hostUnloaded);
            Run(hostUnloadedSession, "-XREF", "A", childPath, "0,0", Enter, Enter, Enter);
            Assert.Null(Assert.Single(Items<DisplayImage2>(hostUnloaded)).FilePath);
            Assert.Empty(Items<DisplayFill2>(hostUnloaded));
        }
    }
}
