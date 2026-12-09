using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit55 package dm55a (rows H1, H2, H3, M2, M4, L1, L2, L3), verified against AutoCAD 2021
    /// headless accoreconsole transcripts.
    /// </summary>
    public class DimensionAudit55AssocTests
    {
        private static readonly ObjectSnap Snaps = new ObjectSnap(Tolerance.Default)
        {
            Modes = CadSnapModes.Endpoint | CadSnapModes.Midpoint | CadSnapModes.Center | CadSnapModes.Quadrant,
        };

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            CadSnapResult result = Snaps.Snap(session.Document.GetPickIndex(session.Document.ModelSpace), cursor, 2.0);
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        [Fact]
        public void H1_DimAssocZero_CreatesExplodedEntitiesWithPrompt_AndSkipsDefpointsAndDimension()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc);

            // Create layer L1 and set DIMCLRD=0 (ByBlock), DIMCLRE=1 (Red), DIMCLRT=256 (ByLayer) as measured in AutoCAD 2021.
            Run(s, "-LAYER", "N", "L1", "C", "3", "L1", "S", "L1", Enter);
            Run(s, "DIMCLRD", "0", "DIMCLRE", "1", "DIMCLRT", "256", "DIMASSOC", "0");

            // 1. DIMLINEAR without prior Text option asks "Enter dimension text <20.0000>:" after placement.
            Run(s, "DIMLINEAR", P(0, 0), P(20, 0), P(10, 5));
            Assert.Equal("Enter dimension text <20.0000>:", s.PromptText);
            Run(s, Enter);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));
            Assert.Empty(All<DxfDBPoint>(doc.ModelSpace));
            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            List<DxfSolid> solids = All<DxfSolid>(doc.ModelSpace);
            DxfMText mtext = Assert.Single(All<DxfMText>(doc.ModelSpace));
            Assert.Equal(4, lines.Count);
            Assert.Equal(2, solids.Count);
            Assert.Contains("20.0000", mtext.Contents, StringComparison.Ordinal);
            Assert.All(lines, l => Assert.Equal("L1", l.Layer));
            Assert.All(solids, sol =>
            {
                Assert.Equal("L1", sol.Layer);
                Assert.True(sol.Color.IsByLayer);
            });
            Assert.Equal("L1", mtext.Layer);
            Assert.True(mtext.Color.IsByLayer);
            // Extension lines keep explicit DIMCLRE=1 (Red); dimension lines resolve ByBlock to ByLayer.
            Assert.Equal(2, lines.Count(l => l.Color.IsByAci && l.Color.ColorIndex == 1));
            Assert.Equal(2, lines.Count(l => l.Color.IsByLayer));

            // 2. DIMLINEAR with prior Text option does NOT ask "Enter dimension text" again.
            Run(s, "DIMLINEAR", P(0, 20), P(20, 20), "T", "CUSTOM", P(10, 25));
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));
            Assert.Contains(All<DxfMText>(doc.ModelSpace), m => m.Contents.Contains("CUSTOM"));

            // 3. DIMLINEAR typing override at the post-placement prompt applies "<> mm".
            Run(s, "DIMLINEAR", P(0, 40), P(20, 40), P(10, 45), "<> mm");
            Assert.False(s.IsRunning);
            Assert.Contains(All<DxfMText>(doc.ModelSpace), m => m.Contents.Contains("20.0000 mm"));

            // 4. DIMRADIUS under DIMASSOC=0 asks "Enter dimension text <8.0000>:" before location, then explodes.
            Run(s, "CIRCLE", P(50, 0), "8");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;
            Run(s, "DIMRADIUS", new[] { circle });
            Assert.Equal("Enter dimension text <8.0000>:", s.PromptText);
            Run(s, Enter, P(65, 0));
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));
            Assert.Contains(All<DxfMText>(doc.ModelSpace), m => m.Contents.Contains("8.0000"));

            // 5. DIMORDINATE under DIMASSOC=0 asks "Enter dimension text <140.0000>:" after leader endpoint, then explodes.
            Run(s, "DIMORDINATE", P(140, 10), P(140, 20));
            Assert.Equal("Enter dimension text <140.0000>:", s.PromptText);
            Run(s, Enter);
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));
            Assert.Contains(All<DxfMText>(doc.ModelSpace), m => m.Contents.Contains("140.0000"));

            // 6. DIMANGULAR, DIMARC, DIMJOGGED, DIMCONTINUE (+ Undo) under DIMASSOC=0.
            Run(s, "DIMANGULAR", Enter, P(100, 0), P(110, 0), P(100, 10), P(105, 5));
            Assert.Equal("Enter dimension text <90>:", s.PromptText);
            Run(s, Enter);
            Assert.Equal("Enter text location (or press ENTER):", s.PromptText);
            Run(s, Enter);
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));

            Run(s, "ARC", "C", P(170, 0), P(180, 0), P(170, 10));
            string arc = All<DxfArc>(doc.ModelSpace).Last().Handle;
            Run(s, "DIMARC", new[] { arc }, P(185, 15));
            Assert.Equal("Enter dimension text <15.7080>:", s.PromptText);
            Run(s, Enter);
            Assert.Equal("Enter text location (or press ENTER):", s.PromptText);
            Run(s, Enter);
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));

            Run(s, "DIMJOGGED", new[] { circle }, P(52, 0));
            Assert.Equal("Enter dimension text <8.0000>:", s.PromptText);
            Run(s, Enter, P(62, 5), P(57, 2));
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));

            // DIMCONTINUE from an existing base dimension under DIMASSOC=0 explodes and Undo removes the exploded entities.
            Run(s, "DIMASSOC", "1", "DIMLINEAR", P(0, 100), P(20, 100), P(10, 105), "DIMASSOC", "0");
            int countBeforeCont = doc.ModelSpace.Block.Count;
            Run(s, "DIMCONTINUE", P(35, 100));
            Assert.Equal("Enter dimension text <15.0000>:", s.PromptText);
            Run(s, Enter);
            Assert.True(doc.ModelSpace.Block.Count > countBeforeCont + 1);
            Assert.Single(All<DxfDimension>(doc.ModelSpace));
            Run(s, "U", Enter, Enter);
            Assert.Equal(countBeforeCont, doc.ModelSpace.Block.Count);

            // 7. QDIM under DIMASSOC=0 still creates a DxfDimension (AutoCAD 2021 probe1).
            Run(s, "LINE", P(240, 0), P(260, 0), Enter);
            string qline = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Run(s, "QDIM", new[] { qline }, Enter, P(250, 5));
            Assert.Equal(2, All<DxfDimension>(doc.ModelSpace).Count);
        }

        [Fact]
        public void H1_DimAssocZero_TextLocationPoint_RebuildsAngularDimension()
        {
            // Measured in AutoCAD 2021 (rv-dm55a-acad/pa.utf8.txt).
            var tol = new Tolerance(1E-4, 1E-4, 1E-4);

            // DIMANGULAR: vertex (100,0), (110,0), (100,10), arc at (105,5), text location at (120,20)
            // -> two arc halves at radius 28.2843 = |(120,20)-(100,0)| with gap around MTEXT at (120,20),
            // extension lines reaching 28.4643 from (100,0).
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "DIMASSOC", "0");
            Run(s, "DIMANGULAR", Enter, P(100, 0), P(110, 0), P(100, 10), P(105, 5), Enter, P(120, 20));
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));

            List<DxfArc> angArcs = All<DxfArc>(doc.ModelSpace);
            Assert.Equal(2, angArcs.Count);
            double expectedRadius = Math.Sqrt(20.0 * 20.0 + 20.0 * 20.0); // 28.2843
            Assert.All(angArcs, a =>
            {
                Near(new GeoPoint3(100, 0, 0), a.Center, tol.EqualPoint);
                Assert.True(Math.Abs(a.Radius - expectedRadius) <= tol.EqualPoint);
            });
            // Gap around pi/4 (45 deg): first arc ends strictly before pi/4, second starts strictly after pi/4.
            angArcs.Sort((a, b) => a.StartAngle.CompareTo(b.StartAngle));
            Assert.True(angArcs[0].EndAngle < Math.PI / 4.0);
            Assert.True(angArcs[1].StartAngle > Math.PI / 4.0);

            DxfMText angText = Assert.Single(All<DxfMText>(doc.ModelSpace));
            Assert.Contains("90°", angText.Contents, StringComparison.Ordinal);
            Near(new GeoPoint3(120, 20, 0), angText.Location, tol.EqualPoint);

            List<DxfLine> angLines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(2, angLines.Count);
            double expectedExtReach = expectedRadius + 0.18; // 28.4643
            Assert.All(angLines, l =>
            {
                double maxDist = Math.Max(
                    (l.StartPoint - new GeoPoint3(100, 0, 0)).Length,
                    (l.EndPoint - new GeoPoint3(100, 0, 0)).Length
                );
                Assert.True(Math.Abs(maxDist - expectedExtReach) <= tol.EqualPoint);
            });
        }

        [Fact]
        public void H1_DimAssocZero_TextLocationPoint_RebuildsArcLengthDimension()
        {
            // Measured in AutoCAD 2021 (rv-dm55a-acad/pb.utf8.txt).
            var tol = new Tolerance(1E-4, 1E-4, 1E-4);

            // DIMARC: arc C(200,0) R=10 0..90 deg, location (215,15), text location at (230,30)
            // -> two dimension arc halves at radius 42.4264 = |(230,30)-(200,0)|, MTEXT at (230,30),
            // extension lines reaching 42.6064, and arc-length symbol arc moved with the text.
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "ARC", "C", P(200, 0), P(210, 0), P(200, 10), "DIMASSOC", "0");
            string sourceArc = Assert.Single(All<DxfArc>(doc.ModelSpace)).Handle;
            Run(s, "DIMARC", new[] { sourceArc }, P(215, 15), Enter, P(230, 30));
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));

            List<DxfArc> addedArcs = All<DxfArc>(doc.ModelSpace).Where(a => a.Handle != sourceArc).ToList();
            Assert.Equal(3, addedArcs.Count);
            double expectedRadius = Math.Sqrt(30.0 * 30.0 + 30.0 * 30.0); // 42.4264
            List<DxfArc> dimArcs = addedArcs.Where(a => Math.Abs(a.Radius - expectedRadius) <= tol.EqualPoint).ToList();
            Assert.Equal(2, dimArcs.Count);
            Assert.All(dimArcs, a => Near(new GeoPoint3(200, 0, 0), a.Center, tol.EqualPoint));

            DxfMText arcText = Assert.Single(All<DxfMText>(doc.ModelSpace));
            Assert.Contains("15.7080", arcText.Contents, StringComparison.Ordinal);
            Near(new GeoPoint3(230, 30, 0), arcText.Location, tol.EqualPoint);

            List<DxfLine> arcLines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(2, arcLines.Count);
            double expectedExtReach = expectedRadius + 0.18; // 42.6064
            Assert.All(arcLines, l =>
            {
                double maxDist = Math.Max(
                    (l.StartPoint - new GeoPoint3(200, 0, 0)).Length,
                    (l.EndPoint - new GeoPoint3(200, 0, 0)).Length
                );
                Assert.True(Math.Abs(maxDist - expectedExtReach) <= tol.EqualPoint);
            });

            DxfArc symbolArc = Assert.Single(addedArcs, a => a.Radius < 1.0);
            Assert.True((symbolArc.Center - arcText.Location).Length < 2.0);
        }

        [Fact]
        public void H1_DimAssocZero_Angular3Point_TextLocationOutsideSector_KeepsMeasuredAngleAndWholeArc()
        {
            // Measured in AutoCAD 2021 (rv2-dm55-acad/p1.utf8.txt:59-92).
            var tol = new Tolerance(1E-4, 1E-4, 1E-4);
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "DIMASSOC", "0");
            Run(s, "DIMANGULAR", Enter, P(100, 0), P(110, 0), P(100, 10), P(105, 5), Enter, P(80, -20));
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));

            double expectedRadius = Math.Sqrt(20.0 * 20.0 + 20.0 * 20.0); // 28.2843
            DxfArc arc = Assert.Single(All<DxfArc>(doc.ModelSpace));
            Near(new GeoPoint3(100, 0, 0), arc.Center, tol.EqualPoint);
            Assert.True(Math.Abs(arc.Radius - expectedRadius) <= tol.EqualPoint);
            Assert.True(Math.Abs(arc.StartAngle - 0.00636397) <= tol.EqualAngleRad);
            Assert.True(Math.Abs(arc.EndAngle - 1.56443) <= tol.EqualAngleRad);

            DxfMText text = Assert.Single(All<DxfMText>(doc.ModelSpace));
            Assert.Contains("90°", text.Contents, StringComparison.Ordinal);
            Near(new GeoPoint3(80, -20, 0), text.Location, tol.EqualPoint);

            List<DxfLine> lines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(2, lines.Count);
            double expectedExtReach = expectedRadius + 0.18; // 28.4643
            Assert.All(lines, l =>
            {
                double maxDist = Math.Max(
                    (l.StartPoint - new GeoPoint3(100, 0, 0)).Length,
                    (l.EndPoint - new GeoPoint3(100, 0, 0)).Length
                );
                Assert.True(Math.Abs(maxDist - expectedExtReach) <= tol.EqualPoint);
            });
        }

        [Fact]
        public void H1_DimAssocZero_Angular2Line_TextLocationOutsideQuadrant_KeepsFirstQuadrantAndWholeArc()
        {
            // Measured in AutoCAD 2021 (rv2-dm55-acad/p1.utf8.txt:94-144).
            var tol = new Tolerance(1E-4, 1E-4, 1E-4);
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "LINE", P(300, 0), P(320, 0), Enter, "LINE", P(300, 0), P(300, 20), Enter);
            List<DxfLine> sourceLines = All<DxfLine>(doc.ModelSpace);
            string l1 = sourceLines[0].Handle;
            string l2 = sourceLines[1].Handle;

            Run(s, "DIMASSOC", "0", "DIMANGULAR", new[] { l1 }, new[] { l2 }, P(305, 5), Enter, P(280, -20));
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));

            double expectedRadius = Math.Sqrt(20.0 * 20.0 + 20.0 * 20.0); // 28.2843
            DxfArc arc = Assert.Single(All<DxfArc>(doc.ModelSpace));
            Near(new GeoPoint3(300, 0, 0), arc.Center, tol.EqualPoint);
            Assert.True(Math.Abs(arc.Radius - expectedRadius) <= tol.EqualPoint);
            Assert.True(Math.Abs(arc.StartAngle - 0.00636397) <= tol.EqualAngleRad);
            Assert.True(Math.Abs(arc.EndAngle - 1.56443) <= tol.EqualAngleRad);

            DxfMText text = Assert.Single(All<DxfMText>(doc.ModelSpace));
            Assert.Contains("90°", text.Contents, StringComparison.Ordinal);
            Near(new GeoPoint3(280, -20, 0), text.Location, tol.EqualPoint);

            List<DxfLine> extLines = All<DxfLine>(doc.ModelSpace).Where(l => l.Handle != l1 && l.Handle != l2).ToList();
            Assert.Equal(2, extLines.Count);
            DxfLine extX = Assert.Single(extLines, l =>
                Math.Abs(l.StartPoint.Y) <= tol.EqualPoint && Math.Abs(l.EndPoint.Y) <= tol.EqualPoint
            );
            Near(new GeoPoint3(320.0625, 0, 0), extX.StartPoint, tol.EqualPoint);
            Near(new GeoPoint3(300.0 + expectedRadius + 0.18, 0, 0), extX.EndPoint, tol.EqualPoint);
            DxfLine extY = Assert.Single(extLines, l =>
                Math.Abs(l.StartPoint.X - 300.0) <= tol.EqualPoint && Math.Abs(l.EndPoint.X - 300.0) <= tol.EqualPoint
            );
            Near(new GeoPoint3(300, 20.0625, 0), extY.StartPoint, tol.EqualPoint);
            Near(new GeoPoint3(300, expectedRadius + 0.18, 0), extY.EndPoint, tol.EqualPoint);
        }

        [Fact]
        public void H1_DimAssocZero_ArcLength_TextLocationOutsideSweep_KeepsMeasuredLengthAndWholeArc()
        {
            // Measured in AutoCAD 2021 (rv2-dm55-acad/p1.utf8.txt:146-185).
            var tol = new Tolerance(1E-4, 1E-4, 1E-4);
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "ARC", "C", P(200, 0), P(210, 0), P(200, 10), "DIMASSOC", "0");
            string sourceArc = Assert.Single(All<DxfArc>(doc.ModelSpace)).Handle;
            Run(s, "DIMARC", new[] { sourceArc }, P(215, 15), Enter, P(170, -30));
            Assert.False(s.IsRunning);
            Assert.Empty(All<DxfDimension>(doc.ModelSpace));

            List<DxfArc> addedArcs = All<DxfArc>(doc.ModelSpace).Where(a => a.Handle != sourceArc).ToList();
            Assert.Equal(2, addedArcs.Count); // 1 whole dimension arc + 1 arc-length symbol arc
            double expectedRadius = Math.Sqrt(30.0 * 30.0 + 30.0 * 30.0); // 42.4264
            DxfArc dimArc = Assert.Single(addedArcs, a => Math.Abs(a.Radius - expectedRadius) <= tol.EqualPoint);
            Near(new GeoPoint3(200, 0, 0), dimArc.Center, tol.EqualPoint);
            Assert.True(Math.Abs(dimArc.StartAngle - 0.00424264) <= tol.EqualAngleRad);
            Assert.True(Math.Abs(dimArc.EndAngle - 1.56655) <= tol.EqualAngleRad);

            DxfMText text = Assert.Single(All<DxfMText>(doc.ModelSpace));
            Assert.Contains("15.7080", text.Contents, StringComparison.Ordinal);
            Near(new GeoPoint3(170, -30, 0), text.Location, tol.EqualPoint);

            DxfArc symbolArc = Assert.Single(addedArcs, a => a.Radius < 1.0);
            Assert.True(Math.Abs(symbolArc.Radius - 0.144) <= tol.EqualPoint);
            Assert.True((symbolArc.Center - text.Location).Length < 2.0);
        }

        [Fact]
        public void H2_PaperSpaceNegativeDimlfac_FormatsMTextWithAbsoluteDimlfacOnCreation()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc);
            CadSpace layout = doc.Spaces.FirstOrDefault(sp => !sp.IsModel);
            if (layout == null)
            {
                var sheet = new DxfLayout { LayoutName = "Layout1" };
                sheet.AddToLayoutDictionary(doc.Database, null);
                doc = CadDocument.From(doc.Database, "ps.dxf");
                s = Start(doc);
                layout = doc.Spaces.First(sp => !sp.IsModel);
            }

            doc.CurrentSpace = layout;
            Run(s, "DIMLFAC", "-2.0");

            // Linear: length 2.0 in paper space with DIMLFAC = -2.0 -> 4.0000 in both group 42 and *D MTEXT.
            Run(s, "DIMLINEAR", P(1, 1), P(3, 1), P(2, 2));
            DxfRotatedDimension lin = Assert.Single(All<DxfRotatedDimension>(layout));
            Assert.Equal(4.0, DimensionBlockPositionTests.Group42(doc.Database, lin), 6);
            Assert.Contains("4.0000", lin.DimBlock.OfType<DxfMText>().Single().Contents, StringComparison.Ordinal);

            // Radial & Diameter on R=2 circle -> 4.0000 and 8.0000.
            Run(s, "CIRCLE", P(10, 10), "2");
            string circle = Assert.Single(All<DxfCircle>(layout)).Handle;
            Run(s, "DIMRADIUS", new[] { circle }, P(15, 10));
            DxfRadialDimension rad = Assert.Single(All<DxfRadialDimension>(layout));
            Assert.Equal(4.0, DimensionBlockPositionTests.Group42(doc.Database, rad), 6);
            Assert.Contains("4.0000", rad.DimBlock.OfType<DxfMText>().Single().Contents, StringComparison.Ordinal);

            // Ordinate at X=5 -> 10.0000.
            Run(s, "DIMORDINATE", P(5, 5), P(5, 8));
            DxfOrdinateDimension ord = Assert.Single(All<DxfOrdinateDimension>(layout));
            Assert.Equal(10.0, DimensionBlockPositionTests.Group42(doc.Database, ord), 6);
            Assert.Contains("10.0000", ord.DimBlock.OfType<DxfMText>().Single().Contents, StringComparison.Ordinal);

            // Arc length on R=2 90-deg arc -> 2 * pi = 6.2832.
            Run(s, "ARC", "C", P(20, 10), P(22, 10), P(20, 12));
            string arc = Assert.Single(All<DxfArc>(layout)).Handle;
            Run(s, "DIMARC", new[] { arc }, P(24, 14));
            DxfArcDimension darc = Assert.Single(All<DxfArcDimension>(layout));
            Assert.Equal(2.0 * Math.PI, DimensionBlockPositionTests.Group42(doc.Database, darc), 4);
            Assert.Contains("6.2832", darc.DimBlock.OfType<DxfMText>().Single().Contents, StringComparison.Ordinal);

            // Jogged radius on R=2 circle -> 4.0000.
            Run(s, "DIMJOGGED", new[] { circle }, P(10.5, 10), P(13, 11), P(11.5, 10.5));
            DxfRadialDimensionLarge jog = Assert.Single(All<DxfRadialDimensionLarge>(layout));
            Assert.Equal(4.0, DimensionBlockPositionTests.Group42(doc.Database, jog), 6);
            Assert.Contains("4.0000", jog.DimBlock.OfType<DxfMText>().Single().Contents, StringComparison.Ordinal);
        }

        [Fact]
        public void H3_DimReassociate_SupportsDisassociatedAndAllDimensionKinds()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc);

            // Geometry: two pairs of lines, two arcs, two circles, and a polyline arc.
            Run(s, "LINE", P(0, 0), P(20, 0), Enter);
            string lA1 = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Run(s, "LINE", P(0, 0), P(0, 20), Enter);
            string lA2 = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Run(s, "LINE", P(50, 0), P(70, 0), Enter);
            string lB1 = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Run(s, "LINE", P(50, 0), P(60, 17.320508075688772), Enter);
            string lB2 = All<DxfLine>(doc.ModelSpace).Last().Handle;
            Run(s, "ARC", "C", P(100, 0), P(110, 0), P(100, 10));
            string a1 = All<DxfArc>(doc.ModelSpace).Last().Handle;
            Run(s, "ARC", "C", P(140, 0), P(155, 0), P(140, 15));
            string a2 = All<DxfArc>(doc.ModelSpace).Last().Handle;
            Run(s, "CIRCLE", P(180, 0), "10");
            string c1 = All<DxfCircle>(doc.ModelSpace).Last().Handle;
            Run(s, "CIRCLE", P(220, 0), "15");
            string c2 = All<DxfCircle>(doc.ModelSpace).Last().Handle;
            Run(s, "PLINE", P(250, 0), "A", "S", P(260, 10), P(270, 0), Enter);
            string plArc = All<DxfPolyline>(doc.ModelSpace).Last().Handle;

            // Create non-associative dimensions under DIMASSOC=1.
            Run(s, "DIMASSOC", "1");
            Run(s, "DIMANGULAR", new[] { lA1 }, new[] { lA2 }, P(8, 8));
            string dAng2 = Assert.Single(All<DxfLineAngularDimension2>(doc.ModelSpace)).Handle;
            Run(s, "DIMANGULAR", Enter, P(0, 0), P(10, 0), P(0, 10), P(5, 5));
            string dAng3p = Assert.Single(All<DxfPoint3AngularDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMORDINATE", P(0, 0), P(0, -15));
            string dOrd = Assert.Single(All<DxfOrdinateDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMARC", new[] { a1 }, P(115, 15));
            string dArc = Assert.Single(All<DxfArcDimension>(doc.ModelSpace)).Handle;
            Run(s, "DIMJOGGED", new[] { c1 }, P(182, 0), P(195, 5), P(188, 2));
            string dJog = Assert.Single(All<DxfRadialDimensionLarge>(doc.ModelSpace)).Handle;
            Run(s, "DIMASSOC", "2");

            // 1. Prompt offers [Disassociated] keyword.
            Run(s, "DIMREASSOCIATE");
            Assert.Equal("Select objects or [Disassociated]:", s.PromptText);
            s.Escape();

            // 2. 2-line angular: Select first line <next>: / Select second line <next>:
            Run(s, "DIMREASSOCIATE", new[] { dAng2 }, Enter);
            Assert.Equal("Select first line <next>:", s.PromptText);
            s.FeedSelection(new[] { c1 });
            Assert.Contains("Object selected is not a line.", s.History);
            Assert.Equal("Select first line <next>:", s.PromptText);
            s.FeedSelection(new[] { lB1 });
            Assert.Equal("Select second line <next>:", s.PromptText);
            s.FeedSelection(new[] { lB2 });
            DxfLineAngularDimension2 ang2After = Entity<DxfLineAngularDimension2>(doc, dAng2);
            Assert.NotNull(ang2After.DimAssoc);
            Assert.Equal(15, ang2After.DimAssoc.AssociativityFlags);
            Assert.Equal(Math.PI / 3.0, ang2After.Measurement, 4);

            // 3. 3-pt angular: snapped vertex + 2 endpoints.
            Run(s, "DIMREASSOCIATE", new[] { dAng3p }, Enter);
            Assert.Equal("Specify angle vertex or [Select arc or circle] <next>:", s.PromptText);
            Snap(s, P(50.2, 0.1));
            Assert.Equal("Specify first angle endpoint <next>:", s.PromptText);
            Snap(s, P(69.8, 0.1));
            Assert.Equal("Specify second angle endpoint <next>:", s.PromptText);
            Snap(s, P(60.0, 17.2));
            DxfPoint3AngularDimension ang3After = Entity<DxfPoint3AngularDimension>(doc, dAng3p);
            Assert.NotNull(ang3After.DimAssoc);
            Assert.Equal(7, ang3After.DimAssoc.AssociativityFlags);
            Near(new GeoPoint3(50, 0, 0), ang3After.CenterPoint);
            Assert.Equal(Math.PI / 3.0, ang3After.Measurement, 4);

            // 4. 3-pt angular: [Select arc or circle] -> circle c2 keeps existing angles on new circle.
            Run(s, "DIMREASSOCIATE", new[] { dAng3p }, Enter, "S");
            Assert.Equal("Select arc or circle <next>:", s.PromptText);
            s.FeedSelection(new[] { c2 });
            ang3After = Entity<DxfPoint3AngularDimension>(doc, dAng3p);
            Assert.NotNull(ang3After.DimAssoc);
            Assert.All(ang3After.DimAssoc.PointReferences, r => Assert.Equal(c2, r.ObjectHandle));
            Near(new GeoPoint3(220, 0, 0), ang3After.CenterPoint);
            Near(new GeoPoint3(235, 0, 0), ang3After.XLine1Point, 1E-3);
            Assert.Equal(Math.PI / 3.0, ang3After.Measurement, 4);

            // 5. Ordinate: Specify feature location <next>:
            Run(s, "DIMREASSOCIATE", new[] { dOrd }, Enter);
            Assert.Equal("Specify feature location <next>:", s.PromptText);
            Snap(s, P(50.2, 0.1));
            DxfOrdinateDimension ordAfter = Entity<DxfOrdinateDimension>(doc, dOrd);
            Assert.NotNull(ordAfter.DimAssoc);
            Assert.Equal(2, ordAfter.DimAssoc.AssociativityFlags);
            Near(new GeoPoint3(50, 0, 0), ordAfter.DefiningPoint);
            Near(new GeoPoint3(50, -15, 0), ordAfter.LeaderEndPoint);

            // 6. Arc length: Select arc or polyline arc segment: -> arc a2, then polyline arc.
            Run(s, "DIMREASSOCIATE", new[] { dArc }, Enter);
            Assert.Equal("Select arc or polyline arc segment:", s.PromptText);
            s.FeedSelection(new[] { a2 });
            DxfArcDimension arcAfter = Entity<DxfArcDimension>(doc, dArc);
            Assert.NotNull(arcAfter.DimAssoc);
            Assert.All(arcAfter.DimAssoc.PointReferences, r => Assert.Equal(a2, r.ObjectHandle));
            Assert.Equal(15.0 * Math.PI / 2.0, arcAfter.Measurement, 4);

            Run(s, "DIMREASSOCIATE", new[] { dArc }, Enter, new[] { plArc });
            arcAfter = Entity<DxfArcDimension>(doc, dArc);
            Assert.NotNull(arcAfter.DimAssoc);
            Assert.All(arcAfter.DimAssoc.PointReferences, r => Assert.Equal(plArc, r.ObjectHandle));
            Assert.Equal(10.0 * Math.PI, arcAfter.Measurement, 4);

            // 7. Jogged radius: Select arc or circle <next>: -> circle c2 updates center, chord, override, jog, text, 42.
            Run(s, "DIMREASSOCIATE", new[] { dJog }, Enter);
            Assert.Equal("Select arc or circle <next>:", s.PromptText);
            s.FeedSelection(new[] { c2 });
            DxfRadialDimensionLarge jogAfter = Entity<DxfRadialDimensionLarge>(doc, dJog);
            Assert.NotNull(jogAfter.DimAssoc);
            Assert.Equal(2, jogAfter.DimAssoc.AssociativityFlags);
            Assert.Equal(c2, Assert.Single(jogAfter.DimAssoc.PointReferences).ObjectHandle);
            Near(new GeoPoint3(220, 0, 0), jogAfter.Center);
            Assert.Equal(15.0, jogAfter.Measurement, 4);

            // 8. [Disassociated] selects only non-associative dimensions and proceeds directly to prompting them.
            Run(s, "DIMASSOC", "1", "DIMORDINATE", P(10, 0), P(10, -5), "DIMASSOC", "2");
            string disassocOrd = All<DxfOrdinateDimension>(doc.ModelSpace).Last().Handle;
            Run(s, "DIMREASSOCIATE", "D");
            Assert.Equal("Specify feature location <next>:", s.PromptText);
            Snap(s, P(69.8, 0.1));
            Assert.False(s.IsRunning);
            Assert.NotNull(Entity<DxfOrdinateDimension>(doc, disassocOrd).DimAssoc);
        }

        [Fact]
        public void M2_DimJogged_IsAssociative_AndFollowsCircleMoveScaleAndSelfMove()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "CIRCLE", P(0, 0), "10");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;

            Run(s, "DIMJOGGED", new[] { circle }, P(2, 0), P(15, 5), P(8, 2));
            DxfRadialDimensionLarge jog = Assert.Single(All<DxfRadialDimensionLarge>(doc.ModelSpace));
            Assert.NotNull(jog.DimAssoc);
            Assert.Equal(2, jog.DimAssoc.AssociativityFlags);
            DxfOsnapPointRef pref = Assert.Single(jog.DimAssoc.PointReferences);
            Assert.Equal(DxfOsnapType.Center, pref.OsnapType);
            Assert.Equal(circle, pref.ObjectHandle);

            GeoPoint3 chordBefore = jog.ChordPoint;
            GeoPoint3 textBefore = jog.TextPosition;
            GeoPoint3 overBefore = jog.OverrideCenter;
            GeoPoint3 jogBefore = jog.JogPoint;

            // MOVE circle by (10, 5) shifts the jogged dimension whole.
            doc.Selection.Set(new[] { circle });
            Run(s, "MOVE", P(0, 0), P(10, 5));
            jog = Entity<DxfRadialDimensionLarge>(doc, jog.Handle);
            Near(new GeoPoint3(10, 5, 0), jog.Center);
            Near(overBefore + new GeoVector3(10, 5, 0), jog.OverrideCenter);
            Near(jogBefore + new GeoVector3(10, 5, 0), jog.JogPoint);
            Near(chordBefore + new GeoVector3(10, 5, 0), jog.ChordPoint);
            Near(textBefore + new GeoVector3(10, 5, 0), jog.TextPosition);
            Assert.Equal(10.0, jog.Measurement, 6);

            // SCALE circle by 2 about (10, 5) keeps center/override/jog, doubles chord distance, shifts text by chord delta.
            GeoPoint3 chordAt10 = jog.ChordPoint;
            GeoPoint3 textAt10 = jog.TextPosition;
            GeoPoint3 overAt10 = jog.OverrideCenter;
            GeoPoint3 jogAt10 = jog.JogPoint;
            GeoVector3 outward = (chordAt10 - jog.Center) / (chordAt10 - jog.Center).Length;
            doc.Selection.Set(new[] { circle });
            Run(s, "SCALE", P(10, 5), "2");
            jog = Entity<DxfRadialDimensionLarge>(doc, jog.Handle);
            Near(new GeoPoint3(10, 5, 0), jog.Center);
            Near(overAt10, jog.OverrideCenter);
            Near(jogAt10, jog.JogPoint);
            Near(new GeoPoint3(10, 5, 0) + outward * 20.0, jog.ChordPoint);
            Near(textAt10 + outward * 10.0, jog.TextPosition);
            Assert.Equal(20.0, jog.Measurement, 6);

            // MOVE dimension alone disassociates it.
            doc.Selection.Set(new[] { jog.Handle });
            Run(s, "MOVE", P(0, 0), P(0, 10));
            Assert.Null(Entity<DxfRadialDimensionLarge>(doc, jog.Handle).DimAssoc);
        }

        [Fact]
        public void M4_SixDimensionCommands_EchoRawMeasuredDimTextDefault()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc);
            Run(s, "DIMPOST", "<> mm", "DIMRND", "0.5");

            Run(s, "CIRCLE", P(300, 0), "8.25");
            string circle = Assert.Single(All<DxfCircle>(doc.ModelSpace)).Handle;
            Run(s, "ARC", "C", P(340, 0), P(348.25, 0), P(340, 8.25));
            string arc = Assert.Single(All<DxfArc>(doc.ModelSpace)).Handle;

            // 1. DIMARC with DIMPOST and _T CUSTOM echoes raw arc length (no DIMPOST, no CUSTOM, no DIMRND).
            int mark = s.History.Count;
            Run(s, "DIMARC", new[] { arc }, "T", "CUSTOM", P(355, 15));
            Assert.Contains("Dimension text = 12.9591", s.History.Skip(mark));

            // 2. DIMJOGGED echoes raw radius "8.2500" (no R, no DIMPOST, no DIMRND).
            mark = s.History.Count;
            Run(s, "DIMJOGGED", new[] { circle }, P(302, 0), P(306, 4), P(304, 2));
            Assert.Contains("Dimension text = 8.2500", s.History.Skip(mark));

            // 3. DIMORDINATE echoes raw coordinate "320.2500" (no DIMPOST, no DIMRND).
            mark = s.History.Count;
            Run(s, "DIMORDINATE", P(320.25, 10.25), P(320.25, 20));
            Assert.Contains("Dimension text = 320.2500", s.History.Skip(mark));

            // 4. DIMCONTINUE / DIMBASELINE linear echo raw unrounded measurement (no DIMPOST, no DIMRND).
            Run(s, "DIMLINEAR", P(300, 40), P(310.25, 40), P(305, 45));
            mark = s.History.Count;
            Run(s, "DIMCONTINUE", P(320.5, 40), Enter, Enter);
            Assert.Contains("Dimension text = 10.2500", s.History.Skip(mark));
            mark = s.History.Count;
            Run(s, "DIMBASELINE", P(330.75, 40), Enter, Enter);
            Assert.Contains("Dimension text = 20.5000", s.History.Skip(mark));

            // 5. DIMCONTINUE angular echoes raw angle "90" (no degree sign, no DIMPOST).
            Run(s, "DIMANGULAR", Enter, P(360, 0), P(370, 0), P(360, 10), P(365, 5));
            mark = s.History.Count;
            Run(s, "DIMCONTINUE", P(350, 0), Enter, Enter);
            Assert.Contains("Dimension text = 90", s.History.Skip(mark));

            // 6. DIM on circle and arc echoes raw diameter "16.5000" / radius "8.2500" (no %%c/R, no DIMPOST, no DIMRND).
            mark = s.History.Count;
            Run(s, "DIM", P(308.25, 0), P(315, 0), Enter);
            Assert.Contains("Dimension text = 16.5000", s.History.Skip(mark));

            mark = s.History.Count;
            Run(s, "DIM", P(340 + 8.25 * Math.Cos(Math.PI / 4), 8.25 * Math.Sin(Math.PI / 4)), P(355, 12), Enter);
            Assert.Contains("Dimension text = 8.2500", s.History.Skip(mark));
        }

        [Fact]
        public void L1_DimArcBlock_ContainsFourthDefpointAtArcPoint()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "ARC", "C", P(10, 40), P(20, 40), P(0, 40));
            string arc = Assert.Single(All<DxfArc>(doc.ModelSpace)).Handle;

            Run(s, "DIMARC", new[] { arc }, P(10, 55));
            DxfArcDimension dim = Assert.Single(All<DxfArcDimension>(doc.ModelSpace));
            List<DxfDBPoint> defpoints = dim
                .DimBlock.OfType<DxfDBPoint>()
                .Where(p => !p.IsErased && string.Equals(p.Layer, "Defpoints", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Assert.Equal(4, defpoints.Count);
            Near(dim.CenterPoint, defpoints[0].Position);
            Near(dim.XLine1Point, defpoints[1].Position);
            Near(dim.XLine2Point, defpoints[2].Position);
            Near(dim.ArcPoint, defpoints[3].Position);
        }

        [Fact]
        public void L2_DimDisassociate_WritesBanner_AndCountsNonAssociativeDimensions()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "DIMASSOC", "1", "DIMLINEAR", P(0, 0), P(10, 0), P(5, 5));
            DxfRotatedDimension nonAssoc = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.Null(nonAssoc.DimAssoc);

            int mark = s.History.Count;
            Run(s, "DIMDISASSOCIATE", new[] { nonAssoc.Handle }, Enter);
            List<string> lines = s.History.Skip(mark).ToList();
            Assert.Contains("Select dimensions to disassociate ...", lines);
            Assert.Contains("1 disassociated.", lines);
        }

        [Fact]
        public void L3_DimReassociate_WritesBanner_AndAutoCadUnsnappedMessage()
        {
            CadDocument doc = Blank();
            StandardCurrent(doc.Database);
            CadCommandSession s = Start(doc, "DIMASSOC", "1", "DIMLINEAR", P(0, 0), P(10, 0), P(5, 5));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));

            int mark = s.History.Count;
            Run(s, "DIMREASSOCIATE", new[] { dim.Handle }, Enter, P(10, 30), Enter);
            List<string> lines = s.History.Skip(mark).ToList();
            Assert.Contains("Select dimensions to reassociate ...", lines);
            Assert.Contains("Dimension point not reassociated.", lines);
            Assert.DoesNotContain("The point is on no object to tie it to.", lines);
        }
    }
}
