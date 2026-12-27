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
    /// AutoCAD 2021 parity tests for audit42 package hat42a (rows 4, 5, 6, 10, 12, 14, 17, 19):
    /// -HATCHEDIT ADd boundaries seed points, HATCHSETBOUNDARY islands and seed points, HPBOUNDRETAIN select/pick
    /// associativity, HATCHGENERATEBOUNDARY / -HATCHEDIT recreate Boundary for ellipses and splines, BOUNDARY/HPBOUND/
    /// Boundary set/Region, Select objects chaining and open polyline, Pick internal point true ellipse and spline edges,
    /// and TEXT/MTEXT/INSERT inside hatch boundaries.
    /// </summary>
    public sealed class HatchAudit42BoundaryTests
    {
        private static DxfPolyline ClosedRect(DxfDatabase db, double x0, double y0, double x1, double y1)
        {
            var pl = new DxfPolyline();
            pl.AddVertexAt(0, new GeoPoint2(x0, y0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(1, new GeoPoint2(x1, y0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(2, new GeoPoint2(x1, y1), 0.0, 0.0, 0.0);
            pl.AddVertexAt(3, new GeoPoint2(x0, y1), 0.0, 0.0, 0.0);
            pl.Closed = true;
            db.ModelSpace.AppendEntity(pl);
            return pl;
        }

        private static CadCommandSession Fresh(CadDocument doc)
        {
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        #region Row 19: -HATCHEDIT ADd boundaries seed points

        [Fact]
        public void HatchEditTyped_AddBoundaries_PrependsSeedPointsForPickedAndSelectedAreas()
        {
            var db = new DxfDatabase("AC1027");
            ClosedRect(db, 0, 0, 50, 50);
            ClosedRect(db, 60, 0, 110, 50);
            DxfPolyline third = ClosedRect(db, 120, 0, 170, 50);
            CadDocument doc = CadDocument.From(db, "r19.dxf");
            CadCommandSession session = Fresh(doc);

            Run(session, "-HATCH", P(25, 25), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(doc.ModelSpace));
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(1, hatch.NumSeedPoints);
            Near(P(25, 25), hatch.GetSeedPointAt(0));

            // AutoCAD 2021 prepends new seed points ahead of existing ones: (85,25), (25,25).
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "AD", P(85, 25), Enter);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(2, hatch.NumSeedPoints);
            Near(P(85, 25), hatch.GetSeedPointAt(0));
            Near(P(25, 25), hatch.GetSeedPointAt(1));

            // Adding a selected object prepends (0,0) ahead of existing seeds: (0,0), (85,25), (25,25).
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "AD", "S", new[] { third.Handle }, Enter, Enter);
            Assert.Equal(3, hatch.NumberOfLoops);
            Assert.Equal(3, hatch.NumSeedPoints);
            Near(P(0, 0), hatch.GetSeedPointAt(0));
            Near(P(85, 25), hatch.GetSeedPointAt(1));
            Near(P(25, 25), hatch.GetSeedPointAt(2));
        }

        #endregion

        #region Row 12: HATCHSETBOUNDARY refuses multiple/nested loops and replaces seed points on single loop

        [Fact]
        public void HatchSetBoundary_RefusesMultipleOrNestedLoops_AndReplacesSeedPointForSingleBoundary()
        {
            var db = new DxfDatabase("AC1027");
            DxfPolyline s1 = ClosedRect(db, 0, 0, 100, 100);
            DxfPolyline s2 = ClosedRect(db, 20, 20, 80, 80);
            DxfPolyline s3 = ClosedRect(db, 35, 35, 65, 65);
            DxfPolyline d1 = ClosedRect(db, 300, 0, 340, 40);
            DxfPolyline d2 = ClosedRect(db, 360, 0, 400, 40);
            ClosedRect(db, 200, 0, 220, 20);
            CadDocument doc = CadDocument.From(db, "r12.dxf");
            CadCommandSession session = Fresh(doc);

            // Initial hatch picked inside 20x20 rect at (210, 10) with Outer style.
            Run(session, "-HATCH", P(210, 10), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(doc.ModelSpace));
            Assert.Equal(DxfHatchStyle.Outer, hatch.HatchStyle);
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(400.0, hatch.Area, 4);
            Assert.Equal(1, hatch.NumSeedPoints);
            Near(P(210, 10), hatch.GetSeedPointAt(0));

            // 1) Nested squares under Outer style: AutoCAD 2021 answers "Unable to hatch the boundary." and leaves hatch unchanged.
            Run(
                session,
                "HATCHSETBOUNDARY",
                new[] { hatch.Handle },
                new[] { s1.Handle, s2.Handle, s3.Handle },
                Enter,
                "N"
            );
            Assert.Contains("Unable to hatch the boundary.", session.History);
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(400.0, hatch.Area, 4);
            Near(P(210, 10), hatch.GetSeedPointAt(0));

            // 2) Nested squares under Normal style: AutoCAD 2021 still answers "Unable to hatch the boundary." and leaves hatch unchanged.
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "S", "Normal");
            Assert.Equal(DxfHatchStyle.Normal, hatch.HatchStyle);
            Run(
                session,
                "HATCHSETBOUNDARY",
                new[] { hatch.Handle },
                new[] { s1.Handle, s2.Handle, s3.Handle },
                Enter,
                "N"
            );
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(400.0, hatch.Area, 4);
            Near(P(210, 10), hatch.GetSeedPointAt(0));

            // 3) Disjoint squares: AutoCAD 2021 also refuses and leaves hatch unchanged.
            Run(session, "HATCHSETBOUNDARY", new[] { hatch.Handle }, new[] { d1.Handle, d2.Handle }, Enter, "N");
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(400.0, hatch.Area, 4);
            Near(P(210, 10), hatch.GetSeedPointAt(0));

            // 4) Single closed boundary: replaces loop and resets seed point from (210, 10) to (0, 0).
            Run(session, "HATCHSETBOUNDARY", new[] { hatch.Handle }, new[] { s1.Handle }, Enter, "N");
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(10000.0, hatch.Area, 4);
            Assert.Equal(1, hatch.NumSeedPoints);
            Near(P(0, 0), hatch.GetSeedPointAt(0));
            Assert.Same(s1, Assert.Single(hatch.GetAssociatedObjectsAt(0)));
        }

        #endregion

        #region Row 14: HPBOUNDRETAIN Select objects no-dup and Pick associates with retained polyline

        [Fact]
        public void Hatch_HpboundretainOn_DoesNotDuplicateSelectedObject_AndAssociatesPickedHatchWithRetainedPolyline()
        {
            // 1) Select objects with HPBOUNDRETAIN = 1: no duplicate polyline (2 entities total: original rect + hatch).
            var dbSelect = new DxfDatabase("AC1027");
            DxfPolyline origSelect = ClosedRect(dbSelect, 0, 0, 50, 50);
            CadDocument docSelect = CadDocument.From(dbSelect, "r14-select.dxf");
            CadCommandSession sSelect = Fresh(docSelect);

            Run(sSelect, "HPBOUNDRETAIN", "1", "-HATCH", "S", new[] { origSelect.Handle }, Enter, Enter);
            Assert.Single(All<DxfPolyline>(docSelect.ModelSpace));
            DxfHatch hSelect = Assert.Single(All<DxfHatch>(docSelect.ModelSpace));
            Assert.Same(origSelect, Assert.Single(hSelect.GetAssociatedObjectsAt(0)));

            // 2) Pick internal point with HPBOUNDRETAIN = 1: retains 1 new polyline and associates hatch with it, not original.
            var dbPick = new DxfDatabase("AC1027");
            DxfPolyline origPick = ClosedRect(dbPick, 0, 0, 50, 50);
            CadDocument docPick = CadDocument.From(dbPick, "r14-pick.dxf");
            CadCommandSession sPick = Fresh(docPick);

            Run(sPick, "HPBOUNDRETAIN", "1", "-HATCH", P(25, 25), Enter);
            List<DxfPolyline> polylines = All<DxfPolyline>(docPick.ModelSpace);
            Assert.Equal(2, polylines.Count);
            DxfPolyline retained = Assert.Single(polylines, p => !ReferenceEquals(p, origPick));
            DxfHatch hPick = Assert.Single(All<DxfHatch>(docPick.ModelSpace));
            Assert.Same(retained, Assert.Single(hPick.GetAssociatedObjectsAt(0)));
        }

        #endregion

        #region Row 10: HATCHGENERATEBOUNDARY and -HATCHEDIT recreate Boundary for ELLIPSE and SPLINE

        private static DxfEllipse FullEllipse(DxfDatabase db, double cx, double cy, double rx, double ry)
        {
            var e = new DxfEllipse(
                new GeoPoint3(cx, cy, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(rx, 0, 0),
                ry / rx,
                0.0,
                2.0 * Math.PI
            );
            db.ModelSpace.AppendEntity(e);
            return e;
        }

        private static DxfSpline ClosedCubicSpline(DxfDatabase db)
        {
            var spline = new DxfSpline(
                3,
                false,
                true,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(50, -10, 0),
                    new GeoPoint3(60, 50, 0),
                    new GeoPoint3(0, 60, 0),
                    new GeoPoint3(-10, 20, 0),
                    new GeoPoint3(0, 0, 0),
                },
                new[] { 0.0, 0, 0, 0, 1, 2, 3, 3, 3, 3 },
                null,
                1E-10,
                1E-10
            );
            db.ModelSpace.AppendEntity(spline);
            return spline;
        }

        [Fact]
        public void HatchGenerateBoundary_AndRecreateBoundary_CreateEllipseAndSplineEntitiesAndEllipseRegion()
        {
            // 1) Full ELLIPSE loop: HATCHGENERATEBOUNDARY makes a DxfEllipse, -HATCHEDIT B P Y makes & reassociates DxfEllipse,
            //    and -HATCHEDIT B R N makes a REGION.
            var dbE = new DxfDatabase("AC1027");
            DxfEllipse origEllipse = FullEllipse(dbE, 50, 50, 50, 25);
            CadDocument docE = CadDocument.From(dbE, "r10-ell.dxf");
            CadCommandSession sE = Fresh(docE);
            Run(sE, "-HATCH", "S", new[] { origEllipse.Handle }, Enter, Enter);
            DxfHatch hE = Assert.Single(All<DxfHatch>(docE.ModelSpace));

            Run(sE, "HATCHGENERATEBOUNDARY", new[] { hE.Handle }, Enter);
            List<DxfEllipse> ellipses = All<DxfEllipse>(docE.ModelSpace);
            Assert.Equal(2, ellipses.Count);
            DxfEllipse genEllipse = Assert.Single(ellipses, e => !ReferenceEquals(e, origEllipse));
            Assert.Equal(50.0, genEllipse.Center.X, 6);
            Assert.Equal(50.0, genEllipse.Center.Y, 6);
            Assert.Equal(50.0, genEllipse.MajorAxis.Length, 6);
            Assert.Equal(0.5, genEllipse.RadiusRatio, 6);
            Assert.True(genEllipse.Closed);

            Run(sE, "-HATCHEDIT", new[] { hE.Handle }, "B", "P", "Y");
            Assert.Equal(3, All<DxfEllipse>(docE.ModelSpace).Count);
            DxfEllipse recreatedEllipse = All<DxfEllipse>(docE.ModelSpace).Last();
            Assert.True(hE.Associative);
            Assert.Same(recreatedEllipse, Assert.Single(hE.GetAssociatedObjectsAt(0)));

            Run(sE, "-HATCHEDIT", new[] { hE.Handle }, "B", "R", "N");
            Assert.Single(docE.ModelSpace.Block.OfType<DxfUnknownEntity>(), e => e.DxfName == "REGION");

            // 2) Closed SPLINE loop: HATCHGENERATEBOUNDARY and -HATCHEDIT B P Y both create DxfSpline.
            var dbS = new DxfDatabase("AC1027");
            DxfSpline origSpline = ClosedCubicSpline(dbS);
            CadDocument docS = CadDocument.From(dbS, "r10-spl.dxf");
            CadCommandSession sS = Fresh(docS);
            Run(sS, "-HATCH", "S", new[] { origSpline.Handle }, Enter, Enter);
            DxfHatch hS = Assert.Single(All<DxfHatch>(docS.ModelSpace));

            Run(sS, "HATCHGENERATEBOUNDARY", new[] { hS.Handle }, Enter);
            Assert.Equal(2, All<DxfSpline>(docS.ModelSpace).Count);

            Run(sS, "-HATCHEDIT", new[] { hS.Handle }, "B", "P", "Y");
            Assert.Equal(3, All<DxfSpline>(docS.ModelSpace).Count);
            DxfSpline recreatedSpline = All<DxfSpline>(docS.ModelSpace).Last();
            Assert.True(hS.Associative);
            Assert.Same(recreatedSpline, Assert.Single(hS.GetAssociatedObjectsAt(0)));
        }

        #endregion

        #region Row 17: BOUNDARY / -BOUNDARY linked to HPBOUND, Boundary set, Region on Ellipse & Ellipse Arc

        [Fact]
        public void BoundaryTyped_LinksToHpbound_SupportsBoundarySet_AndCreatesRegionForEllipseAndEllipticArc()
        {
            // 1) HPBOUND = 0 switches -BOUNDARY and BOUNDARY to Region; -BOUNDARY A O P sets HPBOUND = 1.
            var db = new DxfDatabase("AC1032");
            ClosedRect(db, 0, 0, 100, 100);
            ClosedRect(db, 20, 20, 80, 80);
            CadDocument doc = CadDocument.From(db, "r17-hpbound.dxf");
            CadCommandSession session = Fresh(doc);

            Run(session, "HPBOUND", "0");
            Run(session, "-BOUNDARY", "A");
            Assert.Equal("Enter an option [Boundary set/Island detection/Object type]:", session.PromptText);
            Run(session, "O");
            Assert.Equal("Enter type of boundary object [Region/Polyline] <Region>:", session.PromptText);
            Run(session, "P", Enter, Enter);
            Run(session, "HPBOUND");
            Assert.Equal("Enter new value for HPBOUND <1>:", session.PromptText);
            Run(session, Enter);

            Run(session, "HPBOUND", "0", "-BOUNDARY", P(10, 10), Enter);
            List<DxfUnknownEntity> rectRegions = doc
                .ModelSpace.Block.OfType<DxfUnknownEntity>()
                .Where(e => e.DxfName == "REGION")
                .ToList();
            Assert.Equal(2, rectRegions.Count);
            double[] rectAreas = rectRegions.Select(r => r.GetRegionShape().Area).OrderBy(a => a).ToArray();
            Assert.Equal(3600.0, rectAreas[0], 4);
            Assert.Equal(10000.0, rectAreas[1], 4);

            // 2) -BOUNDARY Advanced -> Boundary set -> New restricts candidate set to the outer rectangle alone.
            var dbSet = new DxfDatabase("AC1032");
            DxfPolyline outer = ClosedRect(dbSet, 0, 0, 100, 100);
            ClosedRect(dbSet, 20, 20, 80, 80);
            CadDocument docSet = CadDocument.From(dbSet, "r17-bset.dxf");
            CadCommandSession sSet = Fresh(docSet);

            Run(sSet, "-BOUNDARY", "A", "B", "N", new[] { outer.Handle }, Enter, Enter, P(10, 10), Enter);
            Assert.Contains("BOUNDARY created 1 polyline", sSet.History);

            // 3) -BOUNDARY with HPBOUND = 0 creates a REGION inside a full ELLIPSE and inside LINE + ELLIPSE arc.
            var dbEll = new DxfDatabase("AC1032");
            FullEllipse(dbEll, 50, 50, 40, 20);
            CadDocument docEll = CadDocument.From(dbEll, "r17-ell.dxf");
            CadCommandSession sEll = Fresh(docEll);
            Run(sEll, "HPBOUND", "0", "-BOUNDARY", P(50, 50), Enter);
            Assert.Contains("BOUNDARY created 1 region", sEll.History);
            DxfUnknownEntity ellReg = Assert.Single(docEll.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Assert.Equal(Math.PI * 40.0 * 20.0, ellReg.GetRegionShape().Area, 3);

            var dbArc = new DxfDatabase("AC1032");
            dbArc.ModelSpace.AppendEntity(
                new DxfEllipse(
                    new GeoPoint3(50, 0, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(50, 0, 0),
                    0.5,
                    0.0,
                    Math.PI
                )
            );
            dbArc.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDocument docArc = CadDocument.From(dbArc, "r17-ellarc.dxf");
            CadCommandSession sArc = Fresh(docArc);
            Run(sArc, "HPBOUND", "0", "-BOUNDARY", P(50, 10), Enter);
            Assert.Contains("BOUNDARY created 1 region", sArc.History);
            DxfUnknownEntity arcReg = Assert.Single(docArc.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Assert.Equal(Math.PI * 50.0 * 25.0 / 2.0, arcReg.GetRegionShape().Area, 3);
        }

        [Fact]
        public void BoundaryTyped_RegionOnWholeEllipseCutByLine_HasHalfEllipseAreaAndPerimeter()
        {
            var db = new DxfDatabase("AC1032");
            FullEllipse(db, 50, 50, 50, 25);
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(50, 0, 0), new GeoPoint3(50, 100, 0)));
            CadDocument doc = CadDocument.From(db, "r17-cut-ell.dxf");
            CadCommandSession session = Fresh(doc);

            Run(session, "HPBOUND", "0", "-BOUNDARY", P(75, 50), Enter);
            Assert.Contains("BOUNDARY created 1 region", session.History);
            DxfUnknownEntity reg = Assert.Single(doc.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            DxfRegionShape shape = reg.GetRegionShape();
            Assert.Equal(Math.PI * 50.0 * 25.0 / 2.0, shape.Area, 3);
            Assert.InRange(shape.Perimeter, 171.09, 171.12);
        }

        [Fact]
        public void HatchEditTyped_RecreateBoundaryRegion_OnPickedLineAndEllipticArc_CreatesOneRegion()
        {
            var db = new DxfDatabase("AC1032");
            db.ModelSpace.AppendEntity(
                new DxfEllipse(
                    new GeoPoint3(50, 0, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(50, 0, 0),
                    0.5,
                    0.0,
                    Math.PI
                )
            );
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDocument doc = CadDocument.From(db, "r10-recreate-ellarc.dxf");
            CadCommandSession session = Fresh(doc);

            Run(session, "-HATCH", P(50, 10), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(doc.ModelSpace));
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "B", "R", "N");
            Assert.Contains("Created 1 region.", session.History);
            DxfUnknownEntity reg = Assert.Single(doc.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Assert.Equal(Math.PI * 50.0 * 25.0 / 2.0, reg.GetRegionShape().Area, 3);
        }

        [Fact]
        public void Hatch_HpboundretainOn_PickInsideEllipseEllipticArcAndSpline_RetainsAndAssociatesBoundary()
        {
            // 1) Whole ELLIPSE pick with HPBOUNDRETAIN = 1: retains REGION (matching AutoCAD 2021 probe3) and associates hatch with it.
            var dbE = new DxfDatabase("AC1032");
            FullEllipse(dbE, 50, 50, 50, 25);
            CadDocument docE = CadDocument.From(dbE, "r14-ret-ell.dxf");
            CadCommandSession sE = Fresh(docE);
            Run(sE, "HPBOUNDRETAIN", "1", "-HATCH", P(50, 50), Enter);
            DxfUnknownEntity regE = Assert.Single(docE.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Assert.Equal(Math.PI * 50.0 * 25.0, regE.GetRegionShape().Area, 3);
            DxfHatch hE = Assert.Single(All<DxfHatch>(docE.ModelSpace));
            Assert.Same(regE, Assert.Single(hE.GetAssociatedObjectsAt(0)));

            // 2) LINE + ELLIPSE ARC pick with HPBOUNDRETAIN = 1: retains REGION and associates hatch with it.
            var dbEA = new DxfDatabase("AC1032");
            dbEA.ModelSpace.AppendEntity(
                new DxfEllipse(
                    new GeoPoint3(50, 0, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(50, 0, 0),
                    0.5,
                    0.0,
                    Math.PI
                )
            );
            dbEA.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDocument docEA = CadDocument.From(dbEA, "r14-ret-ellarc.dxf");
            CadCommandSession sEA = Fresh(docEA);
            Run(sEA, "HPBOUNDRETAIN", "1", "-HATCH", P(50, 10), Enter);
            DxfUnknownEntity regEA = Assert.Single(docEA.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Assert.Equal(Math.PI * 50.0 * 25.0 / 2.0, regEA.GetRegionShape().Area, 3);
            DxfHatch hEA = Assert.Single(All<DxfHatch>(docEA.ModelSpace));
            Assert.Same(regEA, Assert.Single(hEA.GetAssociatedObjectsAt(0)));

            // 3) Closed SPLINE pick with HPBOUNDRETAIN = 1: retains a REGION and associates the hatch with it. AutoCAD 2021 keeps
            // SPLINE, REGION, HATCH after -HATCH picks inside the closed spline through (0, 0), (20, 5), (25, 20), (10, 30) and
            // (-5, 15): "Polyline boundary could not be derived. Region created." (measured in accoreconsole, 2026-12-27).
            var dbS = new DxfDatabase("AC1032");
            DxfSpline origSpline = ClosedCubicSpline(dbS);
            CadDocument docS = CadDocument.From(dbS, "r14-ret-spl.dxf");
            CadCommandSession sS = Fresh(docS);
            Run(sS, "HPBOUNDRETAIN", "1", "-HATCH", P(25, 25), Enter);
            Assert.Same(origSpline, Assert.Single(All<DxfSpline>(docS.ModelSpace)));
            DxfUnknownEntity regS = Assert.Single(docS.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            DxfHatch hS = Assert.Single(All<DxfHatch>(docS.ModelSpace));
            Assert.Same(regS, Assert.Single(hS.GetAssociatedObjectsAt(0)));
            Assert.Equal(hS.Area, regS.GetRegionShape().Area, 2);
            Assert.Contains("Polyline boundary could not be derived. Region created.", sS.History);
        }

        #endregion

        #region Row 5: Select objects chains open curves and accepts open LWPOLYLINE

        [Fact]
        public void HatchSelectObjects_ChainsSeparateLinesArcsAndOpenPolylines_AndAcceptsOpenPolyline()
        {
            // 1) 4 separate LINEs forming a 100x100 square.
            var dbLines = new DxfDatabase("AC1027");
            var l1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var l2 = new DxfLine(new GeoPoint3(100, 0, 0), new GeoPoint3(100, 100, 0));
            var l3 = new DxfLine(new GeoPoint3(100, 100, 0), new GeoPoint3(0, 100, 0));
            var l4 = new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(0, 0, 0));
            foreach (DxfLine l in new[] { l1, l2, l3, l4 })
            {
                dbLines.ModelSpace.AppendEntity(l);
            }

            CadDocument docLines = CadDocument.From(dbLines, "r5-lines.dxf");
            CadCommandSession sLines = Fresh(docLines);
            Run(sLines, "-HATCH", "S", new[] { l1.Handle, l2.Handle, l3.Handle, l4.Handle }, Enter, Enter);
            DxfHatch hLines = Assert.Single(All<DxfHatch>(docLines.ModelSpace));
            Assert.Equal(1, hLines.NumberOfLoops);
            Assert.Equal(10000.0, hLines.Area, 4);
            Assert.Equal(4, hLines.GetAssociatedObjectsAt(0).Count);

            // 2) LINE + ARC forming a D-shape (100x50 semicircle).
            var dbArc = new DxfDatabase("AC1027");
            var baseLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            var topArc = new DxfArc(new GeoPoint3(50, 0, 0), 50.0, 0.0, Math.PI);
            dbArc.ModelSpace.AppendEntity(baseLine);
            dbArc.ModelSpace.AppendEntity(topArc);
            CadDocument docArc = CadDocument.From(dbArc, "r5-line-arc.dxf");
            CadCommandSession sArc = Fresh(docArc);
            Run(sArc, "-HATCH", "S", new[] { baseLine.Handle, topArc.Handle }, Enter, Enter);
            DxfHatch hArc = Assert.Single(All<DxfHatch>(docArc.ModelSpace));
            Assert.Equal(1, hArc.NumberOfLoops);
            Assert.Equal(Math.PI * 50.0 * 50.0 / 2.0, hArc.Area, 2);
            Assert.Equal(2, hArc.GetAssociatedObjectsAt(0).Count);

            // 3) Single open LWPOLYLINE (4 vertices, 3 segments): creates hatch loop flagged External | NotClosed with 3 edges.
            var dbOpen = new DxfDatabase("AC1027");
            var openPl = new DxfPolyline { Closed = false };
            openPl.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            openPl.AddVertexAt(1, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            openPl.AddVertexAt(2, new GeoPoint2(100, 100), 0.0, 0.0, 0.0);
            openPl.AddVertexAt(3, new GeoPoint2(0, 100), 0.0, 0.0, 0.0);
            dbOpen.ModelSpace.AppendEntity(openPl);
            CadDocument docOpen = CadDocument.From(dbOpen, "r5-openpl.dxf");
            CadCommandSession sOpen = Fresh(docOpen);
            Run(sOpen, "-HATCH", "S", new[] { openPl.Handle }, Enter, Enter);
            DxfHatch hOpen = Assert.Single(All<DxfHatch>(docOpen.ModelSpace));
            Assert.Equal(1, hOpen.NumberOfLoops);
            DxfHatchLoop openLoop = hOpen.GetLoopAt(0);
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.NotClosed, openLoop.LoopType);
            Assert.Equal(3, openLoop.Curves.Count);
            Assert.Same(openPl, Assert.Single(hOpen.GetAssociatedObjectsAt(0)));

            // 4) Single standalone LINE is still rejected.
            var dbOne = new DxfDatabase("AC1027");
            var oneLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            dbOne.ModelSpace.AppendEntity(oneLine);
            CadDocument docOne = CadDocument.From(dbOne, "r5-one.dxf");
            CadCommandSession sOne = Fresh(docOne);
            Run(sOne, "-HATCH", "S", new[] { oneLine.Handle }, Enter, Enter);
            Assert.Empty(All<DxfHatch>(docOne.ModelSpace));
            Assert.Contains("1 object is not closed and cannot be a hatch boundary.", sOne.History);
        }

        #endregion

        #region Row 6: Pick internal point preserves exact analytic ELLIPSE and SPLINE edges

        [Fact]
        public void HatchPickInternalPoint_PreservesExactAnalyticEdgesForEllipseSplineAndCompositeLoops()
        {
            // 1) Full ELLIPSE picked inside: non-polyline edge loop with 1 GeoEllipse3 and exact area pi*50*25.
            var dbE = new DxfDatabase("AC1027");
            FullEllipse(dbE, 50, 50, 50, 25);
            CadDocument docE = CadDocument.From(dbE, "r6-ell.dxf");
            CadCommandSession sE = Fresh(docE);
            Run(sE, "-HATCH", P(50, 50), Enter);
            DxfHatch hE = Assert.Single(All<DxfHatch>(docE.ModelSpace));
            DxfHatchLoop loopE = hE.GetLoopAt(0);
            Assert.False(loopE.IsPolyline);
            Assert.IsType<GeoEllipse3>(Assert.Single(loopE.Curves));
            Assert.Equal(Math.PI * 50.0 * 25.0, hE.Area, 4);

            // 2) Closed SPLINE picked inside: non-polyline edge loop with 1 GeoSpline3.
            var dbS = new DxfDatabase("AC1027");
            ClosedCubicSpline(dbS);
            CadDocument docS = CadDocument.From(dbS, "r6-spl.dxf");
            CadCommandSession sS = Fresh(docS);
            Run(sS, "-HATCH", P(25, 25), Enter);
            DxfHatch hS = Assert.Single(All<DxfHatch>(docS.ModelSpace));
            DxfHatchLoop loopS = hS.GetLoopAt(0);
            Assert.False(loopS.IsPolyline);
            Assert.IsType<GeoSpline3>(Assert.Single(loopS.Curves));

            // 3) Composite LINE + ELLIPSE ARC picked inside: non-polyline loop with 2 edges (line + exact rational spline)
            //    and exact half-ellipse area (pi*50*25/2).
            var dbEA = new DxfDatabase("AC1027");
            dbEA.ModelSpace.AppendEntity(
                new DxfEllipse(
                    new GeoPoint3(50, 0, 0),
                    new GeoVector3(0, 0, 1),
                    new GeoVector3(50, 0, 0),
                    0.5,
                    0.0,
                    Math.PI
                )
            );
            dbEA.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            CadDocument docEA = CadDocument.From(dbEA, "r6-ellarc.dxf");
            CadCommandSession sEA = Fresh(docEA);
            Run(sEA, "-HATCH", P(50, 10), Enter);
            DxfHatch hEA = Assert.Single(All<DxfHatch>(docEA.ModelSpace));
            DxfHatchLoop loopEA = hEA.GetLoopAt(0);
            Assert.False(loopEA.IsPolyline);
            Assert.Equal(2, loopEA.Curves.Count);
            Assert.Contains(loopEA.Curves, c => c is GeoSpline3);
            Assert.Equal(Math.PI * 50.0 * 25.0 / 2.0, hEA.Area, 3);

            // 4) Composite LINE + ARC + SPLINE + LINE picked inside: non-polyline loop with 4 edges including GeoSpline3.
            var dbComp = new DxfDatabase("AC1027");
            dbComp.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            dbComp.ModelSpace.AppendEntity(new DxfArc(new GeoPoint3(100, 25, 0), 25.0, -Math.PI / 2.0, Math.PI / 2.0));
            dbComp.ModelSpace.AppendEntity(
                new DxfSpline(
                    3,
                    false,
                    false,
                    false,
                    new[]
                    {
                        new GeoPoint3(100, 50, 0),
                        new GeoPoint3(75, 70, 0),
                        new GeoPoint3(25, 70, 0),
                        new GeoPoint3(0, 50, 0),
                    },
                    new[] { 0.0, 0, 0, 0, 1, 1, 1, 1 },
                    null,
                    1E-10,
                    1E-10
                )
            );
            dbComp.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(0, 0, 0)));
            CadDocument docComp = CadDocument.From(dbComp, "r6-comp.dxf");
            CadCommandSession sComp = Fresh(docComp);
            Run(sComp, "-HATCH", P(50, 25), Enter);
            DxfHatch hComp = Assert.Single(All<DxfHatch>(docComp.ModelSpace));
            DxfHatchLoop loopComp = hComp.GetLoopAt(0);
            Assert.False(loopComp.IsPolyline);
            Assert.Equal(4, loopComp.Curves.Count);
            Assert.Single(loopComp.Curves, c => c is GeoSpline3);
        }

        [Fact]
        public void HatchPickInternalPoint_ExactAnalyticCuts_SplineCutByLine_AndWholeEllipseCutByLine_With72Eq3()
        {
            // 1) Cubic Bezier spline (0,0),(300,600),(700,-300),(1000,0) cut by LINE (0,0)-(1000,0):
            //    exact crossing is at t=2/3 -> x = 18200/27 = 674.074074..., area = 2432000/27 = 90074.074074...
            var dbS = new DxfDatabase("AC1027");
            dbS.ModelSpace.AppendEntity(
                new DxfSpline(
                    3,
                    false,
                    false,
                    false,
                    new[]
                    {
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(300, 600, 0),
                        new GeoPoint3(700, -300, 0),
                        new GeoPoint3(1000, 0, 0),
                    },
                    new[] { 0.0, 0, 0, 0, 1, 1, 1, 1 },
                    null,
                    1E-10,
                    1E-10
                )
            );
            dbS.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)));
            CadDocument docS = CadDocument.From(dbS, "r6-spline-cut.dxf");
            CadCommandSession sS = Fresh(docS);
            Run(sS, "-HATCH", P(200, 50), Enter);
            DxfHatch hS = Assert.Single(All<DxfHatch>(docS.ModelSpace));
            DxfHatchLoop loopS = hS.GetLoopAt(0);
            Assert.False(loopS.IsPolyline);
            Assert.Equal(2, loopS.Curves.Count);
            GeoLine3 cutLine = Assert.Single(loopS.Curves.OfType<GeoLine3>());
            double expectedX = 18200.0 / 27.0;
            double expectedArea = 2432000.0 / 27.0;
            Assert.Equal(expectedArea, hS.Area, 2);
            double lineMaxX = Math.Max(cutLine.StartPoint.X, cutLine.EndPoint.X);
            double lineMinX = Math.Min(cutLine.StartPoint.X, cutLine.EndPoint.X);
            Assert.Equal(0.0, lineMinX, 4);
            Assert.Equal(expectedX, lineMaxX, 4);
            Assert.Equal(0.0, cutLine.StartPoint.Y, 4);
            Assert.Equal(0.0, cutLine.EndPoint.Y, 4);

            // 2) Whole ELLIPSE center (50,50) radii (50,25) cut by vertical LINE (50,0)-(50,100), pick (75,50):
            //    must produce a 2-edge analytic loop (line + 72=3 elliptic arc), exact half-ellipse area,
            //    and HATCHGENERATEBOUNDARY must recreate a DxfEllipse arc (not DxfSpline).
            var dbE = new DxfDatabase("AC1027");
            DxfEllipse origEll = FullEllipse(dbE, 50, 50, 50, 25);
            dbE.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(50, 0, 0), new GeoPoint3(50, 100, 0)));
            CadDocument docE = CadDocument.From(dbE, "r6-ell-cut.dxf");
            CadCommandSession sE = Fresh(docE);
            Run(sE, "-HATCH", P(75, 50), Enter);
            DxfHatch hE = Assert.Single(All<DxfHatch>(docE.ModelSpace));
            DxfHatchLoop loopE = hE.GetLoopAt(0);
            Assert.False(loopE.IsPolyline);
            Assert.Equal(2, loopE.Curves.Count);
            Assert.Equal(Math.PI * 50.0 * 25.0 / 2.0, hE.Area, 3);
            using (var ms = new System.IO.MemoryStream())
            {
                docE.Database.Save(ms);
                string dxfE = System.Text.Encoding.UTF8.GetString(ms.ToArray()).Replace("\r\n", "\n");
                Assert.Contains("\n 72\n3\n", dxfE);
            }

            Run(sE, "HATCHGENERATEBOUNDARY", new[] { hE.Handle }, Enter);
            List<DxfEllipse> genEllipses = All<DxfEllipse>(docE.ModelSpace);
            Assert.Equal(2, genEllipses.Count);
            DxfEllipse arcOut = Assert.Single(genEllipses, e => !ReferenceEquals(e, origEll));
            Assert.False(arcOut.Closed);
            Assert.Equal(50.0, arcOut.Center.X, 4);
            Assert.Equal(50.0, arcOut.Center.Y, 4);
            Assert.Empty(All<DxfSpline>(docE.ModelSpace));
        }

        #endregion

        #region Row 4: TEXT, MTEXT and BLOCK (INSERT) inside hatch boundaries

        [Fact]
        public void HatchPickAndSelect_DetectsTextMTextAndBlockIslands_WithExpectedFlagsAndAssociation()
        {
            // 1) TEXT inside 100x100 square (Pick and Select): 2 loops, loop 1 flagged Outermost|Textbox (24), 4 line edges, associated with TEXT.
            var dbT = new DxfDatabase("AC1027");
            DxfPolyline sqT = ClosedRect(dbT, 0, 0, 100, 100);
            var text = new DxfDBText
            {
                TextString = "HELLO",
                Height = 10.0,
                Position = new GeoPoint3(35, 45, 0),
            };
            dbT.ModelSpace.AppendEntity(text);
            CadDocument docT = CadDocument.From(dbT, "r4-text.dxf");

            // The words are drawn and measured in OpenCAD2D ISO, the same on every machine: the style's font is one no machine
            // has. (AutoCAD 2021, probe l2/ac/f3: in txt.shx the loop of "HELLO" runs from 32.5 to 84.167, in AutoCAD's own
            // txt.ttf from 32.448 to 87.552.)
            docT.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            EditingDrawings.NoFont(docT);
            CadCommandSession sT = Fresh(docT);

            Run(sT, "-HATCH", P(10, 10), Enter);
            DxfHatch hTPick = Assert.Single(All<DxfHatch>(docT.ModelSpace));
            Assert.Equal(2, hTPick.NumberOfLoops);
            Assert.Equal(1, hTPick.NumSeedPoints);
            DxfHatchLoop textLoop = hTPick.GetLoopAt(1);
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, textLoop.LoopType);
            Assert.False(textLoop.IsPolyline);
            Assert.Equal(4, textLoop.Curves.Count);
            Assert.Same(text, Assert.Single(hTPick.GetAssociatedObjectsAt(1)));

            // Pin concrete padded textbox corners for "HELLO" h10 at (35,45) with 0.25*height padding
            // (OpenCAD2D ISO's ink of "HELLO" runs 1.0 to 33.5 from the start: x in [33.5, 71.0], y in [42.5, 57.5]).
            GeoLine3[] textEdges = textLoop.Curves.Cast<GeoLine3>().ToArray();
            Assert.Equal(33.5, textEdges.Min(e => e.StartPoint.X), 3);
            Assert.Equal(71.0, textEdges.Max(e => e.StartPoint.X), 3);
            Assert.Equal(42.5, textEdges.Min(e => e.StartPoint.Y), 4);
            Assert.Equal(57.5, textEdges.Max(e => e.StartPoint.Y), 4);

            // Select objects with square + TEXT
            Run(sT, "-HATCH", "S", new[] { sqT.Handle, text.Handle }, Enter, Enter);
            DxfHatch hTSelect = All<DxfHatch>(docT.ModelSpace).Last();
            Assert.Equal(2, hTSelect.NumberOfLoops);
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, hTSelect.GetLoopAt(1).LoopType);
            Assert.Same(text, Assert.Single(hTSelect.GetAssociatedObjectsAt(1)));

            // BOUNDARY does NOT create a polyline around TEXT
            Run(sT, "-BOUNDARY", P(10, 10), Enter);
            Assert.Contains("BOUNDARY created 1 polyline", sT.History);

            // 2) TEXT inside an island: depth 2 flagged TextIsland | Textbox (136), NumSeedPoints == 2.
            var dbTI = new DxfDatabase("AC1027");
            ClosedRect(dbTI, 0, 0, 200, 200);
            ClosedRect(dbTI, 30, 30, 170, 170);
            var innerText = new DxfDBText
            {
                TextString = "IN",
                Height = 10.0,
                Position = new GeoPoint3(70, 95, 0),
            };
            dbTI.ModelSpace.AppendEntity(innerText);
            CadDocument docTI = CadDocument.From(dbTI, "r4-text-island.dxf");
            CadCommandSession sTI = Fresh(docTI);
            Run(sTI, "-HATCH", P(10, 10), Enter);
            DxfHatch hTI = Assert.Single(All<DxfHatch>(docTI.ModelSpace));
            Assert.Equal(3, hTI.NumberOfLoops);
            Assert.Equal(2, hTI.NumSeedPoints);
            Assert.Equal(DxfHatchLoopTypes.TextIsland | DxfHatchLoopTypes.Textbox, hTI.GetLoopAt(2).LoopType);
            Assert.Same(innerText, Assert.Single(hTI.GetAssociatedObjectsAt(2)));

            // 3) MTEXT inside 100x100 square (Pick and Select): Outermost | Textbox (24), 4 line edges, associated with MTEXT.
            var dbM = new DxfDatabase("AC1027");
            DxfPolyline sqM = ClosedRect(dbM, 0, 0, 100, 100);
            var mtext = new DxfMText
            {
                Contents = "WORLD",
                TextHeight = 10.0,
                Width = 40.0,
                Attachment = DxfAttachmentPoint.TopLeft,
                Location = new GeoPoint3(30, 60, 0),
            };
            dbM.ModelSpace.AppendEntity(mtext);
            CadDocument docM = CadDocument.From(dbM, "r4-mtext.dxf");
            CadCommandSession sM = Fresh(docM);

            Run(sM, "-HATCH", P(10, 10), Enter);
            DxfHatch hMPick = Assert.Single(All<DxfHatch>(docM.ModelSpace));
            Assert.Equal(2, hMPick.NumberOfLoops);
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, hMPick.GetLoopAt(1).LoopType);
            Assert.Equal(4, hMPick.GetLoopAt(1).Curves.Count);
            Assert.Same(mtext, Assert.Single(hMPick.GetAssociatedObjectsAt(1)));

            Run(sM, "-HATCH", "S", new[] { sqM.Handle, mtext.Handle }, Enter, Enter);
            DxfHatch hMSelect = All<DxfHatch>(docM.ModelSpace).Last();
            Assert.Equal(2, hMSelect.NumberOfLoops);
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, hMSelect.GetLoopAt(1).LoopType);
            Assert.Same(mtext, Assert.Single(hMSelect.GetAssociatedObjectsAt(1)));

            // 4) INSERT block (20x20 square) at (40,40) inside 100x100 square: Pick and Select both yield Area = 9600 and associate with INSERT.
            var dbB = new DxfDatabase("AC1027");
            var blk = new DxfBlockTableRecord { Name = "MYBLK" };
            dbB.BlockTable.Add(blk);
            var blkRect = new DxfPolyline { Closed = true };
            blkRect.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            blkRect.AddVertexAt(1, new GeoPoint2(20, 0), 0.0, 0.0, 0.0);
            blkRect.AddVertexAt(2, new GeoPoint2(20, 20), 0.0, 0.0, 0.0);
            blkRect.AddVertexAt(3, new GeoPoint2(0, 20), 0.0, 0.0, 0.0);
            blk.AppendEntity(blkRect);

            DxfPolyline sqB = ClosedRect(dbB, 0, 0, 100, 100);
            var insert = new DxfBlockReference(new GeoPoint3(40, 40, 0), blk);
            dbB.ModelSpace.AppendEntity(insert);
            CadDocument docB = CadDocument.From(dbB, "r4-block.dxf");
            CadCommandSession sB = Fresh(docB);

            Run(sB, "-HATCH", P(10, 10), Enter);
            DxfHatch hBPick = Assert.Single(All<DxfHatch>(docB.ModelSpace));
            Assert.Equal(2, hBPick.NumberOfLoops);
            Assert.Equal(9600.0, hBPick.Area, 4);
            Assert.Same(insert, Assert.Single(hBPick.GetAssociatedObjectsAt(1)));

            Run(sB, "-HATCH", "S", new[] { sqB.Handle, insert.Handle }, Enter, Enter);
            DxfHatch hBSelect = All<DxfHatch>(docB.ModelSpace).Last();
            Assert.Equal(2, hBSelect.NumberOfLoops);
            Assert.Equal(9600.0, hBSelect.Area, 4);
            Assert.Same(insert, Assert.Single(hBSelect.GetAssociatedObjectsAt(1)));

            // 5) Scaled (2x) and rotated (90 deg) INSERT of 20x10 block at (100,50) inside 200x200 square: island area = 800, hatch area = 39200.
            var dbBS = new DxfDatabase("AC1027");
            var blk2 = new DxfBlockTableRecord { Name = "B2" };
            dbBS.BlockTable.Add(blk2);
            var r20x10 = new DxfPolyline { Closed = true };
            r20x10.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            r20x10.AddVertexAt(1, new GeoPoint2(20, 0), 0.0, 0.0, 0.0);
            r20x10.AddVertexAt(2, new GeoPoint2(20, 10), 0.0, 0.0, 0.0);
            r20x10.AddVertexAt(3, new GeoPoint2(0, 10), 0.0, 0.0, 0.0);
            blk2.AppendEntity(r20x10);
            ClosedRect(dbBS, 0, 0, 200, 200);
            var insert2 = new DxfBlockReference(new GeoPoint3(100, 50, 0), blk2)
            {
                ScaleFactors = new GeoVector3(2.0, 2.0, 1.0),
                Rotation = Math.PI / 2.0,
            };
            dbBS.ModelSpace.AppendEntity(insert2);
            CadDocument docBS = CadDocument.From(dbBS, "r4-block-rot.dxf");
            CadCommandSession sBS = Fresh(docBS);
            Run(sBS, "-HATCH", P(10, 10), Enter);
            DxfHatch hBS = Assert.Single(All<DxfHatch>(docBS.ModelSpace));
            Assert.Equal(2, hBS.NumberOfLoops);
            Assert.Equal(40000.0 - 800.0, hBS.Area, 4);
            Assert.Same(insert2, Assert.Single(hBS.GetAssociatedObjectsAt(1)));
        }

        [Fact]
        public void HatchAssociative_MoveTextAndInsertIslands_UpdatesHatchLoopsByDelta_AndMInsertBlockProducesAllCells()
        {
            // 1) Hatch a 200x200 square containing a TEXT island and an INSERT island, then MOVE both by (20, 30):
            //    the associative hatch's textbox loop and block island loop both shift by (20, 30) in the same undo step
            //    (matching AutoCAD 2021 probe3 F8-TEXT-AFTER-MOVE and F8-BLK-AFTER-MOVE).
            var db = new DxfDatabase("AC1027");
            ClosedRect(db, 0, 0, 200, 200);
            var text = new DxfDBText
            {
                TextString = "HELLO",
                Height = 10.0,
                Position = new GeoPoint3(35, 45, 0),
            };
            db.ModelSpace.AppendEntity(text);
            var blk = new DxfBlockTableRecord { Name = "MOVEBLK" };
            db.BlockTable.Add(blk);
            var br = new DxfPolyline { Closed = true };
            br.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            br.AddVertexAt(1, new GeoPoint2(20, 0), 0, 0, 0);
            br.AddVertexAt(2, new GeoPoint2(20, 20), 0, 0, 0);
            br.AddVertexAt(3, new GeoPoint2(0, 20), 0, 0, 0);
            blk.AppendEntity(br);
            var ins = new DxfBlockReference(new GeoPoint3(120, 40, 0), blk);
            db.ModelSpace.AppendEntity(ins);
            CadDocument doc = CadDocument.From(db, "r4-move.dxf");
            CadCommandSession session = Fresh(doc);

            Run(session, "-HATCH", P(10, 10), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(doc.ModelSpace));
            Assert.True(hatch.Associative);
            Assert.Equal(3, hatch.NumberOfLoops);

            int textIdx = -1;
            int insIdx = -1;

            for (int i = 0; i < hatch.NumberOfLoops; i++)
            {
                IReadOnlyList<DxfEntity> assoc = hatch.GetAssociatedObjectsAt(i);
                if (assoc.Count == 1 && ReferenceEquals(assoc[0], text))
                {
                    textIdx = i;
                }
                else if (assoc.Count == 1 && ReferenceEquals(assoc[0], ins))
                {
                    insIdx = i;
                }
            }

            Assert.True(textIdx >= 1);
            Assert.True(insIdx >= 1);

            GeoLine3[] textEdgesBefore = hatch.GetLoopAt(textIdx).Curves.Cast<GeoLine3>().ToArray();
            double tMinXBefore = textEdgesBefore.Min(e => e.StartPoint.X);
            double tMaxXBefore = textEdgesBefore.Max(e => e.StartPoint.X);
            double tMinYBefore = textEdgesBefore.Min(e => e.StartPoint.Y);
            double tMaxYBefore = textEdgesBefore.Max(e => e.StartPoint.Y);

            CadGrips.HatchBoundary insShapeBefore = CadGrips.BoundaryOf(hatch.GetLoopAt(insIdx), insIdx);
            double bMinXBefore = insShapeBefore.Points.Min(p => p.X);
            double bMinYBefore = insShapeBefore.Points.Min(p => p.Y);
            double bMaxXBefore = insShapeBefore.Points.Max(p => p.X);
            double bMaxYBefore = insShapeBefore.Points.Max(p => p.Y);

            Run(session, "MOVE", new[] { text.Handle, ins.Handle }, Enter, P(0, 0), P(20, 30));

            Assert.True(hatch.Associative);
            Assert.Equal(3, hatch.NumberOfLoops);
            Assert.Same(text, Assert.Single(hatch.GetAssociatedObjectsAt(textIdx)));
            Assert.Same(ins, Assert.Single(hatch.GetAssociatedObjectsAt(insIdx)));

            GeoLine3[] textEdgesAfter = hatch.GetLoopAt(textIdx).Curves.Cast<GeoLine3>().ToArray();
            Assert.Equal(tMinXBefore + 20.0, textEdgesAfter.Min(e => e.StartPoint.X), 4);
            Assert.Equal(tMaxXBefore + 20.0, textEdgesAfter.Max(e => e.StartPoint.X), 4);
            Assert.Equal(tMinYBefore + 30.0, textEdgesAfter.Min(e => e.StartPoint.Y), 4);
            Assert.Equal(tMaxYBefore + 30.0, textEdgesAfter.Max(e => e.StartPoint.Y), 4);

            CadGrips.HatchBoundary insShapeAfter = CadGrips.BoundaryOf(hatch.GetLoopAt(insIdx), insIdx);
            Assert.Equal(bMinXBefore + 20.0, insShapeAfter.Points.Min(p => p.X), 4);
            Assert.Equal(bMaxXBefore + 20.0, insShapeAfter.Points.Max(p => p.X), 4);
            Assert.Equal(bMinYBefore + 30.0, insShapeAfter.Points.Min(p => p.Y), 4);
            Assert.Equal(bMaxYBefore + 30.0, insShapeAfter.Points.Max(p => p.Y), 4);

            // Single UNDO restores both the moved islands and the associative hatch loops together.
            Assert.True(doc.Undo());
            DxfHatch hatchUndone = Assert.Single(All<DxfHatch>(doc.ModelSpace));
            GeoLine3[] textEdgesUndone = hatchUndone.GetLoopAt(textIdx).Curves.Cast<GeoLine3>().ToArray();
            Assert.Equal(tMinXBefore, textEdgesUndone.Min(e => e.StartPoint.X), 4);
            Assert.Equal(tMinYBefore, textEdgesUndone.Min(e => e.StartPoint.Y), 4);

            // 2) DxfMInsertBlock (2x2 array of 10x10 squares) inside 200x200 square via CadFlatten.ExpandInsertPieces:
            //    all 4 cells become islands (total island area = 400, hatch area = 39600).
            var dbM = new DxfDatabase("AC1027");
            var mblk = new DxfBlockTableRecord { Name = "MBLK" };
            dbM.BlockTable.Add(mblk);
            var mr = new DxfPolyline { Closed = true };
            mr.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            mr.AddVertexAt(1, new GeoPoint2(10, 0), 0, 0, 0);
            mr.AddVertexAt(2, new GeoPoint2(10, 10), 0, 0, 0);
            mr.AddVertexAt(3, new GeoPoint2(0, 10), 0, 0, 0);
            mblk.AppendEntity(mr);
            ClosedRect(dbM, 0, 0, 200, 200);
            var minsert = new DxfMInsertBlock(new GeoPoint3(30, 30, 0), mblk, 2, 2, 30.0, 30.0);
            dbM.ModelSpace.AppendEntity(minsert);
            CadDocument docM = CadDocument.From(dbM, "r4-minsert.dxf");
            CadCommandSession sM = Fresh(docM);
            Run(sM, "-HATCH", P(10, 10), Enter);
            DxfHatch hM = Assert.Single(All<DxfHatch>(docM.ModelSpace));
            Assert.Equal(5, hM.NumberOfLoops);
            Assert.Equal(40000.0 - 400.0, hM.Area, 4);
            Assert.Same(minsert, Assert.Single(hM.GetAssociatedObjectsAt(1)));
        }

        [Fact]
        public void HatchAssociative_MoveInsertWithMultipleRooms_TransformsOnlyAssociatedLoopsAndPreservesLoopFlags()
        {
            // 1) tworooms (AutoCAD 2021 R1/R2): block with two 100x100 squares at x=0 and x=150, inserted at (0,0),
            //    pick at (10,10) -> 1 loop, area 10000. MOVE (20,30) keeps 1 loop and area 10000, shifted by (20,30).
            var dbTR = new DxfDatabase("AC1027");
            var blkTR = new DxfBlockTableRecord { Name = "TR" };
            dbTR.BlockTable.Add(blkTR);
            var tr1 = new DxfPolyline { Closed = true };
            tr1.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            tr1.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            tr1.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            tr1.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            blkTR.AppendEntity(tr1);
            var tr2 = new DxfPolyline { Closed = true };
            tr2.AddVertexAt(0, new GeoPoint2(150, 0), 0, 0, 0);
            tr2.AddVertexAt(1, new GeoPoint2(250, 0), 0, 0, 0);
            tr2.AddVertexAt(2, new GeoPoint2(250, 100), 0, 0, 0);
            tr2.AddVertexAt(3, new GeoPoint2(150, 100), 0, 0, 0);
            blkTR.AppendEntity(tr2);
            var insTR = new DxfBlockReference(new GeoPoint3(0, 0, 0), blkTR);
            dbTR.ModelSpace.AppendEntity(insTR);
            CadDocument docTR = CadDocument.From(dbTR, "r4-tworooms.dxf");
            CadCommandSession sTR = Fresh(docTR);

            Run(sTR, "-HATCH", P(10, 10), Enter);
            DxfHatch hTR = Assert.Single(All<DxfHatch>(docTR.ModelSpace));
            Assert.True(hTR.Associative);
            Assert.Equal(1, hTR.NumberOfLoops);
            Assert.Equal(10000.0, hTR.Area, 4);
            DxfHatchLoopTypes trFlagBefore = hTR.LoopTypeAt(0);

            Run(sTR, "MOVE", new[] { insTR.Handle }, Enter, P(0, 0), P(20, 30));
            Assert.True(hTR.Associative);
            Assert.Equal(1, hTR.NumberOfLoops);
            Assert.Equal(10000.0, hTR.Area, 4);
            Assert.Equal(trFlagBefore, hTR.LoopTypeAt(0));
            CadGrips.HatchBoundary trMoved = CadGrips.BoundaryOf(hTR.GetLoopAt(0), 0);
            Assert.Equal(20.0, trMoved.Points.Min(p => p.X), 4);
            Assert.Equal(120.0, trMoved.Points.Max(p => p.X), 4);
            Assert.Equal(30.0, trMoved.Points.Min(p => p.Y), 4);
            Assert.Equal(130.0, trMoved.Points.Max(p => p.Y), 4);
            Near(P(30, 40), hTR.GetSeedPointAt(0));

            // ROTATE and SCALE keep 1 loop (never re-adding the second room).
            Run(sTR, "ROTATE", new[] { insTR.Handle }, Enter, P(20, 30), "90");
            Assert.True(hTR.Associative);
            Assert.Equal(1, hTR.NumberOfLoops);
            Assert.Equal(10000.0, hTR.Area, 4);

            Run(sTR, "SCALE", new[] { insTR.Handle }, Enter, P(20, 30), "2");
            Assert.True(hTR.Associative);
            Assert.Equal(1, hTR.NumberOfLoops);
            Assert.Equal(40000.0, hTR.Area, 4);

            // 2) islandandroom: 200x200 square + INSERT of block with 20x20 at (0,0) and 20x20 at (300,0),
            //    inserted at (50,50), pick at (10,10) -> 2 loops, area 39600. MOVE (20,30) keeps 2 loops and area 39600.
            var dbIR = new DxfDatabase("AC1027");
            ClosedRect(dbIR, 0, 0, 200, 200);
            var blkIR = new DxfBlockTableRecord { Name = "IR" };
            dbIR.BlockTable.Add(blkIR);
            var ir1 = new DxfPolyline { Closed = true };
            ir1.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            ir1.AddVertexAt(1, new GeoPoint2(20, 0), 0, 0, 0);
            ir1.AddVertexAt(2, new GeoPoint2(20, 20), 0, 0, 0);
            ir1.AddVertexAt(3, new GeoPoint2(0, 20), 0, 0, 0);
            blkIR.AppendEntity(ir1);
            var ir2 = new DxfPolyline { Closed = true };
            ir2.AddVertexAt(0, new GeoPoint2(300, 0), 0, 0, 0);
            ir2.AddVertexAt(1, new GeoPoint2(320, 0), 0, 0, 0);
            ir2.AddVertexAt(2, new GeoPoint2(320, 20), 0, 0, 0);
            ir2.AddVertexAt(3, new GeoPoint2(300, 20), 0, 0, 0);
            blkIR.AppendEntity(ir2);
            var insIR = new DxfBlockReference(new GeoPoint3(50, 50, 0), blkIR);
            dbIR.ModelSpace.AppendEntity(insIR);
            CadDocument docIR = CadDocument.From(dbIR, "r4-islandandroom.dxf");
            CadCommandSession sIR = Fresh(docIR);

            Run(sIR, "-HATCH", P(10, 10), Enter);
            DxfHatch hIR = Assert.Single(All<DxfHatch>(docIR.ModelSpace));
            Assert.True(hIR.Associative);
            Assert.Equal(2, hIR.NumberOfLoops);
            Assert.Equal(39600.0, hIR.Area, 4);
            DxfHatchLoopTypes irFlag0 = hIR.LoopTypeAt(0);
            DxfHatchLoopTypes irFlag1 = hIR.LoopTypeAt(1);

            Run(sIR, "MOVE", new[] { insIR.Handle }, Enter, P(0, 0), P(20, 30));
            Assert.True(hIR.Associative);
            Assert.Equal(2, hIR.NumberOfLoops);
            Assert.Equal(39600.0, hIR.Area, 4);
            Assert.Equal(irFlag0, hIR.LoopTypeAt(0));
            Assert.Equal(irFlag1, hIR.LoopTypeAt(1));
            CadGrips.HatchBoundary irMoved = CadGrips.BoundaryOf(hIR.GetLoopAt(1), 1);
            Assert.Equal(70.0, irMoved.Points.Min(p => p.X), 4);
            Assert.Equal(90.0, irMoved.Points.Max(p => p.X), 4);
            Assert.Equal(80.0, irMoved.Points.Min(p => p.Y), 4);
            Assert.Equal(100.0, irMoved.Points.Max(p => p.Y), 4);

            // 3) P1/P2 (AutoCAD 2021 92 = (7 22)): block with 100x100 square + circle r=10 at centre, inserted at (0,0),
            //    pick at (10,10). MOVE preserves each loop's own stored flags (External|Polyline, Outermost|Polyline).
            var dbP = new DxfDatabase("AC1027");
            var blkP = new DxfBlockTableRecord { Name = "PB" };
            dbP.BlockTable.Add(blkP);
            var pbRect = new DxfPolyline { Closed = true };
            pbRect.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            pbRect.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
            pbRect.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
            pbRect.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
            blkP.AppendEntity(pbRect);
            blkP.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 10.0));
            var insP = new DxfBlockReference(new GeoPoint3(0, 0, 0), blkP);
            dbP.ModelSpace.AppendEntity(insP);
            CadDocument docP = CadDocument.From(dbP, "r4-p1p2.dxf");
            CadCommandSession sP = Fresh(docP);

            Run(sP, "-HATCH", P(10, 10), Enter);
            DxfHatch hP = Assert.Single(All<DxfHatch>(docP.ModelSpace));
            Assert.Equal(2, hP.NumberOfLoops);
            Assert.Equal(10000.0 - Math.PI * 100.0, hP.Area, 3);
            Assert.Equal(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hP.LoopTypeAt(0)
            );
            Assert.Equal(
                DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hP.LoopTypeAt(1)
            );

            Run(sP, "MOVE", new[] { insP.Handle }, Enter, P(0, 0), P(20, 30));
            Assert.True(hP.Associative);
            Assert.Equal(2, hP.NumberOfLoops);
            Assert.Equal(10000.0 - Math.PI * 100.0, hP.Area, 3);
            Assert.Equal(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hP.LoopTypeAt(0)
            );
            Assert.Equal(
                DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hP.LoopTypeAt(1)
            );

            // 4) N1/N2 (AutoCAD 2021 92 = (7 22 6)): 200x200 square + INSERT of 40x40 square with circle r=5 inside.
            //    MOVE preserves all 3 loops' flags (7, 22, 6) and area 38400.
            var dbN = new DxfDatabase("AC1027");
            ClosedRect(dbN, 0, 0, 200, 200);
            var blkN = new DxfBlockTableRecord { Name = "NB" };
            dbN.BlockTable.Add(blkN);
            var nbRect = new DxfPolyline { Closed = true };
            nbRect.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            nbRect.AddVertexAt(1, new GeoPoint2(40, 0), 0, 0, 0);
            nbRect.AddVertexAt(2, new GeoPoint2(40, 40), 0, 0, 0);
            nbRect.AddVertexAt(3, new GeoPoint2(0, 40), 0, 0, 0);
            blkN.AppendEntity(nbRect);
            blkN.AppendEntity(new DxfCircle(new GeoPoint3(20, 20, 0), new GeoVector3(0, 0, 1), 5.0));
            var insN = new DxfBlockReference(new GeoPoint3(100, 100, 0), blkN);
            dbN.ModelSpace.AppendEntity(insN);
            CadDocument docN = CadDocument.From(dbN, "r4-n1n2.dxf");
            CadCommandSession sN = Fresh(docN);

            Run(sN, "-HATCH", P(10, 10), Enter);
            DxfHatch hN = Assert.Single(All<DxfHatch>(docN.ModelSpace));
            Assert.Equal(3, hN.NumberOfLoops);
            Assert.Equal(38400.0, hN.Area, 4);
            Assert.Equal(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hN.LoopTypeAt(0)
            );
            Assert.Equal(
                DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hN.LoopTypeAt(1)
            );
            Assert.Equal(DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived, hN.LoopTypeAt(2));

            Run(sN, "MOVE", new[] { insN.Handle }, Enter, P(0, 0), P(20, 30));
            Assert.True(hN.Associative);
            Assert.Equal(3, hN.NumberOfLoops);
            Assert.Equal(38400.0, hN.Area, 4);
            Assert.Equal(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hN.LoopTypeAt(0)
            );
            Assert.Equal(
                DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hN.LoopTypeAt(1)
            );
            Assert.Equal(DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived, hN.LoopTypeAt(2));
        }

        [Fact]
        public void HatchAssociative_PropertiesEditOnInsert_MatchesMoveScaleRotateAndKeepsAssociation()
        {
            // Reviewer case (round 5 Must-fix 1): block with 100x100 square + R10 circle at (50,50), inserted at (0,0),
            // -HATCH at (10,10). Properties edits (Position X = 20, Scale X = 1.5, Rotation = 30, Rotation = 90) must
            // transform only the stored loops via block transform delta and match MOVE/SCALE/ROTATE.
            DxfHatch BuildAndHatch(out CadDocument doc, out CadCommandSession session, out DxfBlockReference ins)
            {
                var db = new DxfDatabase("AC1027");
                var blk = new DxfBlockTableRecord { Name = "PB" };
                db.BlockTable.Add(blk);
                var sq = new DxfPolyline { Closed = true };
                sq.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
                sq.AddVertexAt(1, new GeoPoint2(100, 0), 0, 0, 0);
                sq.AddVertexAt(2, new GeoPoint2(100, 100), 0, 0, 0);
                sq.AddVertexAt(3, new GeoPoint2(0, 100), 0, 0, 0);
                blk.AppendEntity(sq);
                blk.AppendEntity(new DxfCircle(new GeoPoint3(50, 50, 0), new GeoVector3(0, 0, 1), 10.0));
                ins = new DxfBlockReference(new GeoPoint3(0, 0, 0), blk);
                db.ModelSpace.AppendEntity(ins);
                doc = CadDocument.From(db, "r5-propedit.dxf");
                session = Fresh(doc);
                Run(session, "-HATCH", P(10, 10), Enter);
                return Assert.Single(All<DxfHatch>(doc.ModelSpace));
            }

            double expectedBaseArea = 10000.0 - Math.PI * 100.0;

            // 1) Position X = 20 via Properties matches MOVE (20, 0).
            DxfHatch hPos = BuildAndHatch(out CadDocument docPos, out _, out DxfBlockReference insPos);
            DxfHatch hMove = BuildAndHatch(out _, out CadCommandSession sMove, out DxfBlockReference insMove);
            Assert.True(CadPropertyEditor.Set(docPos, new[] { insPos.Handle }, "Position X", "20").Succeeded);
            Run(sMove, "MOVE", new[] { insMove.Handle }, Enter, P(0, 0), P(20, 0));

            Assert.True(hPos.Associative);
            Assert.Equal(2, hPos.NumberOfLoops);
            Assert.Equal(expectedBaseArea, hPos.Area, 3);
            Assert.Equal(hMove.Area, hPos.Area, 6);
            Assert.Equal(hMove.LoopTypeAt(0), hPos.LoopTypeAt(0));
            Assert.Equal(hMove.LoopTypeAt(1), hPos.LoopTypeAt(1));
            CadGrips.HatchBoundary posOuter = CadGrips.BoundaryOf(hPos.GetLoopAt(0), 0);
            CadGrips.HatchBoundary posInner = CadGrips.BoundaryOf(hPos.GetLoopAt(1), 1);
            Assert.Equal(20.0, posOuter.Points.Min(p => p.X), 4);
            Assert.Equal(120.0, posOuter.Points.Max(p => p.X), 4);
            Assert.Equal(60.0, posInner.Points.Min(p => p.X), 4);
            Assert.Equal(80.0, posInner.Points.Max(p => p.X), 4);
            Near(hMove.GetSeedPointAt(0), hPos.GetSeedPointAt(0));

            // 2) Scale X = 1.5 via Properties scales both loops by 1.5 in X (area = 1.5 * baseArea, 2 distinct loops).
            DxfHatch hScale = BuildAndHatch(out CadDocument docScale, out _, out DxfBlockReference insScale);
            Assert.True(CadPropertyEditor.Set(docScale, new[] { insScale.Handle }, "Scale X", "1.5").Succeeded);
            Assert.True(hScale.Associative);
            Assert.Equal(2, hScale.NumberOfLoops);
            Assert.Equal(expectedBaseArea * 1.5, hScale.Area, 3);
            CadGrips.HatchBoundary scaleOuter = CadGrips.BoundaryOf(hScale.GetLoopAt(0), 0);
            Assert.Equal(0.0, scaleOuter.Points.Min(p => p.X), 4);
            Assert.Equal(150.0, scaleOuter.Points.Max(p => p.X), 4);
            Assert.Equal(0.0, scaleOuter.Points.Min(p => p.Y), 4);
            Assert.Equal(100.0, scaleOuter.Points.Max(p => p.Y), 4);

            // 3) Rotation = 30 via Properties matches ROTATE 30 and stays associative.
            DxfHatch hRot30 = BuildAndHatch(out CadDocument docRot30, out _, out DxfBlockReference insRot30);
            DxfHatch hCmdRot30 = BuildAndHatch(out _, out CadCommandSession sRot30, out DxfBlockReference insCmdRot30);
            Assert.True(CadPropertyEditor.Set(docRot30, new[] { insRot30.Handle }, "Rotation", "30").Succeeded);
            Run(sRot30, "ROTATE", new[] { insCmdRot30.Handle }, Enter, P(0, 0), "30");

            Assert.True(hRot30.Associative);
            Assert.Equal(2, hRot30.NumberOfLoops);
            Assert.Equal(hCmdRot30.Area, hRot30.Area, 6);
            Assert.Equal(hCmdRot30.LoopTypeAt(0), hRot30.LoopTypeAt(0));
            Assert.Equal(hCmdRot30.LoopTypeAt(1), hRot30.LoopTypeAt(1));
            Near(hCmdRot30.GetSeedPointAt(0), hRot30.GetSeedPointAt(0));

            // 4) Rotation = 90 via Properties also stays associative and matches ROTATE 90.
            DxfHatch hRot90 = BuildAndHatch(out CadDocument docRot90, out _, out DxfBlockReference insRot90);
            DxfHatch hCmdRot90 = BuildAndHatch(out _, out CadCommandSession sRot90, out DxfBlockReference insCmdRot90);
            Assert.True(CadPropertyEditor.Set(docRot90, new[] { insRot90.Handle }, "Rotation", "90").Succeeded);
            Run(sRot90, "ROTATE", new[] { insCmdRot90.Handle }, Enter, P(0, 0), "90");

            Assert.True(hRot90.Associative);
            Assert.Equal(2, hRot90.NumberOfLoops);
            Assert.Equal(hCmdRot90.Area, hRot90.Area, 6);
            Near(hCmdRot90.GetSeedPointAt(0), hRot90.GetSeedPointAt(0));
        }

        [Fact]
        public void HatchAssociative_MoveTextOutOfBoundary_UpdatesLoopFlagToExternalTextbox_AndKeepsArea()
        {
            // AutoCAD 2021 T1/T2-IN/T3-OUT: 200x200 square + TEXT "HELLO" at (35,45), pick at (10,10).
            var db = new DxfDatabase("AC1027");
            ClosedRect(db, 0, 0, 200, 200);
            var text = new DxfDBText
            {
                TextString = "HELLO",
                Height = 10.0,
                Position = new GeoPoint3(35, 45, 0),
            };
            db.ModelSpace.AppendEntity(text);
            CadDocument doc = CadDocument.From(db, "r4-textout.dxf");
            CadCommandSession session = Fresh(doc);

            Run(session, "-HATCH", P(10, 10), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(doc.ModelSpace));
            Assert.True(hatch.Associative);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hatch.LoopTypeAt(0)
            );
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, hatch.LoopTypeAt(1));
            Assert.Equal(40000.0, CadEntityMeasure.Area(hatch).Value, 4);

            Run(session, "AREA", "O", new[] { hatch.Handle });
            Assert.Contains("Area = 40000.0000, Perimeter = 800.0000", session.History);
            Run(session, "LIST", new[] { hatch.Handle }, Enter);
            Assert.Contains(session.History, l => l.Contains("Area      40000.0000"));
            CadPropertyRow areaIn = CadProperties
                .Describe(doc, doc.ModelSpace, new[] { hatch.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Area");
            Assert.Equal("40000.0000", areaIn.Value);

            // T2-IN: move text inside the square -> flag stays Outermost | Textbox (24), AREA stays 40000.
            Run(session, "MOVE", new[] { text.Handle }, Enter, P(0, 0), P(20, 30));
            Assert.True(hatch.Associative);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, hatch.LoopTypeAt(1));
            Assert.Equal(40000.0, CadEntityMeasure.Area(hatch).Value, 4);

            // T3-OUT: move text outside the square -> flag becomes External | Textbox (9), AREA/LIST/Properties stay 40000.
            Run(session, "MOVE", new[] { text.Handle }, Enter, P(0, 0), P(500, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(
                DxfHatchLoopTypes.External | DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived,
                hatch.LoopTypeAt(0)
            );
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Textbox, hatch.LoopTypeAt(1));
            Assert.Equal(40000.0, CadEntityMeasure.Area(hatch).Value, 4);

            Run(session, "AREA", "O", new[] { hatch.Handle });
            Assert.Equal("Area = 40000.0000, Perimeter = 800.0000", session.History.Last());
            int beforeListOut = session.History.Count;
            Run(session, "LIST", new[] { hatch.Handle }, Enter);
            Assert.Contains(session.History.Skip(beforeListOut), l => l.Contains("Area      40000.0000"));
            CadPropertyRow areaOut = CadProperties
                .Describe(doc, doc.ModelSpace, new[] { hatch.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == "Area");
            Assert.Equal("40000.0000", areaOut.Value);

            // Moving text back inside restores Outermost | Textbox (24).
            Run(session, "MOVE", new[] { text.Handle }, Enter, P(0, 0), P(-500, 0));
            Assert.True(hatch.Associative);
            Assert.Equal(DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox, hatch.LoopTypeAt(1));

            // Erasing an outside text drops the textbox loop without disassociating the hatch.
            Run(session, "MOVE", new[] { text.Handle }, Enter, P(0, 0), P(500, 0));
            Assert.Equal(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Textbox, hatch.LoopTypeAt(1));
            Run(session, "ERASE", new[] { text.Handle }, Enter);
            Assert.True(hatch.Associative);
            Assert.Equal(1, hatch.NumberOfLoops);
        }

        [Fact]
        public void BoundaryFinder_ClosedCurveFastPath_IncludesLineCuttingCapWithinChordSagitta()
        {
            // Reviewer case (round 5 Must-fix 2): rotated ellipse major 40 at 1.1 rad, ratio 0.5, centre (50,50);
            // horizontal line 0.03 below the ellipse's true top (inside the sagitta gap of the 64-point chord polygon);
            // distant second line so plain geometry exists. Must cut the cap off (66 points, ELLIPSE+LINE, area 2513.2390).
            var db = new DxfDatabase("AC1027");
            double a = 40.0;
            double b = 20.0;
            double th = 1.1;
            var ell = new DxfEllipse(
                new GeoPoint3(50, 50, 0),
                GeoVector3.ZAxis,
                new GeoVector3(a * Math.Cos(th), a * Math.Sin(th), 0),
                0.5,
                0.0,
                2.0 * Math.PI
            );
            db.ModelSpace.AppendEntity(ell);
            double ymax = Math.Sqrt(Math.Pow(a * Math.Sin(th), 2) + Math.Pow(b * Math.Cos(th), 2));
            double yl = 50.0 + ymax - 0.03;
            var capLine = new DxfLine(new GeoPoint3(-100, yl, 0), new GeoPoint3(200, yl, 0));
            db.ModelSpace.AppendEntity(capLine);
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(-300, -300, 0), new GeoPoint3(-290, 400, 0)));
            CadDocument doc = CadDocument.From(db, "r5-cap.dxf");

            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.Find(
                doc,
                doc.ModelSpace,
                new GeoPoint2(50, 50),
                Tolerance.Default
            );
            Assert.NotNull(loops);
            CadBoundaryLoop outer = Assert.Single(loops);
            Assert.Equal(66, outer.Outline.Count);
            Assert.Contains(ell.Handle, outer.Sources);
            Assert.Contains(capLine.Handle, outer.Sources);
            Assert.Equal(2513.2390, outer.Area, 3);
        }

        #endregion
    }

    /// <summary>
    /// Timing tests for <see cref="CadBoundaryFinder"/> open-curve chaining (O(n)) and viewport culling (2,000 INSERTs + 2,000 TEXTs).
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class HatchAudit42BoundarySpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void BoundaryFinder_SpeedGuards_ChainOpenPieces1600Lines_AndViewportGather2000InsertsAnd2000Texts()
        {
            // 1) 1,600 open lines in a zigzag (unclosed chain) -> O(n) pruning completes well under 500 ms.
            var dbZig = new DxfDatabase("AC1027");
            var handles = new List<string>(1600);

            for (int i = 0; i < 1600; i++)
            {
                var line = new DxfLine(new GeoPoint3(i, i % 2, 0), new GeoPoint3(i + 1, (i + 1) % 2, 0));
                dbZig.ModelSpace.AppendEntity(line);
                handles.Add(line.Handle);
            }

            CadDocument docZig = CadDocument.From(dbZig, "speed-zigzag.dxf");
            var sw = System.Diagnostics.Stopwatch.StartNew();
            IReadOnlyList<CadBoundaryLoop> zigLoops = CadBoundaryFinder.FromObjects(
                docZig,
                handles,
                Tolerance.Default,
                out int zigPassed
            );
            sw.Stop();
            Assert.Empty(zigLoops);
            Assert.Equal(1600, zigPassed);
            Assert.True(sw.ElapsedMilliseconds < 500, "1600-line zigzag took " + sw.ElapsedMilliseconds + " ms");

            // 2) 1,600 lines forming a closed polygon -> O(n) chaining finds 1 closed loop well under 500 ms.
            var dbPoly = new DxfDatabase("AC1027");
            var polyHandles = new List<string>(1600);

            for (int i = 0; i < 1600; i++)
            {
                double a0 = 2.0 * Math.PI * i / 1600.0;
                double a1 = 2.0 * Math.PI * ((i + 1) % 1600) / 1600.0;
                var line = new DxfLine(
                    new GeoPoint3(100.0 * Math.Cos(a0), 100.0 * Math.Sin(a0), 0),
                    new GeoPoint3(100.0 * Math.Cos(a1), 100.0 * Math.Sin(a1), 0)
                );
                dbPoly.ModelSpace.AppendEntity(line);
                polyHandles.Add(line.Handle);
            }

            CadDocument docPoly = CadDocument.From(dbPoly, "speed-poly.dxf");
            sw.Restart();
            IReadOnlyList<CadBoundaryLoop> polyLoops = CadBoundaryFinder.FromObjects(
                docPoly,
                polyHandles,
                Tolerance.Default,
                out int polyPassed
            );
            sw.Stop();
            Assert.Single(polyLoops);
            Assert.Equal(0, polyPassed);
            Assert.True(sw.ElapsedMilliseconds < 500, "1600-line polygon took " + sw.ElapsedMilliseconds + " ms");

            // 3) Zoomed viewport gather benchmark: 242 grid lines, 3,000 circles, 2,000 INSERTs, 2,000 TEXTs,
            //    within covering one 100x100 cell -> culls off-screen blocks/texts before Explode/TextBoxLoop.
            var dbBench = new DxfDatabase("AC1027");
            var blk = new DxfBlockTableRecord { Name = "BENCHBLK" };
            dbBench.BlockTable.Add(blk);
            var blkRect = new DxfPolyline { Closed = true };
            blkRect.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            blkRect.AddVertexAt(1, new GeoPoint2(5, 0), 0, 0, 0);
            blkRect.AddVertexAt(2, new GeoPoint2(5, 5), 0, 0, 0);
            blkRect.AddVertexAt(3, new GeoPoint2(0, 5), 0, 0, 0);
            blk.AppendEntity(blkRect);

            for (int i = 0; i <= 120; i++)
            {
                dbBench.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(i * 100, 0, 0), new GeoPoint3(i * 100, 12000, 0))
                );
                dbBench.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, i * 100, 0), new GeoPoint3(12000, i * 100, 0))
                );
            }

            for (int i = 0; i < 3000; i++)
            {
                double cx = 500 + (i % 60) * 180;
                double cy = 500 + (i / 60) * 180;
                dbBench.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(cx, cy, 0), GeoVector3.ZAxis, 10.0));
            }

            for (int i = 0; i < 2000; i++)
            {
                double ix = 500 + (i % 50) * 200;
                double iy = 500 + (i / 50) * 200;
                dbBench.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(ix, iy, 0), blk));
            }

            for (int i = 0; i < 2000; i++)
            {
                double tx = 500 + (i % 50) * 200;
                double ty = 550 + (i / 50) * 200;
                dbBench.ModelSpace.AppendEntity(
                    new DxfDBText
                    {
                        TextString = "T" + i,
                        Height = 4.0,
                        Position = new GeoPoint3(tx, ty, 0),
                    }
                );
            }

            CadDocument docBench = CadDocument.From(dbBench, "speed-gather.dxf");
            var within = new DisplayBox(-10, -10, 110, 110);
            sw.Restart();
            IReadOnlyList<CadBoundaryLoop> cell = CadBoundaryFinder.Find(
                docBench,
                docBench.ModelSpace,
                new GeoPoint2(50, 50),
                Tolerance.Default,
                within
            );
            sw.Stop();
            Assert.NotNull(cell);
            Assert.Single(cell);
            Assert.Equal(10000.0, cell[0].Area, 2);
            Assert.True(
                sw.ElapsedMilliseconds < 500,
                "Viewport gather with 2000 INSERTs + 2000 TEXTs took " + sw.ElapsedMilliseconds + " ms"
            );
        }
    }
}
