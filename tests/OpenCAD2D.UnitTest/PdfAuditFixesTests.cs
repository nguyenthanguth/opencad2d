using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for PDF reader and PDF underlay command audit findings (audit4): recursion and overflow guards in
    /// <see cref="PdfFile"/>, <see cref="PdfParser"/>, <see cref="PdfFilters"/>, <see cref="PdfFunction"/>,
    /// <see cref="PdfFont"/>, <see cref="PdfInterpreter"/>, <see cref="PdfScene"/>, <see cref="PdfColorSpace"/>,
    /// <see cref="PdfImages"/> and the PDF underlay commands.
    /// </summary>
    public class PdfAuditFixesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "pdf-audit-" + Guid.NewGuid().ToString("N")
        );

        public PdfAuditFixesTests()
        {
            Directory.CreateDirectory(_folder);
            CadPdfCache.Clear();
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

        private static byte[] Latin1(string text) => Encoding.GetEncoding("iso-8859-1").GetBytes(text);

        private CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        private string LayeredPdf()
        {
            var file = new PdfTestFile();
            int walls = file.Add("<< /Type /OCG /Name (Walls) >>");
            int pages = file.Reserve();
            int content = file.AddStream(string.Empty, "/OC /L1 BDC 1 0 0 rg 0 0 50 50 re f EMC");
            int page = file.Add(
                "<< /Type /Page /Parent "
                    + pages
                    + " 0 R /MediaBox [0 0 144 144] /Contents "
                    + content
                    + " 0 R /Resources << /Properties << /L1 "
                    + walls
                    + " 0 R >> >> >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = file.Add(
                "<< /Type /Catalog /Pages "
                    + pages
                    + " 0 R /OCProperties << /OCGs ["
                    + walls
                    + " 0 R] /D << /Order ["
                    + walls
                    + " 0 R] >> >> >>"
            );
            string path = Path.Combine(_folder, "layered.pdf");
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        // #1 HIGH: PdfFile.StreamLength indirect /Length self-reference
        [Fact]
        public void High01_SelfReferentialStreamLength_DoesNotStackOverflow()
        {
            string raw =
                "%PDF-1.4\n"
                + "1 0 obj\n<< /Length 1 0 R >>\nstream\n0 0 10 10 re f\nendstream\nendobj\n"
                + "2 0 obj\n<< /Type /Page /Parent 3 0 R /MediaBox [0 0 100 100] /Contents 1 0 R >>\nendobj\n"
                + "3 0 obj\n<< /Type /Pages /Count 1 /Kids [2 0 R] >>\nendobj\n"
                + "4 0 obj\n<< /Type /Catalog /Pages 3 0 R >>\nendobj\n";
            PdfDocument document = PdfDocument.Open(Latin1(raw));
            PdfScene scene = document.Scene(1);
            Assert.Single(scene.Items);
        }

        // #2 HIGH: PdfFile.ReadTable /XRefStm cycle without seen set
        [Fact]
        public void High02_CyclicHybridXRefStm_DoesNotStackOverflow()
        {
            string header = "%PDF-1.5\n";
            int xrefOffset = header.Length;
            string raw =
                header
                + "xref\n0 1\n0000000000 65535 f \n"
                + "trailer\n<< /Size 1 /XRefStm "
                + xrefOffset
                + " >>\nstartxref\n"
                + xrefOffset
                + "\n%%EOF\n";
            Assert.Throws<PdfException>(() => PdfFile.Open(Latin1(raw)));
        }

        // #3 HIGH: PdfFunction Calculator.Block unbounded brace recursion
        [Fact]
        public void High03_DeeplyNestedType4FunctionBraces_DoesNotStackOverflow()
        {
            var file = new PdfTestFile();
            byte[] braces = Encoding.ASCII.GetBytes(new string('{', 20000));
            int fn = file.AddStream("/FunctionType 4 /Domain [0 1] /Range [0 1]", braces, flate: true);
            file.Page(string.Empty, string.Empty, out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));
            Assert.Null(PdfFunction.Parse(opened, new PdfRef(fn, 0)));
        }

        // #4 HIGH: Deeply nested BDC /OC and recursive PdfOc.IsShown
        [Fact]
        public void High04_DeeplyNestedBdcOptionalContent_DoesNotStackOverflow()
        {
            var file = new PdfTestFile();
            int walls = file.Add("<< /Type /OCG /Name (Walls) >>");
            int pages = file.Reserve();
            var content = new StringBuilder();

            for (int i = 0; i < 15000; i++)
            {
                content.Append("/OC /L1 BDC ");
            }

            content.Append("0 0 m 10 10 l S");
            int stream = file.AddStream(string.Empty, content.ToString(), flate: true);
            int page = file.Add(
                "<< /Type /Page /Parent "
                    + pages
                    + " 0 R /MediaBox [0 0 100 100] /Contents "
                    + stream
                    + " 0 R /Resources << /Properties << /L1 "
                    + walls
                    + " 0 R >> >> >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = file.Add(
                "<< /Type /Catalog /Pages "
                    + pages
                    + " 0 R /OCProperties << /OCGs ["
                    + walls
                    + " 0 R] /D << /ON ["
                    + walls
                    + " 0 R] >> >> >>"
            );
            PdfDocument doc = PdfDocument.Open(file.Build(root));
            PdfScene scene = doc.Scene(1);
            PdfItem item = Assert.Single(scene.Items);
            Assert.NotNull(item.Oc);
            Assert.True(item.Oc.IsShown(id => true));
            Assert.False(item.Oc.IsShown(id => false));

            // Also verify PdfOc.IsShown directly on a deep chain that overflows a default stack if recursive.
            PdfOc deep = new PdfOc(new[] { 1 }, "AnyOn", null);

            for (int i = 0; i < 150000; i++)
            {
                deep = new PdfOc(new[] { 1 }, "AnyOn", deep);
            }

            Assert.True(deep.IsShown(id => true));
            Assert.False(deep.IsShown(id => false));
        }

        // #5 HIGH: InlineImage int overflow and negative BPC causing backwards rewind infinite loop
        [Fact]
        public void High05_InlineImageNegativeBitsOrOverflowWidth_DoesNotLoopForever()
        {
            string negBits = "BI /W 1 /H 1 /BPC 8 /CS /G ID \0 EI BI /W 10 /H 1 /BPC -8 /CS /G ID  EI";
            PdfScene scene1 = PdfDocument.Open(PdfTestFile.OnePage(negBits)).Scene(1);
            Assert.Single(scene1.Items);

            string overflowWidth = "BI /W 1 /H 1 /BPC 8 /CS /G ID \0 EI BI /W 536870850 /H 1 /BPC 8 /CS /G ID  EI";
            PdfScene scene2 = PdfDocument.Open(PdfTestFile.OnePage(overflowWidth)).Scene(1);
            Assert.Single(scene2.Items);
        }

        // #6 HIGH: DoForm cyclic self-reference causing exponential 10^12 execution
        [Fact]
        public void High06_SelfReferencingFormXObject_DoesNotHang()
        {
            var file = new PdfTestFile();
            int form = file.Reserve();
            byte[] streamBody = Latin1(
                "<< /Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /XObject << /F1 "
                    + form
                    + " 0 R >> >> /Length 70 >>\nstream\n"
                    + "/F1 Do /F1 Do /F1 Do /F1 Do /F1 Do /F1 Do /F1 Do /F1 Do /F1 Do /F1 Do \nendstream"
            );
            file.Set(form, Encoding.GetEncoding("iso-8859-1").GetString(streamBody));
            file.Page("/F1 Do", "/XObject << /F1 " + form + " 0 R >>", out int root);

            PdfScene scene = PdfDocument.Open(file.Build(root)).Scene(1);
            Assert.Empty(scene.Items);
        }

        // #7 HIGH: PdfFilters.Predicted signed long overflow and negative int bytesPerPixel
        [Fact]
        public void High07_PredictorOverflowingParameters_DoesNotThrowIndexOutOfRange()
        {
            byte[] data = new byte[9];
            var pngParms = new PdfDict
            {
                ["Predictor"] = 12.0,
                ["Colors"] = 2147352580.0,
                ["BitsPerComponent"] = 16.0,
                ["Columns"] = 536903681.0,
            };
            byte[] compressed = PdfTestFile.Zlib(data);
            byte[] decodedPng = PdfFilters.Apply("FlateDecode", compressed, pngParms);
            Assert.Equal(data, decodedPng);

            var tiffParms = new PdfDict
            {
                ["Predictor"] = 2.0,
                ["Colors"] = 2147352580.0,
                ["BitsPerComponent"] = 16.0,
                ["Columns"] = 536903681.0,
            };
            byte[] decodedTiff = PdfFilters.Apply("FlateDecode", compressed, tiffParms);
            Assert.Equal(data, decodedTiff);
        }

        // #8 HIGH: ReadCompressed & PdfParser negative /First offset
        [Fact]
        public void High08_ObjectStreamNegativeFirst_DoesNotThrowIndexOutOfRange()
        {
            var parser = new PdfParser(Encoding.ASCII.GetBytes("1"), -1, 1, false);
            Assert.Equal(1.0, parser.Read());

            var output = new MemoryStream();
            void Write(string s)
            {
                byte[] b = Latin1(s);
                output.Write(b, 0, b.Length);
            }

            Write("%PDF-1.5\n");
            long objStmAt = output.Position;
            Write("2 0 obj\n<< /Type /ObjStm /N 1 /First -1 /Length 3 >>\nstream\n1 0\nendstream\nendobj\n");
            long pageAt = output.Position;
            Write("3 0 obj\n<< /Type /Page /Parent 4 0 R /MediaBox [0 0 100 100] >>\nendobj\n");
            long pagesAt = output.Position;
            Write("4 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n");
            long rootAt = output.Position;
            Write("5 0 obj\n<< /Type /Catalog /Pages 4 0 R >>\nendobj\n");
            long xrefAt = output.Position;
            var entries = new List<byte>();
            void Entry(int t, long a, int b) =>
                entries.AddRange(
                    new[]
                    {
                        (byte)t,
                        (byte)(a >> 24),
                        (byte)(a >> 16),
                        (byte)(a >> 8),
                        (byte)a,
                        (byte)(b >> 8),
                        (byte)b,
                    }
                );
            Entry(0, 0, 65535);
            Entry(2, 2, 0); // object 1 inside ObjStm 2
            Entry(1, objStmAt, 0);
            Entry(1, pageAt, 0);
            Entry(1, pagesAt, 0);
            Entry(1, rootAt, 0);
            Entry(1, xrefAt, 0);
            Write("6 0 obj\n<< /Type /XRef /Size 7 /W [1 4 2] /Root 5 0 R /Length " + entries.Count + " >>\nstream\n");
            output.Write(entries.ToArray(), 0, entries.Count);
            Write("\nendstream\nendobj\nstartxref\n" + xrefAt + "\n%%EOF\n");

            PdfFile opened = PdfFile.Open(output.ToArray());
            Assert.Null(opened.Resolve(new PdfRef(1, 0)));
        }

        // #9 HIGH: ReadXrefStream negative widths or zero row with huge Size
        [Fact]
        public void High09_XrefStreamNegativeOrZeroWidths_DoesNotCrashOrHang()
        {
            string BuildWithXref(string w, string size, byte[] data)
            {
                var sb = new StringBuilder();
                sb.Append("%PDF-1.5\n");
                sb.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
                sb.Append("2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n");
                sb.Append("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>\nendobj\n");
                int xrefAt = sb.Length;
                sb.Append(
                    "4 0 obj\n<< /Type /XRef /W "
                        + w
                        + " /Size "
                        + size
                        + " /Root 1 0 R /Length "
                        + data.Length
                        + " >>\nstream\n"
                );
                sb.Append(Encoding.GetEncoding("iso-8859-1").GetString(data));
                sb.Append("\nendstream\nendobj\nstartxref\n" + xrefAt + "\n%%EOF\n");
                return sb.ToString();
            }

            PdfDocument negDoc = PdfDocument.Open(Latin1(BuildWithXref("[-1 2 1]", "2", new byte[4])));
            Assert.Single(negDoc.Pages);

            PdfDocument zeroDoc = PdfDocument.Open(Latin1(BuildWithXref("[0 0 0]", "2000000000", Array.Empty<byte>())));
            Assert.Single(zeroDoc.Pages);
        }

        // #10 HIGH: Rebuild ObjStm loop missing break on EOF (timing check is in PdfAuditSpeedTests)
        [Fact]
        public void High10_RebuildWithHugeObjStmCountOnEmptyStream_DoesNotHang()
        {
            string raw =
                "%PDF-1.5\n"
                + "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
                + "2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n"
                + "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>\nendobj\n"
                + "4 0 obj\n<< /Type /ObjStm /N 2000000000 /First 0 /Length 0 >>\nstream\n\nendstream\nendobj\n";
            PdfDocument doc = PdfDocument.Open(Latin1(raw));
            Assert.Single(doc.Pages);
        }

        // #11 HIGH: PdfFont /W and ToUnicode bfrange int.MaxValue loop wrap-around
        [Fact]
        public void High11_Type0WidthsAndToUnicodeAtIntMaxValue_DoesNotLoopForever()
        {
            var file = new PdfTestFile();
            int cmap = file.AddStream(
                string.Empty,
                "/CIDInit /ProcSet findresource begin\n"
                    + "1 begincodespacerange <0000> <FFFF> endcodespacerange\n"
                    + "1 beginbfrange <7FFF0000> <7FFFFFFF> <0041> endbfrange\n"
                    + "end"
            );
            int cid = file.Add(
                "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Test /DW 600 /W [2147418112 2147483647 500] >>"
            );
            int type0 = file.Add(
                "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts ["
                    + cid
                    + " 0 R] /ToUnicode "
                    + cmap
                    + " 0 R >>"
            );
            file.Page("BT /F0 10 Tf <0041> Tj ET", "/Font << /F0 " + type0 + " 0 R >>", out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));
            PdfFont font = PdfFont.Load(opened, opened.Dict(new PdfRef(type0, 0)));
            Assert.True(font.IsTwoByte);
        }

        // #12 HIGH: ClosePath pushes extra single-point subpath, breaking ApplyClip polygon preservation
        [Fact]
        public void High12_ClosedPolygonClipPath_PreservesPolygonRingInsteadOfBoundingBox()
        {
            PdfScene scene = PdfDocument
                .Open(PdfTestFile.OnePage("0 0 m 100 0 l 50 100 l h W n 0 0 100 100 re f"))
                .Scene(1);
            var fill = Assert.IsType<PdfFill>(Assert.Single(scene.Items));
            Assert.NotNull(fill.Clip);
            Assert.False(fill.Clip.IsBox);
            Assert.Equal(new double[] { 0, 0, 100, 0, 50, 100 }, fill.Clip.Ring);

            // A stroked closed polygon emits one closed line, and a line after h continues from the start point.
            PdfScene stroked = PdfDocument
                .Open(PdfTestFile.OnePage("0 0 m 100 0 l 50 100 l h S 0 0 m 100 0 l 50 100 l h 10 10 l S"))
                .Scene(1);
            var first = Assert.IsType<PdfStroke>(stroked.Items[0]);
            Assert.Single(first.Lines);
            Assert.True(first.Closed[0]);

            var second = Assert.IsType<PdfStroke>(stroked.Items[1]);
            Assert.Equal(2, second.Lines.Count);
            Assert.True(second.Closed[0]);
            Assert.False(second.Closed[1]);
            Assert.Equal(new double[] { 0, 0, 10, 10 }, second.Lines[1]);
        }

        // #13 HIGH: PDFADJUST, PDFCLIP, PDFLAYERS must refuse PDF underlays on locked layers
        [Fact]
        public void High13_PdfAdjustPdfClipAndPdfLayers_RefuseUnderlayOnLockedLayer()
        {
            CadDocument document = Host();
            string pdf = LayeredPdf();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdf, "1", "0,0", "1", "0");
            DxfPdfUnderlay underlay = Assert.Single(All<DxfPdfUnderlay>(document.ModelSpace));

            // Lock layer "0".
            CadLayerEditor.SetLocked(document, "0", true);

            // -PDFADJUST on locked underlay leaves Fade/Contrast/Monochrome unchanged and reports locked layer.
            Run(session, "-PDFADJUST", new[] { underlay.Handle }, Enter, "Fade", "50");
            Assert.Equal(0, All<DxfPdfUnderlay>(document.ModelSpace).Single().Fade);
            Assert.Contains("1 was on a locked layer.", session.History);

            // PDFCLIP on locked underlay refuses and asks again; Enter ends cleanly leaving it unclipped.
            Run(session, "PDFCLIP", new[] { underlay.Handle }, Enter);
            Assert.False(All<DxfPdfUnderlay>(document.ModelSpace).Single().HasClipBoundary);
            Assert.Contains("The object is on a locked layer.", session.History);

            // PDFLAYERS on locked underlay refuses and asks again; Enter ends cleanly leaving overrides empty.
            Run(session, "PDFLAYERS", new[] { underlay.Handle }, Enter);
            Assert.Empty(CadPdfLayers.Overrides(All<DxfPdfUnderlay>(document.ModelSpace).Single()));
            Assert.Contains("The object is on a locked layer.", session.History);
        }

        // #28 MEDIUM: Stitching & Sampled function bounds and int bytePosition overflow
        [Fact]
        public void Medium28_StitchingAndSampledFunctions_ValidateBoundsAndPreventOverflow()
        {
            var file = new PdfTestFile();
            int sub = file.Add("<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >>");
            int badStitch = file.Add(
                "<< /FunctionType 3 /Domain [] /Functions [" + sub + " 0 R] /Bounds [] /Encode [0 1] >>"
            );
            int hugeSampled = file.AddStream(
                "/FunctionType 0 /Domain [0 1] /Range [0 1] /Size [600000000] /BitsPerSample 32",
                new byte[4]
            );
            int badDomainSampled = file.AddStream(
                "/FunctionType 0 /Domain [0] /Range [0 1] /Size [2] /BitsPerSample 8",
                new byte[] { 0, 255 }
            );
            int okSampled = file.AddStream(
                "/FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 8",
                new byte[] { 0, 255 }
            );
            file.Page(string.Empty, string.Empty, out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));

            Assert.Null(PdfFunction.Parse(opened, new PdfRef(badStitch, 0)));
            Assert.Null(PdfFunction.Parse(opened, new PdfRef(badDomainSampled, 0)));

            PdfFunction sampled = PdfFunction.Parse(opened, new PdfRef(hugeSampled, 0));
            Assert.NotNull(sampled);
            Assert.Equal(new[] { 0.0 }, sampled.Evaluate(new[] { 1.0 }));

            PdfFunction ok = PdfFunction.Parse(opened, new PdfRef(okSampled, 0));
            Assert.NotNull(ok);
            Assert.Equal(new[] { 0.0 }, ok.Evaluate(Array.Empty<double>()));
        }

        // #29 MEDIUM: Type 4 Calculator stack amplification via copy
        [Fact]
        public void Medium29_Type4CalculatorCopy_CapsStackSizeWithoutOom()
        {
            var file = new PdfTestFile();
            var program = new StringBuilder("{ 1 1 ");

            for (int n = 2; n <= 134217728; n *= 2)
            {
                program.Append(n).Append(" copy ");
            }

            program.Append('}');
            int fn = file.AddStream("/FunctionType 4 /Domain [0 1] /Range [0 1]", program.ToString());
            file.Page(string.Empty, string.Empty, out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));
            PdfFunction parsed = PdfFunction.Parse(opened, new PdfRef(fn, 0));
            Assert.NotNull(parsed);
            double[] result = parsed.Evaluate(new[] { 0.5 });
            Assert.Equal(513, result.Length);
            Assert.Equal(0.5, result[0]);
            Assert.Equal(1.0, result[result.Length - 1]);
        }

        // #30 MEDIUM: Dash pattern d scales by CTM at stroke time, not at d time
        [Fact]
        public void Medium30_DashPattern_ScalesByCtmAtStrokeTimeNotSetTime()
        {
            PdfScene scene = PdfDocument
                .Open(PdfTestFile.OnePage("[6 3] 2 d 0.1 0 0 0.1 0 0 cm 0 0 m 100 0 l S"))
                .Scene(1);
            var stroke = Assert.IsType<PdfStroke>(Assert.Single(scene.Items));
            Assert.NotNull(stroke.Dash);
            Assert.Equal(2, stroke.Dash.Length);
            Assert.InRange(stroke.Dash[0], 0.599999, 0.600001);
            Assert.InRange(stroke.Dash[1], 0.299999, 0.300001);
            Assert.InRange(stroke.Phase, 0.199999, 0.200001);
        }

        // #31 MEDIUM: EmitWords Width includes text matrix scale
        [Fact]
        public void Medium31_EmitWordsWidth_IncludesTextMatrixScale()
        {
            PdfScene scene = PdfDocument
                .Open(
                    PdfTestFile.OnePage(
                        "BT /F1 1 Tf 12 0 0 12 0 0 Tm (Hello World) Tj ET",
                        "/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>"
                    )
                )
                .Scene(1);
            var words = Assert.IsType<PdfWords>(Assert.Single(scene.Items));
            Assert.InRange(words.Width, 73.3, 73.5);
        }

        // #32 MEDIUM: Tr == 1 stroke color/alpha in EmitWords, StrokeAlpha & EvenOdd == false in EmitGlyph
        [Fact]
        public void Medium32_TextRenderModeAndGlyphStrokeAlphaAndWinding()
        {
            // Stroke-only words (1 Tr) with FillAlpha = 0 and red StrokeRgb must still appear in red.
            PdfScene wordsScene = PdfDocument
                .Open(
                    PdfTestFile.OnePage(
                        "/GS0 gs 1 0 0 RG BT /F1 12 Tf 1 Tr 10 20 Td (Stroke) Tj ET",
                        "/ExtGState << /GS0 << /ca 0 /CA 1 >> >> /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>"
                    )
                )
                .Scene(1);
            var words = Assert.IsType<PdfWords>(Assert.Single(wordsScene.Items));
            Assert.Equal("Stroke", words.Text);
            Assert.Equal(0xFF0000, words.Rgb);

            // Embedded TrueType font: 0 Tr uses nonzero winding (EvenOdd == false); 1 Tr with CA = 0 emits no stroke.
            List<GeometryHelper.UnitTest.Dxf.TrueTypeFile.Letter> letters =
                GeometryHelper.UnitTest.Dxf.TrueTypeFile.Letters();
            letters.First(l => l.Number == 'A').Record = SimpleTriangleGlyph();
            byte[] ttf = GeometryHelper.UnitTest.Dxf.TrueTypeFile.Font(letters);
            var file = new PdfTestFile();
            int program = file.AddStream("/Length1 " + ttf.Length, ttf);
            int descriptor = file.Add(
                "<< /Type /FontDescriptor /FontName /AAAAAA+Test /Flags 32 /FontFile2 " + program + " 0 R >>"
            );
            int simple = file.Add(
                "<< /Type /Font /Subtype /TrueType /BaseFont /AAAAAA+Test /FirstChar 65 /LastChar 65 /Widths [600] /Encoding /WinAnsiEncoding /FontDescriptor "
                    + descriptor
                    + " 0 R >>"
            );
            file.Page(
                "BT /F1 10 Tf 0 Tr 10 20 Td (A) Tj ET /GS1 gs BT /F1 10 Tf 1 Tr 40 20 Td (A) Tj ET",
                "/ExtGState << /GS1 << /CA 0 >> >> /Font << /F1 " + simple + " 0 R >>",
                out int root
            );
            PdfScene glyphScene = PdfDocument.Open(file.Build(root)).Scene(1);
            var fill = Assert.IsType<PdfFill>(Assert.Single(glyphScene.Items));
            Assert.False(fill.EvenOdd);
        }

        // #33 MEDIUM: OCMD with indirect /OCGs array reference
        [Fact]
        public void Medium33_OcmdWithIndirectOcgsArray_ResolvesMemberLayerIds()
        {
            var file = new PdfTestFile();
            int walls = file.Add("<< /Type /OCG /Name (Walls) >>");
            int notes = file.Add("<< /Type /OCG /Name (Notes) >>");
            int ocgsArray = file.Add("[" + walls + " 0 R " + notes + " 0 R]");
            int ocmd = file.Add("<< /Type /OCMD /OCGs " + ocgsArray + " 0 R /P /AnyOn >>");
            file.Page("/OC /M1 BDC 0 0 10 10 re f EMC", "/Properties << /M1 " + ocmd + " 0 R >>", out int root);
            PdfScene scene = PdfDocument.Open(file.Build(root)).Scene(1);
            PdfItem item = Assert.Single(scene.Items);
            Assert.NotNull(item.Oc);
            Assert.Equal(new[] { walls, notes }, item.Oc.Groups);
            Assert.False(item.Oc.IsShown(id => id != walls && id != notes));
            Assert.True(item.Oc.IsShown(id => id == notes));
        }

        // #34 MEDIUM: Bezier v operator under small CTM where |det| < 1e-12
        [Fact]
        public void Medium34_BezierVOperator_PreservesFirstControlPointUnderTinyCtm()
        {
            PdfScene scene = PdfDocument
                .Open(PdfTestFile.OnePage("q 5e-7 0 0 5e-7 0 0 cm 1e8 2e8 m 2e8 2e8 2e8 3e8 v S Q"))
                .Scene(1);
            var stroke = Assert.IsType<PdfStroke>(Assert.Single(scene.Items));
            double[] pts = Assert.Single(stroke.Lines);
            // Midpoint of cubic (50,100)-(50,100)-(100,100)-(100,150) at t=0.5 is (75, 106.25).
            int mid = (pts.Length / 2) / 2;
            Assert.InRange(pts[2 * mid], 70.0, 80.0);
            Assert.InRange(pts[2 * mid + 1], 103.0, 110.0);
        }

        // #35 MEDIUM: Indexed(Lab) and Lab image default Decode scale by Lab range
        [Fact]
        public void Medium35_IndexedLabAndImageLab_ScaleByLabRange()
        {
            PdfScene idxScene = PdfDocument
                .Open(
                    PdfTestFile.OnePage(
                        "/CS1 cs 0 sc 0 0 10 10 re f",
                        "/ColorSpace << /CS1 [/Indexed [/Lab << /WhitePoint [0.9505 1 1.089] >>] 0 <FF8080>] >>"
                    )
                )
                .Scene(1);
            var fill = Assert.IsType<PdfFill>(Assert.Single(idxScene.Items));
            int r = (fill.Rgb >> 16) & 0xFF;
            int g = (fill.Rgb >> 8) & 0xFF;
            int b = fill.Rgb & 0xFF;
            Assert.True(r >= 250 && g >= 250 && b >= 250, "Expected near-white, got 0x" + fill.Rgb.ToString("X6"));

            // 1x1 8-bit Lab image with no /Decode array containing <FF 80 80> (white).
            var file = new PdfTestFile();
            int img = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace [/Lab << /WhitePoint [0.9505 1 1.089] >>]",
                new byte[] { 0xFF, 0x80, 0x80 }
            );
            file.Page("10 0 0 10 0 0 cm /Im0 Do", "/XObject << /Im0 " + img + " 0 R >>", out int root);
            var pic = Assert.IsType<PdfPicture>(Assert.Single(PdfDocument.Open(file.Build(root)).Scene(1).Items));

            using (var bmp = new System.Drawing.Bitmap(new MemoryStream(pic.Bytes)))
            {
                System.Drawing.Color pixel = bmp.GetPixel(0, 0);
                Assert.True(
                    pixel.R >= 250 && pixel.G >= 250 && pixel.B >= 250,
                    "Expected near-white Lab image pixel, got " + pixel
                );
            }
        }

        // #36 MEDIUM: PdfColorSpace.Pack with NaN does not produce negative 0x80000000
        [Fact]
        public void Medium36_ColorSpacePackWithNaN_DoesNotProduceNegativeRgb()
        {
            int packed = PdfColorSpace.Pack(double.NaN, double.NaN, double.NaN);
            Assert.Equal(0, packed);
        }

        // #37 MEDIUM: Color-key /Mask array makes matching pixels transparent
        [Fact]
        public void Medium37_ColorKeyMaskArray_MakesMatchingPixelsTransparent()
        {
            var file = new PdfTestFile();
            int img = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 2 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceRGB /Mask [250 255 250 255 250 255]",
                new byte[] { 255, 255, 255, 255, 0, 0 }
            );
            file.Page("10 0 0 10 0 0 cm /Im0 Do", "/XObject << /Im0 " + img + " 0 R >>", out int root);
            var pic = Assert.IsType<PdfPicture>(Assert.Single(PdfDocument.Open(file.Build(root)).Scene(1).Items));

            using (var bmp = new System.Drawing.Bitmap(new MemoryStream(pic.Bytes)))
            {
                Assert.Equal(0, bmp.GetPixel(0, 0).A);
                System.Drawing.Color red = bmp.GetPixel(1, 0);
                Assert.Equal(255, red.A);
                Assert.Equal(255, red.R);
                Assert.Equal(0, red.G);
                Assert.Equal(0, red.B);
            }
        }

        // #38 MEDIUM: /DecodeParms with indirect references
        [Fact]
        public void Medium38_DecodeParmsWithIndirectReferences_ResolvesBeforeFilter()
        {
            var file = new PdfTestFile();
            int predRef = file.Add("12");
            int colsRef = file.Add("3");
            // Two PNG Up-predicted rows of 3 bytes: row 0 = [10, 20, 30], row 1 = [15, 25, 35] -> encoded [2,10,20,30, 2,5,5,5]
            byte[] predicted = { 2, 10, 20, 30, 2, 5, 5, 5 };
            int stream = file.AddStream(
                "/DecodeParms << /Predictor " + predRef + " 0 R /Columns " + colsRef + " 0 R >>",
                predicted,
                flate: true
            );
            file.Page(string.Empty, string.Empty, out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));
            byte[] decoded = opened.Decode(opened.Stream(new PdfRef(stream, 0)));
            Assert.Equal(new byte[] { 10, 20, 30, 15, 25, 35 }, decoded);
        }

        // #39 MEDIUM: Free xref entry in incremental update must not resurrect object from /Prev
        [Fact]
        public void Medium39_IncrementalUpdateFreeEntry_DoesNotResurrectDeletedObject()
        {
            var output = new MemoryStream();
            void Write(string s)
            {
                byte[] b = Latin1(s);
                output.Write(b, 0, b.Length);
            }

            Write("%PDF-1.4\n");
            long o1 = output.Position;
            Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            long o2 = output.Position;
            Write("2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n");
            long o3 = output.Position;
            Write("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>\nendobj\n");
            long o4 = output.Position;
            Write("4 0 obj\n(OldValue)\nendobj\n");
            long xref1 = output.Position;
            Write(
                "xref\n0 5\n"
                    + "0000000000 65535 f \n"
                    + o1.ToString("0000000000")
                    + " 00000 n \n"
                    + o2.ToString("0000000000")
                    + " 00000 n \n"
                    + o3.ToString("0000000000")
                    + " 00000 n \n"
                    + o4.ToString("0000000000")
                    + " 00000 n \n"
                    + "trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"
                    + xref1
                    + "\n%%EOF\n"
            );
            long xref2 = output.Position;
            Write(
                "xref\n4 1\n"
                    + "0000000000 65535 f \n"
                    + "trailer\n<< /Size 5 /Root 1 0 R /Prev "
                    + xref1
                    + " >>\nstartxref\n"
                    + xref2
                    + "\n%%EOF\n"
            );

            PdfFile opened = PdfFile.Open(output.ToArray());
            Assert.Null(opened.Resolve(new PdfRef(4, 0)));
        }

        // #40 MEDIUM: StandardEncoding maps Adobe Standard high bytes (0xB1, 0xB7, 0xD0, 0xAE)
        [Fact]
        public void Medium40_StandardEncoding_MapsAdobeStandardHighBytes()
        {
            PdfScene scene = PdfDocument
                .Open(
                    PdfTestFile.OnePage(
                        "BT /F1 12 Tf 10 20 Td (\\261\\267\\320\\256) Tj ET",
                        "/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /StandardEncoding >> >>"
                    )
                )
                .Scene(1);
            var words = Assert.IsType<PdfWords>(Assert.Single(scene.Items));
            Assert.Equal("\u2013\u2022\u2014\uFB01", words.Text);
        }

        // #41 MEDIUM: PDFCLIP rejects zero-area boundary and 2-vertex closed polyline
        [Fact]
        public void Medium41_PdfClip_RejectsZeroAreaAndTwoVertexClosedPolyline()
        {
            CadDocument document = Host();
            string pdf = LayeredPdf();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdf, "1", "0,0", "1", "0");
            DxfPdfUnderlay underlay = Assert.Single(All<DxfPdfUnderlay>(document.ModelSpace));

            // Coincident rectangle corners (zero area) -> "Invalid clipping boundary."
            Run(session, "PDFCLIP", new[] { underlay.Handle }, "New", "Rectangular", "0.5,0.5", "0.5,0.5");
            Assert.False(All<DxfPdfUnderlay>(document.ModelSpace).Single().HasClipBoundary);
            Assert.Contains("Invalid clipping boundary.", session.History);

            // 2-vertex closed polyline -> "Invalid clipping boundary." and asks again; Enter cancels cleanly.
            var poly2 = new DxfPolyline { Closed = true };
            poly2.AddVertexAt(0, new GeoPoint2(0.0, 0.0), 0.0, 0.0, 0.0);
            poly2.AddVertexAt(1, new GeoPoint2(1.0, 1.0), 0.0, 0.0, 0.0);
            document.ApplyEdit("Add polyline", null, s => s.Append(document.ModelSpace, poly2));
            int beforeCount = session.History.Count(line => line == "Invalid clipping boundary.");
            Run(session, "PDFCLIP", new[] { underlay.Handle }, "New", "Select polyline", new[] { poly2.Handle }, Enter);
            Assert.False(All<DxfPdfUnderlay>(document.ModelSpace).Single().HasClipBoundary);
            Assert.Equal(beforeCount + 1, session.History.Count(line => line == "Invalid clipping boundary."));
        }

        private static byte[] SimpleTriangleGlyph()
        {
            var bytes = new List<byte>();

            void Short(int v)
            {
                bytes.Add((byte)(v >> 8));
                bytes.Add((byte)v);
            }

            Short(1);
            Short(0);
            Short(0);
            Short(600);
            Short(700);
            Short(2);
            Short(0);
            bytes.AddRange(new byte[] { 1, 1, 1 });
            Short(0);
            Short(600);
            Short(-300);
            Short(0);
            Short(0);
            Short(700);
            return bytes.ToArray();
        }

        // #71 LOW: TryReadNumber must not split 5l or produce +Infinity
        [Fact]
        public void Low71_ParserNumberToken_DoesNotSplitGluedKeywordOrProduceInfinity()
        {
            byte[] glued = Encoding.ASCII.GetBytes("5l");
            object token = new PdfParser(glued, 0, glued.Length, false).Read();
            var kw = Assert.IsType<PdfKeyword>(token);
            Assert.Equal("5l", kw.Value);

            byte[] huge = Encoding.ASCII.GetBytes(new string('9', 400));
            object hugeToken = new PdfParser(huge, 0, huge.Length, false).Read();
            Assert.False(hugeToken is double d && double.IsInfinity(d));
        }

        // #72 LOW: ReadLiteral normalizes unescaped CR and CRLF to LF
        [Fact]
        public void Low72_ParserLiteralString_NormalizesUnescapedCrAndCrLfToLf()
        {
            byte[] bytes = Encoding.ASCII.GetBytes("(a\r\nb\rc\\rd)");
            var parsed = Assert.IsType<PdfString>(new PdfParser(bytes, 0, bytes.Length, false).Read());
            Assert.Equal("a\nb\nc\rd", parsed.Text);
        }

        // #73 LOW: ReadArray rewinds before >> or endobj on unclosed array
        [Fact]
        public void Low73_ParserUnclosedArrayInDictionary_RewindsBeforeClosingDelimiter()
        {
            byte[] bytes = Encoding.ASCII.GetBytes("<< /A [1 2 >> /Next");
            var parser = new PdfParser(bytes, 0, bytes.Length, false);
            var dict = Assert.IsType<PdfDict>(parser.Read());
            Assert.True(dict.ContainsKey("A"));
            Assert.False(dict.ContainsKey("Next"));
            var next = Assert.IsType<PdfName>(parser.Read());
            Assert.Equal("Next", next.Value);
        }

        // #74 LOW: PdfString.Text decodes PDFDocEncoding bytes without BOM
        [Fact]
        public void Low74_PdfStringText_DecodesPdfDocEncodingBytes()
        {
            var text = new PdfString(new byte[] { 0xA0, 0x80, 0x84, 0x85 });
            Assert.Equal("\u20AC\u2022\u2014\u2013", text.Text);
        }

        // #75 LOW: Type 4 bitshift uses 32-bit logical shift and returns 0 when |shift| >= 32
        [Fact]
        public void Low75_Type4Bitshift_Uses32BitLogicalShiftWithZeroAt32()
        {
            var file = new PdfTestFile();
            int f1 = file.AddStream(
                "/FunctionType 4 /Domain [0 1] /Range [-2147483648 5000000000]",
                "{ pop 1 32 bitshift }"
            );
            int f2 = file.AddStream(
                "/FunctionType 4 /Domain [0 1] /Range [-2147483648 5000000000]",
                "{ pop -1 -1 bitshift }"
            );
            file.Page(string.Empty, string.Empty, out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));

            Assert.Equal(new[] { 0.0 }, PdfFunction.Parse(opened, new PdfRef(f1, 0)).Evaluate(new[] { 0.0 }));
            Assert.Equal(new[] { 2147483647.0 }, PdfFunction.Parse(opened, new PdfRef(f2, 0)).Evaluate(new[] { 0.0 }));
        }

        // #76 LOW: Rebuild checks word boundaries around "n g obj"
        [Fact]
        public void Low76_Rebuild_ChecksWordBoundariesAroundObjKeyword()
        {
            string raw =
                "%PDF-1.4\n"
                + "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
                + "2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n"
                + "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>\nendobj\n"
                + "% fake 1 0 object and x1 0 obj should not overwrite object 1\n";
            PdfDocument doc = PdfDocument.Open(Latin1(raw));
            Assert.Single(doc.Pages);
        }

        // #77 LOW: TJ word split works under negative font size
        [Fact]
        public void Low77_TJWordSplit_SplitsWordsUnderNegativeFontSize()
        {
            PdfScene scene = PdfDocument
                .Open(
                    PdfTestFile.OnePage(
                        "BT /F1 -10 Tf -1 0 0 -1 50 50 Tm [(A) -1000 (B)] TJ ET",
                        "/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>"
                    )
                )
                .Scene(1);
            Assert.Equal(2, scene.Items.Count);
            Assert.Equal("A", ((PdfWords)scene.Items[0]).Text);
            Assert.Equal("B", ((PdfWords)scene.Items[1]).Text);
        }

        // #78 LOW: -PDFATTACH refuses zero or negative scale factor and re-prompts
        [Fact]
        public void Low78_PdfAttachTyped_RejectsZeroOrNegativeScaleFactor()
        {
            CadDocument document = Host();
            string pdf = LayeredPdf();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdf, "1", "0,0", "0", "-5", "2", "0");

            Assert.Contains("Value must be positive and nonzero.", session.History);
            DxfPdfUnderlay underlay = Assert.Single(All<DxfPdfUnderlay>(document.ModelSpace));
            Assert.InRange(underlay.ScaleFactors.X, 1.999999, 2.000001);
        }

        // #84 LOW: PdfUnitScale reuses CadUnitScale.Millimetres for all DXF units
        [Fact]
        public void Low84_PdfUnitScale_SupportsAllDxfUnitsViaCadUnitScale()
        {
            double inchInMiles = CadCommands.PdfUnitScale("Inch", DxfUnits.Miles);
            Assert.InRange(inchInMiles, 25.4 / 1609344.0 - 1E-12, 25.4 / 1609344.0 + 1E-12);

            double surveyFootMm = 1200.0 / 3937.0 * 1000.0;
            double inchInSurveyFeet = CadCommands.PdfUnitScale("Inch", DxfUnits.USSurveyFeet);
            Assert.InRange(inchInSurveyFeet, 25.4 / surveyFootMm - 1E-9, 25.4 / surveyFootMm + 1E-9);
        }

        // Round 2 #1: Hybrid xref table marks ObjStm objects as 'f' while /XRefStm lists them as type 2 (ISO 32000-1 7.5.8.4)
        [Fact]
        public void Round2_HybridXRefStm_ResolvesObjectMarkedFreeInClassicTable()
        {
            var output = new MemoryStream();
            void Write(string s)
            {
                byte[] b = Latin1(s);
                output.Write(b, 0, b.Length);
            }

            Write("%PDF-1.5\n");
            long o1 = output.Position;
            Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            long o3 = output.Position;
            Write("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R >>\nendobj\n");
            long o4 = output.Position;
            Write("4 0 obj\n<< /Length 14 >>\nstream\n0 0 10 10 re f\nendstream\nendobj\n");

            // Object 2 (Pages dictionary) is stored compressed inside ObjStm 5.
            string head = "2 0 ";
            string body = "<< /Type /Pages /Count 1 /Kids [3 0 R] >>";
            byte[] objStmData = Latin1(head + body);
            long o5 = output.Position;
            Write(
                "5 0 obj\n<< /Type /ObjStm /N 1 /First "
                    + head.Length
                    + " /Length "
                    + objStmData.Length
                    + " >>\nstream\n"
            );
            output.Write(objStmData, 0, objStmData.Length);
            Write("\nendstream\nendobj\n");

            // /XRefStm (obj 6) holds type-2 entry for object 2 in ObjStm 5, index 0.
            byte[] xrefStmData = { 2, 0, 0, 0, 5, 0, 0 };
            long o6 = output.Position;
            Write(
                "6 0 obj\n<< /Type /XRef /Size 7 /W [1 4 2] /Index [2 1] /Length "
                    + xrefStmData.Length
                    + " >>\nstream\n"
            );
            output.Write(xrefStmData, 0, xrefStmData.Length);
            Write("\nendstream\nendobj\n");

            // Classic xref table lists object 2 as free ('f') per ISO 32000-1 7.5.8.4.
            long xrefAt = output.Position;
            Write(
                "xref\n0 7\n"
                    + "0000000000 65535 f \n"
                    + o1.ToString("0000000000")
                    + " 00000 n \n"
                    + "0000000000 65535 f \n"
                    + o3.ToString("0000000000")
                    + " 00000 n \n"
                    + o4.ToString("0000000000")
                    + " 00000 n \n"
                    + o5.ToString("0000000000")
                    + " 00000 n \n"
                    + o6.ToString("0000000000")
                    + " 00000 n \n"
                    + "trailer\n<< /Size 7 /Root 1 0 R /XRefStm "
                    + o6
                    + " >>\nstartxref\n"
                    + xrefAt
                    + "\n%%EOF\n"
            );

            byte[] pdfBytes = output.ToArray();
            PdfFile opened = PdfFile.Open(pdfBytes);
            Assert.IsType<PdfDict>(opened.Resolve(new PdfRef(2, 0)));

            PdfDocument doc = PdfDocument.Open(pdfBytes);
            Assert.Single(doc.Pages);
            Assert.Single(doc.Scene(1).Items);

            // Also verify that an incremental deletion of an object (Kind=0, A=0) never reads from an ObjStm at object 0,
            // proving the entry.Kind != 0 guard in Load is required.
            var inc = new MemoryStream();
            void WriteInc(string s)
            {
                byte[] b = Latin1(s);
                inc.Write(b, 0, b.Length);
            }

            WriteInc("%PDF-1.5\n");
            long i0 = inc.Position;
            string revHead = "4 0 ";
            string revBody = "(RevivedFromObj0)";
            byte[] obj0Data = Latin1(revHead + revBody);
            WriteInc(
                "0 0 obj\n<< /Type /ObjStm /N 1 /First "
                    + revHead.Length
                    + " /Length "
                    + obj0Data.Length
                    + " >>\nstream\n"
            );
            inc.Write(obj0Data, 0, obj0Data.Length);
            WriteInc("\nendstream\nendobj\n");
            long i1 = inc.Position;
            WriteInc("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            long i2 = inc.Position;
            WriteInc("2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n");
            long i3 = inc.Position;
            WriteInc("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>\nendobj\n");
            long i4 = inc.Position;
            WriteInc("4 0 obj\n(OldValue)\nendobj\n");
            long iXref1 = inc.Position;
            WriteInc(
                "xref\n0 5\n"
                    + i0.ToString("0000000000")
                    + " 00000 n \n"
                    + i1.ToString("0000000000")
                    + " 00000 n \n"
                    + i2.ToString("0000000000")
                    + " 00000 n \n"
                    + i3.ToString("0000000000")
                    + " 00000 n \n"
                    + i4.ToString("0000000000")
                    + " 00000 n \n"
                    + "trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n"
                    + iXref1
                    + "\n%%EOF\n"
            );
            long iXref2 = inc.Position;
            WriteInc(
                "xref\n4 1\n0000000000 65535 f \n"
                    + "trailer\n<< /Size 5 /Root 1 0 R /Prev "
                    + iXref1
                    + " >>\nstartxref\n"
                    + iXref2
                    + "\n%%EOF\n"
            );

            // Verifies entry.Kind != 0 in Load: a deleted object (Kind=0, A=0) must not read from ObjStm 0.
            PdfFile incOpened = PdfFile.Open(inc.ToArray());
            Assert.Null(incOpened.Resolve(new PdfRef(4, 0)));
        }

        // Round 2 #2: PDFCLIP and PDFLAYERS re-prompt on locked layer; PDFCLIP Select polyline re-prompts on invalid polyline
        [Fact]
        public void Round2_PdfClipAndPdfLayers_RepromptAfterLockedLayerOrInvalidPolyline()
        {
            CadDocument document = Host();
            string pdf = LayeredPdf();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdf, "1", "0,0", "1", "0");
            Run(session, "-PDFATTACH", pdf, "1", "5,0", "1", "0");
            List<DxfPdfUnderlay> underlays = All<DxfPdfUnderlay>(document.ModelSpace);
            Assert.Equal(2, underlays.Count);

            Run(session, "-LAYER", "New", "LockedPdf", Enter);
            DxfPdfUnderlay locked = underlays[0];
            DxfPdfUnderlay unlocked = underlays[1];
            document.ApplyEdit("Set layer", null, s =>
                ((DxfPdfUnderlay)s.Document.FindEntity(locked.Handle)).Layer = "LockedPdf"
            );
            CadLayerEditor.SetLocked(document, "LockedPdf", true);

            // PDFCLIP: picking locked underlay prints message and asks again; picking unlocked underlay clips it.
            Run(
                session,
                "PDFCLIP",
                new[] { locked.Handle },
                new[] { unlocked.Handle },
                "New",
                "Rectangular",
                "5.2,0.2",
                "6.5,1.5"
            );
            Assert.Contains("The object is on a locked layer.", session.History);
            Assert.False(((DxfPdfUnderlay)document.FindEntity(locked.Handle)).HasClipBoundary);
            Assert.True(((DxfPdfUnderlay)document.FindEntity(unlocked.Handle)).HasClipBoundary);

            // PDFLAYERS: picking locked underlay prints message and asks again; picking unlocked underlay switches Walls off.
            Run(session, "PDFLAYERS", new[] { locked.Handle }, new[] { unlocked.Handle }, "Walls", Enter);
            Assert.Empty(CadPdfLayers.Overrides((DxfPdfUnderlay)document.FindEntity(locked.Handle)));
            Assert.Equal(
                new Dictionary<string, bool> { ["Walls"] = false },
                CadPdfLayers.Overrides((DxfPdfUnderlay)document.FindEntity(unlocked.Handle))
            );

            // PDFCLIP Select polyline: picking 2-vertex closed polyline prints Invalid clipping boundary and asks again; picking triangle succeeds.
            var poly2 = new DxfPolyline { Closed = true };
            poly2.AddVertexAt(0, new GeoPoint2(5.0, 0.0), 0.0, 0.0, 0.0);
            poly2.AddVertexAt(1, new GeoPoint2(6.0, 1.0), 0.0, 0.0, 0.0);

            var poly3 = new DxfPolyline { Closed = true };
            poly3.AddVertexAt(0, new GeoPoint2(5.1, 0.1), 0.0, 0.0, 0.0);
            poly3.AddVertexAt(1, new GeoPoint2(6.5, 0.1), 0.0, 0.0, 0.0);
            poly3.AddVertexAt(2, new GeoPoint2(5.8, 1.4), 0.0, 0.0, 0.0);
            document.ApplyEdit("Add polylines", null, s =>
            {
                s.Append(document.ModelSpace, poly2);
                s.Append(document.ModelSpace, poly3);
            });

            Run(
                session,
                "PDFCLIP",
                new[] { unlocked.Handle },
                "New",
                "Yes",
                "Select polyline",
                new[] { poly2.Handle },
                new[] { poly3.Handle }
            );
            Assert.Contains("Invalid clipping boundary.", session.History);
            Assert.Equal(3, ((DxfPdfUnderlay)document.FindEntity(unlocked.Handle)).GetClipBoundary().Count);
        }

        [Fact]
        public void PdfClipSelectPolyline_MissPickWritesNothingSelectedAndReprompts_AndEnterEndsSilently()
        {
            CadDocument document = Host();
            string pdf = LayeredPdf();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdf, "1", "0,0", "1", "0");
            DxfPdfUnderlay underlay = Assert.Single(All<DxfPdfUnderlay>(document.ModelSpace));

            var line = new DxfLine(new GeoPoint3(0.0, 5.0, 0.0), new GeoPoint3(2.0, 5.0, 0.0));
            var triangle = new DxfPolyline { Closed = true };
            triangle.AddVertexAt(0, new GeoPoint2(0.1, 0.1), 0.0, 0.0, 0.0);
            triangle.AddVertexAt(1, new GeoPoint2(0.9, 0.1), 0.0, 0.0, 0.0);
            triangle.AddVertexAt(2, new GeoPoint2(0.5, 0.9), 0.0, 0.0, 0.0);
            document.ApplyEdit("Add entities", null, s =>
            {
                s.Append(document.ModelSpace, line);
                s.Append(document.ModelSpace, triangle);
            });

            // Enter at Select polyline: ends the command silently (AutoCAD 2021).
            int historyBeforeEnter = session.History.Count;
            Run(session, "PDFCLIP", new[] { underlay.Handle }, "New", "Select polyline", Enter);
            Assert.False(session.IsRunning);
            Assert.False(All<DxfPdfUnderlay>(document.ModelSpace).Single().HasClipBoundary);
            List<string> enterLines = session.History.Skip(historyBeforeEnter).ToList();
            Assert.DoesNotContain("Nothing Selected.", enterLines);
            Assert.DoesNotContain("Nothing selected.", enterLines);
            Assert.DoesNotContain("Selected object is not a polyline.", enterLines);

            // Miss pick ("99,99"), invalid text ("foo"), and non-polyline (line) each write AutoCAD 2021's message and ask again; valid triangle succeeds.
            int historyBeforeMiss = session.History.Count;
            Run(
                session,
                "PDFCLIP",
                new[] { underlay.Handle },
                "New",
                "Select polyline",
                "99,99",
                "foo",
                new[] { line.Handle },
                new[] { triangle.Handle }
            );
            Assert.False(session.IsRunning);
            List<string> missLines = session.History.Skip(historyBeforeMiss).ToList();
            Assert.Contains("Nothing Selected.", missLines);
            Assert.Contains("*Invalid selection*", missLines);
            Assert.Contains("Expects a point or Last", missLines);
            Assert.Contains("Selected object is not a polyline.", missLines);
            Assert.Equal(3, All<DxfPdfUnderlay>(document.ModelSpace).Single().GetClipBoundary().Count);
        }
    }

    /// <summary>Timing regression tests for PDF reading bounds.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class PdfAuditSpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void High10_RebuildWithHugeObjStmCountOnEmptyStream_FinishesUnderTwoSeconds()
        {
            string raw =
                "%PDF-1.5\n"
                + "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"
                + "2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n"
                + "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] >>\nendobj\n"
                + "4 0 obj\n<< /Type /ObjStm /N 2000000000 /First 0 /Length 0 >>\nstream\n\nendstream\nendobj\n";
            var watch = System.Diagnostics.Stopwatch.StartNew();
            PdfDocument doc = PdfDocument.Open(Encoding.GetEncoding("iso-8859-1").GetBytes(raw));
            watch.Stop();
            Assert.Single(doc.Pages);
            Assert.True(watch.ElapsedMilliseconds < 2000, "Rebuild took " + watch.ElapsedMilliseconds + " ms");
        }
    }
}
