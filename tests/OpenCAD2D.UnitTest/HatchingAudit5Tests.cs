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
    /// Regression tests for audit5 findings in Hatching (#33-#36, #88-#94, #109).
    /// </summary>
    public sealed class HatchingAudit5Tests : IDisposable
    {
        private readonly ScratchFolders _scratch = new ScratchFolders();

        public void Dispose() => _scratch.Dispose();

        private string Folder() => _scratch.Make("gh-ht-a5-");

        // #33: Tangent arc at angle -pi + eps (1e-12 < eps < 5e-10) does not collapse boundary region
        [Fact]
        public void Row33_TangentCircleInsideSquareNearMinusPiDoesNotCollapseBoundary()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 100, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(50, 50.0 - 1E-9, 0), new GeoVector3(0, 0, 1), 50.0));
            CadDocument doc = CadDocument.From(db, "tan.dxf");

            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(5, 5),
                Tolerance.Default
            );
            Assert.NotNull(loops);
            Assert.True(loops[0].Area > 100.0);
        }

        // #34: Gather/AddEdges forwards caller's tolerance so tiny geometry (< 0.001) is found
        [Fact]
        public void Row34_FindRespectsCallerToleranceForTinyShapesBelowDefaultTolerance()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0.0005, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0.0005, 0, 0), new GeoPoint3(0.0005, 0.0005, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0.0005, 0.0005, 0), new GeoPoint3(0, 0.0005, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0.0005, 0), new GeoPoint3(0, 0, 0)));
            CadDocument doc = CadDocument.From(db, "tiny.dxf");

            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(0.00025, 0.00025),
                new Tolerance(1E-6, 1E-9)
            );
            Assert.NotNull(loops);
            Assert.Equal(2.5E-7, loops[0].Area, 10);
        }

        // #35: Tiny non-zero bulge (1e-20, 1e-300) treated as straight segment, no catastrophic cancellation or NaN
        [Fact]
        public void Row35_TinyBulgeDoesNotExplodeArcCenterOrProduceNaNArea()
        {
            GeoPoint2[] square =
            {
                new GeoPoint2(0, 0),
                new GeoPoint2(10, 0),
                new GeoPoint2(10, 10),
                new GeoPoint2(0, 10),
            };

            CadBoundaryLoop tiny20 = CadBoundaryFinder.Corners(
                square,
                new[] { 1E-20, 0.0, 0.0, 0.0 },
                Array.Empty<string>()
            );
            Assert.All(tiny20.Outline, p => Assert.InRange(p.X, -1E-6, 10.0 + 1E-6));
            Assert.Equal(100.0, tiny20.Area, 6);

            double area300 = CadBoundaryFinder.Signed(square, new[] { 1E-300, 0.0, 0.0, 0.0 });
            Assert.False(double.IsNaN(area300));
            Assert.Equal(100.0, area300, 6);
        }

        // #36: UTF-8 BOM .pat file does not drop its first pattern
        [Fact]
        public void Row36_PatternFileWithUtf8BomReadsFirstPattern()
        {
            string folder = Folder();
            string pat = Path.Combine(folder, "MYPAT.pat");
            File.WriteAllText(pat, "*MYPAT,Custom\n45, 0,0, 0,3.175\n", new UTF8Encoding(true));

            IReadOnlyList<CadHatchPattern> patterns = CadPatternFile.Read(pat);
            CadHatchPattern first = Assert.Single(patterns);
            Assert.Equal("MYPAT", first.Name);
        }

        // #88: Large coordinates (4e10) with small tolerance (1e-9) do not overflow Graph.Node grid cell
        [Fact]
        public void Row88_LargeCoordinatesWithSmallToleranceStillFindBoundary()
        {
            const double x0 = 4E10;
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x0, 0, 0), new GeoPoint3(x0 + 100, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x0 + 100, 0, 0), new GeoPoint3(x0 + 100, 100, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x0 + 100, 100, 0), new GeoPoint3(x0, 100, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x0, 100, 0), new GeoPoint3(x0, 0, 0)));
            CadDocument doc = CadDocument.From(db, "far.dxf");

            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(x0 + 50, 50),
                new Tolerance(1E-9, 1E-9)
            );
            Assert.NotNull(loops);
            Assert.Equal(10000.0, loops[0].Area, 2);
        }

        // #89: Touching island Depth == 1, duplicate handles deduplicated, unclosed polyline with start==end accepted, large circle sagitta accurate
        [Fact]
        public void Row89_FromObjectsHandlesTouchingIslandDuplicateHandlesAndClosedByEndpointsPolyline()
        {
            var db = new DxfDatabase("AC1027");
            var outer = new DxfPolyline { Closed = true };
            outer.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            outer.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            outer.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            outer.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            db.ModelSpace.AppendEntity(outer);

            var inner = new DxfPolyline { Closed = true };
            inner.AddVertexAt(0, new GeoPoint2(100, 0), 0, 0, 0);
            inner.AddVertexAt(1, new GeoPoint2(100, 40), 0, 0, 0);
            inner.AddVertexAt(2, new GeoPoint2(60, 40), 0, 0, 0);
            inner.AddVertexAt(3, new GeoPoint2(60, 0), 0, 0, 0);
            db.ModelSpace.AppendEntity(inner);

            // Unclosed polyline whose last vertex equals first vertex
            var openClosed = new DxfPolyline { Closed = false };
            openClosed.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            openClosed.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            openClosed.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            openClosed.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
            openClosed.AddVertexAt(4, new GeoPoint2(0, 0), 0, 0, 0);
            db.ModelSpace.AppendEntity(openClosed);

            // Circle of radius 50 must preserve exact quadrant points (-50, 50) so HPORIGINMODE bottom-left stays (-50, -50)
            var r50Circle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 50.0);
            db.ModelSpace.AppendEntity(r50Circle);

            // Large circle R=1000 outline must be accurate for point 0.5 inside circumference AND keep exact quadrant points
            var bigCircle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 1000.0);
            db.ModelSpace.AppendEntity(bigCircle);

            CadDocument doc = CadDocument.From(db, "nest.dxf");
            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.FromObjects(
                doc,
                new[] { outer.Handle, outer.Handle, inner.Handle },
                Tolerance.Default,
                out int passed
            );
            Assert.Equal(0, passed);
            Assert.Equal(2, loops.Count);
            Assert.Equal(0, loops[0].Depth);
            Assert.Equal(1, loops[1].Depth);

            IReadOnlyList<CadBoundaryLoop> openLoops = CadBoundaryFinder.FromObjects(
                doc,
                new[] { openClosed.Handle },
                Tolerance.Default,
                out int openPassed
            );
            Assert.Equal(0, openPassed);
            CadBoundaryLoop one = Assert.Single(openLoops);
            Assert.Equal(100.0, one.Area, 6);

            CadBoundaryLoop r50Loop = Assert.Single(
                CadBoundaryFinder.FromObjects(doc, new[] { r50Circle.Handle }, Tolerance.Default, out _)
            );
            Assert.Equal(64, r50Loop.Outline.Count);
            Assert.Equal(-50.0, r50Loop.Outline.Min(p => p.Y), 12);
            Assert.Equal(50.0, r50Loop.Outline.Max(p => p.Y), 12);
            Assert.Equal(-50.0, r50Loop.Outline.Min(p => p.X), 12);
            Assert.Equal(50.0, r50Loop.Outline.Max(p => p.X), 12);

            // HATCH with HPORIGINMODE = BottomLeft inside radius-50 circle gets exact (-50, -50) origin
            var originDb = new DxfDatabase("AC1027");
            var originCircle = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 50.0);
            originDb.ModelSpace.AppendEntity(originCircle);
            CadDocument originDoc = CadDocument.From(originDb, "r50.dxf");
            originDoc.HatchSettings.PatternName = "ANSI31";
            originDoc.HatchSettings.OriginMode = CadHatchOriginMode.BottomLeft;
            CadCommandSession originSession = EditingDrawings.Session(originDoc);
            originSession.Tolerance = Tolerance.Default;
            EditingDrawings.Run(
                originSession,
                "HATCH",
                "S",
                new[] { originCircle.Handle },
                EditingDrawings.Enter,
                EditingDrawings.Enter
            );
            DxfHatch circleHatch = Assert.Single(originDoc.ModelSpace.Block.OfType<DxfHatch>());
            GeoPoint2 hatchOrigin = CadHatchOrigin.Of(circleHatch, originDoc);
            Assert.Equal(-50.0, hatchOrigin.X, 12);
            Assert.Equal(-50.0, hatchOrigin.Y, 12);

            CadBoundaryLoop circleLoop = Assert.Single(
                CadBoundaryFinder.FromObjects(doc, new[] { bigCircle.Handle }, Tolerance.Default, out _)
            );
            Assert.Equal(-1000.0, circleLoop.Outline.Min(p => p.Y), 9);
            // Midpoint of a 64-gon chord on R=1000 is at distance 998.795; point at radius 999.5 must be inside!
            double midAngle = Math.PI / 64.0;
            Assert.True(circleLoop.Contains(new GeoPoint2(999.5 * Math.Cos(midAngle), 999.5 * Math.Sin(midAngle))));
        }

        // #90: Across==0 / all-zero dashes rejected, Place rejects scale <= 0, blanks in field keep base behaviour
        [Fact]
        public void Row90_PatternParseRejectsMalformedLinesAndPlaceRejectsNonPositiveScale()
        {
            Assert.Single(CadPatternFile.Parse("*BLANK\n0, 0,0, 0,.125 .5\n"));
            Assert.Empty(CadPatternFile.Parse("*ZEROACROSS\n45, 0,0, 0,0\n"));
            Assert.Empty(CadPatternFile.Parse("*ZERODASH\n45, 0,0, 0,3.175, 0,0\n"));

            CadHatchPattern ansi33 = CadPatternFile.FindBuiltIn("ANSI33");
            Assert.Throws<ArgumentOutOfRangeException>(() => ansi33.Place(0, -1, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => ansi33.Place(0, 0, 0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => ansi33.Place(0, double.NaN, 0, 0));
        }

        // #91: Tilted hatch with Normal.Z > 0 returns null shapes (not projected onto XY)
        [Fact]
        public void Row91_TiltedHatchWithPositiveNormalZReturnsNullShapes()
        {
            var hatch = new DxfHatch { Normal = new GeoVector3(0.7071067811865476, 0.0, 0.7071067811865476) };
            hatch.AppendLoop(
                DxfHatchLoopTypes.External,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(10, 0), new GeoPoint2(10, 10), new GeoPoint2(0, 10) },
                null
            );

            CadGrips.HatchBoundary[] shapes = CadHatchBoundaries.Shapes(hatch);
            Assert.Single(shapes);
            Assert.Null(shapes[0]);
        }

        // #92: WholeCircle with zero-length chord returns null instead of throwing on NaN
        [Fact]
        public void Row92_WholeCircleWithZeroChordReturnsNullInsteadOfThrowing()
        {
            var shape = new CadGrips.HatchBoundary { IsCircle = false };
            shape.Points.Add(new GeoPoint2(0, 0));
            shape.Points.Add(new GeoPoint2(0, 0));
            shape.Points.Add(new GeoPoint2(10, 0));
            shape.Bulges.Add(1.0);
            shape.Bulges.Add(0.414213562373095);
            shape.Bulges.Add(0.414213562373095);

            Assert.Null(CadHatchBoundaries.WholeCircle(shape, Tolerance.Default));
        }

        // #93: Same matches circular boundaries and distinguishes bulges
        [Fact]
        public void Row93_SameMatchesCircleBoundaryAndDistinguishesBulges()
        {
            var db = new DxfDatabase("AC1027");
            var circle = new DxfCircle(new GeoPoint3(10, 20, 0), new GeoVector3(0, 0, 1), 15.0);
            db.ModelSpace.AppendEntity(circle);
            CadDocument doc = CadDocument.From(db, "c.dxf");

            CadBoundaryLoop circleLoop = Assert.Single(
                CadBoundaryFinder.FromObjects(doc, new[] { circle.Handle }, Tolerance.Default, out _)
            );
            var circHatch = new DxfHatch();
            circHatch.AppendLoop(new DxfHatchLoop(DxfHatchLoopTypes.External, new object[] { circle.ToGeoCircle3() }));
            CadGrips.HatchBoundary circShape = CadHatchBoundaries.Shapes(circHatch)[0];
            Assert.True(circShape.IsCircle);
            Assert.True(CadHatchBoundaries.Same(circShape, circleLoop, Tolerance.Default));

            // Square vs 4-arc shape with same 4 corners must NOT match
            GeoPoint2[] corners =
            {
                new GeoPoint2(0, 0),
                new GeoPoint2(10, 0),
                new GeoPoint2(10, 10),
                new GeoPoint2(0, 10),
            };
            var sqHatch = new DxfHatch();
            sqHatch.AppendLoop(DxfHatchLoopTypes.External, corners, new[] { 0.0, 0.0, 0.0, 0.0 });
            CadGrips.HatchBoundary sqShape = CadHatchBoundaries.Shapes(sqHatch)[0];
            CadBoundaryLoop curvedLoop = CadBoundaryFinder.Corners(
                corners,
                new[] { 0.5, 0.5, 0.5, 0.5 },
                Array.Empty<string>()
            );
            Assert.False(CadHatchBoundaries.Same(sqShape, curvedLoop, Tolerance.Default));
        }

        // #94: Preview guards NaN/missing file (not SOLID); ApplyTo handles Pattern+SOLID; Of handles null GradientName
        [Fact]
        public void Row94_PreviewAndApplyToHandleInvalidScaleMissingFileAndSolidPatternName()
        {
            // Preview with NaN scale does not throw
            CadDocument nanPrev = new CadHatchSettings { Type = CadHatchType.Pattern, Scale = double.NaN }.Preview(
                null
            );
            Assert.NotNull(nanPrev);

            // Preview with missing PatternFile does not leave SOLID fill
            string missingPat = Path.Combine(Folder(), "missing.pat");
            CadDocument missPrev = new CadHatchSettings
            {
                Type = CadHatchType.Pattern,
                PatternName = "CUSTOM",
                PatternFile = missingPat,
            }.Preview(null);
            DxfHatch prevHatch = Assert.Single(missPrev.ModelSpace.Block.OfType<DxfHatch>());
            Assert.False(prevHatch.IsSolidFill);

            // ApplyTo with Type=Pattern and PatternName="SOLID" does not throw InvalidOperationException
            var db = new DxfDatabase("AC1027");
            var h = new DxfHatch();
            db.ModelSpace.AppendEntity(h);
            CadDocument doc = CadDocument.From(db, "a.dxf");
            string err = new CadHatchSettings { Type = CadHatchType.Pattern, PatternName = "SOLID" }.ApplyTo(
                h,
                db,
                doc
            );
            Assert.Null(err);
            Assert.True(h.IsSolidFill);
        }

        // #109: MoveTo with missing custom pattern does not accumulate origin; PatternOf respects CustomDefined
        [Fact]
        public void Row109_MoveToDoesNotAccumulateWhenCustomPatternMissing_AndPatternOfRespectsCustomDefined()
        {
            string folder = Folder();
            var db = new DxfDatabase("AC1027");
            var hatch = new DxfHatch();
            db.ModelSpace.AppendEntity(hatch);
            hatch.SetHatchPattern(DxfHatchPatternType.CustomDefined, "MYCUSTOM");
            hatch.SetPatternDefinitions(
                new[] { new DxfPatternDefinition(0.0, 12.0, 6.0, 0.0, 5.0, Array.Empty<double>()) }
            );
            CadDocument doc = CadDocument.From(db, Path.Combine(folder, "a.dxf"));

            // Matching AutoCAD 2021: when the .pat file is missing, MoveTo leaves pattern lines untouched and never accumulates
            Assert.False(CadHatchOrigin.MoveTo(hatch, new GeoPoint2(10, 0), doc));
            Assert.False(CadHatchOrigin.MoveTo(hatch, new GeoPoint2(10, 0), doc));
            Assert.Equal(12.0, hatch.GetPatternDefinitionAt(0).BaseX, 9);
            Assert.Equal(6.0, hatch.GetPatternDefinitionAt(0).BaseY, 9);

            // CustomDefined pattern sharing a built-in name (ANSI31) should prefer custom file on support path
            string customPat = Path.Combine(folder, "ANSI31.pat");
            File.WriteAllText(customPat, "*ANSI31,Custom override\n0, 2,3, 0,10\n", new UTF8Encoding(false));
            doc.SupportFolders = new[] { folder };
            var customHatch = new DxfHatch();
            db.ModelSpace.AppendEntity(customHatch);
            customHatch.SetHatchPattern(DxfHatchPatternType.CustomDefined, "ANSI31");
            CadHatchPattern found = CadHatchOrigin.PatternOf(customHatch, doc);
            Assert.NotNull(found);
            Assert.Equal("Custom override", found.Description);
        }
    }
}
