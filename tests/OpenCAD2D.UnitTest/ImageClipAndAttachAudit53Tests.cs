using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Wpf;
using SkiaSharp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 parity tests for audit53 rows 1 (OpenCAD2D side), 2, 3, 6 and 10: XCLIP generate Polyline on an
    /// inverted clip, IMAGECLIP Delete on an inverted clip, -IMAGE Attach ([Unit], RASTERVARIABLES 72, &lt;last&gt;,
    /// re-attach by name, loop on error), IMAGECLIP (non-image re-prompt, open/arc/heavy Select polyline, pixel
    /// clamping, self-intersecting Polygonal), TRANSPARENCY multi-image default and XCLIP selection/prompt/Clipdepth.
    /// </summary>
    public class ImageClipAndAttachAudit53Tests : IDisposable
    {
        private static readonly Tolerance Tol = new Tolerance(1E-3, 1E-6);

        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "im53a-" + Guid.NewGuid().ToString("N")
        );

        public ImageClipAndAttachAudit53Tests()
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
                // Best effort cleanup for temp files.
            }
        }

        private CadDocument MetricHost()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        private string RedPng(string name, int width = 200, int height = 100)
        {
            string path = Path.Combine(_folder, name);

            using (
                var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul))
            )
            {
                bitmap.Erase(SKColors.Red);

                using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                {
                    File.WriteAllBytes(path, data.ToArray());
                }
            }

            return path;
        }

        private string Tiff254(string name)
        {
            var rgba = new byte[40 * 30 * 4];

            for (int i = 0; i < rgba.Length; i += 4)
            {
                rgba[i] = 255;
                rgba[i + 3] = 255;
            }

            string path = Path.Combine(_folder, name);
            File.WriteAllBytes(
                path,
                RasterFormatTests.Tiff(
                    40,
                    RasterFormatTests.RgbRows(rgba, 40, 30),
                    new RasterFormatTests.TiffOptions
                    {
                        Compression = 32773,
                        Resolution = 254,
                        RowsPerStrip = 10,
                    }
                )
            );
            return path;
        }

        private static List<T> Items<T>(CadDocument document)
            where T : DisplayItem2 => document.GetDisplay(document.ModelSpace).Items.OfType<T>().ToList();

        private static SKColor RenderPixel(CadDocument document, DisplayBox box, double x, double y)
        {
            var view = new CadView(200, 100);
            view.ZoomTo(box);

            using (var bitmap = new SKBitmap(200, 100))
            using (var canvas = new SKCanvas(bitmap))
            using (var renderer = new SkiaCanvasRenderer())
            {
                renderer.Render(
                    canvas,
                    document,
                    document.ModelSpace,
                    view,
                    new CanvasOptions { Background = 0x203040 }
                );
                return bitmap.GetPixel(
                    (int)Math.Round(view.DrawingToScreen.X(x, y)),
                    (int)Math.Round(view.DrawingToScreen.Y(x, y))
                );
            }
        }

        private static void AssertPointNear(GeoPoint2 expected, GeoPoint2 actual)
        {
            Assert.True(
                expected.IsEqualTo(actual, Tol),
                "Expected " + expected + " within " + Tol.EqualPoint + ", got " + actual
            );
        }

        [Fact]
        public void Row1_XClipGeneratePolyline_OnInvertedClip_DrawsCleanFourVertexPolygonWithoutSlit()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "REC", P(0, 0), P(100, 80));
            string rect = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "-BLOCK", "BLK1", P(0, 0), new[] { rect }, Enter);
            Run(session, "-INSERT", "BLK1", P(0, 0), "1", "1", "0");
            string blockRef = Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle;

            Run(session, "XCLIP", new[] { blockRef }, Enter, "N", "I", "R", P(20, 20), P(60, 50));
            Run(session, "XCLIP", new[] { blockRef }, Enter, "P");

            DxfPolyline made = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Assert.True(made.Closed);
            Assert.Equal(4, made.NumberOfVertices);
            AssertPointNear(P(20, 20), made.GetPoint2dAt(0));
            AssertPointNear(P(60, 20), made.GetPoint2dAt(1));
            AssertPointNear(P(60, 50), made.GetPoint2dAt(2));
            AssertPointNear(P(20, 50), made.GetPoint2dAt(3));
        }

        [Fact]
        public void Row2_ImageClipDelete_OnInvertedClip_HonoursGroup280RestoresFullImageAndClearsClippedState()
        {
            string png = RedPng("red.png", 200, 100);
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            Run(session, "-IMAGE", "A", "p1=" + png, "0,0", "100", "0");
            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));

            // Create inverted rectangular clip hiding (20,10)-(70,35)
            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "I", "R", P(20, 10), P(70, 35));
            Assert.True(image.IsClipInverted);

            // Delete clip: AutoCAD 2021 (probe4.utf8.txt:117-169) writes 280=0, keeps 290=1, shows full image,
            // and clears Clipped() so the next IMAGECLIP New asks for the boundary directly.
            Run(session, "IMAGECLIP", new[] { image.Handle }, "D");
            Assert.True(image.IsClipInverted);
            Assert.False(CadCommands.HasImageClipBoundary(image));
            Assert.False(CadCommands.Clipped(image));

            DisplayImage2 picture = Assert.Single(Items<DisplayImage2>(document));
            Assert.False(picture.IsClipInverted);
            Assert.Null(picture.Clip);

            // Center pixel must render red (the image), not background
            SKColor center = RenderPixel(document, new DisplayBox(0, 0, 100, 50), 50, 25);
            Assert.Equal(SKColors.Red, center);

            // Next IMAGECLIP New must NOT ask "Delete old boundary?"
            Run(session, "IMAGECLIP", new[] { image.Handle }, "N");
            Assert.DoesNotContain("Delete old boundary?", session.PromptText);
            Assert.Contains("Specify clipping boundary or select invert option:", session.PromptText);
            Run(session, Esc);

            // Also verify CadImageEditor.RemoveClipping sets 280=0, keeps 290=1, and restores full display
            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "I", "R", P(20, 10), P(70, 35));
            Assert.True(image.IsClipInverted);
            CadImageEditor.RemoveClipping(document, new[] { image.Handle });
            Assert.True(image.IsClipInverted);
            Assert.False(CadCommands.HasImageClipBoundary(image));
            Assert.False(CadCommands.Clipped(image));
            Assert.False(Assert.Single(Items<DisplayImage2>(document)).IsClipInverted);

            // Also verify an AutoCAD-saved image with 280=0 and 290=1 renders unclipped and does NOT ask "Delete old boundary?"
            image.SetClipBoundaryToWholeImage();
            image.IsClipped = true;
            image.IsClipInverted = true;
            document.Regen();
            DisplayImage2 autoCadDeleted = Assert.Single(Items<DisplayImage2>(document));
            Assert.False(autoCadDeleted.IsClipInverted);
            Assert.Null(autoCadDeleted.Clip);
            Assert.False(CadCommands.Clipped(image));

            Run(session, "IMAGECLIP", new[] { image.Handle }, "N");
            Assert.DoesNotContain("Delete old boundary?", session.PromptText);
            Assert.Contains("Specify clipping boundary or select invert option:", session.PromptText);
            Run(session, "R", P(10, 10), P(80, 40));
            Assert.False(image.IsClipInverted);
            Assert.True(CadCommands.HasImageClipBoundary(image));
        }

        [Fact]
        public void Row3_ImageAttach_UnitOptionUpdatesBaseSizeAndRasterVariables72_AndInitializes72FromInsunits()
        {
            string tif = Tiff254("t254.tif");
            string noDpi = RedPng("nodpi.png", 40, 30);
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (probe9.utf8.txt:41-54): SETVAR INSUNITS before any attach does not create ACAD_IMAGE_VARS
            Run(session, "SETVAR", "INSUNITS", "1");
            Assert.False(document.Database.NamedObjectsDictionary.Contains("ACAD_IMAGE_VARS"));
            Run(session, "SETVAR", "INSUNITS", "4");
            Assert.False(document.Database.NamedObjectsDictionary.Contains("ACAD_IMAGE_VARS"));

            // First attach on metric drawing (INSUNITS=4): RASTERVARIABLES 72 initialized to Millimeter (1)
            Run(session, "-IMAGE", "A", "t1=" + tif, "0,0", "1", "0");
            Assert.Contains("Base image size: Width: 4, Height: 3, Millimeters", session.History);
            Assert.Contains("Specify scale factor or [Unit] <1>: 1", session.History);
            DxfRasterVariables vars = DxfRasterVariables.GetRasterVariables(document.Database);
            Assert.Equal(DxfUnit.Millimeter, vars.UserScale);

            // [Unit] -> Centimeter: base size becomes 0.4 x 0.3, INSUNITS becomes 5 (Centimeters) and RASTERVARIABLES 72 becomes 2 (pc.utf8.txt:43-75)
            Run(session, "-IMAGE", "A", "tcm=" + tif, "20,0", "U");
            Assert.Equal(
                "Enter unit [MM/Centimeter/Meter/Kilometer/Inch/Foot/Yard/MILe/Unitless] <Millimeters>:",
                session.PromptText
            );
            Run(session, "Centimeter", "1", "0");
            Assert.Contains("Base image size: Width: 0.4, Height: 0.3, Centimeters", session.History);
            DxfRasterImage imgCm = All<DxfRasterImage>(document.ModelSpace).Last();
            Assert.True(Math.Abs(imgCm.Width - 0.4) <= Tol.EqualPoint);
            Assert.True(Math.Abs(imgCm.Height - 0.3) <= Tol.EqualPoint);
            Assert.Equal(DxfUnits.Centimeters, document.Database.Insunits);
            Assert.Equal(DxfUnit.Centimeter, vars.UserScale);

            // [Unit] -> Unitless: base size becomes 1 x 0.75, INSUNITS becomes 0 (Undefined) and RASTERVARIABLES 72 becomes 0 (pc.utf8.txt:84-115)
            Run(session, "-IMAGE", "A", "tul=" + tif, "40,0", "U", "Unitless", "1", "0");
            Assert.Contains("Base image size: Width: 1, Height: 0.75, Unitless", session.History);
            Assert.Equal(DxfUnits.Undefined, document.Database.Insunits);
            Assert.Equal(DxfUnit.None, vars.UserScale);

            Run(session, "-IMAGE", "A", "tnext=" + tif, "60,0", "1", "0");
            DxfRasterImage imgNext = All<DxfRasterImage>(document.ModelSpace).Last();
            Assert.True(Math.Abs(imgNext.Width - 1.0) <= Tol.EqualPoint);

            // Changing INSUNITS via SETVAR to 1 (Inches) updates RASTERVARIABLES 72 to Inch (5)
            Run(session, "SETVAR", "INSUNITS", "1");
            Assert.Equal(DxfUnit.Inch, vars.UserScale);
            Run(session, "-IMAGE", "A", "tin=" + tif, "80,0", "1", "0");
            Assert.Contains("Base image size: Width: 0.15748, Height: 0.11811, Inches", session.History);

            // Picture with no resolution offers no [Unit] keyword
            Run(session, "-IMAGE", "A", "nd=" + noDpi, "100,0");
            Assert.Equal("Specify scale factor <1>:", session.PromptText);
            Run(session, "1", "0");
        }

        [Fact]
        public void Row3_ImageAttach_UnitThenCancelAtScalePrompt_KeepsInsunitsAndGroup72_AndUndoRevertsThem()
        {
            string tif = Tiff254("t254.tif");
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (pf.utf8.txt:38-98): start at INSUNITS=4 with one attached image (72=Millimeter)
            Assert.Equal(DxfUnits.Millimeters, document.Database.Insunits);
            Run(session, "-IMAGE", "A", "tmm=" + tif, "0,0", "1", "0");
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(DxfUnit.Millimeter, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);

            // Pick [Unit] Centimeter and pause at Specify scale factor or [Unit] <1>:
            Run(session, "-IMAGE", "A", "tcx=" + tif, "20,0", "U", "Centimeter");
            Assert.True(session.IsRunning);
            Assert.Equal("Specify scale factor or [Unit] <1>:", session.PromptText);
            Assert.Equal(DxfUnits.Centimeters, document.Database.Insunits);
            Assert.Equal(DxfUnit.Centimeter, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);

            // Cancel (Escape) at the scale prompt: INSUNITS=5 and 72=Centimeter stay set, no second image placed
            session.Escape();
            Assert.False(session.IsRunning);
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(DxfUnits.Centimeters, document.Database.Insunits);
            Assert.Equal(DxfUnit.Centimeter, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);

            // U undoes the unit change back to Millimeters / Millimeter while keeping the first image
            Run(session, "U");
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(DxfUnits.Millimeters, document.Database.Insunits);
            Assert.Equal(DxfUnit.Millimeter, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);

            // REDO reapplies the unit change
            Run(session, "REDO");
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(DxfUnits.Centimeters, document.Database.Insunits);
            Assert.Equal(DxfUnit.Centimeter, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);

            // Completing -IMAGE Attach after [Unit] still undoes both the image and the unit change in one U step
            Run(session, "-IMAGE", "A", "tm=" + tif, "40,0", "U", "Meter", "1", "0");
            Assert.Equal(2, All<DxfRasterImage>(document.ModelSpace).Count);
            Assert.Equal(DxfUnits.Meters, document.Database.Insunits);
            Assert.Equal(DxfUnit.Meter, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);

            Run(session, "U");
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Assert.Equal(DxfUnits.Centimeters, document.Database.Insunits);
            Assert.Equal(DxfUnit.Centimeter, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);
        }

        [Fact]
        public void Row3_ImageUnits_FollowInsunits_AndSyncGroup72OnOpenAndUnitsDialog()
        {
            string tif = Tiff254("t254.tif");
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);

            // Attach in mm (INSUNITS=4, 72=1), then attach in cm ([Unit] Centimeter -> INSUNITS=5, 72=2)
            Run(session, "-IMAGE", "A", "tmm=" + tif, "0,0", "1", "0");
            DxfRasterImage imgMm = Assert.Single(All<DxfRasterImage>(document.ModelSpace));
            Run(session, "-IMAGE", "A", "tcm=" + tif, "20,0", "U", "Centimeter", "1", "0");
            DxfRasterImage imgCm = All<DxfRasterImage>(document.ModelSpace).Last();

            // AutoCAD 2021 (probe9.utf8.txt:207, 238; pc.utf8.txt:57-74): INSUNITS=5, 72=2 -> Scale is 1.0000 for tcm and 10.0000 for tmm
            Assert.Equal(DxfUnits.Centimeters, document.Database.Insunits);
            Assert.Equal(1.0, CadProperties.ImageScale(document.Database, imgCm), 6);
            Assert.Equal(10.0, CadProperties.ImageScale(document.Database, imgMm), 6);

            // CadAttachRequest uses INSUNITS (Centimeters)
            var reqCm = new CadAttachRequest(document, CadAttachKind.Image) { FileName = tif };
            Assert.Equal(DxfUnits.Centimeters, reqCm.Units);
            Assert.True(reqCm.HasResolution);
            Assert.Equal(0.4, reqCm.BaseWidth, 6);
            Assert.Equal(0.3, reqCm.BaseHeight, 6);

            // UNITS dialog changing INSUNITS to Inches syncs RASTERVARIABLES 72 to Inch (5)
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "UNITS")
                {
                    var request = (CadUnitsRequest)e.Payload;
                    request.InsertionUnits = DxfUnits.Inches;
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "UNITS");
            Assert.Equal(DxfUnits.Inches, document.Database.Insunits);
            Assert.Equal(DxfUnit.Inch, DxfRasterVariables.GetRasterVariables(document.Database).UserScale);
            var reqIn = new CadAttachRequest(document, CadAttachKind.Image) { FileName = tif };
            Assert.Equal(DxfUnits.Inches, reqIn.Units);

            // Legacy saved drawing (INSUNITS=4, RASTERVARIABLES 72=0) with a 4x3 mm image:
            // AutoCAD 2021 (pe.utf8.txt:36-122) syncs 72 to Millimeter (1) on open, reads Scale 1.0000,
            // and reports Width: 4, Height: 3, Millimeters for the next attach.
            CadDocument legacySource = MetricHost();
            CadCommandSession legacyBuild = Session(legacySource);
            Run(legacyBuild, "-IMAGE", "A", "leg=" + tif, "0,0", "1", "0");
            DxfRasterVariables.GetRasterVariables(legacySource.Database).UserScale = DxfUnit.None;
            string legacyPath = Path.Combine(_folder, "legacy72zero.dxf");
            legacySource.Database.Save(legacyPath);

            CadDocument reopened = CadDocument.Open(legacyPath);
            Assert.Equal(DxfUnits.Millimeters, reopened.Database.Insunits);
            Assert.Equal(DxfUnit.Millimeter, DxfRasterVariables.GetRasterVariables(reopened.Database).UserScale);
            DxfRasterImage imgLegacy = Assert.Single(All<DxfRasterImage>(reopened.ModelSpace));
            Assert.Equal(1.0, CadProperties.ImageScale(reopened.Database, imgLegacy), 6);

            var reqLegacy = new CadAttachRequest(reopened, CadAttachKind.Image) { FileName = tif };
            Assert.Equal(DxfUnits.Millimeters, reqLegacy.Units);
            Assert.True(reqLegacy.HasResolution);
            Assert.Equal(4.0, reqLegacy.BaseWidth, 6);
            Assert.Equal(3.0, reqLegacy.BaseHeight, 6);

            CadCommandSession reopenedSession = Session(reopened);
            Run(reopenedSession, "-IMAGE", "A", "t2=" + tif, "20,0", "1", "0");
            Assert.Contains("Base image size: Width: 4, Height: 3, Millimeters", reopenedSession.History);
            DxfRasterImage imgSecond = All<DxfRasterImage>(reopened.ModelSpace).Last();
            Assert.Equal(4.0, imgSecond.Width, 6);
            Assert.Equal(3.0, imgSecond.Height, 6);
            Assert.Equal(1.0, CadProperties.ImageScale(reopened.Database, imgSecond), 6);
        }

        [Fact]
        public void Row3_InsertOfDrawingWithImage_SyncsRasterVariables72ToInsunits_AndMatchesAutoCadScaleAndBaseSize()
        {
            string tif = Tiff254("t254.tif");

            // Source drawing containing a 4x3 mm raster image (AutoCAD 2021 pb.utf8.txt:43-144)
            CadDocument source = MetricHost();
            CadCommandSession sourceSession = Session(source);
            Run(sourceSession, "-IMAGE", "A", "t254=" + tif, "0,0", "1", "0");
            string sourcePath = Path.Combine(_folder, "src_img.dxf");
            source.Database.Save(sourcePath);

            // Target metric drawing has no ACAD_IMAGE_VARS yet
            CadDocument target = MetricHost();
            Assert.False(target.Database.NamedObjectsDictionary.Contains("ACAD_IMAGE_VARS"));
            CadCommandSession targetSession = Session(target);

            Run(targetSession, "-INSERT", sourcePath, "0,0", "1", "1", "0");
            Assert.True(target.Database.NamedObjectsDictionary.Contains("ACAD_IMAGE_VARS"));
            Assert.Equal(DxfUnit.Millimeter, DxfRasterVariables.GetRasterVariables(target.Database).UserScale);

            DxfBlockReference inserted = Assert.Single(All<DxfBlockReference>(target.ModelSpace));
            Run(targetSession, "EXPLODE", new[] { inserted.Handle }, Enter);
            DxfRasterImage exploded = Assert.Single(All<DxfRasterImage>(target.ModelSpace));
            Assert.Equal(1.0, CadProperties.ImageScale(target.Database, exploded), 6);

            Run(targetSession, "-IMAGE", "A", "t254b=" + tif, "50,0", "1", "0");
            Assert.Contains("Base image size: Width: 4, Height: 3, Millimeters", targetSession.History);
            Assert.Equal(DxfUnit.Millimeter, DxfRasterVariables.GetRasterVariables(target.Database).UserScale);
        }

        [Fact]
        public void Row3_ImageAttach_RemembersLast_ReattachesByDefinitionName_AndLoopsOnInvalidInput()
        {
            string png = RedPng("sample.png", 200, 100);
            string other = RedPng("other.png", 200, 100);
            string notes = Path.Combine(_folder, "notes.txt");
            File.WriteAllText(notes, "not an image");

            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);

            // First attach with alias tr1
            Run(session, "-IMAGE", "A", "tr1=" + png, "0,0", "20", "0");
            Assert.Single(All<DxfRasterImage>(document.ModelSpace));

            // Second attach offers <tr1>; Enter re-attaches tr1
            Run(session, "-IMAGE", "A");
            Assert.Equal("Enter image file name to attach <tr1>:", session.PromptText);
            Run(session, Enter, "30,0", "20", "0");
            Assert.Equal(2, All<DxfRasterImage>(document.ModelSpace).Count);

            // Missing file, invalid file, duplicate alias all loop at Enter image file name to attach <tr1>:
            Run(session, "-IMAGE", "A", "no_such_image.png");
            Assert.Contains("Image not found.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter image file name to attach <tr1>:", session.PromptText);

            Run(session, notes);
            Assert.Contains("Invalid or unsupported image file.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter image file name to attach <tr1>:", session.PromptText);

            Run(session, "tr1=" + other);
            Assert.Contains(
                "Warning: The image name tr1 is already in use. Use the syntax <imagename>=<filename>.",
                session.History
            );
            Assert.Contains("*Invalid*", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter image file name to attach <tr1>:", session.PromptText);

            // Typing existing definition name tr1 succeeds and reuses the IMAGEDEF
            Run(session, "tr1", "60,0", "20", "0");
            Assert.False(session.IsRunning);
            List<DxfRasterImage> all = All<DxfRasterImage>(document.ModelSpace);
            Assert.Equal(3, all.Count);
            Assert.All(all, img => Assert.Equal(all[0].ImageDef.Handle, img.ImageDef.Handle));

            // Detaching tr1 clears <last> default
            Run(session, "-IMAGE", "D", "tr1");
            Run(session, "-IMAGE", "A");
            Assert.Equal("Enter image file name to attach:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Row6_ImageClip_RepromptsNonImage_AcceptsOpenArcHeavyPolyline_ClampsPixels_AndAllowsSelfIntersectingPolygon()
        {
            string png = RedPng("clip.png", 200, 100);
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            Run(session, "-IMAGE", "A", "ic1=" + png, "0,50", "100", "0");
            DxfRasterImage ic1 = Assert.Single(All<DxfRasterImage>(document.ModelSpace));

            Run(session, "-IMAGE", "A", "ic1", "150,0", "100", "30");
            DxfRasterImage ic2 = All<DxfRasterImage>(document.ModelSpace).Last();

            Run(session, "LINE", P(0, 0), P(10, 10), Enter);
            string lineHandle = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;

            // (b) Picking non-image at "Select image to clip:" re-prompts without exiting
            Run(session, "IMAGECLIP", new[] { lineHandle });
            Assert.True(session.IsRunning);
            Assert.Equal("Select image to clip:", session.PromptText);
            Assert.DoesNotContain("Object selected is not an image.", session.History);
            Run(session, Esc);

            // (a) Select polyline: open polyline, arc polyline, heavy 2D polyline accepted; non-polyline & 2-vertex re-prompt
            var openPl = new DxfPolyline { Closed = false };
            openPl.AddVertexAt(0, P(10, 60), 0, 0, 0);
            openPl.AddVertexAt(1, P(80, 60), 0, 0, 0);
            openPl.AddVertexAt(2, P(80, 90), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(openPl);

            var arcPl = new DxfPolyline { Closed = true };
            arcPl.AddVertexAt(0, P(10, 60), 0.5, 0, 0);
            arcPl.AddVertexAt(1, P(80, 60), 0, 0, 0);
            arcPl.AddVertexAt(2, P(45, 90), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(arcPl);

            var heavyPl = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[] { new GeoPoint3(10, 60, 0), new GeoPoint3(80, 60, 0), new GeoPoint3(80, 90, 0) },
                0.0,
                true,
                0.0,
                0.0,
                null
            );
            document.Database.ModelSpace.AppendEntity(heavyPl);

            var twoVertexPl = new DxfPolyline { Closed = false };
            twoVertexPl.AddVertexAt(0, P(10, 60), 0, 0, 0);
            twoVertexPl.AddVertexAt(1, P(80, 60), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(twoVertexPl);
            document.Regen();

            Run(session, "IMAGECLIP", new[] { ic1.Handle }, "N", "S", new[] { lineHandle });
            Assert.True(session.IsRunning);
            Assert.Equal("Select polyline:", session.PromptText);

            Run(session, (object)new[] { twoVertexPl.Handle });
            Assert.True(session.IsRunning);
            Assert.Contains("Invalid clipping boundary.", session.History);
            Assert.Equal("Select polyline:", session.PromptText);

            Run(session, (object)new[] { openPl.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Poly, ic1.ClipBoundaryType);
            Assert.Equal(4, ic1.GetClipBoundary().Count);

            Run(session, "IMAGECLIP", new[] { ic1.Handle }, "N", "Y", "S", new[] { arcPl.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Poly, ic1.ClipBoundaryType);
            Assert.Equal(4, ic1.GetClipBoundary().Count);

            Run(session, "IMAGECLIP", new[] { ic1.Handle }, "N", "Y", "S", new[] { heavyPl.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Poly, ic1.ClipBoundaryType);
            Assert.Equal(4, ic1.GetClipBoundary().Count);

            // (c) Rectangular clamps pixel coordinates to [-0.5, width-0.5] x [-0.5, height-0.5] on rotated image
            // AutoCAD 2021 (02-image-clip-adjust:421-422): (26.8205, 92.1795) and (160.744, 99.5)
            Run(session, "IMAGECLIP", new[] { ic2.Handle }, "N", "R", P(160, 10), P(220, 40));
            Assert.False(session.IsRunning);
            IReadOnlyList<GeoPoint2> clamped = ic2.GetClipBoundary();
            Assert.True(Math.Abs(clamped.Max(p => p.Y) - 99.5) <= Tol.EqualPoint);
            Assert.True(Math.Abs(clamped.Min(p => p.X) - 26.8205) <= 0.01);
            Assert.True(Math.Abs(clamped.Max(p => p.X) - 160.744) <= 0.01);

            // Both corners outside on same side clamp to zero size -> refused and re-prompts opposite corner
            Run(session, "IMAGECLIP", new[] { ic1.Handle }, "N", "Y", "R", P(-50, 30), P(-10, 45));
            Assert.True(session.IsRunning);
            Assert.Contains("Zero size rectangular clipping boundary is not allowed.", session.History);
            Assert.Contains("Specify opposite corner point", session.PromptText);
            Run(session, Esc);

            // (d) Polygonal allows self-intersecting bow-tie (AutoCAD 06a:574-620)
            Run(
                session,
                "IMAGECLIP",
                new[] { ic1.Handle },
                "N",
                "Y",
                "P",
                P(10, 60),
                P(80, 90),
                P(80, 60),
                P(10, 90),
                Enter
            );
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Poly, ic1.ClipBoundaryType);
            Assert.Equal(5, ic1.GetClipBoundary().Count);

            // Polygonal outside image bounds clamps each vertex to [-0.5, width-0.5] x [-0.5, height-0.5] (probe3:491-495)
            Run(session, "IMAGECLIP", new[] { ic1.Handle }, "N", "Y", "P", P(-20, 40), P(120, 40), P(50, 120), Enter);
            Assert.False(session.IsRunning);
            IReadOnlyList<GeoPoint2> polyClamped = ic1.GetClipBoundary();
            Assert.Equal(4, polyClamped.Count);
            AssertPointNear(P(-0.5, 99.5), polyClamped[0]);
            AssertPointNear(P(199.5, 99.5), polyClamped[1]);
            AssertPointNear(P(99.5, -0.5), polyClamped[2]);

            // Select polyline extending outside image clips polygon to [-0.5, width-0.5] x [-0.5, height-0.5]
            // in AutoCAD 2021's exact vertex order (probe4:236-243, im57a-acad/probe1:104-111).
            var outPl = new DxfPolyline { Closed = true };
            outPl.AddVertexAt(0, P(-20, 40), 0, 0, 0);
            outPl.AddVertexAt(1, P(120, 40), 0, 0, 0);
            outPl.AddVertexAt(2, P(50, 120), 0, 0, 0);
            document.Database.ModelSpace.AppendEntity(outPl);
            document.Regen();
            Run(session, "IMAGECLIP", new[] { ic1.Handle }, "N", "Y", "S", new[] { outPl.Handle });
            Assert.False(session.IsRunning);
            IReadOnlyList<GeoPoint2> spolyClipped = ic1.GetClipBoundary();
            GeoPoint2[] expectedTriangle =
            {
                P(-0.5, 516.5 / 7.0),
                P(-0.5, 99.5),
                P(199.5, 99.5),
                P(199.5, 516.5 / 7.0),
                P(134.5, -0.5),
                P(64.5, -0.5),
                P(-0.5, 516.5 / 7.0),
            };
            Assert.Equal(expectedTriangle.Length, spolyClipped.Count);

            for (int i = 0; i < expectedTriangle.Length; i++)
            {
                AssertPointNear(expectedTriangle[i], spolyClipped[i]);
            }
        }

        [Fact]
        public void ImageClip_SelectPolyline_MatchesAutoCadVertexOrderAcrossShapesAndWindings()
        {
            string png = RedPng("clip_order.png", 200, 100);
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            Run(session, "-IMAGE", "A", "ord=" + png, "0,0", "100", "0");
            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));

            void AssertClipOrder(bool hasOldBoundary, GeoPoint2[] worldVertices, GeoPoint2[] expectedPixels)
            {
                var pl = new DxfPolyline { Closed = true };

                for (int i = 0; i < worldVertices.Length; i++)
                {
                    pl.AddVertexAt(i, worldVertices[i], 0, 0, 0);
                }

                document.Database.ModelSpace.AppendEntity(pl);
                document.Regen();

                if (hasOldBoundary)
                {
                    Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "Y", "S", new[] { pl.Handle });
                }
                else
                {
                    Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "S", new[] { pl.Handle });
                }

                Assert.False(session.IsRunning);
                IReadOnlyList<GeoPoint2> actual = image.GetClipBoundary();
                Assert.Equal(expectedPixels.Length, actual.Count);

                for (int i = 0; i < expectedPixels.Length; i++)
                {
                    AssertPointNear(expectedPixels[i], actual[i]);
                }
            }

            // Clockwise triangle partly outside (im57a-acad/probe1:161-167): preserves CW winding and starts at (-0.5, 99.5).
            AssertClipOrder(
                false,
                new[] { P(-20, -10), P(50, 70), P(120, -10) },
                new[]
                {
                    P(-0.5, 99.5),
                    P(-0.5, 516.5 / 7.0),
                    P(64.5, -0.5),
                    P(134.5, -0.5),
                    P(199.5, 516.5 / 7.0),
                    P(199.5, 99.5),
                    P(-0.5, 99.5),
                }
            );

            // Square partly outside on right and top, starting inside (im57a-acad/probe1:331-335): keeps start vertex first.
            AssertClipOrder(
                true,
                new[] { P(50, 20), P(120, 20), P(120, 70), P(50, 70) },
                new[] { P(99.5, 59.5), P(199.5, 59.5), P(199.5, -0.5), P(99.5, -0.5), P(99.5, 59.5) }
            );

            // Same square reversed (CW), starting inside (im57a-acad/probe1:387-391): preserves CW winding and start vertex.
            AssertClipOrder(
                true,
                new[] { P(50, 20), P(50, 70), P(120, 70), P(120, 20) },
                new[] { P(99.5, 59.5), P(99.5, -0.5), P(199.5, -0.5), P(199.5, 59.5), P(99.5, 59.5) }
            );

            // Square partly outside on left and bottom, starting outside (im57a-acad/probe1:443-447).
            AssertClipOrder(
                true,
                new[] { P(-20, -10), P(50, -10), P(50, 30), P(-20, 30) },
                new[] { P(-0.5, 99.5), P(99.5, 99.5), P(99.5, 39.5), P(-0.5, 39.5), P(-0.5, 99.5) }
            );

            // Square crossing only bottom edge with v0,v1 outside and v2,v3 inside (im57a-acad/probe1b:194-198).
            AssertClipOrder(
                true,
                new[] { P(20, -10), P(80, -10), P(80, 30), P(20, 30) },
                new[] { P(39.5, 99.5), P(159.5, 99.5), P(159.5, 39.5), P(39.5, 39.5), P(39.5, 99.5) }
            );

            // Polyline wholly inside, starting at a non-extreme vertex, CCW then CW (im57a-acad/probe1b:298-303, 352-357).
            AssertClipOrder(
                true,
                new[] { P(60, 25), P(80, 10), P(80, 40), P(20, 40), P(20, 10) },
                new[] { P(119.5, 49.5), P(159.5, 79.5), P(159.5, 19.5), P(39.5, 19.5), P(39.5, 79.5), P(119.5, 49.5) }
            );
            AssertClipOrder(
                true,
                new[] { P(60, 25), P(20, 10), P(20, 40), P(80, 40), P(80, 10) },
                new[] { P(119.5, 49.5), P(39.5, 79.5), P(39.5, 19.5), P(159.5, 19.5), P(159.5, 79.5), P(119.5, 49.5) }
            );

            // Diamond crossing all four image edges, CCW then CW (im57a-acad/probe1b:458-466, 513-521).
            AssertClipOrder(
                true,
                new[] { P(-10, 20), P(50, -10), P(110, 20), P(50, 60) },
                new[]
                {
                    P(-0.5, 277.0 / 6.0),
                    P(-0.5, 69.5),
                    P(59.5, 99.5),
                    P(139.5, 99.5),
                    P(199.5, 69.5),
                    P(199.5, 277.0 / 6.0),
                    P(129.5, -0.5),
                    P(69.5, -0.5),
                    P(-0.5, 277.0 / 6.0),
                }
            );
            AssertClipOrder(
                true,
                new[] { P(-10, 20), P(50, 60), P(110, 20), P(50, -10) },
                new[]
                {
                    P(-0.5, 69.5),
                    P(-0.5, 277.0 / 6.0),
                    P(69.5, -0.5),
                    P(129.5, -0.5),
                    P(199.5, 277.0 / 6.0),
                    P(199.5, 69.5),
                    P(139.5, 99.5),
                    P(59.5, 99.5),
                    P(-0.5, 69.5),
                }
            );

            // Closing edge wholly outside bottom, crossing X from < minX to > maxX (im57a-acad/probe1:267-280, 04_TRI_CCW_SHIFT2).
            AssertClipOrder(
                true,
                new[] { P(120, -10), P(50, 70), P(-20, -10) },
                new[]
                {
                    P(-0.5, 99.5),
                    P(199.5, 99.5),
                    P(199.5, 516.5 / 7.0),
                    P(134.5, -0.5),
                    P(64.5, -0.5),
                    P(-0.5, 516.5 / 7.0),
                    P(-0.5, 99.5),
                }
            );

            // Closing edge wholly outside left, crossing world-up Y from < min to > max (im57a-acad/probe1e:142-152, 2_TRI_LEFT_TL).
            AssertClipOrder(
                true,
                new[] { P(-20, 60), P(120, 25), P(-20, -10) },
                new[]
                {
                    P(-0.5, 99.5),
                    P(-0.5, -0.5),
                    P(39.5, -0.5),
                    P(199.5, 39.5),
                    P(199.5, 59.5),
                    P(39.5, 99.5),
                    P(-0.5, 99.5),
                }
            );

            // Rectangular polyline whose closing edge spans bottom from < minX to > maxX (im57a-acad/probe1e:356-364, 6_RECT_BOT_BR).
            AssertClipOrder(
                true,
                new[] { P(120, -10), P(120, 30), P(-20, 30), P(-20, -10) },
                new[] { P(-0.5, 99.5), P(199.5, 99.5), P(199.5, 39.5), P(-0.5, 39.5), P(-0.5, 99.5) }
            );
        }

        [Fact]
        public void ImageClip_SelectPolyline_StoresInsideAxisAlignedRectAsTwoPoints()
        {
            string png = RedPng("clip_rect_in.png", 200, 100);
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            Run(session, "-IMAGE", "A", "ri=" + png, "0,0", "100", "0");
            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));

            DxfPolyline MakePoly(bool closed, params GeoPoint2[] pts)
            {
                var pl = new DxfPolyline { Closed = closed };

                for (int i = 0; i < pts.Length; i++)
                {
                    pl.AddVertexAt(i, pts[i], 0, 0, 0);
                }

                document.Database.ModelSpace.AppendEntity(pl);
                return pl;
            }

            // 1. Axis-aligned rectangle wholly inside image (CCW from BL) -> stored as Rectangle (71=1, 91=2) (probe1:493-500).
            DxfPolyline rectInCcw = MakePoly(true, P(20, 10), P(80, 10), P(80, 40), P(20, 40));
            // 2. Axis-aligned rectangle wholly inside starting at TR -> keeps pick order (159.5, 19.5) then (39.5, 79.5) (probe1:599-606).
            DxfPolyline rectInTr = MakePoly(true, P(80, 40), P(20, 40), P(20, 10), P(80, 10));
            // 3. Open 4-vertex axis-aligned rectangle wholly inside -> also stored as Rectangle (71=1, 91=2) (probe3:398-406).
            DxfPolyline rectOpen = MakePoly(false, P(20, 10), P(80, 10), P(80, 40), P(20, 40));
            // 4. Rotated 45-deg diamond wholly inside -> stays Poly (71=2, 91=5) (probe3:342-352).
            DxfPolyline diamond45 = MakePoly(true, P(50, 10), P(70, 25), P(50, 40), P(30, 25));
            document.Regen();

            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "S", new[] { rectInCcw.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Rectangle, image.ClipBoundaryType);
            List<GeoPoint2> rawCcw = SavedImageClipPoints(document, "rect_ccw.dxf");
            Assert.Equal(2, rawCcw.Count);
            AssertPointNear(P(39.5, 79.5), rawCcw[0]);
            AssertPointNear(P(159.5, 19.5), rawCcw[1]);

            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "Y", "S", new[] { rectInTr.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Rectangle, image.ClipBoundaryType);
            List<GeoPoint2> rawTr = SavedImageClipPoints(document, "rect_tr.dxf");
            Assert.Equal(2, rawTr.Count);
            AssertPointNear(P(159.5, 19.5), rawTr[0]);
            AssertPointNear(P(39.5, 79.5), rawTr[1]);

            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "Y", "S", new[] { rectOpen.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Rectangle, image.ClipBoundaryType);
            Assert.Equal(2, SavedImageClipPoints(document, "rect_open.dxf").Count);

            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "Y", "S", new[] { diamond45.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Poly, image.ClipBoundaryType);
            Assert.Equal(5, SavedImageClipPoints(document, "diamond45.dxf").Count);
        }

        [Fact]
        public void ImageClip_SelectPolyline_RefusesEnclosingAndDisjointPolylineAndKeepsOldBoundary()
        {
            string png = RedPng("clip_over.png", 200, 100);
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            Run(session, "-IMAGE", "A", "ov=" + png, "0,0", "100", "0");
            DxfRasterImage image = Assert.Single(All<DxfRasterImage>(document.ModelSpace));

            DxfPolyline MakePoly(params GeoPoint2[] pts)
            {
                var pl = new DxfPolyline { Closed = true };

                for (int i = 0; i < pts.Length; i++)
                {
                    pl.AddVertexAt(i, pts[i], 0, 0, 0);
                }

                document.Database.ModelSpace.AppendEntity(pl);
                return pl;
            }

            // Enclosing polyline (probe1:650-651, probe3:105-106) and disjoint polyline (probe3:223-224).
            DxfPolyline oversize = MakePoly(P(-10, -10), P(110, -10), P(110, 60), P(-10, 60));
            DxfPolyline disjoint = MakePoly(P(200, 200), P(250, 200), P(250, 250), P(200, 250));
            document.Regen();

            // Establish an existing rectangular clip boundary first.
            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "R", P(20, 10), P(80, 40));
            Assert.False(session.IsRunning);
            Assert.Equal(DxfClipBoundaryType.Rectangle, image.ClipBoundaryType);
            List<GeoPoint2> beforePts = SavedImageClipPoints(document, "before_over.dxf");
            Assert.Equal(2, beforePts.Count);

            int beforeOver = session.History.Count;
            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "Y", "S", new[] { oversize.Handle });
            Assert.True(session.IsRunning);
            Assert.Equal("Select polyline:", session.PromptText);
            Assert.Contains("New clip boundary entirely outside image extents.", session.History.Skip(beforeOver));
            Assert.Contains("Old boundary restored.", session.History.Skip(beforeOver));
            Run(session, Esc);
            Assert.Equal(DxfClipBoundaryType.Rectangle, image.ClipBoundaryType);
            List<GeoPoint2> afterOver = SavedImageClipPoints(document, "after_over.dxf");
            Assert.Equal(2, afterOver.Count);
            AssertPointNear(beforePts[0], afterOver[0]);
            AssertPointNear(beforePts[1], afterOver[1]);

            int beforeDisj = session.History.Count;
            Run(session, "IMAGECLIP", new[] { image.Handle }, "N", "Y", "S", new[] { disjoint.Handle });
            Assert.True(session.IsRunning);
            Assert.Equal("Select polyline:", session.PromptText);
            Assert.Contains("New clip boundary entirely outside image extents.", session.History.Skip(beforeDisj));
            Assert.Contains("Old boundary restored.", session.History.Skip(beforeDisj));
            Run(session, Esc);
            Assert.Equal(DxfClipBoundaryType.Rectangle, image.ClipBoundaryType);
            List<GeoPoint2> afterDisj = SavedImageClipPoints(document, "after_disj.dxf");
            Assert.Equal(2, afterDisj.Count);
            AssertPointNear(beforePts[0], afterDisj[0]);
            AssertPointNear(beforePts[1], afterDisj[1]);
        }

        private List<GeoPoint2> SavedImageClipPoints(CadDocument document, string fileName)
        {
            string path = Path.Combine(_folder, fileName);
            document.Database.Save(path);
            string[] lines = File.ReadAllLines(path);
            var result = new List<GeoPoint2>();
            bool inImage = false;
            double? x = null;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();
                string val = lines[i + 1].Trim();

                if (code == "0")
                {
                    inImage = val == "IMAGE";
                    x = null;
                    continue;
                }

                if (!inImage)
                {
                    continue;
                }

                if (code == "14")
                {
                    x = double.Parse(val, CultureInfo.InvariantCulture);
                }
                else if (code == "24" && x.HasValue)
                {
                    result.Add(new GeoPoint2(x.Value, double.Parse(val, CultureInfo.InvariantCulture)));
                    x = null;
                }
            }

            return result;
        }

        [Fact]
        public void Row10_Transparency_DefaultsToOnForMultipleImages_EvenWhenAllOff()
        {
            string png = RedPng("tr.png", 200, 100);
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            Run(session, "-IMAGE", "A", "t1=" + png, "0,0", "20", "0");
            Run(session, "-IMAGE", "A", "t1", "30,0", "20", "0");
            List<DxfRasterImage> images = All<DxfRasterImage>(document.ModelSpace);
            Assert.Equal(2, images.Count);
            Assert.All(images, i => Assert.False(i.ImageTransparency));

            // Single image OFF -> <OFF>
            Run(session, "TRANSPARENCY", new[] { images[0].Handle }, Enter);
            Assert.Equal("Enter transparency mode [ON/OFF] <OFF>:", session.PromptText);
            Run(session, Esc);

            // Two images both OFF -> <ON> (AutoCAD 2021 06c-clean:92-104)
            Run(session, "TRANSPARENCY", new[] { images[0].Handle, images[1].Handle }, Enter);
            Assert.Equal("Enter transparency mode [ON/OFF] <ON>:", session.PromptText);
            Run(session, "ON");
            Assert.All(images, i => Assert.True(i.ImageTransparency));

            // Two images both ON -> <ON> (AutoCAD 2021 probe2:464-476)
            Run(session, "TRANSPARENCY", new[] { images[0].Handle, images[1].Handle }, Enter);
            Assert.Equal("Enter transparency mode [ON/OFF] <ON>:", session.PromptText);
            Run(session, "OFF");
            Assert.All(images, i => Assert.False(i.ImageTransparency));
        }

        [Fact]
        public void Row10_XClip_ReportsIneligibleImmediately_BreaksMainPromptLine_AndPrefixesClipdepthError()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(-50, 0), P(-10, 0), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "REC", P(0, 0), P(100, 80));
            string rect = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "-BLOCK", "BLK1", P(0, 0), new[] { rect }, Enter);
            Run(session, "-INSERT", "BLK1", P(0, 0), "1", "1", "0");
            string blockRef = Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle;

            // Picking an ineligible line reports "1 was ineligible for clipping." immediately while still at Select objects:
            Run(session, "XCLIP", new[] { line });
            Assert.True(session.IsRunning);
            Assert.Equal("Select objects:", session.PromptText);
            Assert.Equal("1 was ineligible for clipping.", session.History.Last());

            // Now pick the block reference and press Enter -> main prompt breaks line before keywords
            Run(session, new[] { blockRef }, Enter);
            Assert.Equal(
                "Enter clipping option\n[ON/OFF/Clipdepth/Delete/generate Polyline/New boundary] <New>:",
                session.PromptText
            );
            Run(session, "N", "R", P(10, 10), P(80, 60));

            // Clipdepth front behind back includes "Error: " prefix (AutoCAD 2021 05-xclip-draworder:507)
            Run(session, "XCLIP", new[] { blockRef }, Enter, "C", "D", "-10", "D", "5");
            Assert.Equal(
                "Error: Front clipping plane behind back clipping plane.  Clipdepth not applied.",
                session.History.Last()
            );
        }

        [Fact]
        public void Row10_XClip_InteractiveSelection_LeavesOutBlockReferenceOutsideActiveRefEditWorkingSet()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "REC", P(0, 0), P(20, 10));
            string r1 = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "-BLOCK", "BLK1", P(0, 0), new[] { r1 }, Enter);
            Run(session, "-INSERT", "BLK1", P(0, 0), "1", "1", "0");
            Run(session, "-INSERT", "BLK1", P(200, 0), "1", "1", "0");
            List<DxfBlockReference> refs = All<DxfBlockReference>(document.ModelSpace);
            Assert.Equal(2, refs.Count);
            string insideRef = refs[0].Handle;
            string outsideRef = refs[1].Handle;

            // Open REFEDIT on the first reference so the second reference lies outside the active working set
            Run(session, "REFEDIT", new[] { insideRef }, Enter);
            Assert.NotNull(document.RefEdit);

            // Interactive XCLIP selection must leave out the locked outside block reference
            int before = session.History.Count;
            Run(session, "XCLIP", new[] { outsideRef }, Enter);
            Assert.False(session.IsRunning);
            string[] xclipLines = session.History.Skip(before).ToArray();
            Assert.Equal("None found.", xclipLines.Last());
            Assert.DoesNotContain(xclipLines, line => line.Contains("was on a locked layer."));
            Assert.DoesNotContain(xclipLines, line => line.Contains("ineligible for clipping."));
        }
    }
}
