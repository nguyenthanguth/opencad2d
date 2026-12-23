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
    /// <content>Pages that are awkward for PDFIMPORT: rings of two arcs, concave clips, very many things and two threads.</content>
    public sealed partial class PdfImportTests
    {
        private const double Kappa = 0.5522847498307936;

        /// <summary>The path of an arc of a circle as cubic curves of 90 degrees at most, its angles in degrees.</summary>
        private static string Arc(double cx, double cy, double r, double from, double sweep, bool move = true)
        {
            var path = new StringBuilder();
            int pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / 90.0 - 1E-9));
            double step = sweep / pieces * Math.PI / 180.0;
            double k = 4.0 / 3.0 * Math.Tan(step / 4.0);
            double a = from * Math.PI / 180.0;

            if (move)
            {
                path.Append(FormattableString.Invariant($"{cx + r * Math.Cos(a)} {cy + r * Math.Sin(a)} m "));
            }

            for (int i = 0; i < pieces; i++, a += step)
            {
                double b = a + step;
                path.Append(
                    FormattableString.Invariant(
                        $"{cx + r * (Math.Cos(a) - k * Math.Sin(a))} {cy + r * (Math.Sin(a) + k * Math.Cos(a))} "
                    )
                );
                path.Append(
                    FormattableString.Invariant(
                        $"{cx + r * (Math.Cos(b) + k * Math.Sin(b))} {cy + r * (Math.Sin(b) - k * Math.Cos(b))} "
                    )
                );
                path.Append(FormattableString.Invariant($"{cx + r * Math.Cos(b)} {cy + r * Math.Sin(b)} c "));
            }

            return path.ToString();
        }

        private static List<GeoPolygonArc3> Loops(DxfHatch hatch) =>
            Enumerable.Range(0, hatch.NumberOfLoops).Select(i => (GeoPolygonArc3)hatch.GetLoopAt(i).Polyline).ToList();

        /// <summary>The area of a hatch of straight loops: the first less the others.</summary>
        private static double AreaOf(DxfHatch hatch)
        {
            double area = 0.0;

            foreach (GeoPolygonArc3 loop in Loops(hatch))
            {
                List<GeoPoint3> v = loop.Vertices.ToList();
                double twice = 0.0;

                for (int i = 0; i < v.Count; i++)
                {
                    GeoPoint3 p = v[i];
                    GeoPoint3 q = v[(i + 1) % v.Count];
                    twice += p.X * q.Y - q.X * p.Y;
                }

                area += area == 0.0 ? Math.Abs(twice) / 2.0 : -Math.Abs(twice) / 2.0;
            }

            return area;
        }

        [Fact]
        public void RoundFills_OfTwoArcs_AllComeWithTheRestOfThePage()
        {
            string content =
                "10 10 m 110 10 l S "
                + Arc(50, 100, 20, 0, 360)
                + "h f "
                + Arc(100, 100, 0.5, 0, 360)
                + "h f "
                + Arc(150, 100, 20, 0, 180)
                + "h f "
                + Arc(200, 100, 20, 0, 360)
                + "h "
                + Arc(200, 100, 10, 0, 360)
                + "h f* "
                + "40 150 m 60 170 90 170 110 150 c 90 130 60 130 40 150 c h f "
                + "10 200 m 20 200 l 10 200 l h f";
            CadDocument document = Host();
            CadCommandSession session = Import(document, Pdf(content));

            Assert.Single(Made<DxfPolyline>(document));
            List<DxfHatch> hatches = Made<DxfHatch>(document);
            Assert.Equal(5, hatches.Count);
            Assert.Equal(4, Loops(hatches[0])[0].Vertices.Count());
            Assert.Equal(2, hatches[3].NumberOfLoops);
            Assert.Contains("1 area too small to fill was left out.", session.History);
            Assert.Contains("Imported page 1 of page.pdf: 1 polyline, 5 hatches on 2 layers.", session.History);
        }

        [Fact]
        public void AFillThinnerThanTheThousandthOfAUnit_KeepsItsCornersAtScaleOne()
        {
            // An L with legs of 0.05 pt, 0.0007 of a unit, and a bar of five corners 0.03 pt wide.
            string pdf = Pdf(
                "10 10 m 60 10 l 60 10.05 l 10.05 10.05 l 10.05 60 l 10 60 l h f "
                    + "100 100 m 150 100 l 150 100.03 l 120 100.03 l 100 100.03 l h f"
            );
            CadDocument document = Host();
            CadCommandSession session = Run(Session(document), "-PDFIMPORT", Enter, pdf, "1", "0,0", "1", "0");

            // The corners as they are written: a loop read back joins corners nearer than 0.001.
            Assert.Equal(
                "(6 5)",
                LispEntityTests.Value(
                    session,
                    "(progn (setq s (ssget \"_X\" '((0 . \"HATCH\")))) (mapcar '(lambda (i) (cdr (assoc 93 (entget (ssname s i))))) '(1 0)))"
                )
            );
            Assert.DoesNotContain(session.History, line => line.Contains("could not be made"));
        }

        [Fact]
        public void AHoleCutByARoundClip_StaysAHole()
        {
            // The clip gives the hole and the square around it sides in common, whose middles say nothing of which holds
            // which: by the first of them, some of these circles gave a second hatch that filled the hole.
            var content = new StringBuilder();

            for (int i = 0; i < 200; i++)
            {
                content.Append("q " + Arc(100 + i % 20 * 3.7, 70 + i / 20 * 5.3, 45, 0, 360) + "h W n ");
                content.Append("40 20 m 260 20 l 260 180 l 40 180 l h 110 60 60 50 re f* Q ");
            }

            CadDocument document = Host();
            Run(Session(document), "-PDFIMPORT", Enter, Pdf(content.ToString()), "1", "0,0", "72", "0");
            List<DxfHatch> hatches = Made<DxfHatch>(document);
            Assert.Equal(200, hatches.Count);
            Assert.All(hatches, hatch => Assert.Equal(2, hatch.NumberOfLoops));
        }

        [Theory]
        [InlineData("30 100 m 100 100 l 100 90 l 30 90 l h f")]
        [InlineData("30 90 m 30 100 l 100 100 l 100 90 l h f")]
        public void RingsOfOneFillThatCross_BothCome(string bar)
        {
            CadDocument document = Host();
            Import(document, Pdf("20 20 m 20 120 l 40 120 l 40 40 l 120 40 l 120 20 l h " + bar));
            Assert.Single(Made<DxfHatch>(document));
            Assert.Single(Made<DxfSolid>(document));
        }

        /// <summary>A fill that encloses nothing, so that no hatch is made of it at a small scale: an arc there and back.</summary>
        private static string Unmakeable => Arc(50, 100, 20, 0, 90) + Arc(50, 100, 20, 90, -90, false) + "h f ";

        [Fact]
        public void AnObjectThatCannotBeMade_IsCounted_AndTheRestComes()
        {
            CadDocument document = Host();
            string pdf = Pdf(Unmakeable + "10 10 m 110 10 l S");
            CadCommandSession session = Run(Session(document), "-PDFIMPORT", Enter, pdf, "1", "0,0", "0.0001", "0");
            Assert.Single(Made<DxfPolyline>(document));
            Assert.Contains("1 object of the page could not be made.", session.History);
            Assert.Contains("Imported page 1 of page.pdf: 1 polyline on 1 layer.", session.History);
        }

        [Fact]
        public void WhereNoObjectCanBeMade_NothingIsImported_AndTheUnderlayStaysLoaded()
        {
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", Pdf(Unmakeable), "1", "10,10", "0.0001", "0");
            DxfPdfUnderlay underlay = Assert.Single(Made<DxfPdfUnderlay>(document));
            Run(session, "-PDFIMPORT", new[] { underlay.Handle }, Enter);

            Assert.Contains("1 object of the page could not be made.", session.History);
            Assert.Contains("Nothing was imported.", session.History);
            Assert.DoesNotContain(session.History, line => line.StartsWith("Imported page"));
            Assert.False(session.IsRunning);
            Assert.True(Assert.Single(Made<DxfEntity>(document).OfType<DxfPdfUnderlay>()).Definition.IsLoaded);
            Assert.DoesNotContain(document.Database.LayerTable, layer =>
                layer.Name.StartsWith("PDF_", StringComparison.Ordinal)
            );
        }

        [Theory]
        [InlineData(DxfUnits.Millimeters)]
        [InlineData(DxfUnits.Inches)]
        [InlineData(DxfUnits.Undefined)]
        public void AtScaleOne_AnInchOfThePageIsOneUnit_AsInAutoCad(DxfUnits units)
        {
            CadDocument document = Host();
            document.Database.Insunits = units;
            Run(Session(document), "-PDFIMPORT", Enter, Pdf("72 72 m 144 72 l S"), "1", "0,0", "1", "0");
            DxfPolyline line = Assert.Single(Made<DxfPolyline>(document));
            Near(new GeoPoint2(1, 1), line.GetPoint2dAt(0), 1E-9);
            Near(new GeoPoint2(2, 1), line.GetPoint2dAt(1), 1E-9);
        }

        [Fact]
        public void AFillUnderAConcaveClip_IsCutByTheClipItself()
        {
            const string u = "10 10 m 110 10 l 110 110 l 80 110 l 80 40 l 40 40 l 40 110 l 10 110 l h W n ";
            CadDocument document = Host();
            Import(document, Pdf(u + "0 0 200 200 re f 15 15 20 10 re f"));

            // The U is 100 by 100 less a notch of 40 by 70; the small rectangle inside it is cut nowhere.
            DxfHatch hatch = Assert.Single(Made<DxfHatch>(document));
            Assert.Equal(7200 * Mm * Mm, AreaOf(hatch), 3);
            Assert.Single(Made<DxfSolid>(document));
        }

        [Fact]
        public void AnUnderlayClippedInsideOut_CutsAHoleInAFill()
        {
            string pdf = Pdf("0 0 200 200 re f");
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            DxfPdfUnderlay underlay = Attach(document, session, pdf);
            underlay.SetClipBoundary(
                new[] { new GeoPoint2(50.0 / 72.0, 50.0 / 72.0), new GeoPoint2(100.0 / 72.0, 100.0 / 72.0) }
            );
            underlay.IsClipped = true;
            underlay.IsClipInverted = true;
            Run(session, "-PDFIMPORT", new[] { underlay.Handle }, Enter, "Keep");

            DxfHatch hatch = Assert.Single(Made<DxfHatch>(document));
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal((40000 - 2500) * 4.0 / (72.0 * 72.0), AreaOf(hatch), 6);
        }

        [Fact]
        public void WhatLiesWhollyOutsideThePage_IsLeftOut_AndWhatCrossesItsEdgeIsWhole()
        {
            CadDocument document = Host();
            Import(document, Pdf("10 10 m 50 10 l S 500 500 m 600 500 l S 200 200 m 400 200 l S 0 g 300 0 20 20 re f"));
            List<DxfPolyline> lines = Made<DxfPolyline>(document);
            Assert.Equal(2, lines.Count);
            At(400, 200, lines[1].GetPoint2dAt(1));
            Assert.Empty(Made<DxfSolid>(document));
        }

        [Fact]
        public void AnArcCutByAClip_StaysAnArc()
        {
            CadDocument document = Host();
            Import(document, Pdf("0 0 100 200 re W n " + Arc(100, 100, 30, 0, 360) + "h S"));
            DxfArc arc = Assert.Single(Made<DxfArc>(document));
            At(100, 100, new GeoPoint2(arc.Center.X, arc.Center.Y));
            Assert.Equal(30 * Mm, arc.Radius, 3);
            Assert.Equal(1.0, Math.Sin(arc.StartAngle), 3);
            Assert.Equal(-1.0, Math.Sin(arc.EndAngle), 3);
            Assert.Empty(Made<DxfPolyline>(document));
        }

        [Fact]
        public void AnArcThatStopsShortOfAFullTurn_IsAnArc()
        {
            CadDocument document = Host();
            Import(document, Pdf(Arc(100, 100, 90, 0, 359.5) + "S"));
            Assert.Single(Made<DxfArc>(document));
            Assert.Empty(Made<DxfCircle>(document));
        }

        [Fact]
        public void SlantedDashes_OfCoordinatesRounded_AreOneLine()
        {
            var content = new StringBuilder();
            double cos = Math.Cos(0.65);
            double sin = Math.Sin(0.65);

            for (int i = 0; i < 12; i++)
            {
                double a = 6.0 * i;
                double b = a + 4.0;
                content.Append(
                    FormattableString.Invariant(
                        $"{20 + a * cos:0.00} {20 + a * sin:0.00} m {20 + b * cos:0.00} {20 + b * sin:0.00} l S "
                    )
                );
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
            Assert.Equal("PDF_IMPORT", line.Linetype);
        }

        [Fact]
        public void AFillOfVeryManyRings_SaysThatItLostItsHoles()
        {
            var content = new StringBuilder("0 0 2000 2000 re ");

            for (int i = 0; i < 4000; i++)
            {
                content.Append(FormattableString.Invariant($"{i % 100 * 2} {i / 100 * 2} 1 1 re "));
            }

            CadDocument document = Host();
            CadCommandSession session = Import(document, Pdf(content + "f*", box: "[0 0 2000 2000]"));
            Assert.Contains(session.History, line => line.Contains("4000"));
        }

        [Fact]
        public void TextThatOnlyClips_Comes_AndInvisibleTextDoesNot()
        {
            const string font = "/Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >>";
            CadDocument document = Host();
            Import(
                document,
                Pdf("3 Tr BT /F1 10 Tf 10 10 Td (Invisible) Tj ET 7 Tr BT /F1 10 Tf 10 30 Td (Clip) Tj ET", font)
            );
            Assert.Equal("Clip", Assert.Single(Made<DxfMText>(document)).Contents);
        }

        [Fact]
        public void ABowTie_IsFilled_AHatchTakesTheCurrentLineweight_ASolidThePagesLineWidth()
        {
            CadDocument document = Host();
            Run(Session(document), "CELWEIGHT", "50");
            Import(document, Pdf("10 10 m 50 50 l 50 10 l 10 50 l h f 2 w 80 10 20 20 re f"));
            Assert.Equal(DxfLineWeight.LineWeight050, Assert.Single(Made<DxfHatch>(document)).LineWeight);
            Assert.Equal(DxfLineWeight.LineWeight070, Assert.Single(Made<DxfSolid>(document)).LineWeight);
        }

        [Fact]
        public void TheAreaOfAnUnderlay_LiesAlongTheAxesOfTheUcs()
        {
            string pdf = Pdf("50 50 m 55 55 l S 80 5 m 85 5 l S");
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdf, "1", "0,0", "72", "0");
            DxfPdfUnderlay underlay = Made<DxfPdfUnderlay>(document).Single();
            Run(session, "UCS", "Z", "45");

            // A narrow band along the diagonal: the line at (80, 5) is not in it.
            Run(session, "-PDFIMPORT", new[] { underlay.Handle }, "0,-10", "150,10", "Keep");
            DxfPolyline line = Assert.Single(Made<DxfPolyline>(document));
            Near(new GeoPoint2(50, 50), line.GetPoint2dAt(0), 1E-6);
        }

        [Fact]
        public void ADryRun_WritesNoPictureFile_AndSaysHowManyThereWouldBe()
        {
            string pdf = Picture();
            CadDocument document = Host();
            CadCommandSession session = Session(document);
            Run(session, "PDFIMPORTFILTER", "0");

            using (document.EnterDryRun())
            {
                Run(session, "-PDFIMPORT", Enter, pdf, "1", "0,0", "1", "0");
            }

            Assert.False(Directory.Exists(Path.Combine(_folder, "PDF Images")));
            Assert.Contains(session.History, line => line.StartsWith("1 picture would be written to "));
        }

        [Fact]
        public void ADrawingNeverSaved_SaysWhereThePicturesWent()
        {
            string pdf = Picture();
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "Drawing1.dxf");
            CadCommandSession session = Session(document);
            Run(session, "PDFIMPORTFILTER", "0", "-PDFIMPORT", Enter, pdf, "1", "0,0", "1", "0");
            string file = Assert.Single(Made<DxfRasterImage>(document)).ImageDef.SourceFileName;
            string folder = Path.GetDirectoryName(file);

            try
            {
                Assert.Contains(session.History, line => line.Contains(folder));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void AnUnderlayOfVeryManyCurves_IsDrawnWhole()
        {
            var content = new StringBuilder();

            for (int i = 0; i < 200_000; i++)
            {
                content.Append(
                    FormattableString.Invariant(
                        $"0 {i % 700} m 300 {i % 700 + 50} 300 {i % 700 - 50} 600 {i % 700} c S "
                    )
                );
            }

            PdfDocument pdf = PdfDocument.OpenFile(Pdf(content.ToString(), box: "[0 0 700 800]"));
            Assert.Equal(200_000, pdf.Scene(1).Items.Count);
        }

        [Fact]
        public void TwoThreadsReadingOneFile_ReadTheWholePageBothTimes()
        {
            var file = new PdfTestFile();
            var names = new StringBuilder();
            var content = new StringBuilder();

            for (int i = 0; i < 600; i++)
            {
                int form = file.AddStream(
                    "/Type /XObject /Subtype /Form /BBox [0 0 288 216]",
                    Encoding.ASCII.GetBytes(FormattableString.Invariant($"10 {i * 0.3} m 100 {i * 0.3} l S")),
                    true
                );
                names.Append("/X").Append(i).Append(' ').Append(form).Append(" 0 R ");
                content.Append("/X").Append(i).Append(" Do ");
            }

            file.Page(content.ToString(), "/XObject << " + names + ">>", out int root, "[0 0 288 216]");
            byte[] bytes = file.Build(root);
            var faults = new List<string>();

            for (int round = 0; round < 40; round++)
            {
                PdfDocument pdf = PdfDocument.Open(bytes);
                var counts = new int[2];

                var other = new Thread(() =>
                {
                    try
                    {
                        counts[1] = pdf.Scene(1).Items.Count;
                    }
                    catch (Exception exception)
                    {
                        counts[1] = -1;
                        GC.KeepAlive(exception);
                    }
                });
                other.Start();

                try
                {
                    var import = new PdfImport();
                    counts[0] = import.Read(pdf, 1, null, CancellationToken.None).Count;
                }
                catch (Exception exception)
                {
                    faults.Add(exception.GetType().Name);
                }

                other.Join();

                if (counts[0] != 600 || counts[1] != 600)
                {
                    faults.Add("round " + round + ": " + counts[0] + " and " + counts[1]);
                }
            }

            Assert.Empty(faults);
        }

        [Fact]
        public void AFormOfForms_PastTheLimit_EndsAndIsToldSo()
        {
            var file = new PdfTestFile();
            int form = file.AddStream(
                "/Type /XObject /Subtype /Form /BBox [0 0 288 216]",
                Encoding.ASCII.GetBytes("10 10 m 100 10 l S"),
                true
            );

            for (int depth = 0; depth < 10; depth++)
            {
                form = file.AddStream(
                    "/Type /XObject /Subtype /Form /BBox [0 0 288 216] /Resources << /XObject << /A "
                        + form
                        + " 0 R >> >>",
                    Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("/A Do ", 10))),
                    true
                );
            }

            file.Page("/A Do", "/XObject << /A " + form + " 0 R >>", out int root, "[0 0 288 216]");
            string path = Path.Combine(_folder, "bomb.pdf");
            File.WriteAllBytes(path, file.Build(root));
            CadDocument document = Host();
            CadCommandSession session = Import(document, path);
            Assert.False(session.IsRunning);
            Assert.Contains(session.History, line => line.Contains("200 000"));
        }
    }
}
