using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Object snaps on a clipped PDF underlay (PDFCLIP), pinned to AutoCAD 2021 (accoreconsole, VIEWSIZE=534,
    /// SCREENSIZE=942x534, APERTURE=10 -> 10 drawing units):
    /// strokes outside the clip never snap; strokes whose visible part enters the aperture snap to their true geometry
    /// (including endpoints, midpoints and intersections outside the clip); PDFFRAME 1 and 2 allow snapping to the frame
    /// (even with PDFOSNAP 0) and external lines intersect the frame, while a clipped PDF stroke never produces a fake
    /// intersection with its own clip frame.
    /// </summary>
    public class ObjectSnapPdfClipTests : IDisposable
    {
        private const double Aperture = 10.0;
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "pdf-clip-snap-" + Guid.NewGuid().ToString("N")
        );

        public ObjectSnapPdfClipTests()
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

        private static ObjectSnap Snaps(CadSnapModes modes) => new ObjectSnap(Tight) { Modes = modes };

        private static void Snapped(CadSnapResult result, CadSnapKind kind, double x, double y)
        {
            Assert.Equal(kind, result.Kind);
            Near(P(x, y), result.Point, 1E-6);
        }

        private static string Value(CadCommandSession session, string expression)
        {
            Run(session, expression);
            return session.History.Last();
        }

        private string WriteProbePdf()
        {
            // MediaBox [0 0 288 288] = 4x4 in; attached at scale 72 => 1 PDF pt = 1 drawing unit.
            string content = string.Join(
                "\n",
                "0 0 0 RG 1 w",
                "10 50 m 150 50 l S", // A: crosses x=100, ends (10,50) and (150,50), mid (80,50)
                "10 80 m 103 80 l S", // A2: crosses x=100, hidden end (103,80) 3 units outside
                "80 120 m 180 120 l S", // B: crosses x=100, hidden mid (130,120), hidden end (180,120)
                "130 50 m 200 50 l S", // Z: completely outside clip
                "103 160 m 103 200 l S", // Z2: vertical, completely outside clip, 3 units from edge
                "83 220 m 123 240 l S", // E1: crosses clip, meets E2 at (103,230) outside clip
                "83 240 m 123 220 l S", // E2
                "50 220 m 70 240 l S", // D1: meets D2 at (60,230) inside clip
                "50 240 m 70 220 l S" // D2
            );
            string path = Path.Combine(_folder, "clip_probe.pdf");
            File.WriteAllBytes(path, PdfTestFile.OnePage(content, box: "[0 0 288 288]"));
            return path;
        }

        private CadDocument ClippedPdf(out CadCommandSession session, bool inverted = false)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string hostPath = Path.Combine(_folder, "host.dxf");
            database.Save(hostPath);
            CadDocument document = CadDocument.Open(hostPath);
            string pdf = WriteProbePdf();
            session = Session(document);
            Run(session, "-PDFATTACH", pdf, Enter, "0,0", "72", Enter);
            DxfPdfUnderlay underlay = Assert.Single(All<DxfPdfUnderlay>(document.ModelSpace));

            if (inverted)
            {
                Run(session, "PDFCLIP", new[] { underlay.Handle }, "New", "Invert", "Rectangular", "0,0", "100,288");
            }
            else
            {
                Run(session, "PDFCLIP", new[] { underlay.Handle }, "New", "Rectangular", "0,0", "100,288");
            }

            Run(session, "ZOOM", "C", "100,140", "534");
            Value(session, "(setvar \"APERTURE\" 10)");
            return document;
        }

        [Fact]
        public void ClippedPdfUnderlay_WithPdfFrameZero_SnapsOnlyThroughVisiblePart_AndNeverOutside()
        {
            CadDocument document = ClippedPdf(out CadCommandSession session);
            Run(session, "PDFOSNAP", "1");
            Run(session, "PDFFRAME", "0");
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // Inside endpoints, midpoint, intersection.
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(10, 50), Aperture), CadSnapKind.Endpoint, 10, 50);
            Snapped(Snaps(CadSnapModes.Midpoint).Snap(index, P(80, 50), Aperture), CadSnapKind.Midpoint, 80, 50);
            Snapped(
                Snaps(CadSnapModes.Intersection).Snap(index, P(60, 230), Aperture),
                CadSnapKind.Intersection,
                60,
                230
            );
            Assert.Equal("(10.0 50.0 0.0)", Value(session, "(osnap '(10 50) \"_end\")"));
            Assert.Equal("(80.0 50.0 0.0)", Value(session, "(osnap '(80 50) \"_mid\")"));
            Assert.Equal("(60.0 230.0 0.0)", Value(session, "(osnap '(60 230) \"_int\")"));

            // Outside endpoints and completely hidden strokes (including Z2 only 3 units outside the clip).
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(150, 50), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(130, 50), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(103, 180), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Nearest).Snap(index, P(99, 180), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(99, 160), Aperture).Kind);
            Assert.Equal("nil", Value(session, "(osnap '(150 50) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(130 50) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(103 180) \"_nea\")"));
            Assert.Equal("nil", Value(session, "(osnap '(99 180) \"_nea\")"));
            Assert.Equal("nil", Value(session, "(osnap '(99 160) \"_end\")"));

            // Crossing line A: true hidden endpoint (150, 50) via visible part in aperture; nil once aperture misses clip.
            Assert.Equal("(150.0 50.0 0.0)", Value(session, "(osnap '(99 50) \"_end\")"));
            Assert.Equal("(99.0 50.0 0.0)", Value(session, "(osnap '(99 50) \"_nea\")"));
            Assert.Equal("nil", Value(session, "(osnap '(99 50) \"_int\")"));
            Assert.Equal("(150.0 50.0 0.0)", Value(session, "(osnap '(102 50) \"_end\")"));
            Assert.Equal("(102.0 50.0 0.0)", Value(session, "(osnap '(102 50) \"_nea\")"));
            Assert.Equal("(150.0 50.0 0.0)", Value(session, "(osnap '(108 50) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(115 50) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(115 50) \"_nea\")"));

            // Crossing line A2: hidden endpoint (103, 80) snapped when aperture meets visible part, nil at (112, 80).
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(99, 80), Aperture), CadSnapKind.Endpoint, 103, 80);
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(103, 80), Aperture), CadSnapKind.Endpoint, 103, 80);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(112, 80), Aperture).Kind);
            Assert.Equal("(103.0 80.0 0.0)", Value(session, "(osnap '(99 80) \"_end\")"));
            Assert.Equal("(103.0 80.0 0.0)", Value(session, "(osnap '(103 80) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(112 80) \"_end\")"));

            // Crossing line B: hidden midpoint (130, 120) reached from visible part at (99, 120), nil at (130, 120).
            Assert.Equal("(130.0 120.0 0.0)", Value(session, "(osnap '(99 120) \"_mid\")"));
            Assert.Equal("nil", Value(session, "(osnap '(130 120) \"_mid\")"));
            Assert.Equal("nil", Value(session, "(osnap '(180 120) \"_end\")"));

            // Crossing pair E1/E2 meeting outside clip at (103, 230).
            Snapped(
                Snaps(CadSnapModes.Intersection).Snap(index, P(99, 230), Aperture),
                CadSnapKind.Intersection,
                103,
                230
            );
            Snapped(
                Snaps(CadSnapModes.Intersection).Snap(index, P(103, 230), Aperture),
                CadSnapKind.Intersection,
                103,
                230
            );
            Assert.Equal("(103.0 230.0 0.0)", Value(session, "(osnap '(99 230) \"_int\")"));
            Assert.Equal("(103.0 230.0 0.0)", Value(session, "(osnap '(103 230) \"_int\")"));

            // With PDFFRAME 0, the clip frame corners and edges give nothing.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(0, 0), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(100, 0), Aperture).Kind);
            Assert.Equal("nil", Value(session, "(osnap '(0 0) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(100 0) \"_end\")"));
        }

        [Fact]
        public void ClippedPdfUnderlay_WithPdfFrameShown_SnapsToFrame_AndNeverCreatesFakeIntersectionWithStroke()
        {
            CadDocument document = ClippedPdf(out CadCommandSession session);
            Run(session, "LINE", "50,30", "50,70", Enter);
            Run(session, "LINE", "80,140", "120,140", Enter);
            Run(session, "PDFOSNAP", "1");

            foreach (string frame in new[] { "1", "2" })
            {
                Run(session, "PDFFRAME", frame);
                PickIndex index = document.GetPickIndex(document.ModelSpace);

                // Frame corners and edges snap when PDFFRAME is 1 or 2.
                Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(0, 0), Aperture), CadSnapKind.Endpoint, 0, 0);
                Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(100, 0), Aperture), CadSnapKind.Endpoint, 100, 0);
                Assert.Equal("(100.0 0.0 0.0)", Value(session, "(osnap '(100 0) \"_end\")"));

                // Clipped PDF stroke crossing its own clip frame at (100, 50) gives NO fake intersection.
                Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Intersection).Snap(index, P(100, 50), Aperture).Kind);
                Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Intersection).Snap(index, P(99, 50), Aperture).Kind);
                Assert.Equal("nil", Value(session, "(osnap '(100 50) \"_int\")"));
                Assert.Equal("nil", Value(session, "(osnap '(99 50) \"_int\")"));

                // External drawing lines DO intersect both the PDF frame and the visible PDF stroke.
                Snapped(
                    Snaps(CadSnapModes.Intersection).Snap(index, P(100, 140), Aperture),
                    CadSnapKind.Intersection,
                    100,
                    140
                );
                Snapped(
                    Snaps(CadSnapModes.Intersection).Snap(index, P(50, 50), Aperture),
                    CadSnapKind.Intersection,
                    50,
                    50
                );
                Assert.Equal("(100.0 140.0 0.0)", Value(session, "(osnap '(100 140) \"_int\")"));
                Assert.Equal("(50.0 50.0 0.0)", Value(session, "(osnap '(50 50) \"_int\")"));
            }

            // With PDFOSNAP 0 and PDFFRAME 1: PDF strokes do not snap, but the frame still does.
            Run(session, "PDFFRAME", "1");
            Run(session, "PDFOSNAP", "0");
            PickIndex noOsnapIndex = document.GetPickIndex(document.ModelSpace);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Midpoint).Snap(noOsnapIndex, P(80, 50), Aperture).Kind);
            Assert.Equal("nil", Value(session, "(osnap '(80 50) \"_mid\")"));
            Assert.Equal("nil", Value(session, "(osnap '(60 230) \"_int\")"));
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(noOsnapIndex, P(100, 0), Aperture), CadSnapKind.Endpoint, 100, 0);
            Assert.Equal("(100.0 0.0 0.0)", Value(session, "(osnap '(100 0) \"_end\")"));
        }

        [Fact]
        public void InvertedClippedPdfUnderlay_SnapsOnlyToGeometryOutsideTheHole()
        {
            CadDocument document = ClippedPdf(out CadCommandSession session, inverted: true);
            Run(session, "PDFOSNAP", "1");
            Run(session, "PDFFRAME", "0");
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            // Inside the inverted clip rectangle (hidden hole): no snaps.
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Endpoint).Snap(index, P(10, 50), Aperture).Kind);
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Intersection).Snap(index, P(60, 230), Aperture).Kind);
            Assert.Equal("nil", Value(session, "(osnap '(10 50) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(85 50) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(60 230) \"_int\")"));

            // Outside the hole (visible): snaps normally, and just inside the hole within aperture of x=100 reaches A.
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(150, 50), Aperture), CadSnapKind.Endpoint, 150, 50);
            Snapped(Snaps(CadSnapModes.Endpoint).Snap(index, P(130, 50), Aperture), CadSnapKind.Endpoint, 130, 50);
            Snapped(
                Snaps(CadSnapModes.Intersection).Snap(index, P(103, 230), Aperture),
                CadSnapKind.Intersection,
                103,
                230
            );
            Assert.Equal("(150.0 50.0 0.0)", Value(session, "(osnap '(150 50) \"_end\")"));
            Assert.Equal("(130.0 50.0 0.0)", Value(session, "(osnap '(130 50) \"_end\")"));
            Assert.Equal("(150.0 50.0 0.0)", Value(session, "(osnap '(98 50) \"_end\")"));
            Assert.Equal("(103.0 230.0 0.0)", Value(session, "(osnap '(103 230) \"_int\")"));
        }

        [Fact]
        public void NestedClippedBlock_StillIntersectsOuterBlocksOwnLines()
        {
            var database = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(inner);
            inner.AppendEntity(new DxfLine(new GeoPoint3(20, 10, 0), new GeoPoint3(20, 90, 0)));

            var outer = new DxfBlockTableRecord { Name = "OUTER", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(outer);
            outer.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(100, 50, 0)));
            var innerInsert = new DxfBlockReference(new GeoPoint3(0, 0, 0), inner);
            outer.AppendEntity(innerInsert);
            innerInsert.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(80, 100) }, GeoTransform3.Identity);

            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), outer));
            CadDocument document = CadDocument.From(database, "nested-xclip-int.dxf");
            PickIndex index = document.GetPickIndex(document.ModelSpace);

            Snapped(Snaps(CadSnapModes.Intersection).Snap(index, P(21, 51), 5.0), CadSnapKind.Intersection, 20, 50);
        }

        [Fact]
        public void ClippedPdfUnderlayInsideBlock_IntersectsBlocksOwnLines_WithoutFakeFrameCrossing()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string hostPath = Path.Combine(_folder, "block_pdf.dxf");
            database.Save(hostPath);
            CadDocument document = CadDocument.Open(hostPath);
            string pdf = WriteProbePdf();
            CadCommandSession session = Session(document);
            Run(session, "-PDFATTACH", pdf, Enter, "0,0", "72", Enter);
            DxfPdfUnderlay underlay = Assert.Single(All<DxfPdfUnderlay>(document.ModelSpace));
            Run(session, "PDFCLIP", new[] { underlay.Handle }, "New", "Rectangular", "0,0", "100,288");
            Run(session, "LINE", "50,30", "50,70", Enter);
            Run(session, "LINE", "80,140", "120,140", Enter);

            string[] handles = All<DxfEntity>(document.ModelSpace).Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "WITH_PDF", "0,0", handles, Enter);
            Run(session, "-INSERT", "WITH_PDF", "0,0", "1", "1", "0");
            Run(session, "PDFFRAME", "1");
            Run(session, "PDFOSNAP", "1");

            PickIndex index = document.GetPickIndex(document.ModelSpace);
            Snapped(
                Snaps(CadSnapModes.Intersection).Snap(index, P(50, 50), Aperture),
                CadSnapKind.Intersection,
                50,
                50
            );
            Snapped(
                Snaps(CadSnapModes.Intersection).Snap(index, P(100, 140), Aperture),
                CadSnapKind.Intersection,
                100,
                140
            );
            Assert.Equal(CadSnapKind.None, Snaps(CadSnapModes.Intersection).Snap(index, P(100, 50), Aperture).Kind);
        }

        [Fact]
        public void ClippedPdfAndArc_UseSquareApertureBoxForLispOsnap()
        {
            ClippedPdf(out CadCommandSession session);
            Run(session, "PDFOSNAP", "1");
            Run(session, "PDFFRAME", "0");

            // Line A is (10,50)-(150,50), visible up to (100,50). Probe (108,58) is 11.31 Euclidean (> 10)
            // from (100,50), but Chebyshev distance is max(8, 8) = 8 <= 10 (inside the square aperture box).
            Assert.Equal("(150.0 50.0 0.0)", Value(session, "(osnap '(108 58) \"_end\")"));
            Assert.Equal("nil", Value(session, "(osnap '(112 58) \"_end\")"));

            // Clipped circle at (50, 50) r=20 clipped to x in [0, 50]: topmost visible point is (50, 70).
            var arcDb = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "CLIPARC", Origin = new GeoPoint3(0, 0, 0) };
            arcDb.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), GeoVector3.ZAxis, 20));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            arcDb.ModelSpace.AppendEntity(insert);
            insert.ClipTo(new[] { new GeoPoint2(0, 0), new GeoPoint2(50, 100) }, GeoTransform3.Identity);
            CadCommandSession arcSession = Session(CadDocument.From(arcDb, "clip-arc.dxf"));
            Run(arcSession, "ZOOM", "C", "50,50", "534");
            Value(arcSession, "(setvar \"APERTURE\" 10)");

            // (58, 78) is 11.31 Euclidean (> 10) from (50, 70), but Chebyshev 8 <= 10 -> hits center (50, 50).
            Assert.Equal("(50.0 50.0 0.0)", Value(arcSession, "(osnap '(58 78) \"_cen\")"));
            Assert.Equal("nil", Value(arcSession, "(osnap '(62 78) \"_cen\")"));
        }
    }
}
