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
        public void HatchEditTyped_AddBoundaries_AppendsSeedPointsForPickedAndSelectedAreas()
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

            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, Enter, "AD", P(85, 25), Enter);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(2, hatch.NumSeedPoints);
            Near(P(85, 25), hatch.GetSeedPointAt(1));

            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, Enter, "AD", "S", new[] { third.Handle }, Enter, Enter);
            Assert.Equal(3, hatch.NumberOfLoops);
            Assert.Equal(3, hatch.NumSeedPoints);
            Near(P(0, 0), hatch.GetSeedPointAt(2));
        }

        #endregion

        #region Row 12: HATCHSETBOUNDARY keeps all island loops and replaces seed points

        [Fact]
        public void HatchSetBoundary_OuterStyle_KeepsAllThreeConcentricLoopsAndReplacesSeedPoints()
        {
            var db = new DxfDatabase("AC1027");
            DxfPolyline s1 = ClosedRect(db, 0, 0, 100, 100);
            DxfPolyline s2 = ClosedRect(db, 20, 20, 80, 80);
            DxfPolyline s3 = ClosedRect(db, 35, 35, 65, 65);
            ClosedRect(db, 200, 0, 220, 20);
            CadDocument doc = CadDocument.From(db, "r12.dxf");
            CadCommandSession session = Fresh(doc);

            // Default HPISLANDDETECTION is 1 (Outer); initial hatch has pick seed (210, 10).
            Run(session, "-HATCH", P(210, 10), Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(doc.ModelSpace));
            Assert.Equal(DxfHatchStyle.Outer, hatch.HatchStyle);
            Assert.Equal(1, hatch.NumSeedPoints);
            Near(P(210, 10), hatch.GetSeedPointAt(0));

            Run(
                session,
                "HATCHSETBOUNDARY",
                new[] { hatch.Handle },
                new[] { s1.Handle, s2.Handle, s3.Handle },
                Enter,
                "N"
            );

            // All 3 loops must be retained even under Outer style, and old seed (210, 10) replaced with (0, 0).
            Assert.Equal(3, hatch.NumberOfLoops);
            Assert.Equal(1, hatch.NumSeedPoints);
            Near(P(0, 0), hatch.GetSeedPointAt(0));
            Assert.Equal(10000.0 - 3600.0, hatch.Area, 4);

            // Switching style to Normal later must fill the inner 30x30 core because loop 3 was preserved.
            Run(session, "-HATCHEDIT", new[] { hatch.Handle }, Enter, "S", "Normal");
            Assert.Equal(10000.0 - 3600.0 + 900.0, hatch.Area, 4);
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
    }
}
