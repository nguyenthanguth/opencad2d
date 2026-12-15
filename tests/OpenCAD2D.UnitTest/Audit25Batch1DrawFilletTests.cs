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
    /// Regression tests for audit 25 findings in Draw, DrawArc, DrawPolyline, DrawCircle, Blend, Construction and Fillet.
    /// </summary>
    public sealed class Audit25Batch1DrawFilletTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfLine AddLine(CadDocument doc, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0.0), new GeoPoint3(x2, y2, 0.0));
            doc.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        private static DxfCircle AddCircle(CadDocument doc, double x, double y, double r)
        {
            var circle = new DxfCircle(new GeoPoint3(x, y, 0.0), new GeoVector3(0.0, 0.0, 1.0), r);
            doc.Database.ModelSpace.AppendEntity(circle);
            return circle;
        }

        [Fact]
        public void Row1_ArcAndPline_SmallAndNearFullIncludedAngles_AreDrawn()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            // AutoCAD 2021 draws 0.5 deg and 359.5 deg arcs.
            Run(session, "ARC", "C", "0,0", "100,0", "A", "0.5");
            DxfArc small = Assert.Single(All<DxfArc>(doc.ModelSpace));
            Assert.Equal(0.0, small.StartAngle, 6);
            Assert.Equal(0.5 * Math.PI / 180.0, small.EndAngle, 6);

            Run(session, "ARC", "C", "0,0", "100,0", "A", "359.5");
            DxfArc large = All<DxfArc>(doc.ModelSpace).Last();
            Assert.Equal(0.0, large.StartAngle, 6);
            Assert.Equal(359.5 * Math.PI / 180.0, large.EndAngle, 6);

            // AutoCAD 2021 draws a PLINE arc segment with 0.5 deg included angle.
            Run(session, "PLINE", "0,0", "A", "A", "0.5", "100,0", Enter);
            DxfPolyline pline = Assert.Single(All<DxfPolyline>(doc.ModelSpace));
            Assert.Equal(Math.Tan((0.5 * Math.PI / 180.0) / 4.0), pline.GetBulgeAt(0), 6);
        }

        [Fact]
        public void Row3_Arc_DegenerateSweepAndHugeRadius_AreRejectedWithoutNullException()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            Run(session, "ARC", "0,0", "E", "10,0", "R", "1e20");
            Assert.Empty(All<DxfArc>(doc.ModelSpace));
            Assert.Contains(session.History, line => line.Contains("*Invalid*"));
            Assert.DoesNotContain(session.History, line =>
                line.Contains("Value cannot be null") || line.Contains("entity")
            );

            Run(session, "ARC", "C", "0,0", "1e10,1e10", "L", "1e-9");
            Assert.Empty(All<DxfArc>(doc.ModelSpace));
            Assert.DoesNotContain(session.History, line =>
                line.Contains("Value cannot be null") || line.Contains("entity")
            );

            Run(session, "ARC", "0,0", "E", "1e8,1e-9", "D", "0");
            Assert.Empty(All<DxfArc>(doc.ModelSpace));
            Assert.DoesNotContain(session.History, line =>
                line.Contains("Value cannot be null") || line.Contains("entity")
            );
        }

        [Fact]
        public void Row4_Pline_HugeNegativeRadiusOverflowAndHalfwidthOverflow_AreRejected()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            // Negative huge radius must not produce a bulge of 1.633e16.
            Run(session, "PLINE", "0,0", "A", "R", "-1e20", "10,0", Enter);
            Assert.Empty(All<DxfPolyline>(doc.ModelSpace));

            // Angle -> Radius with huge radius must not throw ArgumentException from Infinity point.
            Run(session, "PLINE", "0,0", "A", "A", "90", "R", "1" + new string('0', 308), "0", Enter);
            Assert.Empty(All<DxfPolyline>(doc.ModelSpace));

            // Halfwidth overflow must not store +Infinity into $PLINEWID.
            Run(session, "PLINE", "0,0", "H", "1" + new string('0', 308), Enter, Enter);
            Assert.False(double.IsInfinity(doc.Database.Plinewid));
            Assert.Equal(0.0, doc.Database.Plinewid, 6);
        }

        [Fact]
        public void Row5_And_Row64_CircleAndEllipse_OverflowAndTinyRadius_AreRejectedCleanly()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            // CIRCLE 2P overflow must not throw or poison remembered radius with Infinity.
            Run(session, "CIRCLE", "2P", "-17" + new string('0', 307) + ",0", "17" + new string('0', 307) + ",0");
            Assert.Empty(All<DxfCircle>(doc.ModelSpace));
            Run(session, "CIRCLE", "0,0");
            Assert.DoesNotContain("Infinity", session.Prompt.Default ?? string.Empty);
            session.Escape();

            // CIRCLE 2P tiny radius <= EqualPoint must be rejected.
            Run(session, "CIRCLE", "2P", "0,0", "1e-12,0");
            Assert.Empty(All<DxfCircle>(doc.ModelSpace));

            // ELLIPSE with huge axis and tiny minor axis (ratio underflow to 0) must not throw.
            Run(session, "ELLIPSE", "-17" + new string('0', 307) + ",0", "17" + new string('0', 307) + ",0", "10");
            Assert.Empty(All<DxfEllipse>(doc.ModelSpace));
        }

        [Fact]
        public void Row12_Fillet_TangentLineAndCircle_SkipsZeroSweepCandidate()
        {
            CadDocument doc = Blank();
            AddLine(doc, -10.0, 0.0, 10.0, 0.0);
            AddCircle(doc, 0.0, 10.0, 10.0);
            CadCommandSession session = Start(doc);
            session.PickAperture = 0.02;

            // AutoCAD 2021 creates arc centered at (14.1421, 5.0), R=5, not degenerate arc at (0, 5).
            Run(session, "FILLET", "R", "5", P(1.0, 0.0), P(1.0, 0.05));
            DxfArc arc = Assert.Single(All<DxfArc>(doc.ModelSpace));
            Assert.Equal(5.0, arc.Radius, 6);
            Near(new GeoPoint3(Math.Sqrt(200.0), 5.0, 0.0), arc.Center, 1E-4);
            Assert.True(Math.Abs(arc.EndAngle - arc.StartAngle) > 0.1);
        }

        [Fact]
        public void Row13_Blend_SmoothFarApartLines_DoesNotProduceNaNControlPoints()
        {
            CadDocument doc = Blank();
            DxfLine a = AddLine(doc, -1E154, 0.0, -0.9E154, 0.0);
            DxfLine b = AddLine(doc, 0.9E154, 0.0, 1E154, 0.0);
            CadCommandSession session = Start(doc);

            Run(session, "BLEND", "CON", "S", new[] { a.Handle }, new[] { b.Handle });
            Assert.Empty(All<DxfSpline>(doc.ModelSpace));
            Assert.Contains(session.History, line => line.Contains("*Invalid*"));
        }

        [Fact]
        public void Row53_Fillet_ArcEndpointPickSlackAndShallowPolylineCorner_Succeed()
        {
            // (a) Arc 30..90 deg with line (20,0)-(30,0), FILLET R=0, pick slightly past 90 deg at (-0.02, 10).
            CadDocument doc1 = Blank();
            var arc = new DxfArc(GeoPoint3.Origin, 10.0, 30.0 * Math.PI / 180.0, 90.0 * Math.PI / 180.0);
            doc1.Database.ModelSpace.AppendEntity(arc);
            AddLine(doc1, 20.0, 0.0, 30.0, 0.0);
            CadCommandSession s1 = Start(doc1);

            Run(s1, "FILLET", "R", "0", P(-0.02, 10.0), P(25.0, 0.0));
            DxfArc trimmed = Assert.Single(All<DxfArc>(doc1.ModelSpace));
            Assert.Equal(0.0, trimmed.StartAngle, 4);
            Assert.Equal(Math.PI / 2.0, trimmed.EndAngle, 4);

            // (b) Shallow 179.5 deg polyline corner is chamfered (AutoCAD 2021: 1 line was chamfered).
            CadDocument doc2 = Blank();
            var pl = new DxfPolyline();
            pl.AddVertexAt(0, new GeoPoint2(0.0, 0.0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(1, new GeoPoint2(100.0, 0.0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(2, new GeoPoint2(200.0, 0.873), 0.0, 0.0, 0.0);
            doc2.Database.ModelSpace.AppendEntity(pl);
            CadCommandSession s2 = Start(doc2);

            Run(s2, "CHAMFER", "D", "1", "1", "P", P(50.0, 0.0));
            DxfPolyline after = Assert.Single(All<DxfPolyline>(doc2.ModelSpace));
            Assert.Equal(4, after.NumberOfVertices);
        }

        [Fact]
        public void Row57_FilletAndChamfer_PolylineNoTrim_KeepsPolylineAndAddsSeparateEntities()
        {
            CadDocument doc = Blank();
            var pl = new DxfPolyline { Closed = true };
            pl.AddVertexAt(0, new GeoPoint2(0.0, 0.0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(1, new GeoPoint2(10.0, 0.0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(2, new GeoPoint2(10.0, 10.0), 0.0, 0.0, 0.0);
            pl.AddVertexAt(3, new GeoPoint2(0.0, 10.0), 0.0, 0.0, 0.0);
            doc.Database.ModelSpace.AppendEntity(pl);
            CadCommandSession session = Start(doc);

            // AutoCAD 2021: TRIMMODE=0 + FILLET P keeps 4-vertex polyline unchanged and adds 4 arcs.
            Run(session, "FILLET", "T", "N", "R", "2", "P", P(5.0, 0.0));
            Assert.Equal(4, pl.NumberOfVertices);
            Assert.Equal(4, All<DxfArc>(doc.ModelSpace).Count);

            // Same for CHAMFER P in NOTRIM mode: keeps polyline and adds 4 lines.
            Run(session, "CHAMFER", "T", "N", "D", "1", "1", "P", P(5.0, 0.0));
            Assert.Equal(4, pl.NumberOfVertices);
            Assert.Equal(4, All<DxfLine>(doc.ModelSpace).Count);
        }

        [Fact]
        public void Row67_PolygonAndDonut_RejectNegativeOrZeroRadiusAndAvoidOverflow()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Start(doc);

            // AutoCAD 2021 rejects -10 and 0 with "Value must be positive and nonzero." and re-prompts.
            Run(session, "POLYGON", "4", "0,0", "I", "-10", "0", "10");
            Assert.Contains(session.History, line => line.Contains("Value must be positive and nonzero."));
            Assert.Single(All<DxfPolyline>(doc.ModelSpace));

            // Circumscribed huge radius overflow must not throw ArgumentException.
            Run(session, "POLYGON", "3", "0,0", "C", "1" + new string('0', 308));
            Assert.Single(All<DxfPolyline>(doc.ModelSpace));

            // DONUT with 1e308 inside & outside must not overflow radius to Infinity.
            Run(session, "DONUT", "1" + new string('0', 308), "1" + new string('0', 308), "0,0", Enter);
            DxfPolyline donut = All<DxfPolyline>(doc.ModelSpace).Last();
            Assert.False(double.IsInfinity(donut.GetPoint2dAt(0).X));
            Assert.False(double.IsInfinity(donut.GetPoint2dAt(1).X));
        }

        [Fact]
        public void Row114_EllipseIncludedAngleDefault_UsesAunitsFormat()
        {
            CadDocument doc = Blank();
            doc.Database.Aunits = 2;
            CadCommandSession session = Start(doc);

            Run(session, "ELLIPSE", "A", "0,0", "10,0", "5", "0", "I");
            Assert.Equal("200g", session.Prompt.Default);
            session.Escape();
        }
    }
}
