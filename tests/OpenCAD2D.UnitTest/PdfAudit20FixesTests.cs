using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit20 findings in <c>src/OpenCAD2D.Core/Pdf/</c>.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class PdfAudit20FixesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "pdf-audit20-" + Guid.NewGuid().ToString("N")
        );

        public PdfAudit20FixesTests()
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

        private CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        private static byte[] SimpleTriangleRecord()
        {
            var bytes = new List<byte>();

            void Short(int v)
            {
                bytes.Add((byte)(v >> 8));
                bytes.Add((byte)v);
            }

            Short(1); // one contour
            Short(0);
            Short(0);
            Short(600);
            Short(700);
            Short(2); // last point index
            Short(0); // no instructions
            bytes.AddRange(new byte[] { 1, 1, 1 });
            Short(0);
            Short(600);
            Short(-300);
            Short(0);
            Short(0);
            Short(700);
            return bytes.ToArray();
        }

        private static byte[] CompositeRecord(params int[] glyphIndices)
        {
            var bytes = new List<byte>();

            void Short(int v)
            {
                bytes.Add((byte)(v >> 8));
                bytes.Add((byte)v);
            }

            Short(-1); // composite glyph
            Short(0);
            Short(0);
            Short(600);
            Short(700);

            for (int i = 0; i < glyphIndices.Length; i++)
            {
                int flags = 0x0002; // ARGS_ARE_XY_VALUES (byte dx, dy)
                if (i + 1 < glyphIndices.Length)
                {
                    flags |= 0x0020; // MORE_COMPONENTS
                }

                Short(flags);
                Short(glyphIndices[i]);
                bytes.Add(0);
                bytes.Add(0);
            }

            return bytes.ToArray();
        }

        // #2 HIGH: PdfTrueType composite glyph cycle and exponential DAG blowup
        [Fact]
        public void High02_CompositeTrueTypeGlyphCycleAndDag_DoesNotRepeatCyclesOrBlowUp()
        {
            List<GeometryHelper.UnitTest.Dxf.TrueTypeFile.Letter> letters =
                GeometryHelper.UnitTest.Dxf.TrueTypeFile.Letters();
            int triIndex = letters.FindIndex(l => l.Number == 'A');
            letters[triIndex].Record = SimpleTriangleRecord();

            int AddGlyph(int code)
            {
                letters.Add(new GeometryHelper.UnitTest.Dxf.TrueTypeFile.Letter(code, 600, 0, 0, 600, 700));
                return letters.Count - 1;
            }

            int cycleIndex = AddGlyph('B');
            // Self-cycle referencing triangle and itself: without cycle detection this duplicates 9 times (depth 0..8).
            letters[cycleIndex].Record = CompositeRecord(triIndex, cycleIndex);

            // 8-level DAG (C -> D -> E -> F -> G -> H -> I -> A) with 4 refs per level = 4^7 = 16,384 expansions without budget.
            int[] dag =
            {
                AddGlyph('C'),
                AddGlyph('D'),
                AddGlyph('E'),
                AddGlyph('F'),
                AddGlyph('G'),
                AddGlyph('H'),
                AddGlyph('I'),
            };

            for (int level = 0; level < dag.Length; level++)
            {
                int next = level + 1 < dag.Length ? dag[level + 1] : triIndex;
                letters[dag[level]].Record = CompositeRecord(next, next, next, next);
            }

            // Also verify a 20-component self-referencing composite (20^8 without cycle/visit guards) finishes cleanly.
            int fan20Index = AddGlyph('J');
            letters[fan20Index].Record = CompositeRecord(Enumerable.Repeat(fan20Index, 20).ToArray());

            byte[] fontBytes = GeometryHelper.UnitTest.Dxf.TrueTypeFile.Font(letters);
            PdfTrueType font = PdfTrueType.Read(fontBytes);
            Assert.NotNull(font);

            IReadOnlyList<double[]> cycleOutline = font.Outline(cycleIndex);
            Assert.Single(cycleOutline);
            Assert.Empty(font.Outline(fan20Index));

            IReadOnlyList<double[]> dagOutline = font.Outline(dag[0]);
            Assert.True(
                dagOutline.Count <= 512,
                "Expected bounded contours for composite DAG, got " + dagOutline.Count
            );
        }

        // #3 HIGH: PdfFunction Type 3 Stitching DAG exponential blowup and cycle
        [Fact]
        [Trait("Category", "Timing")]
        public void High03_StitchingFunctionDag_MemoizesInsteadOfExponentialReParsing()
        {
            var file = new PdfTestFile();
            int leaf = file.Add("<< /FunctionType 2 /Domain [0 1] /C0 [0] /C1 [1] /N 1 >>");

            // Build an 8-level DAG where each level references the next level 6 times (6^8 = 1,679,616 unmemoized parses).
            int current = leaf;

            for (int level = 0; level < 8; level++)
            {
                string refs = string.Join(" ", Enumerable.Repeat(current + " 0 R", 6));
                current = file.Add(
                    "<< /FunctionType 3 /Domain [0 1] /Functions ["
                        + refs
                        + "] /Bounds [0.2 0.4 0.6 0.8 0.9] /Encode [0 1 0 1 0 1 0 1 0 1 0 1] >>"
                );
            }

            // Also verify a 20-way 8-level DAG (20^8 = 2.56e10 without memoization) and a direct cycle.
            int current20 = leaf;
            string bounds20 = string.Join(
                " ",
                Enumerable
                    .Range(1, 19)
                    .Select(i => (i / 20.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))
            );
            string encode20 = string.Join(" ", Enumerable.Repeat("0 1", 20));

            for (int level = 0; level < 8; level++)
            {
                string refs = string.Join(" ", Enumerable.Repeat(current20 + " 0 R", 20));
                current20 = file.Add(
                    "<< /FunctionType 3 /Domain [0 1] /Functions ["
                        + refs
                        + "] /Bounds ["
                        + bounds20
                        + "] /Encode ["
                        + encode20
                        + "] >>"
                );
            }

            int tooDeep20 = file.Add(
                "<< /FunctionType 3 /Domain [0 1] /Functions ["
                    + string.Join(" ", Enumerable.Repeat(current20 + " 0 R", 20))
                    + "] /Bounds ["
                    + bounds20
                    + "] /Encode ["
                    + encode20
                    + "] >>"
            );

            int cycleFn = file.Reserve();
            file.Set(
                cycleFn,
                "<< /FunctionType 3 /Domain [0 1] /Functions [" + cycleFn + " 0 R] /Bounds [] /Encode [0 1] >>"
            );

            file.Page(string.Empty, string.Empty, out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));

            var watch = Stopwatch.StartNew();
            PdfFunction fn = PdfFunction.Parse(opened, new PdfRef(current, 0));
            PdfFunction fn20 = PdfFunction.Parse(opened, new PdfRef(current20, 0));
            PdfFunction fnTooDeep = PdfFunction.Parse(opened, new PdfRef(tooDeep20, 0));
            PdfFunction cyclic = PdfFunction.Parse(opened, new PdfRef(cycleFn, 0));
            watch.Stop();

            Assert.NotNull(fn);
            Assert.NotNull(fn20);
            Assert.Null(fnTooDeep);
            Assert.Null(cyclic);
            Assert.True(
                watch.ElapsedMilliseconds < 250,
                "Stitching DAG parse took " + watch.ElapsedMilliseconds + " ms"
            );
            double[] result = fn.Evaluate(new[] { 0.5 });
            Assert.Single(result);
            Assert.True(!double.IsNaN(result[0]) && !double.IsInfinity(result[0]));
        }

        // #4 HIGH: PdfFont Type0 /W and ToUnicode bfrange out-of-range 32-bit codes
        [Fact]
        public void High04_Type0WidthsAndToUnicodeOutOfRangeCodes_AreNotStoredInDictionaries()
        {
            var file = new PdfTestFile();
            var cmap = new StringBuilder();
            cmap.Append("1 begincodespacerange <0000> <FFFF> endcodespacerange\n");
            cmap.Append("3 beginbfrange\n");
            cmap.Append("<0041> <0042> <0041>\n");
            cmap.Append("<00010000> <0001FFFF> <0041>\n");
            cmap.Append("<80000000> <8000FFFF> <0041>\n");
            cmap.Append("endbfrange\n");
            int toUnicode = file.AddStream(string.Empty, cmap.ToString(), flate: true);

            int cid = file.Add(
                "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Test /DW 1000 /W [65 66 500 65536 131071 500 131072 196607 500] >>"
            );
            int type0 = file.Add(
                "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /Identity-H /DescendantFonts ["
                    + cid
                    + " 0 R] /ToUnicode "
                    + toUnicode
                    + " 0 R >>"
            );
            file.Page(string.Empty, "/Font << /F0 " + type0 + " 0 R >>", out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));
            PdfFont font = PdfFont.Load(opened, opened.Dict(new PdfRef(type0, 0)));

            // Valid 16-bit codes work.
            Assert.Equal(500.0, font.Width(65));
            Assert.Equal("A", font.TextOf(0x0041));
            Assert.Equal("B", font.TextOf(0x0042));

            // Out-of-range 32-bit and negative codes must not have been stored.
            Assert.Equal(1000.0, font.Width(65536));
            Assert.Equal(1000.0, font.Width(131072));
            Assert.Equal(string.Empty, font.TextOf(0x00010000));
            Assert.Equal(string.Empty, font.TextOf(unchecked((int)0x80000000)));
        }

        // #24 MEDIUM: PDFLAYERS command prompt splits "All off" and layer names with spaces
        [Fact]
        public void Medium24_PdfLayersCommand_SupportsAllOffAndLayerNamesWithSpaces()
        {
            var file = new PdfTestFile();
            int layer1 = file.Add("<< /Type /OCG /Name (Layer 1) >>");
            int walls = file.Add("<< /Type /OCG /Name (Walls) >>");
            int pages = file.Reserve();
            int content = file.AddStream(
                string.Empty,
                "/OC /L1 BDC 1 0 0 rg 0 0 20 20 re f EMC /OC /L2 BDC 0 0 1 rg 30 0 20 20 re f EMC"
            );
            int page = file.Add(
                "<< /Type /Page /Parent "
                    + pages
                    + " 0 R /MediaBox [0 0 144 144] /Contents "
                    + content
                    + " 0 R /Resources << /Properties << /L1 "
                    + layer1
                    + " 0 R /L2 "
                    + walls
                    + " 0 R >> >> >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = file.Add(
                "<< /Type /Catalog /Pages "
                    + pages
                    + " 0 R /OCProperties << /OCGs ["
                    + layer1
                    + " 0 R "
                    + walls
                    + " 0 R] /D << /Order ["
                    + layer1
                    + " 0 R "
                    + walls
                    + " 0 R] >> >> >>"
            );
            string pdfPath = Path.Combine(_folder, "spaced-layers.pdf");
            File.WriteAllBytes(pdfPath, file.Build(root));

            CadDocument document = Host();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdfPath, "1", "0,0", "1", "0");
            DxfPdfUnderlay underlay = All<DxfPdfUnderlay>(document.ModelSpace).Single();

            // Typed "All off" on the command line must turn every layer off, not split into "All" (= All on) + "off".
            int historyStart = session.History.Count;
            Run(session, "PDFLAYERS", new[] { underlay.Handle });
            session.FeedLine("All off");
            session.Enter();
            IReadOnlyDictionary<string, bool> afterAllOff = CadPdfLayers.Overrides(
                All<DxfPdfUnderlay>(document.ModelSpace).Single()
            );
            Assert.False(afterAllOff["Layer 1"]);
            Assert.False(afterAllOff["Walls"]);
            Assert.DoesNotContain("No matching layer found.", session.History.Skip(historyStart));

            // Typing a layer name containing a space ("Layer 1") must switch it back on.
            historyStart = session.History.Count;
            Run(session, "PDFLAYERS", new[] { underlay.Handle });
            session.FeedLine("Layer 1");
            session.Enter();
            IReadOnlyDictionary<string, bool> afterToggle = CadPdfLayers.Overrides(
                All<DxfPdfUnderlay>(document.ModelSpace).Single()
            );
            Assert.True(afterToggle["Layer 1"]);
            Assert.False(afterToggle["Walls"]);
            Assert.DoesNotContain("No matching layer found.", session.History.Skip(historyStart));
        }

        // #26 MEDIUM: PdfImages.ApplyMasks ignores numeric /Decode [d0 d1] endpoints on /SMask
        [Fact]
        public void Medium26_SoftMaskDecodeEndpoints_InterpolateAlphaLinearly()
        {
            byte AlphaForDecode(string decodeArray, byte sample)
            {
                var file = new PdfTestFile();
                int mask = file.AddStream(
                    "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Decode "
                        + decodeArray,
                    new[] { sample }
                );
                int image = file.AddStream(
                    "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask "
                        + mask
                        + " 0 R",
                    new byte[] { 255, 255, 255 }
                );
                file.Page("q 10 0 0 10 0 0 cm /Im0 Do Q", "/XObject << /Im0 " + image + " 0 R >>", out int root);
                var picture = Assert.IsType<PdfPicture>(
                    Assert.Single(PdfDocument.Open(file.Build(root)).Scene(1).Items)
                );

                using (var bitmap = new Bitmap(new MemoryStream(picture.Bytes)))
                {
                    return bitmap.GetPixel(0, 0).A;
                }
            }

            // /Decode [0 0.5] with sample 255 -> alpha = 0.5 -> 128 (not 255).
            Assert.Equal((byte)128, AlphaForDecode("[0 0.5]", 255));
            // /Decode [0.5 0.0] with sample 0 -> alpha = 0.5 -> 128 (not 255).
            Assert.Equal((byte)128, AlphaForDecode("[0.5 0.0]", 0));
        }

        // #27 MEDIUM: Stray Q / EMC inside Form XObject and q overflow past 256
        [Fact]
        public void Medium27_FormXObjectStrayQAndEmc_AndDeepQOverflow_KeepOuterStacksIntact()
        {
            var file = new PdfTestFile();
            int formQ = file.AddStream("/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "Q");
            int formEmc = file.AddStream("/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "EMC");
            int walls = file.Add("<< /Type /OCG /Name (Walls) >>");
            int pages = file.Reserve();
            int content = file.AddStream(
                string.Empty,
                "q 1 0 0 rg /FQ Do Q 0 0 10 10 re f "
                    + "/OC /L1 BDC /FE Do 20 0 10 10 re f EMC "
                    + "0 1 0 rg "
                    + string.Concat(Enumerable.Repeat("q ", 260))
                    + "0 0 1 rg Q 40 0 10 10 re f"
            );
            int page = file.Add(
                "<< /Type /Page /Parent "
                    + pages
                    + " 0 R /MediaBox [0 0 100 100] /Contents "
                    + content
                    + " 0 R /Resources << /XObject << /FQ "
                    + formQ
                    + " 0 R /FE "
                    + formEmc
                    + " 0 R >> /Properties << /L1 "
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
            PdfScene scene = PdfDocument.Open(file.Build(root)).Scene(1);

            Assert.Equal(3, scene.Items.Count);
            // First rect: Q after /FQ Do must restore the outer black fill (not stay red).
            Assert.Equal(0x000000, Assert.IsType<PdfFill>(scene.Items[0]).Rgb);
            // Second rect: stray EMC inside /FE Do must not pop outer /OC /L1.
            Assert.NotNull(scene.Items[1].Oc);
            // Third rect: single Q after 260 q's must only cancel overflowed q #260, keeping blue fill.
            Assert.Equal(0x0000FF, Assert.IsType<PdfFill>(scene.Items[2]).Rgb);
        }

        // #28 MEDIUM: TJ large positive (leftward) adjustment and leading adjustment before first glyph
        [Fact]
        public void Medium28_TjLargePositiveAdjustmentAndLeadingAdjustment_SplitWordsAndPreserveWidth()
        {
            var file = new PdfTestFile();
            int font = file.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            file.Page(
                "BT /F1 10 Tf [(Right) 5000 (Left)] TJ ET "
                    + "BT /F1 10 Tf 0 20 Td (Hello) Tj ET "
                    + "BT /F1 10 Tf 0 40 Td [200 (Hello)] TJ ET",
                "/Font << /F1 " + font + " 0 R >>",
                out int root
            );
            PdfScene scene = PdfDocument.Open(file.Build(root)).Scene(1);

            List<PdfWords> words = scene.Items.OfType<PdfWords>().ToList();
            Assert.Equal(4, words.Count);
            Assert.Equal("Right", words[0].Text);
            Assert.Equal("Left", words[1].Text);
            Assert.Equal("Hello", words[2].Text);
            Assert.Equal("Hello", words[3].Text);
            Assert.True(
                Math.Abs(words[2].Width - words[3].Width) <= 1E-6,
                "Expected identical width for leading-adjusted TJ, got " + words[3].Width + " vs " + words[2].Width
            );
        }

        // #30 MEDIUM: PDFCLIP on underlay with singular transform throws unhandled InvalidOperationException
        [Fact]
        public void Medium30_PdfClipOnSingularUnderlayTransform_ReportsInvalidBoundaryWithoutThrowing()
        {
            var pdf = new PdfTestFile();
            pdf.Page("0 0 100 100 re S", string.Empty, out int root);
            string pdfPath = Path.Combine(_folder, "plain.pdf");
            File.WriteAllBytes(pdfPath, pdf.Build(root));

            CadDocument document = Host();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdfPath, "1", "0,0", "2", "0");
            string corruptDxf = Path.Combine(_folder, "singular-underlay.dxf");
            document.Database.Save(corruptDxf);

            // Corrupt group 41 (X scale factor) of the PDFUNDERLAY entity to 0 so Transform is singular.
            string dxfText = File.ReadAllText(corruptDxf);
            int entityAt = dxfText.IndexOf("AcDbUnderlayReference", StringComparison.Ordinal);
            Assert.True(entityAt >= 0);
            int code41 = dxfText.IndexOf("\n 41\n", entityAt, StringComparison.Ordinal);
            if (code41 < 0)
            {
                code41 = dxfText.IndexOf("\n41\n", entityAt, StringComparison.Ordinal);
            }

            Assert.True(code41 >= 0);
            int valStart = dxfText.IndexOf('\n', code41 + 1) + 1;
            int valEnd = dxfText.IndexOf('\n', valStart);
            dxfText = dxfText.Substring(0, valStart) + "0.0" + dxfText.Substring(valEnd);
            File.WriteAllText(corruptDxf, dxfText);

            CadDocument reopened = CadDocument.Open(corruptDxf);
            DxfPdfUnderlay underlay = All<DxfPdfUnderlay>(reopened.ModelSpace).Single();
            Assert.Equal(0.0, underlay.ScaleFactors.X);
            Assert.Throws<InvalidOperationException>(() => underlay.Transform.Inverse(session.Tolerance));

            CadCommandSession reopenedSession = Session(reopened);
            int historyStart = reopenedSession.History.Count;
            Run(reopenedSession, "PDFCLIP", new[] { underlay.Handle }, "New", "Rectangular", "0,0", "10,10");

            Assert.False(reopenedSession.IsRunning);
            List<string> lines = reopenedSession.History.Skip(historyStart).ToList();
            Assert.Contains("Invalid clipping boundary.", lines);
            Assert.DoesNotContain(lines, line => line.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0);
            Assert.False(All<DxfPdfUnderlay>(reopened.ModelSpace).Single().HasClipBoundary);
        }

        // #31 MEDIUM: /Contents array repeating a stream past 400 MB cap, while a single stream > 64 MB still draws
        [Fact]
        [Trait("Category", "Timing")]
        public void Medium31_RepeatedContentsStreamsPastCap_DropsContentWhileLargeSingleStreamDraws()
        {
            // (a) Single stream > 64 MB (70 MB of spaces + one stroke) draws just as on main (bounded by PdfFilters.MostBytes = 400 MB).
            byte[] largeSingle = new byte[70 * 1024 * 1024 + 16];
            for (int i = 0; i < 70 * 1024 * 1024; i++)
            {
                largeSingle[i] = (byte)' ';
            }

            byte[] draw = Encoding.ASCII.GetBytes("0 0 m 10 10 l S\n");
            Buffer.BlockCopy(draw, 0, largeSingle, 70 * 1024 * 1024, draw.Length);
            var singleFile = new PdfTestFile();
            int singleStream = singleFile.AddStream(string.Empty, largeSingle, flate: true);
            int singlePages = singleFile.Reserve();
            int singlePage = singleFile.Add(
                "<< /Type /Page /Parent "
                    + singlePages
                    + " 0 R /MediaBox [0 0 100 100] /Contents "
                    + singleStream
                    + " 0 R >>"
            );
            singleFile.Set(singlePages, "<< /Type /Pages /Count 1 /Kids [" + singlePage + " 0 R] >>");
            int singleRoot = singleFile.Add("<< /Type /Catalog /Pages " + singlePages + " 0 R >>");

            PdfScene singleScene = PdfDocument.Open(singleFile.Build(singleRoot)).Scene(1);
            Assert.Single(singleScene.Items);
            Assert.Empty(singleScene.Dropped);

            // (b) Repeated /Contents array whose concatenated total passes 400 MB (1 MB x 450 = 450 MB) is refused fast.
            var arrayFile = new PdfTestFile();
            byte[] chunk = Encoding.ASCII.GetBytes(new string(' ', 1024 * 1024));
            int stream = arrayFile.AddStream(string.Empty, chunk, flate: true);
            string contentsArray = "[" + string.Join(" ", Enumerable.Repeat(stream + " 0 R", 450)) + "]";
            int pages = arrayFile.Reserve();
            int page = arrayFile.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [0 0 100 100] /Contents " + contentsArray + " >>"
            );
            arrayFile.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + page + " 0 R] >>");
            int root = arrayFile.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");

            var watch = Stopwatch.StartNew();
            PdfScene scene = PdfDocument.Open(arrayFile.Build(root)).Scene(1);
            watch.Stop();
            Assert.Contains("content that could not be read", scene.Dropped);
            Assert.True(
                watch.ElapsedMilliseconds < 1000,
                "Repeated /Contents check took " + watch.ElapsedMilliseconds + " ms"
            );
        }

        // #51 LOW: Overflowing MediaBox/UserUnit and /Type /Pages node without /Kids
        [Fact]
        public void Low51_OverflowingMediaBoxOrUserUnit_AndEmptyPagesNode_AreHandledSafely()
        {
            var file = new PdfTestFile();
            int pages = file.Reserve();
            int emptyPages = file.Add("<< /Type /Pages /Parent " + pages + " 0 R /Count 0 >>");
            int page = file.Add(
                "<< /Type /Page /Parent " + pages + " 0 R /MediaBox [-1e308 0 1e308 100] /UserUnit 1e308 >>"
            );
            file.Set(pages, "<< /Type /Pages /Count 1 /Kids [" + emptyPages + " 0 R " + page + " 0 R] >>");
            int root = file.Add("<< /Type /Catalog /Pages " + pages + " 0 R >>");

            PdfDocument doc = PdfDocument.Open(file.Build(root));
            PdfPage single = Assert.Single(doc.Pages);
            Assert.True(!double.IsNaN(single.Width) && !double.IsInfinity(single.Width));
            Assert.True(!double.IsNaN(single.Height) && !double.IsInfinity(single.Height));
            Assert.True(!double.IsNaN(single.WidthInches) && !double.IsInfinity(single.WidthInches));
            Assert.True(!double.IsNaN(single.HeightInches) && !double.IsInfinity(single.HeightInches));
        }

        // #52 LOW: Type 0 Unicode CMap drops BMP characters in U+E000..U+FFFF
        [Fact]
        public void Low52_Type0UnicodeEncoding_PreservesBmpCharactersAboveSurrogates()
        {
            var file = new PdfTestFile();
            int cid = file.Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Test /DW 1000 >>");
            int type0 = file.Add(
                "<< /Type /Font /Subtype /Type0 /BaseFont /Test /Encoding /UniJIS-UCS2-H /DescendantFonts ["
                    + cid
                    + " 0 R] >>"
            );
            file.Page(string.Empty, "/Font << /F0 " + type0 + " 0 R >>", out int root);
            PdfFile opened = PdfFile.Open(file.Build(root));
            PdfFont font = PdfFont.Load(opened, opened.Dict(new PdfRef(type0, 0)));

            Assert.Equal("\uFF01", font.TextOf(0xFF01));
            Assert.Equal("\uE000", font.TextOf(0xE000));
            Assert.Equal(string.Empty, font.TextOf(0xD800));
            Assert.Equal(string.Empty, font.TextOf(0xDFFF));
        }

        // #65 LOW: PdfImages.Png keeps Fastest zlib compression so PDF image bytes stay bit-for-bit identical to main
        [Fact]
        public void Low65_PdfImagePng_MatchesMainBytesBitForBitAndKeepsDefaultOptimalForPlotStyles()
        {
            var file = new PdfTestFile();
            int mask = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8",
                new byte[] { 255, 255, 255, 128 }
            );
            int image = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask "
                    + mask
                    + " 0 R",
                new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255 }
            );
            file.Page("q 10 0 0 10 0 0 cm /Im0 Do Q", "/XObject << /Im0 " + image + " 0 R >>", out int root);
            var picture = Assert.IsType<PdfPicture>(Assert.Single(PdfDocument.Open(file.Build(root)).Scene(1).Items));

            string sha256;
            using (var sha = SHA256.Create())
            {
                sha256 = BitConverter.ToString(sha.ComputeHash(picture.Bytes)).Replace("-", string.Empty);
            }

            // Hash pinned from main (0x78 0x01 header + CompressionLevel.Fastest + Adler-32).
            Assert.Equal("EAC6DC7D445E6FC7FCE79B6AA29AF1AA77EF39CE25D040B7A38416D19537E8E9", sha256);

            // Default CadPlotStyleSheet.Zlib keeps Optimal (0x78 0x9C) for plot-style callers.
            byte[] sample = Encoding.ASCII.GetBytes("plot style sample text");
            byte[] optimal = CadPlotStyleSheet.Zlib(sample);
            byte[] fastest = CadPlotStyleSheet.Zlib(sample, CompressionLevel.Fastest);
            Assert.Equal((byte)0x78, optimal[0]);
            Assert.Equal((byte)0x9C, optimal[1]);
            Assert.Equal((byte)0x78, fastest[0]);
            Assert.Equal((byte)0x01, fastest[1]);
        }
    }
}
