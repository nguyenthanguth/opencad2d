using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for audit53 rows 4, 5, 7, 8, 9 and 11 against AutoCAD 2021:
    /// FRAME with WIPEOUTFRAME, PDFCLIP, -PDFADJUST/PDFADJUST, WIPEOUT and frame regeneration messages,
    /// missing/unloaded image frame IsNotPlotted, REFPATHTYPE/IMAGEHLT/UOSNAP, and -PDFATTACH base image size units.
    /// </summary>
    public sealed class Audit53ImagePdfWipeoutTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "oc2d-im53b-" + Guid.NewGuid().ToString("N")
        );

        public Audit53ImagePdfWipeoutTests()
        {
            Directory.CreateDirectory(_folder);
            CadPdfCache.Clear();
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_folder))
                {
                    Directory.Delete(_folder, true);
                }
            }
            catch (IOException)
            {
                // A file still held is left for the system to clear.
            }
        }

        private string SamplePdf(string name = "sample.pdf")
        {
            var file = new PdfTestFile();
            int pages = file.Reserve();
            int content = file.AddStream(string.Empty, "1 0 0 rg 20 20 100 50 re f 0 0 1 RG 2 w 10 10 m 190 90 l S");
            int page = file.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 200 100] /Contents " + content + " 0 R >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = file.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");
            string path = Path.Combine(_folder, name);
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        private CadDocument MetricHost(string name = "host.dxf")
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, name);
            database.Save(path);
            return CadDocument.Open(path);
        }

        private static DxfPdfUnderlay AttachPdf(
            CadDocument document,
            CadCommandSession session,
            string pdf,
            string at = "0,0",
            string scale = "1",
            string rotation = "0"
        )
        {
            Run(session, "-PDFATTACH", pdf, "1", at, scale, rotation);
            return All<DxfPdfUnderlay>(document.ModelSpace).Last();
        }

        private static void AssertPointNear(GeoPoint2 expected, GeoPoint2 actual, Tolerance tolerance)
        {
            Assert.True(
                actual.IsEqualTo(expected, tolerance),
                "Expected (" + expected.X + ", " + expected.Y + ") but got (" + actual.X + ", " + actual.Y + ")."
            );
        }

        [Fact]
        public void Row04_Frame_ReadsAndWritesWipeoutFrame_AndUndoRestoresAllFour()
        {
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            object Var(string name) => session.Editor.GetVariable(name);

            Run(session, "FRAME", "0");
            Assert.Equal(0, Var("FRAME"));
            Assert.Equal(0, Var("IMAGEFRAME"));
            Assert.Equal(0, Var("PDFFRAME"));
            Assert.Equal(0, Var("XCLIPFRAME"));
            Assert.Equal(0, Var("WIPEOUTFRAME"));

            // Changing only WIPEOUTFRAME makes FRAME read 3 (mixed), matching AutoCAD 2021.
            Run(session, "WIPEOUTFRAME", "2");
            Assert.Equal(2, Var("WIPEOUTFRAME"));
            Assert.Equal(3, Var("FRAME"));

            Run(session, "FRAME", "2");
            Assert.Equal(2, Var("FRAME"));
            Assert.Equal(2, Var("IMAGEFRAME"));
            Assert.Equal(2, Var("PDFFRAME"));
            Assert.Equal(2, Var("XCLIPFRAME"));
            Assert.Equal(2, Var("WIPEOUTFRAME"));

            Run(session, "FRAME", "1");
            Assert.Equal(1, Var("FRAME"));
            Assert.Equal(1, Var("WIPEOUTFRAME"));

            // Undo of FRAME restores WIPEOUTFRAME (including mode 2) alongside the other three.
            Run(session, "WIPEOUTFRAME", "2");
            Assert.Equal(3, Var("FRAME"));
            Run(session, "FRAME", "0");
            Assert.Equal(0, Var("WIPEOUTFRAME"));
            Assert.True(document.Undo());
            Assert.Equal(2, Var("WIPEOUTFRAME"));
            Assert.Equal(1, Var("IMAGEFRAME"));
            Assert.Equal(1, Var("PDFFRAME"));
            Assert.Equal(1, Var("XCLIPFRAME"));
            Assert.Equal(3, Var("FRAME"));
        }

        [Fact]
        public void Row05a_PdfClip_RectangularOnRotatedUnderlay_StoresTwoPageAlignedCorners()
        {
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            DxfPdfUnderlay underlay = AttachPdf(document, session, SamplePdf(), "20,0", "1", "30");

            Run(session, "PDFCLIP", new[] { underlay.Handle }, "N", "R", "20.5,0.5", "22.0,1.5");
            Assert.False(session.IsRunning);

            underlay = All<DxfPdfUnderlay>(document.ModelSpace).Single();
            IReadOnlyList<GeoPoint2> boundary = underlay.GetClipBoundary();
            Assert.Equal(2, boundary.Count);

            // AutoCAD 2021 measured values for 30-deg rotated underlay at (20,0) with corners (20.5,0.5) and (22.0,1.5).
            var tol = new Tolerance(1E-5, 1E-5);
            AssertPointNear(new GeoPoint2(0.683012702, 0.299038106), boundary[0], tol);
            AssertPointNear(new GeoPoint2(2.482050808, 0.183012702), boundary[1], tol);

            // Zero-width rectangle in page space is rejected with AutoCAD 2021's message.
            Run(session, "PDFCLIP", new[] { underlay.Handle }, "N", "Y", "R", "20.5,0.5", "20.5,0.5");
            Assert.Contains("Invalid clipping boundary.", session.History);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void Row05b_PdfClip_SelectPolyline_AcceptsOpenArcAndHeavy2dPolylines()
        {
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            DxfPdfUnderlay underlay = AttachPdf(document, session, SamplePdf(), "0,0", "1", "0");

            // 1. Open lightweight polyline
            var openPoly = new DxfPolyline { Closed = false };
            openPoly.AddVertexAt(0, new GeoPoint2(0.5, 0.2), 0.0, 0.0, 0.0);
            openPoly.AddVertexAt(1, new GeoPoint2(2.0, 0.2), 0.0, 0.0, 0.0);
            openPoly.AddVertexAt(2, new GeoPoint2(2.0, 1.0), 0.0, 0.0, 0.0);
            document.ApplyEdit("Add open poly", null, s => s.Append(document.ModelSpace, openPoly));

            Run(session, "PDFCLIP", new[] { underlay.Handle }, "N", "S", new[] { openPoly.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(3, All<DxfPdfUnderlay>(document.ModelSpace).Single().GetClipBoundary().Count);

            // 2. Closed lightweight polyline with an arc segment (AutoCAD takes its vertices)
            var arcPoly = new DxfPolyline { Closed = true };
            arcPoly.AddVertexAt(0, new GeoPoint2(0.5, 0.2), 0.0, 0.0, 0.0);
            arcPoly.AddVertexAt(1, new GeoPoint2(2.0, 0.2), 2.41421, 0.0, 0.0);
            arcPoly.AddVertexAt(2, new GeoPoint2(1.2, 1.0), 0.0, 0.0, 0.0);
            document.ApplyEdit("Add arc poly", null, s => s.Append(document.ModelSpace, arcPoly));

            Run(session, "PDFCLIP", new[] { underlay.Handle }, "N", "Y", "S", new[] { arcPoly.Handle });
            Assert.False(session.IsRunning);
            var tol = new Tolerance(1E-6, 1E-6);
            IReadOnlyList<GeoPoint2> arcBoundary = All<DxfPdfUnderlay>(document.ModelSpace).Single().GetClipBoundary();
            Assert.Equal(3, arcBoundary.Count);
            AssertPointNear(new GeoPoint2(0.5, 0.2), arcBoundary[0], tol);
            AssertPointNear(new GeoPoint2(2.0, 0.2), arcBoundary[1], tol);
            AssertPointNear(new GeoPoint2(1.2, 1.0), arcBoundary[2], tol);

            // 3. Heavy 2D polyline (DxfPolyline2d)
            var heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                new[]
                {
                    new GeoPoint3(0.4, 0.3, 0.0),
                    new GeoPoint3(1.8, 0.3, 0.0),
                    new GeoPoint3(1.8, 1.1, 0.0),
                    new GeoPoint3(0.4, 1.1, 0.0),
                },
                0.0,
                true,
                0.0,
                0.0,
                null
            );
            document.ApplyEdit("Add heavy poly", null, s => s.Append(document.ModelSpace, heavy));

            Run(session, "PDFCLIP", new[] { underlay.Handle }, "N", "Y", "S", new[] { heavy.Handle });
            Assert.False(session.IsRunning);
            Assert.Equal(4, All<DxfPdfUnderlay>(document.ModelSpace).Single().GetClipBoundary().Count);
        }

        [Fact]
        public void Row05c_PdfClip_NonPdfSelection_PromptsAgainInsteadOfEnding()
        {
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            DxfPdfUnderlay underlay = AttachPdf(document, session, SamplePdf(), "0,0", "1", "0");
            var line = new DxfLine(new GeoPoint3(10, 10, 0), new GeoPoint3(15, 15, 0));
            document.ApplyEdit("Add line", null, s => s.Append(document.ModelSpace, line));

            Run(session, "PDFCLIP", new[] { line.Handle });
            Assert.Contains("Object selected was not a PDF underlay.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Select PDF to clip:", session.PromptText);

            Run(session, (object)new[] { underlay.Handle });
            Assert.Equal("Enter PDF clipping option [ON/OFF/Delete/New boundary] <New boundary>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Row05d_PdfClip_DefaultPromptIsNewBoundary_AndDeleteClearsClipFlag()
        {
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            DxfPdfUnderlay underlay = AttachPdf(document, session, SamplePdf(), "0,0", "1", "0");

            Run(session, "PDFCLIP", new[] { underlay.Handle });
            Assert.Equal("Enter PDF clipping option [ON/OFF/Delete/New boundary] <New boundary>:", session.PromptText);
            Run(session, Enter, "R", "0.5,0.2", "2.0,1.0");
            underlay = All<DxfPdfUnderlay>(document.ModelSpace).Single();
            Assert.True(underlay.HasClipBoundary);
            Assert.True(underlay.IsClipped);

            Run(session, "PDFCLIP", new[] { underlay.Handle }, "D");
            underlay = All<DxfPdfUnderlay>(document.ModelSpace).Single();
            Assert.False(underlay.HasClipBoundary);
            Assert.False(underlay.IsClipped);

            // CadPdfEditor.RemoveClipping matches PDFCLIP Delete (group 280 = 10, IsClipped = false).
            Run(session, "PDFCLIP", new[] { underlay.Handle }, "N", "R", "0.5,0.2", "2.0,1.0");
            Assert.True(All<DxfPdfUnderlay>(document.ModelSpace).Single().IsClipped);
            CadPdfEditor.RemoveClipping(document, new[] { underlay.Handle });
            Assert.False(All<DxfPdfUnderlay>(document.ModelSpace).Single().IsClipped);
        }

        [Fact]
        public void Row07_PdfAdjust_RepromptsOutOfRangeAndRemembersOptionAndValues()
        {
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            string pdf = SamplePdf();
            DxfPdfUnderlay p1 = AttachPdf(document, session, pdf, "0,0", "1", "0");
            DxfPdfUnderlay p2 = AttachPdf(document, session, pdf, "20,0", "1", "0");

            // First call: default <Fade>, initial fade default <25>, invalid inputs reprompt with AutoCAD wording.
            Run(session, "-PDFADJUST", new[] { p1.Handle }, Enter);
            Assert.Equal("Enter PDF underlay option [Fade/Contrast/Monochrome] <Fade>:", session.PromptText);
            Run(session, "F");
            Assert.Equal("Enter fade value (0-100) <25>:", session.PromptText);

            Run(session, "-1");
            Assert.Contains("Requires an integer between 0 and 100.", session.History);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter fade value (0-100) <25>:", session.PromptText);

            Run(session, "101");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter fade value (0-100) <25>:", session.PromptText);

            Run(session, "abc");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter fade value (0-100) <25>:", session.PromptText);

            Run(session, "40");
            Assert.False(session.IsRunning);
            Assert.Equal(40, Entity<DxfPdfUnderlay>(document, p1.Handle).Fade);

            // Second call: option <Fade>, choose Contrast -> default <75>, out of range reprompts.
            Run(session, "-PDFADJUST", new[] { p1.Handle }, Enter);
            Assert.Equal("Enter PDF underlay option [Fade/Contrast/Monochrome] <Fade>:", session.PromptText);
            Run(session, "C");
            Assert.Equal("Enter contrast value (0-100) <75>:", session.PromptText);
            Run(session, "101");
            Assert.True(session.IsRunning);
            Run(session, "80");
            Assert.False(session.IsRunning);
            Assert.Equal(80, Entity<DxfPdfUnderlay>(document, p1.Handle).Contrast);

            // Third call: remembers <Contrast>, choose Monochrome -> <No>, set Yes.
            Run(session, "-PDFADJUST", new[] { p1.Handle }, Enter);
            Assert.Equal("Enter PDF underlay option [Fade/Contrast/Monochrome] <Contrast>:", session.PromptText);
            Run(session, "M");
            Assert.Equal("Monochrome? [Yes/No] <No>:", session.PromptText);
            Run(session, "Y");
            Assert.True(Entity<DxfPdfUnderlay>(document, p1.Handle).Monochrome);

            // Fourth call on p2 (whose Monochrome is No): remembers <Monochrome> and <Yes>.
            Run(session, "PDFADJUST", new[] { p2.Handle }, Enter);
            Assert.Equal("Enter PDF underlay option [Fade/Contrast/Monochrome] <Monochrome>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Monochrome? [Yes/No] <Yes>:", session.PromptText);
            Run(session, Enter);
            Assert.True(Entity<DxfPdfUnderlay>(document, p2.Handle).Monochrome);

            // Fifth call on both: Fade remembers <40> and Enter applies 40 to both.
            Run(session, "-PDFADJUST", new[] { p1.Handle, p2.Handle }, Enter, "F");
            Assert.Equal("Enter fade value (0-100) <40>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal(40, Entity<DxfPdfUnderlay>(document, p1.Handle).Fade);
            Assert.Equal(40, Entity<DxfPdfUnderlay>(document, p2.Handle).Fade);
        }

        [Fact]
        public void Row08b_Wipeout_ThreeCollinearPoints_EndsSilentlyWithoutError()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "WIPEOUT", P(0, 0), P(10, 0), P(20, 0), Enter);
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
            Assert.DoesNotContain("*Invalid* The points do not close an area.", session.History);

            Run(session, "WIPEOUT", P(0, 0), P(10, 0), P(20, 0), "C");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
            Assert.DoesNotContain("*Invalid* The points do not close an area.", session.History);
        }

        [Fact]
        public void Row08c_FrameCommands_WriteRegeneratingModelOnChangeOnly()
        {
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            int RegenCount() => session.History.Count(l => l == "Regenerating model.");

            int before = RegenCount();
            Run(session, "IMAGEFRAME", "0");
            Assert.Equal(before + 1, RegenCount());
            Run(session, "IMAGEFRAME", "0");
            Assert.Equal(before + 1, RegenCount());

            before = RegenCount();
            Run(session, "WIPEOUTFRAME", "0");
            Assert.Equal(before + 1, RegenCount());
            Run(session, "WIPEOUTFRAME", "0");
            Assert.Equal(before + 1, RegenCount());

            before = RegenCount();
            Run(session, "XCLIPFRAME", "0");
            Assert.Equal(before + 1, RegenCount());
            Run(session, "XCLIPFRAME", "0");
            Assert.Equal(before + 1, RegenCount());

            before = RegenCount();
            Run(session, "PDFFRAME", "0");
            Assert.Equal(before + 1, RegenCount());

            before = RegenCount();
            Run(session, "FRAME", "1");
            Assert.Equal(before + 1, RegenCount());
            Run(session, "FRAME", "1");
            Assert.Equal(before + 1, RegenCount());

            before = RegenCount();
            Run(session, "WIPEOUT", "F", "OFF");
            Assert.Equal(before + 1, RegenCount());
            Run(session, "WIPEOUT", "F", "OFF");
            Assert.Equal(before + 1, RegenCount());
        }

        [Fact]
        public void Row09a_DisplayBuilder_DrawImage_MarksMissingAndUnloadedFrameAndLabelIsNotPlotted()
        {
            CadDocument document = MetricHost();
            DxfDBDictionary dict = DxfRasterImageDef.CreateImageDictionary(document.Database);
            var missingDef = new DxfRasterImageDef("missing_photo.png", new GeoVector2(200, 100));
            dict.SetAt("missing_photo", missingDef);
            var missingImage = new DxfRasterImage(missingDef);
            missingImage.SetOrientation(new GeoPoint3(0, 0, 0), new GeoVector3(20, 0, 0), new GeoVector3(0, 10, 0));

            var unloadedDef = new DxfRasterImageDef("unloaded_photo.png", new GeoVector2(200, 100))
            {
                IsLoaded = false,
            };
            dict.SetAt("unloaded_photo", unloadedDef);
            var unloadedImage = new DxfRasterImage(unloadedDef);
            unloadedImage.SetOrientation(new GeoPoint3(50, 0, 0), new GeoVector3(20, 0, 0), new GeoVector3(0, 10, 0));

            document.ApplyEdit("Add images", null, s =>
            {
                s.Append(document.ModelSpace, missingImage);
                s.Append(document.ModelSpace, unloadedImage);
            });

            CadCommandSession session = Session(document);

            foreach (string mode in new[] { "0", "1", "2" })
            {
                Run(session, "IMAGEFRAME", mode);
                DisplayList2 display = document.GetDisplay(document.ModelSpace);

                List<DisplayItem2> missingItems = display.Items.Where(i => i.Handle == missingImage.Handle).ToList();
                List<DisplayPolyline2> missingFrames = missingItems.OfType<DisplayPolyline2>().ToList();
                List<DisplayText2> missingLabels = missingItems.OfType<DisplayText2>().ToList();
                Assert.NotEmpty(missingFrames);
                Assert.NotEmpty(missingLabels);
                Assert.All(missingFrames, f =>
                    Assert.True(f.IsNotPlotted, "Missing frame plotted at IMAGEFRAME=" + mode)
                );
                Assert.All(missingLabels, l =>
                    Assert.True(l.IsNotPlotted, "Missing label plotted at IMAGEFRAME=" + mode)
                );

                List<DisplayPolyline2> unloadedFrames = display
                    .Items.OfType<DisplayPolyline2>()
                    .Where(i => i.Handle == unloadedImage.Handle)
                    .ToList();
                Assert.NotEmpty(unloadedFrames);
                Assert.All(unloadedFrames, f =>
                    Assert.True(f.IsNotPlotted, "Unloaded frame plotted at IMAGEFRAME=" + mode)
                );
            }
        }

        [Fact]
        public void Row09b_RefPathTypeImageHltAndUosnap_RegisteredWithAutoCadDefaultsBoundsAndStorage()
        {
            CadDocument document = MetricHost();
            CadCommandSession session = Session(document);
            string pdf = SamplePdf();

            CadSystemVariable refPath = session.Registry.FindVariable("REFPATHTYPE");
            CadSystemVariable imageHlt = session.Registry.FindVariable("IMAGEHLT");
            CadSystemVariable uosnap = session.Registry.FindVariable("UOSNAP");
            Assert.NotNull(refPath);
            Assert.NotNull(imageHlt);
            Assert.NotNull(uosnap);

            Assert.Equal(CadVariableStorage.App, refPath.Storage);
            Assert.Equal(CadVariableStorage.App, imageHlt.Storage);
            Assert.Equal(CadVariableStorage.App, uosnap.Storage);
            Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("REFPATHTYPE")));
            Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("IMAGEHLT")));
            Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("UOSNAP")));

            Assert.Equal(1, refPath.ValueForLisp(session));
            Assert.Equal(0, imageHlt.ValueForLisp(session));
            Assert.Equal(1, uosnap.ValueForLisp(session));

            // Bounds and DBMOD = 0 (not modified).
            Run(session, "REFPATHTYPE", "3");
            Assert.True(session.IsRunning);
            Assert.Contains("Requires an integer between 0 and 2.", session.History);
            Run(session, "2");
            Assert.False(session.IsRunning);
            Assert.Equal(2, refPath.ValueForLisp(session));
            Assert.False(document.IsModified);

            Run(session, "IMAGEHLT", "2");
            Assert.True(session.IsRunning);
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "1");
            Assert.False(session.IsRunning);
            Assert.Equal(1, imageHlt.ValueForLisp(session));
            Assert.False(document.IsModified);

            Run(session, "UOSNAP", "2");
            Assert.True(session.IsRunning);
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal(0, uosnap.ValueForLisp(session));
            Assert.False(document.IsModified);

            // REFPATHTYPE controls default saved path type on attach: 2 = Full, 0 = None, 1 = Relative.
            DxfPdfUnderlay fullUnderlay = AttachPdf(document, session, pdf, "0,0", "1", "0");
            Assert.Equal(pdf, fullUnderlay.Path);

            Run(session, "REFPATHTYPE", "0");
            DxfPdfUnderlay noPathUnderlay = AttachPdf(document, session, SamplePdf("nopath.pdf"), "10,0", "1", "0");
            Assert.Equal("nopath.pdf", noPathUnderlay.Path);

            // UOSNAP = 0 disables PDF underlay geometry snaps even when PDFOSNAP = 1.
            Assert.True(document.PdfOsnap);
            DisplayList2 displayOff = document.GetDisplay(document.ModelSpace);
            Assert.True(
                displayOff
                    .Items.OfType<DisplayPolyline2>()
                    .Single(p => p.Handle == fullUnderlay.Handle && p.Style.Rgb == 0x0000FF)
                    .IsFrameInside
            );
            Run(session, "UOSNAP", "1");
            DisplayList2 displayOn = document.GetDisplay(document.ModelSpace);
            Assert.False(
                displayOn
                    .Items.OfType<DisplayPolyline2>()
                    .Single(p => p.Handle == fullUnderlay.Handle && p.Style.Rgb == 0x0000FF)
                    .IsFrameInside
            );
        }

        [Fact]
        public void Row11_PdfAttach_BaseImageSizeLine_PrintsInchesRegardlessOfDrawingInsunits()
        {
            CadDocument document = MetricHost();
            Assert.Equal(DxfUnits.Millimeters, document.Database.Insunits);
            CadCommandSession session = Session(document);

            Run(session, "-PDFATTACH", SamplePdf(), "1", "0,0", "25.4", "0");

            Assert.Contains("Base image size: Width: 2.777778, Height: 1.388889, Inches", session.History);
            Assert.DoesNotContain("Base image size: Width: 2.777778, Height: 1.388889, Millimeters", session.History);
        }
    }
}
