using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit19 findings in Hatching (#1-#4, #49-#54, #69-#70).
    /// </summary>
    public sealed class HatchingAudit19Tests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private string Folder() => _scratch.Make("gh-ht-a19-");

        // #1: Closed DxfEllipse passes normalized [0, 1] parameter to GeoEllipse2.GetPointAtParameter
        [Fact]
        public void Row01_ClosedEllipseUsesNormalizedParameterInFromObjectsAndFind()
        {
            var db = new DxfDatabase("AC1027");
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(10, 0, 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            db.ModelSpace.AppendEntity(ellipse);
            CadDocument doc = CadDocument.From(db, "ellipse.dxf");

            double expectedArea = Math.PI * 10.0 * 5.0; // 50*pi ~= 157.08

            IReadOnlyList<CadBoundaryLoop> fromObjects = CadBoundaryFinder.FromObjects(
                doc,
                new[] { ellipse.Handle },
                Tolerance.Default,
                out int passed
            );
            Assert.Equal(0, passed);
            CadBoundaryLoop loop = Assert.Single(fromObjects);
            Assert.InRange(loop.Area, expectedArea - 1.5, expectedArea + 0.5);
            Assert.True(loop.Contains(new GeoPoint2(0, 0)));

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(0, 0),
                Tolerance.Default
            );
            Assert.NotNull(found);
            CadBoundaryLoop picked = Assert.Single(found);
            Assert.InRange(picked.Area, expectedArea - 1.5, expectedArea + 0.5);
            Assert.True(picked.Contains(new GeoPoint2(0, 0)));
        }

        // #2: DxfSpline and open DxfEllipse pass normalized [0, 1] parameter to GeoSpline2.GetPointAtParameter
        [Fact]
        public void Row02_SplineWithNonUnitKnotDomainUsesNormalizedParameterInFromObjectsAndFind()
        {
            var db = new DxfDatabase("AC1027");
            var spline = new DxfSpline(
                degree: 3,
                rational: false,
                closed: true,
                periodic: false,
                controlPoints: new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100, 0, 0),
                    new GeoPoint3(100, 100, 0),
                    new GeoPoint3(0, 100, 0),
                    new GeoPoint3(0, 0, 0),
                },
                knots: new[] { 0.0, 0.0, 0.0, 0.0, 100.0, 200.0, 200.0, 200.0, 200.0 },
                weights: Array.Empty<double>(),
                controlPointTolerance: 1E-7,
                knotTolerance: 1E-7
            );
            db.ModelSpace.AppendEntity(spline);
            CadDocument doc = CadDocument.From(db, "spline.dxf");

            IReadOnlyList<CadBoundaryLoop> fromObjects = CadBoundaryFinder.FromObjects(
                doc,
                new[] { spline.Handle },
                Tolerance.Default,
                out int passed
            );
            Assert.Equal(0, passed);
            CadBoundaryLoop loop = Assert.Single(fromObjects);
            Assert.True(loop.Area > 1000.0, "Expected spline loop area > 1000, got " + loop.Area);

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(50, 50),
                Tolerance.Default
            );
            Assert.NotNull(found);
            CadBoundaryLoop picked = Assert.Single(found);
            Assert.True(picked.Area > 1000.0, "Expected picked spline area > 1000, got " + picked.Area);

            // Also verify an open elliptical arc whose GeoSpline2 domain is [0, pi] (> 1) closes with a line
            var openDb = new DxfDatabase("AC1027");
            var halfEllipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(20, 0, 0),
                0.5,
                0.0,
                Math.PI
            );
            openDb.ModelSpace.AppendEntity(halfEllipse);
            openDb.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-20, 0, 0), new GeoPoint3(20, 0, 0)));
            CadDocument openDoc = CadDocument.From(openDb, "half-ellipse.dxf");
            IReadOnlyList<CadBoundaryLoop> halfFound = CadBoundaryFinder.Find(
                openDoc,
                openDoc.ModelSpace,
                new GeoPoint2(0, 5),
                Tolerance.Default
            );
            Assert.NotNull(halfFound);
            double expectedHalf = 0.5 * Math.PI * 20.0 * 10.0; // 100*pi ~= 314.16
            Assert.InRange(halfFound[0].Area, expectedHalf - 2.0, expectedHalf + 1.0);
        }

        // #3: Signed area shifts by vertices[0] to prevent catastrophic cancellation at large coordinates
        [Fact]
        public void Row03_SignedAreaPreservesPrecisionAtLargeGeodeticCoordinates()
        {
            GeoPoint2[] smallAtUtm =
            {
                new GeoPoint2(5e8, 4.5e9),
                new GeoPoint2(5e8 + 10.0, 4.5e9),
                new GeoPoint2(5e8 + 10.0, 4.5e9 + 10.0),
                new GeoPoint2(5e8, 4.5e9 + 10.0),
            };
            Assert.Equal(100.0, CadBoundaryFinder.Signed(smallAtUtm, null), 6);

            GeoPoint2[] hundredAtHuge =
            {
                new GeoPoint2(4e10, 4e10),
                new GeoPoint2(4e10 + 100.0, 4e10),
                new GeoPoint2(4e10 + 100.0, 4e10 + 100.0),
                new GeoPoint2(4e10, 4e10 + 100.0),
            };
            Assert.Equal(10000.0, CadBoundaryFinder.Signed(hundredAtHuge, null), 6);

            var db = new DxfDatabase("AC1027");
            var poly = new DxfPolyline { Closed = true };
            for (int i = 0; i < smallAtUtm.Length; i++)
            {
                poly.AddVertexAt(i, smallAtUtm[i], 0.0, 0.0, 0.0);
            }
            db.ModelSpace.AppendEntity(poly);
            CadDocument doc = CadDocument.From(db, "utm.dxf");

            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(5e8 + 5.0, 4.5e9 + 5.0),
                Tolerance.Default
            );
            Assert.NotNull(found);
            Assert.Equal(100.0, Assert.Single(found).Area, 6);
        }

        // #4: Unclosed-but-meeting DxfPolyline negates bulge for flipped normal (0,0,-1) and hatches elevated and tilted polylines in XY (matching AutoCAD 2021)
        [Fact]
        public void Row04_ClosedByEndpointsPolylineNegatesBulgeForFlippedNormalAndHatchesElevatedAndTilted()
        {
            var db = new DxfDatabase("AC1027");

            // Flipped normal (0,0,-1) with two outward semicircular bulges (1.0): expected area = 10*10 + pi*5^2 ~= 178.54
            var flipped = new DxfPolyline { Closed = false, Normal = new GeoVector3(0, 0, -1) };
            flipped.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            flipped.AddVertexAt(1, new GeoPoint2(10, 0), 1.0, 0.0, 0.0);
            flipped.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 0.0, 0.0);
            flipped.AddVertexAt(3, new GeoPoint2(0, 10), 1.0, 0.0, 0.0);
            flipped.AddVertexAt(4, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(flipped);

            // Non-zero elevation = 5: AutoCAD 2021 hatches this polyline (area = 50.0)
            var elevated = new DxfPolyline { Closed = false, Elevation = 5.0 };
            elevated.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            elevated.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 0.0, 0.0);
            elevated.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 0.0, 0.0);
            elevated.AddVertexAt(3, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(elevated);

            // Tilted normal: AutoCAD 2021 hatches it in the XY plane (normal (0, 0, 1))
            var tilted = new DxfPolyline { Closed = false, Normal = new GeoVector3(0, 0.70710678, 0.70710678) };
            tilted.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            tilted.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 0.0, 0.0);
            tilted.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 0.0, 0.0);
            tilted.AddVertexAt(3, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(tilted);

            CadDocument doc = CadDocument.From(db, "poly-norm.dxf");

            IReadOnlyList<CadBoundaryLoop> flippedLoops = CadBoundaryFinder.FromObjects(
                doc,
                new[] { flipped.Handle },
                Tolerance.Default,
                out int passedFlipped
            );
            Assert.Equal(0, passedFlipped);
            double expected = 100.0 + Math.PI * 25.0; // ~= 178.5398
            Assert.InRange(Assert.Single(flippedLoops).Area, expected - 0.1, expected + 0.1);

            IReadOnlyList<CadBoundaryLoop> elevatedLoops = CadBoundaryFinder.FromObjects(
                doc,
                new[] { elevated.Handle },
                Tolerance.Default,
                out int passedElevated
            );
            Assert.Equal(0, passedElevated);
            Assert.Equal(50.0, Assert.Single(elevatedLoops).Area, 6);

            // Pin that the tilted unclosed polyline produces a hatch loop in the XY plane (no area asserted)
            IReadOnlyList<CadBoundaryLoop> tiltedLoops = CadBoundaryFinder.FromObjects(
                doc,
                new[] { tilted.Handle },
                Tolerance.Default,
                out int passedTilted
            );
            Assert.Equal(0, passedTilted);
            CadBoundaryLoop tiltedLoop = Assert.Single(tiltedLoops);
            Assert.Equal(3, tiltedLoop.Vertices.Count);
            Assert.All(tiltedLoop.Vertices, v => Assert.True(!double.IsNaN(v.X) && !double.IsNaN(v.Y)));

            // Also verify -HATCH creates a HATCH entity in the XY plane (Normal = (0,0,1))
            var session = new CadCommandSession(doc);
            EditingDrawings.Run(session, "-HATCH", "P", "S", "S", "L", "", "");
            DxfHatch hatch = Assert.Single(doc.ModelSpace.Block.OfType<DxfHatch>());
            Assert.Equal(0.0, hatch.Normal.X, 9);
            Assert.Equal(0.0, hatch.Normal.Y, 9);
            Assert.Equal(1.0, hatch.Normal.Z, 9);
        }

        // #49: Partially overlapping closed polylines both stay Depth 0 regardless of starting vertex
        [Fact]
        public void Row49_PartiallyOverlappingLoopsStayDepthZeroRegardlessOfStartVertex()
        {
            var db = new DxfDatabase("AC1027");
            var outer = new DxfPolyline { Closed = true };
            outer.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outer.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            outer.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            outer.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            db.ModelSpace.AppendEntity(outer);

            // Start vertex (50,20) lies strictly inside outer, while (120,20) and (120,80) lie outside
            var overlapping = new DxfPolyline { Closed = true };
            overlapping.AddVertexAt(0, new GeoPoint2(50, 20), 0, 0, 0);
            overlapping.AddVertexAt(1, new GeoPoint2(120, 20), 0, 0, 0);
            overlapping.AddVertexAt(2, new GeoPoint2(120, 80), 0, 0, 0);
            overlapping.AddVertexAt(3, new GeoPoint2(50, 80), 0, 0, 0);
            db.ModelSpace.AppendEntity(overlapping);

            CadDocument doc = CadDocument.From(db, "overlap.dxf");
            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.FromObjects(
                doc,
                new[] { outer.Handle, overlapping.Handle },
                Tolerance.Default,
                out int passed
            );
            Assert.Equal(0, passed);
            Assert.Equal(2, loops.Count);
            Assert.All(loops, l => Assert.Equal(0, l.Depth));
            Assert.Equal(2, CadBoundaryFinder.Kept(loops, DxfHatchStyle.Ignore).Count);

            // Also verify concave outer whose notch crosses an inner edge (bounding box contained, vertices & midpoints inside)
            var db2 = new DxfDatabase("AC1027");
            var concave = new DxfPolyline { Closed = true };
            concave.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            concave.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            concave.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            concave.AddVertexAt(3, new GeoPoint2(65, 100), 0, 0, 0);
            concave.AddVertexAt(4, new GeoPoint2(65, 40), 0, 0, 0);
            concave.AddVertexAt(5, new GeoPoint2(55, 40), 0, 0, 0);
            concave.AddVertexAt(6, new GeoPoint2(55, 100), 0, 0, 0);
            concave.AddVertexAt(7, new GeoPoint2(0, 100), 0, 0, 0);
            db2.ModelSpace.AppendEntity(concave);

            // Inner square [10,90]x[20,80]: all 4 vertices are inside concave, top edge [10,90] at y=80 crosses the notch x=[55,65]
            var bridged = new DxfPolyline { Closed = true };
            bridged.AddVertexAt(0, new GeoPoint2(10, 20), 0, 0, 0);
            bridged.AddVertexAt(1, new GeoPoint2(90, 20), 0, 0, 0);
            bridged.AddVertexAt(2, new GeoPoint2(90, 80), 0, 0, 0);
            bridged.AddVertexAt(3, new GeoPoint2(10, 80), 0, 0, 0);
            db2.ModelSpace.AppendEntity(bridged);

            CadDocument doc2 = CadDocument.From(db2, "concave.dxf");
            IReadOnlyList<CadBoundaryLoop> loops2 = CadBoundaryFinder.FromObjects(
                doc2,
                new[] { concave.Handle, bridged.Handle },
                Tolerance.Default,
                out int passed2
            );
            Assert.Equal(0, passed2);
            Assert.Equal(2, loops2.Count);
            Assert.All(loops2, l => Assert.Equal(0, l.Depth));

            // Degenerate 2-vertex double-backed polyline inside a square must not throw IndexOutOfRangeException
            var db3 = new DxfDatabase("AC1027");
            var box = new DxfPolyline { Closed = true };
            box.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            box.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            box.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            box.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            db3.ModelSpace.AppendEntity(box);

            var degen = new DxfPolyline { Closed = false };
            degen.AddVertexAt(0, new GeoPoint2(10, 10), 0, 0, 0);
            degen.AddVertexAt(1, new GeoPoint2(50, 10), 0, 0, 0);
            degen.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            db3.ModelSpace.AppendEntity(degen);

            CadDocument doc3 = CadDocument.From(db3, "degen.dxf");
            IReadOnlyList<CadBoundaryLoop> loops3 = CadBoundaryFinder.FromObjects(
                doc3,
                new[] { box.Handle, degen.Handle },
                Tolerance.Default,
                out int passed3
            );
            Assert.Equal(0, passed3);
            Assert.Equal(2, loops3.Count);
            Assert.Equal(0, loops3[0].Depth);
            Assert.Equal(1, loops3[1].Depth);
        }

        // #50: Gather ignores invisible entities (Visible == false / DXF group 60 = 1)
        [Fact]
        public void Row50_FindIgnoresInvisibleEntities()
        {
            var db = new DxfDatabase("AC1027");
            var outer = new DxfPolyline { Closed = true, Visible = true };
            outer.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outer.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            outer.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            outer.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            db.ModelSpace.AppendEntity(outer);

            var hiddenInner = new DxfPolyline { Closed = true, Visible = false };
            hiddenInner.AddVertexAt(0, new GeoPoint2(20, 20), 0, 0, 0);
            hiddenInner.AddVertexAt(1, new GeoPoint2(80, 20), 0, 0, 0);
            hiddenInner.AddVertexAt(2, new GeoPoint2(80, 80), 0, 0, 0);
            hiddenInner.AddVertexAt(3, new GeoPoint2(20, 80), 0, 0, 0);
            db.ModelSpace.AppendEntity(hiddenInner);

            CadDocument doc = CadDocument.From(db, "hidden.dxf");

            IReadOnlyList<CadBoundaryLoop> nearCorner = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(10, 10),
                Tolerance.Default
            );
            Assert.NotNull(nearCorner);
            Assert.Single(nearCorner);
            Assert.Equal(10000.0, nearCorner[0].Area, 4);

            IReadOnlyList<CadBoundaryLoop> atCenter = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(50, 50),
                Tolerance.Default
            );
            Assert.NotNull(atCenter);
            Assert.Single(atCenter);
            Assert.Equal(10000.0, atCenter[0].Area, 4);
        }

        // #51: Graph.Bridge does not self-bridge a short isolated straight segment back onto itself
        [Fact]
        public void Row51_BridgeDoesNotSelfBridgeIsolatedShortSegmentBlockingRealGaps()
        {
            var db = new DxfDatabase("AC1027");
            // 100x100 square with a 2.5 gap along the bottom edge (97.5 -> 100)
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(97.5, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 100, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0)));
            // Short 0.5 isolated segment inside the gap, leaving two 1.0 gaps on either side
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(98.5, 0, 0), new GeoPoint3(99.0, 0, 0)));
            CadDocument doc = CadDocument.From(db, "self-bridge.dxf");

            // Gap between (97.5,0) and (100,0) is 2.5 > reachMax (2 * 1.2 = 2.4), so it can ONLY close
            // via the two 1.0 gaps through the isolated 0.5 segment (98.5,0)-(99.0,0).
            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(50, 50),
                Tolerance.Default,
                null,
                null,
                1.2,
                0.0
            );
            Assert.NotNull(loops);
            Assert.Equal(10000.0, Assert.Single(loops).Area, 3);
        }

        // #52: CadHatchOrigin.MoveTo returns false and leaves lines untouched when pattern definition count mismatches built-in
        [Fact]
        public void Row52_MoveToDoesNotShiftWhenPatternDefinitionCountMismatchesBuiltIn()
        {
            var db = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            db.ModelSpace.AppendEntity(hatch);
            // AR-BRSTD built-in has 4 definition lines; simulate an AutoCAD AR-BRSTD with 2 lines at base (12, 6)
            hatch.SetHatchPattern(DxfHatchPatternType.PreDefined, "AR-BRSTD");
            hatch.SetPatternDefinitions(
                new[]
                {
                    new DxfPatternDefinition(0.0, 12.0, 6.0, 0.0, 2.66667, Array.Empty<double>()),
                    new DxfPatternDefinition(90.0, 12.0, 6.0, 2.66667, 4.0, new[] { 2.66667, -2.66667 }),
                }
            );
            CadDocument doc = CadDocument.From(db, "ar-brstd.dxf");

            Assert.False(CadHatchOrigin.MoveTo(hatch, new GeoPoint2(10, 0), doc));
            Assert.False(CadHatchOrigin.MoveTo(hatch, new GeoPoint2(10, 0), doc));
            Assert.Equal(12.0, hatch.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(6.0, hatch.GetPatternDefinitionAt(0).BaseY, 9);
        }

        // #53: CadHatchBoundaries.Same matches polyline-encoded circular boundaries against DxfCircle loop
        [Fact]
        public void Row53_SameMatchesPolylineCircleBoundaryWithCircleLoop()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 10.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "circ-poly.dxf");

            CadBoundaryLoop circleLoop = Assert.Single(
                CadBoundaryFinder.FromObjects(doc, new[] { circle.Handle }, Tolerance.Default, out _)
            );

            // 2-arc polyline circle starting at (0, -10) and (0, 10) instead of (-10, 0) and (10, 0)
            var twoArcHatch = new DxfHatch();
            twoArcHatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, -10), new GeoPoint2(0, 10) },
                new[] { 1.0, 1.0 }
            );
            CadGrips.HatchBoundary twoArcShape = CadHatchBoundaries.Shapes(twoArcHatch)[0];
            Assert.False(twoArcShape.IsCircle);
            Assert.True(CadHatchBoundaries.Same(twoArcShape, circleLoop, Tolerance.Default));

            // 3-arc polyline circle around (0, 0) R = 10 (120 deg each -> bulge = tan(pi/6) = 1/sqrt(3))
            double b3 = Math.Tan(Math.PI / 6.0);
            var threeArcHatch = new DxfHatch();
            threeArcHatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[]
                {
                    new GeoPoint2(10.0, 0.0),
                    new GeoPoint2(-5.0, 10.0 * Math.Sqrt(3.0) / 2.0),
                    new GeoPoint2(-5.0, -10.0 * Math.Sqrt(3.0) / 2.0),
                },
                new[] { b3, b3, b3 }
            );
            CadGrips.HatchBoundary threeArcShape = CadHatchBoundaries.Shapes(threeArcHatch)[0];
            Assert.False(threeArcShape.IsCircle);
            Assert.True(CadHatchBoundaries.Same(threeArcShape, circleLoop, Tolerance.Default));
        }

        // #54: CadHatchEditor.ApplySettings preserves CustomDefined pattern from SupportFolders when name collides with built-in
        [Fact]
        public void Row54_ApplySettingsPreservesCustomDefinedPatternOverSameNamedBuiltIn()
        {
            string folder = Folder();
            string customPat = Path.Combine(folder, "ANSI31.pat");
            File.WriteAllText(customPat, "*ANSI31,Custom horizontal\n0, 0,0, 0,10\n", new UTF8Encoding(false));

            var db = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(100, 100), new GeoPoint2(0, 100) },
                new[] { 0.0, 0.0, 0.0, 0.0 }
            );
            hatch.SetHatchPattern(DxfHatchPatternType.CustomDefined, "ANSI31");
            CadHatchPattern custom = CadPatternFile.Read(customPat)[0];
            hatch.SetPatternDefinitions(custom.Place(0.0, 1.0, 0.0, 0.0));
            db.ModelSpace.AppendEntity(hatch);

            CadDocument doc = CadDocument.From(db, Path.Combine(folder, "a.dxf"));
            doc.SupportFolders = new[] { folder };

            CadHatchSettings edited = CadCommands.HatchSettingsOf(hatch, doc);
            edited.Scale = 2.0;

            CadEditResult res = CadHatchEditor.ApplySettings(doc, new[] { hatch.Handle }, edited, out string fault);
            Assert.True(res.Succeeded);
            Assert.Null(fault);

            var updated = (DxfHatch)doc.FindEntity(hatch.Handle);
            Assert.Equal(DxfHatchPatternType.CustomDefined, updated.PatternType);
            Assert.Equal(1, updated.NumberOfPatternDefinitions);
            DxfPatternDefinition def = updated.GetPatternDefinitionAt(0);
            Assert.Equal(0.0, def.Angle, 6);
            Assert.Equal(20.0, def.OffsetY, 6);
        }

        // #69: Graph.Rays falls back to straight ray when piece has 0 < |Bulge| < MinBulge
        [Fact]
        public void Row69_RaysFallsBackToStraightExtensionForSubMinBulgePiece()
        {
            var db = new DxfDatabase("AC1027");
            // Bottom boundary is an arc of radius 1000 from (0,0) to ~(8.5, 0.036), cut by a tiny vertical
            // crossing line 1e-6 before its end so the final dangling piece has length 1e-6 > tol (1e-9)
            // and bulge = tan((1e-6/1000)/4) = 2.5e-10 < MinBulge (1e-9).
            // Right wall is 1.5 away at x=10; with gap=1.0 (joinMax=1.0, reachMax=2.0), only the ray from
            // that dangling end can close the boundary.
            double r = 1000.0;
            double startAngle = -Math.PI / 2.0;
            double sweep = 8.5 / r;
            double endAngle = startAngle + sweep;
            var bottomArc = new DxfArc(
                new GeoPoint3(0.0, r, 0.0),
                new GeoVector3(0.0, 0.0, 1.0),
                r,
                startAngle,
                endAngle
            );
            double cutAngle = endAngle - 1E-6 / r;
            double cutX = r * Math.Cos(cutAngle);
            double cutY = r + r * Math.Sin(cutAngle);
            db.ModelSpace.AppendEntity(bottomArc);
            // Downward line touching the arc 1e-6 before its loose end (its other end is at y=-5, outside reachMax)
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(cutX, cutY, 0), new GeoPoint3(cutX, -5.0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10.0, -5.0, 0), new GeoPoint3(10.0, 10.0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(10.0, 10.0, 0), new GeoPoint3(0.0, 10.0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0.0, 10.0, 0), new GeoPoint3(0.0, 0.0, 0)));
            CadDocument doc = CadDocument.From(db, "tiny-bulge-ray.dxf");

            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(5.0, 5.0),
                new Tolerance(1E-9, 1E-9),
                null,
                null,
                1.0,
                0.0
            );
            Assert.NotNull(loops);
            Assert.True(Assert.Single(loops).Area > 90.0);
        }

        // #70: CadHatchSettings.ApplyTo returns error message instead of throwing ArgumentException for empty/multiline pattern name
        [Fact]
        public void Row70_ApplyToReturnsErrorForEmptyOrMultilinePatternName()
        {
            var db = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            db.ModelSpace.AppendEntity(hatch);
            CadDocument doc = CadDocument.From(db, "patname.dxf");

            string emptyErr = new CadHatchSettings { Type = CadHatchType.Pattern, PatternName = "" }.ApplyTo(
                hatch,
                db,
                doc
            );
            Assert.False(string.IsNullOrEmpty(emptyErr));

            string spaceErr = new CadHatchSettings { Type = CadHatchType.Pattern, PatternName = "   " }.ApplyTo(
                hatch,
                db,
                doc
            );
            Assert.False(string.IsNullOrEmpty(spaceErr));

            string multiErr = new CadHatchSettings { Type = CadHatchType.Pattern, PatternName = "A\nB" }.ApplyTo(
                hatch,
                db,
                doc
            );
            Assert.False(string.IsNullOrEmpty(multiErr));
        }
    }
}
