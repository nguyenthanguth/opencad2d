using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// PDFIMPORT and -PDFIMPORT: a page of a PDF as objects of the drawing. The prompts, the variables and the kinds of
    /// object are those measured in AutoCAD 2021's console on PDFs written for it. At scale 1 an inch of the page is one
    /// unit of the drawing, whatever its units are, so most tests here import at 25.4, where a millimetre is one.
    /// </summary>
    public sealed partial class PdfImportTests : IDisposable
    {
        /// <summary>A point of a page in millimetres.</summary>
        private const double Mm = 25.4 / 72.0;

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "oc2d-pi-" + Guid.NewGuid().ToString("N"));

        public PdfImportTests()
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

        private string Pdf(
            string content,
            string resources = "",
            string name = "page.pdf",
            string box = "[0 0 288 216]"
        )
        {
            var file = new PdfTestFile();
            file.Page(content, resources, out int root, box);
            string path = Path.Combine(_folder, name);
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        private CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        private static CadCommandSession Import(CadDocument document, string pdf)
        {
            return Run(Session(document), "-PDFIMPORT", Enter, pdf, "1", "0,0", "25.4", "0");
        }

        private static List<T> Made<T>(CadDocument document)
            where T : DxfEntity => All<T>(document.ModelSpace);

        private static void At(double x, double y, GeoPoint2 actual)
        {
            Near(new GeoPoint2(x * Mm, y * Mm), actual, 1E-3);
        }

        private static List<GeoPoint2> Vertices(DxfPolyline polyline) =>
            Enumerable.Range(0, polyline.NumberOfVertices).Select(polyline.GetPoint2dAt).ToList();

        [Fact]
        public void Prompts_AndMessages_AreAutoCads()
        {
            string pdf = Pdf("10 10 m 110 10 l S");
            CadDocument document = Host();
            CadCommandSession session = Run(Session(document), "-PDFIMPORT");
            Assert.Equal("Select PDF underlay or [File] <File>:", session.Prompt.Text);
            Run(session, Enter);
            Assert.Equal("Enter filename for PDF import:", session.Prompt.Text);
            Run(session, Enter);
            Assert.Contains("Filename cannot be blank", session.History);
            Run(session, Path.Combine(_folder, "none"));
            Assert.Contains("File " + Path.Combine(_folder, "none") + ".pdf does not exist.", session.History);
            Run(session, pdf);
            Assert.Equal("Enter page number or [?] <1>:", session.Prompt.Text);
            Run(session, "5");
            Assert.Contains("There is no 5 in " + pdf + ".", session.History);
            Run(session, "?", "3");
            Assert.Contains("No matching page found.", session.History);
            Run(session, "1");
            Assert.Equal("Specify insertion point <0,0>:", session.Prompt.Text);
            Run(session, Enter);
            Assert.Equal("Specify scale factor <1.0>:", session.Prompt.Text);
            Run(session, "0");
            Assert.Contains("Value must be positive and nonzero.", session.History);
            Run(session, Enter);
            Assert.Equal("Specify rotation <0>:", session.Prompt.Text);
            Run(session, Enter);
            Assert.Contains("Importing page 1 of PDF file: " + pdf + "...", session.History);
            Assert.Contains("Imported page 1 of page.pdf: 1 polyline on 1 layer.", session.History);
            Assert.False(session.IsRunning);
            Assert.Single(Made<DxfPolyline>(document));
        }

        [Fact]
        public void Variables_HaveAutoCadsDefaults_AndRanges()
        {
            CadCommandSession session = Session(Host());
            Assert.Equal(6, session.Editor.GetVariable("PDFIMPORTMODE"));
            Assert.Equal(8, session.Editor.GetVariable("PDFIMPORTFILTER"));
            Assert.Equal(0, session.Editor.GetVariable("PDFIMPORTLAYERS"));
            Assert.Equal("PDF Images", session.Editor.GetVariable("PDFIMPORTIMAGEPATH"));
            Run(session, "PDFIMPORTMODE", "31", "PDFIMPORTFILTER", "15", "PDFIMPORTLAYERS", "2");
            Assert.Equal(31, session.Editor.GetVariable("PDFIMPORTMODE"));
            Assert.Equal(15, session.Editor.GetVariable("PDFIMPORTFILTER"));
            Assert.Equal(2, session.Editor.GetVariable("PDFIMPORTLAYERS"));
        }

        [Fact]
        public void Paths_ComeAsPolylines_Circles_Arcs_AndSplines()
        {
            const double K = 0.5522847498307936;
            var content = new StringBuilder("1 w 10 200 m 110 200 l S 130 180 60 30 re S ");
            content.Append(Circle(230, 190, 20)).Append(" S ");
            content.Append(FormattableString.Invariant($"40 120 m 40 {120 + 30 * K} {10 + 30 * K} 150 10 150 c S "));
            content.Append("60 120 m 90 170 110 100 140 140 c S ");
            content.Append(
                FormattableString.Invariant(
                    $"160 120 m 190 120 l {190 + 20 * K} 120 210 {140 - 20 * K} 210 140 c 210 160 l S"
                )
            );
            CadDocument document = Host();
            Import(document, Pdf(content.ToString()));

            DxfCircle circle = Assert.Single(Made<DxfCircle>(document));
            At(230, 190, new GeoPoint2(circle.Center.X, circle.Center.Y));
            Assert.Equal(20 * Mm, circle.Radius, 3);
            DxfArc arc = Assert.Single(Made<DxfArc>(document));
            At(10, 120, new GeoPoint2(arc.Center.X, arc.Center.Y));
            Assert.Equal(30 * Mm, arc.Radius, 3);
            Assert.Equal(0.0, Math.Sin(arc.StartAngle), 3);
            Assert.Equal(1.0, Math.Sin(arc.EndAngle), 3);
            DxfSpline spline = Assert.Single(Made<DxfSpline>(document));
            Assert.Equal(3, spline.Degree);
            Assert.Equal(4, spline.NumControlPoints);

            List<DxfPolyline> polylines = Made<DxfPolyline>(document);
            Assert.Equal(3, polylines.Count);
            DxfPolyline line = polylines.Single(p => p.NumberOfVertices == 2);
            At(10, 200, line.GetPoint2dAt(0));
            At(110, 200, line.GetPoint2dAt(1));
            DxfPolyline rectangle = polylines.Single(p => p.Closed);
            Assert.Equal(4, rectangle.NumberOfVertices);
            DxfPolyline run = polylines.Single(p => !p.Closed && p.NumberOfVertices == 4);
            Assert.Equal(Math.Tan(Math.PI / 8.0), run.GetBulgeAt(1), 3);
            Assert.All(Made<DxfEntity>(document), e => Assert.Equal("PDF_Geometry", e.Layer));
        }

        private static string Circle(double x, double y, double r)
        {
            double k = r * 0.5522847498307936;
            return FormattableString.Invariant(
                $"{x + r} {y} m {x + r} {y + k} {x + k} {y + r} {x} {y + r} c {x - k} {y + r} {x - r} {y + k} {x - r} {y} c {x - r} {y - k} {x - k} {y - r} {x} {y - r} c {x + k} {y - r} {x + r} {y - k} {x + r} {y} c h"
            );
        }

        [Fact]
        public void Widths_AreTheNearestLineweights_AndColoursCome()
        {
            CadDocument document = Host();
            Import(
                document,
                Pdf("0 w 10 10 m 60 10 l S 0.51 w 10 20 m 60 20 l S 6 w 10 30 m 60 30 l S 1 0 0 RG 10 40 m 60 40 l S")
            );
            List<DxfPolyline> lines = Made<DxfPolyline>(document).OrderBy(p => p.GetPoint2dAt(0).Y).ToList();
            Assert.Equal(
                new[] { DxfLineWeight.LineWeight000, DxfLineWeight.LineWeight018, DxfLineWeight.LineWeight211 },
                lines.Take(3).Select(p => p.LineWeight)
            );
            Assert.True(lines[0].Color.IsByLayer);
            Assert.Equal(1, lines[3].ColorIndex);
        }

        [Fact]
        public void Join_MakesOnePolyline_OfPathsThatMeet_UnlessItIsOff()
        {
            const string content =
                "10 100 m 40 100 l S 40 100 m 40 80 l S 40 80 m 10 100 l S 1 0 0 RG 40 80 m 70 80 l S";
            CadDocument document = Host();
            Import(document, Pdf(content));
            Assert.Equal(2, Made<DxfPolyline>(document).Count);
            DxfPolyline joined = Made<DxfPolyline>(document).Single(p => p.Closed);
            Assert.Equal(3, joined.NumberOfVertices);

            CadDocument apart = Host();
            Run(Session(apart), "PDFIMPORTMODE", "2");
            CadCommandSession session = Session(apart);
            Run(session, "PDFIMPORTMODE", "2", "-PDFIMPORT", Enter, Pdf(content), "1", "0,0", "1", "0");
            Assert.Equal(4, Made<DxfPolyline>(apart).Count);
        }

        [Fact]
        public void Fills_AreSolidsAndHatches_HalfSeeThrough_WhiteOnesTooAsAutoCad()
        {
            string pdf = Pdf(
                "1 0 0 rg 10 160 m 60 160 l 35 200 l h f 0 1 0 rg 70 160 40 30 re f "
                    + "0.5 g 180 160 m 240 160 l 240 200 l 210 175 l 180 200 l h f "
                    + "0 g 10 90 60 50 re 25 105 30 20 re f* 1 g 150 20 40 40 re f "
                    + "0 g 200 90 40 40 re f 1 g 210 100 20 20 re f"
            );
            CadDocument document = Host();
            Import(document, pdf);
            Assert.Equal(5, Made<DxfSolid>(document).Count);
            List<DxfHatch> hatches = Made<DxfHatch>(document);
            Assert.Equal(2, hatches.Count);
            Assert.Contains(hatches, h => h.NumberOfLoops == 2);
            Assert.All(Made<DxfEntity>(document), e => Assert.Equal("PDF_Solid Fills", e.Layer));
            Assert.All(Made<DxfEntity>(document), e => Assert.Equal((byte)127, e.Transparency.Alpha));

            CadDocument hatched = Host();
            Run(Session(hatched), "PDFIMPORTMODE", "14", "-PDFIMPORT", Enter, pdf, "1", "0,0", "25.4", "0");
            Assert.Empty(Made<DxfSolid>(hatched));
            Assert.Equal(7, Made<DxfHatch>(hatched).Count);
        }

        [Fact]
        public void Words_AreMText_StandingWhereThePageHasThem()
        {
            const string font = "/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>";
            string pdf = Pdf("BT /F1 12 Tf 10 200 Td (HHH) Tj ET BT /F1 20 Tf 0 1 -1 0 150 40 Tm (HHH) Tj ET", font);
            CadDocument document = Host();
            Import(document, pdf);
            List<DxfMText> texts = Made<DxfMText>(document).OrderBy(t => t.Rotation).ToList();
            Assert.Equal(2, texts.Count);
            Assert.Equal("HHH", texts[0].Contents);
            Assert.Equal("PDF Arial", texts[0].TextStyleName);
            Assert.Equal("PDF_Text", texts[0].Layer);

            // Helvetica H is 722 thousandths wide, its capitals 716 high.
            double height = 0.716 * 12 * Mm;
            Assert.Equal(height, texts[0].TextHeight, 0.01 * height);
            Assert.Equal(Math.PI / 2.0, texts[1].Rotation, 3);

            DisplayText2 shown = document
                .GetDisplay(document.ModelSpace)
                .Items.OfType<DisplayText2>()
                .Single(t => Math.Abs(t.Rotation) < 1E-6);
            Assert.Equal(10 * Mm, shown.Bounds.MinX, 0.01 * height);
            Assert.Equal(200 * Mm, shown.Bounds.MinY, 0.01 * height);
            Assert.Equal((10 + 3 * 0.722 * 12) * Mm, shown.Bounds.MaxX, 0.02 * height);
        }

        [Fact]
        public void Words_OfOneLine_AreOneText_AndAColumnApartIsItsOwn()
        {
            const string font = "/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>";
            CadDocument document = Host();
            Import(document, Pdf("BT /F1 10 Tf 10 50 Td (First) Tj 30 0 Td (Second) Tj 100 0 Td (Far) Tj ET", font));
            List<DxfMText> texts = Made<DxfMText>(document);
            Assert.Equal(2, texts.Count);
            Assert.Contains(texts, t => t.Text == "First Second");
            Assert.Contains(texts, t => t.Text == "Far");
        }

        [Fact]
        public void AFontWindowsHasNot_IsArial_AndSaidOnce_AndAFontWithNoUnicodeMapWritesNoLetters()
        {
            string resources =
                "/Font << /F1 << /Type /Font /Subtype /TrueType /BaseFont /Zzyzx-Roman >> "
                + "/F2 << /Type /Font /Subtype /Type0 /BaseFont /ArialMT /Encoding /Identity-H /DescendantFonts "
                + "[<< /Type /Font /Subtype /CIDFontType2 /BaseFont /ArialMT /DW 600 >>] >> >>";
            CadDocument document = Host();
            CadCommandSession session = Import(
                document,
                Pdf(
                    "BT /F1 10 Tf 10 50 Td (one) Tj ET BT /F1 10 Tf 10 30 Td (two) Tj ET "
                        + "BT /F2 10 Tf 10 80 Td <002B00480048> Tj ET",
                    resources
                )
            );
            Assert.Equal(2, Made<DxfMText>(document).Count);
            Assert.All(Made<DxfMText>(document), t => Assert.Equal("PDF Arial", t.TextStyleName));
            Assert.Single(session.History, "Font Zzyzx was not found: Arial is used.");
            Assert.Single(session.History, "Some text was left out: its font has no Unicode map.");
        }

        private string Layered(string name = "layers.pdf")
        {
            var file = new PdfTestFile();
            int walls = file.Add("<< /Type /OCG /Name (Walls) >>");
            int hidden = file.Add("<< /Type /OCG /Name (Hidden) >>");
            int odd = file.Add("<< /Type /OCG /Name (A<B>:C,D) >>");
            file.Page(
                "/OC /L1 BDC 10 200 m 100 200 l S EMC /OC /L2 BDC 10 140 m 100 140 l S EMC "
                    + "/OC /L3 BDC 10 130 m 100 130 l S EMC 10 120 m 100 120 l S",
                "/Properties << /L1 " + walls + " 0 R /L2 " + hidden + " 0 R /L3 " + odd + " 0 R >>",
                out int root,
                "[0 0 288 216]"
            );
            string all = walls + " 0 R " + hidden + " 0 R " + odd + " 0 R";
            file.Set(
                root,
                "<< /Type /Catalog /Pages "
                    + (root - 3)
                    + " 0 R /OCProperties << /OCGs ["
                    + all
                    + "] /D << /OFF ["
                    + hidden
                    + " 0 R] >> >> >>"
            );
            string path = Path.Combine(_folder, name);
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        [Fact]
        public void Layers_AreThoseOfThePdf_OrByKind_OrTheCurrentOne()
        {
            string pdf = Layered();
            CadDocument document = Host();
            CadCommandSession session = Import(document, pdf);
            Assert.Equal(
                new[] { "PDF_A$B$$C$D", "PDF_Geometry", "PDF_Walls" },
                Made<DxfPolyline>(document).Select(p => p.Layer).OrderBy(n => n, StringComparer.Ordinal)
            );

            // A second import makes its own layers.
            Run(session, "-PDFIMPORT", Enter, pdf, "1", "0,0", "25.4", "0");
            Assert.Contains(Made<DxfPolyline>(document), p => p.Layer == "PDF2_Walls");

            CadDocument kinds = Host();
            Run(Session(kinds), "PDFIMPORTLAYERS", "1", "-PDFIMPORT", Enter, pdf, "1", "0,0", "25.4", "0");
            Assert.All(Made<DxfPolyline>(kinds), p => Assert.Equal("PDF_Geometry", p.Layer));

            CadDocument current = Host();
            Run(Session(current), "PDFIMPORTLAYERS", "2", "-PDFIMPORT", Enter, pdf, "1", "0,0", "25.4", "0");
            Assert.All(Made<DxfPolyline>(current), p => Assert.Equal("0", p.Layer));
        }

        [Fact]
        public void AClip_CutsTheLines()
        {
            CadDocument document = Host();
            Import(document, Pdf("q 10 10 50 30 re W n 0 25 m 100 25 l S Q"));
            DxfPolyline line = Assert.Single(Made<DxfPolyline>(document));
            At(10, 25, Vertices(line).OrderBy(p => p.X).First());
            At(60, 25, Vertices(line).OrderBy(p => p.X).Last());
        }

        [Fact]
        public void Dashes_AreOneLineWithPdfImportLinetype_WhenInferred()
        {
            var content = new StringBuilder();

            for (int i = 0; i < 10; i++)
            {
                content.Append(FormattableString.Invariant($"{110 + 9 * i} 90 m {116 + 9 * i} 90 l S "));
            }

            CadDocument document = Host();
            Run(
                Session(document),
                "PDFIMPORTMODE",
                "22",
                "-PDFIMPORT",
                Enter,
                Pdf(content.ToString()),
                "1",
                "0,0",
                "25.4",
                "0"
            );
            DxfPolyline line = Assert.Single(Made<DxfPolyline>(document));
            At(110, 90, line.GetPoint2dAt(0));
            At(197, 90, line.GetPoint2dAt(1));
            Assert.Equal("PDF_IMPORT", line.Linetype);
            Assert.Equal(6 * Mm, line.LinetypeScale, 3);
        }

        private string Picture()
        {
            var file = new PdfTestFile();
            var pixels = new byte[4 * 2 * 3];
            pixels[0] = 255;
            int image = file.AddStream(
                "/Type /XObject /Subtype /Image /Width 4 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8",
                pixels,
                true
            );
            file.Page(
                "q 80 0 0 40 10 150 cm /I1 Do Q",
                "/XObject << /I1 " + image + " 0 R >>",
                out int root,
                "[0 0 288 216]"
            );
            string path = Path.Combine(_folder, "scan.pdf");
            File.WriteAllBytes(path, file.Build(root));
            return path;
        }

        [Fact]
        public void Pictures_AreLeftOutUntilAsked_ThenWrittenBesideTheDrawingAndAttached()
        {
            string pdf = Picture();
            CadDocument document = Host();
            CadCommandSession session = Import(document, pdf);
            Assert.Empty(Made<DxfRasterImage>(document));

            Run(session, "PDFIMPORTFILTER", "0", "-PDFIMPORT", Enter, pdf, "1", "0,0", "25.4", "0");
            DxfRasterImage image = Assert.Single(Made<DxfRasterImage>(document));
            Assert.Equal("PDF_Images", image.Layer);
            Assert.Equal(DxfLineWeight.LineWeight035, image.LineWeight);
            string file = image.ImageDef.SourceFileName;
            Assert.StartsWith(Path.Combine(_folder, "PDF Images", "scan"), file, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(file));
            image.GetOrientation(out GeoPoint3 corner, out GeoVector3 along, out GeoVector3 up);
            Near(new GeoPoint2(10 * Mm, 150 * Mm), new GeoPoint2(corner.X, corner.Y), 1E-3);
            Assert.Equal(80 * Mm, along.X, 3);
            Assert.Equal(40 * Mm, up.Y, 3);
        }

        [Fact]
        public void AsABlock_TheContentIsAboutTheInsertionPoint_ScaledAndTurned()
        {
            CadDocument document = Host();
            Run(
                Session(document),
                "PDFIMPORTMODE",
                "7",
                "-PDFIMPORT",
                Enter,
                Pdf("10 10 m 110 10 l S", name: "plan.pdf"),
                "1",
                "5,5",
                "50.8",
                "90"
            );
            DxfBlockReference insert = Assert.Single(Made<DxfBlockReference>(document));
            Assert.Equal("plan", insert.Name);
            Near(new GeoPoint2(5, 5), new GeoPoint2(insert.Position.X, insert.Position.Y), 1E-9);
            DxfPolyline line = Assert.Single(insert.BlockTableRecord.OfType<DxfPolyline>());
            Near(new GeoPoint2(-20 * Mm, 20 * Mm), line.GetPoint2dAt(0), 1E-6);
            Near(new GeoPoint2(-20 * Mm, 220 * Mm), line.GetPoint2dAt(1), 1E-6);
        }

        private DxfPdfUnderlay Attach(CadDocument document, CadCommandSession session, string pdf)
        {
            Run(session, "-PDFATTACH", pdf, "1", "10,10", "2", "90");
            return Made<DxfPdfUnderlay>(document).Last();
        }

        [Fact]
        public void AnUnderlay_GivesWhatCrossesTheArea_WhereItStands_AndIsKeptDetachedOrUnloaded()
        {
            string pdf = Pdf("10 10 m 110 10 l S 200 200 m 250 200 l S");
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            DxfPdfUnderlay underlay = Attach(document, session, pdf);

            Run(session, "-PDFIMPORT", new[] { underlay.Handle });
            Assert.Equal(
                "Specify first corner of area to import or [Polygonal/All/Settings] <All>:",
                session.Prompt.Text
            );

            // The first line stands at x = 10 - 20 pt, y from 10 + 20 pt to 10 + 220 pt: the area crosses its lower end.
            Run(session, "9,9");
            Assert.Equal("Specify opposite corner:", session.Prompt.Text);
            Run(session, "11,11");
            Assert.Equal("Keep, Detach or Unload PDF underlay? [Keep/Detach/Unload] <Unload>:", session.Prompt.Text);
            Run(session, "Keep");
            DxfPolyline line = Assert.Single(Made<DxfPolyline>(document));
            Near(new GeoPoint2(10 - 20.0 / 72.0, 10 + 20.0 / 72.0), line.GetPoint2dAt(0), 1E-6);
            Near(new GeoPoint2(10 - 20.0 / 72.0, 10 + 220.0 / 72.0), line.GetPoint2dAt(1), 1E-6);

            Run(session, "-PDFIMPORT", new[] { underlay.Handle }, "Polygonal", "0,0", "5,0", "5,20", Enter, "Detach");
            Assert.Equal(2, Made<DxfPolyline>(document).Count);
            Assert.Empty(Made<DxfPdfUnderlay>(document));
        }

        [Fact]
        public void AnUnderlay_AllByDefault_UnloadsIt_AndItsClipKeepsTheRestOut()
        {
            string pdf = Pdf("10 10 m 110 10 l S 200 200 m 250 200 l S");
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            DxfPdfUnderlay underlay = Attach(document, session, pdf);
            Run(session, "PDFCLIP", new[] { underlay.Handle }, "New", "Rectangular", "0,0", "10,14");
            Run(session, "-PDFIMPORT", new[] { underlay.Handle }, Enter, Enter);
            Assert.Single(Made<DxfPolyline>(document));
            Assert.False(Made<DxfPdfUnderlay>(document).Single().Definition.IsLoaded);
        }

        [Fact]
        public void OneUndo_TakesEverythingBack()
        {
            CadDocument document = Host();
            Import(document, Pdf("10 10 m 110 10 l S 0 g 20 20 30 30 re f"));
            Assert.Equal(2, Made<DxfEntity>(document).Count);
            Assert.True(document.Undo());
            Assert.Empty(Made<DxfEntity>(document));
            Assert.False(document.Database.LayerTable.Has("PDF_Geometry"));
        }

        [Fact]
        public void FontsWithNoWidths_TakeThoseOfTheWindowsFont()
        {
            const string font = "/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Times-Roman >> >>";
            CadDocument document = Host();
            Import(document, Pdf("BT /F1 10 Tf 10 50 Td (iiii) Tj ET", font));
            Assert.Equal("iiii", Assert.Single(Made<DxfMText>(document)).Contents);
        }

        [Fact]
        public void Esc_WhileThePageIsRead_LeavesNothing()
        {
            string pdf = Pdf("10 10 m 110 10 l S");
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PDFIMPORTRUN")
                {
                    e.Handled = true;
                    ((Action<IProgress<double>, CancellationToken>)e.Payload)(
                        new Progress<double>(),
                        new CancellationToken(true)
                    );
                }
            };
            Run(session, "-PDFIMPORT", Enter, pdf, "1", "0,0", "25.4", "0");
            Assert.Contains("*Cancel*", session.History);
            Assert.Empty(Made<DxfEntity>(document));
            Assert.False(document.Database.LayerTable.Has("PDF_Geometry"));
        }

        [Fact]
        public void Esc_WhileThePageIsRead_MakesNoUndoStepAndKeepsTheRedo()
        {
            string pdf = Pdf("10 10 m 110 10 l S");
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PDFIMPORTRUN")
                {
                    e.Handled = true;
                    ((Action<IProgress<double>, CancellationToken>)e.Payload)(
                        new Progress<double>(),
                        new CancellationToken(true)
                    );
                }
            };
            Run(session, "LINE", P(-50, -50), P(-40, -50), Enter);
            Run(session, "LINE", P(-50, -60), P(-40, -60), Enter);
            Assert.True(document.Undo());
            CadUndoStep undo = document.NextUndo;
            string redo = document.NextRedo.Name;

            Run(session, "-PDFIMPORT", Enter, pdf, "1", "0,0", "25.4", "0");

            Assert.Contains("*Cancel*", session.History);
            Assert.Equal(CadCommandOutcome.Cancelled, session.LastOutcome);
            Assert.Same(undo, document.NextUndo);
            Assert.Equal(redo, document.NextRedo?.Name);
        }

        [Theory]
        [InlineData("10 10 m 1e308 1e308 l S -1e40 5 m 7 8 l S")]
        [InlineData("garbage ( << [ 10 m l S q q q q cm")]
        [InlineData("")]
        public void HostilePages_EndWithoutAFault(string content)
        {
            CadDocument document = Host();
            CadCommandSession session = Import(document, Pdf(content));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void AFormThatCallsItself_AndAPageOfNoSize_AndAFileThatIsNoPdf_EndInAPlainSentence()
        {
            var file = new PdfTestFile();
            int form = file.Reserve();
            file.Set(
                form,
                "<< /Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << /XObject << /F "
                    + form
                    + " 0 R >> >> /Length 17 >>\nstream\n1 1 m 9 9 l S /F Do\nendstream"
            );
            file.Page("/F Do", "/XObject << /F " + form + " 0 R >>", out int root, "[0 0 288 216]");
            string nested = Path.Combine(_folder, "nested.pdf");
            File.WriteAllBytes(nested, file.Build(root));
            CadDocument document = Host();
            Import(document, nested);
            Assert.Single(Made<DxfPolyline>(document));

            CadCommandSession session = Import(Host(), Pdf("10 10 m 20 20 l S", name: "zero.pdf", box: "[0 0 0 0]"));
            Assert.False(session.IsRunning);

            string broken = Path.Combine(_folder, "broken.pdf");
            File.WriteAllText(broken, "hello");
            session = Run(Session(Host()), "-PDFIMPORT", Enter, broken);
            Assert.Contains("This file cannot be opened.", session.History);
            Assert.Equal("Enter filename for PDF import:", session.Prompt.Text);
        }
    }
}
