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
    }
}
