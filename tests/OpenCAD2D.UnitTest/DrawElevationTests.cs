using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Tests that every draw command places typed 2D points on the current construction plane
    /// (<c>UCS.Origin.Z + ELEVATION</c> in model space, <c>UCS.Origin.Z + $PELEVATION</c> in paper space),
    /// while object-snapped points keep the snapped object's world Z when <c>OSNAPZ = 0</c> and project
    /// onto the construction plane when <c>OSNAPZ = 1</c>, matching AutoCAD 2021.
    /// </summary>
    public sealed class DrawElevationTests
    {
        private static CadCommandSession Elevated(out CadDocument doc, double ucsZ, double elevation)
        {
            doc = Blank();
            doc.Database.Elevation = elevation;

            if (ucsZ != 0.0)
            {
                doc.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0.0, 0.0, ucsZ), GeoVector3.XAxis, GeoVector3.YAxis));
            }

            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static CadCommandSession WithSnapLineAtZ5(out CadDocument doc, out DxfLine target)
        {
            CadCommandSession session = Elevated(out CadDocument document, 3.0, 4.0);
            DxfLine made = null;
            document.ApplyEdit("Add line", null, s =>
            {
                made = new DxfLine(new GeoPoint3(0.0, 0.0, 5.0), new GeoPoint3(20.0, 0.0, 5.0));
                s.Append(document.ModelSpace, made);
            });
            doc = document;
            target = (DxfLine)document.FindEntity(made.Handle);
            return session;
        }

        private static CadSnapResult EndSnap(DxfLine line, bool atEnd = false) =>
            new CadSnapResult(
                CadSnapKind.Endpoint,
                atEnd
                    ? new GeoPoint2(line.EndPoint.X, line.EndPoint.Y)
                    : new GeoPoint2(line.StartPoint.X, line.StartPoint.Y),
                line.Handle
            );

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Line_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "LINE", "0,0", "10,0", Enter);
            DxfLine line = Assert.Single(All<DxfLine>(doc.ModelSpace));
            Assert.Equal(expectedZ, line.StartPoint.Z, 6);
            Assert.Equal(expectedZ, line.EndPoint.Z, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Arc_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "ARC", "0,0", "5,5", "10,0");
            DxfArc arc3p = Assert.Single(All<DxfArc>(doc.ModelSpace));
            Assert.Equal(expectedZ, arc3p.Center.Z, 6);

            Run(s, "ARC", "C", "0,0", "10,0", "0,10");
            DxfArc arcCse = All<DxfArc>(doc.ModelSpace).Last();
            Assert.Equal(expectedZ, arcCse.Center.Z, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Pline_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "PLINE", "0,0", "10,0", "10,10", Enter);
            DxfPolyline pline = Assert.Single(All<DxfPolyline>(doc.ModelSpace));
            Assert.Equal(expectedZ, pline.Elevation, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Rectang_Typed2dPoints_FollowsConstructionPlaneAndElevationOption(
            double ucsZ,
            double elev,
            double expectedZ
        )
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "RECTANG", "0,0", "10,5");
            Assert.Equal(expectedZ, Assert.Single(All<DxfPolyline>(doc.ModelSpace)).Elevation, 6);

            // Setting RECTANG's Elevation option to 9 overrides the construction plane directly, and sticks.
            Run(s, "RECTANG", "E", "9", "20,0", "30,5");
            Assert.Equal(9.0, All<DxfPolyline>(doc.ModelSpace).Last().Elevation, 6);
            Run(s, "RECTANG", "40,0", "50,5");
            Assert.Equal(9.0, All<DxfPolyline>(doc.ModelSpace).Last().Elevation, 6);

            // Resetting RECTANG's Elevation option to 0 returns to UCS.Origin.Z + ELEVATION.
            Run(s, "RECTANG", "E", "0", "60,0", "70,5");
            Assert.Equal(expectedZ, All<DxfPolyline>(doc.ModelSpace).Last().Elevation, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Polygon_InscribedAndEdge_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "POLYGON", "4", "5,5", "I", "10");
            Assert.Equal(expectedZ, Assert.Single(All<DxfPolyline>(doc.ModelSpace)).Elevation, 6);

            Run(s, "POLYGON", "4", "E", "0,0", "10,0");
            Assert.Equal(expectedZ, All<DxfPolyline>(doc.ModelSpace).Last().Elevation, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Ellipse_FullAndArc_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "ELLIPSE", "0,0", "10,0", "3");
            Assert.Equal(expectedZ, Assert.Single(All<DxfEllipse>(doc.ModelSpace)).Center.Z, 6);

            Run(s, "ELLIPSE", "A", "0,0", "10,0", "3", "0", "90");
            Assert.Equal(expectedZ, All<DxfEllipse>(doc.ModelSpace).Last().Center.Z, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Donut_Typed2dPoint_LiesOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "DONUT", "2", "6", "5,5", Enter);
            Assert.Equal(expectedZ, Assert.Single(All<DxfPolyline>(doc.ModelSpace)).Elevation, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Point_Typed2dPoint_LiesOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "POINT", "5,5");
            Assert.Equal(expectedZ, Assert.Single(All<DxfDBPoint>(doc.ModelSpace)).Position.Z, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Spline_FitAndCv_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "SPLINE", "0,0", "5,5", "10,0", Enter);
            DxfSpline fit = Assert.Single(All<DxfSpline>(doc.ModelSpace));
            Assert.All(fit.FitData.GetFitPoints(), p => Assert.Equal(expectedZ, p.Z, 6));
            Assert.All(fit.NurbsData.GetControlPoints(), p => Assert.Equal(expectedZ, p.Z, 6));

            Run(s, "SPLINE", "M", "CV", "0,0", "5,5", "10,0", Enter);
            DxfSpline cv = All<DxfSpline>(doc.ModelSpace).Last();
            Assert.All(cv.NurbsData.GetControlPoints(), p => Assert.Equal(expectedZ, p.Z, 6));
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Text_LeftAndMiddleCenter_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "-TEXT", "5,5", "2.5", "0", "Hello");
            DxfDBText left = Assert.Single(All<DxfDBText>(doc.ModelSpace));
            Assert.Equal(expectedZ, left.Position.Z, 6);

            Run(s, "-TEXT", "J", "MC", "5,5", "2.5", "0", "Mid");
            DxfDBText mc = All<DxfDBText>(doc.ModelSpace).Last();
            Assert.Equal(expectedZ, mc.Position.Z, 6);
            Assert.Equal(expectedZ, mc.AlignmentPoint.Z, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void MText_Typed2dCorners_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "-MTEXT", "5,5", "20,0", "Hello", Enter);
            Assert.Equal(expectedZ, Assert.Single(All<DxfMText>(doc.ModelSpace)).Location.Z, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void XLineAndRay_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "XLINE", "0,0", "10,0", Enter);
            Run(s, "XLINE", "H", "5,5", Enter);
            Run(s, "XLINE", "V", "5,5", Enter);
            Run(s, "XLINE", "A", "45", "5,5", Enter);
            Run(s, "XLINE", "B", "0,0", "10,0", "0,10", Enter);
            Assert.All(All<DxfXline>(doc.ModelSpace), x => Assert.Equal(expectedZ, x.BasePoint.Z, 6));

            Run(s, "RAY", "0,0", "10,0", Enter);
            Assert.Equal(expectedZ, Assert.Single(All<DxfRay>(doc.ModelSpace)).BasePoint.Z, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Poly3d_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "3DPOLY", "0,0", "10,0", "10,10", Enter);
            DxfPolyline3d poly = Assert.Single(All<DxfPolyline3d>(doc.ModelSpace));
            Assert.All(poly, v => Assert.Equal(expectedZ, v.Position.Z, 6));
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Solid_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "SOLID", "0,0", "10,0", "0,10", "10,10", Enter);
            DxfSolid solid = Assert.Single(All<DxfSolid>(doc.ModelSpace));
            for (short i = 0; i < 4; i++)
            {
                Assert.Equal(expectedZ, solid.GetPointAt(i).Z, 6);
            }
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Trace_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "TRACE", "2", "0,0", "10,0", Enter);
            DxfSolid trace = Assert.Single(All<DxfSolid>(doc.ModelSpace));
            for (short i = 0; i < 4; i++)
            {
                Assert.Equal(expectedZ, trace.GetPointAt(i).Z, 6);
            }
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Mline_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "MLINE", "0,0", "10,0", "10,10", Enter);
            DxfUnknownEntity mline = Assert.Single(All<DxfUnknownEntity>(doc.ModelSpace));
            var builder = new DxfMlineBuilder(mline);
            Assert.All(builder.Points, p => Assert.Equal(expectedZ, p.Z, 6));
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void Wipeout_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "WIPEOUT", "0,0", "10,0", "10,10", "0,10", Enter);
            DxfWipeout wipeout = Assert.Single(All<DxfWipeout>(doc.ModelSpace));
            wipeout.GetOrientation(out GeoPoint3 origin, out _, out _);
            Assert.Equal(expectedZ, origin.Z, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void RevCloud_RectangularAndPolygonal_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "REVCLOUD", "A", "2", "R", "0,0", "20,10");
            Assert.Equal(expectedZ, Assert.Single(All<DxfPolyline>(doc.ModelSpace)).Elevation, 6);

            Run(s, "REVCLOUD", "P", "0,0", "20,0", "20,10", "0,10", Enter);
            Assert.Equal(expectedZ, All<DxfPolyline>(doc.ModelSpace).Last().Elevation, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void LeaderAndMLeader_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "LEADER", "0,0", "10,10", Enter, Enter, "N");
            DxfLeader leader = Assert.Single(All<DxfLeader>(doc.ModelSpace));
            for (int i = 0; i < leader.NumVertices; i++)
            {
                Assert.Equal(expectedZ, leader.VertexAt(i).Z, 6);
            }

            Run(s, "MLEADER", "0,0", "10,10", "Note");
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(doc.ModelSpace));
            Assert.Equal(expectedZ, mleader.GetFirstVertex(0).Z, 6);
            Assert.Equal(expectedZ, mleader.GetLastVertex(0).Z, 6);

            Run(s, "QLEADER", "0,0", "10,10", Enter, "0", "QNote", Enter);
            DxfLeader qleader = All<DxfLeader>(doc.ModelSpace).Last();
            for (int i = 0; i < qleader.NumVertices; i++)
            {
                Assert.Equal(expectedZ, qleader.VertexAt(i).Z, 6);
            }
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void HatchDrawBoundary_Typed2dPoints_LieOnConstructionPlane(double ucsZ, double elev, double expectedZ)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "-HATCH", "W", "Y", "0,0", "10,0", "10,10", "0,10", "C", Enter, Enter);
            Assert.Equal(expectedZ, Assert.Single(All<DxfPolyline>(doc.ModelSpace)).Elevation, 6);
        }

        [Theory]
        [InlineData(0.0, 4.0, 4.0)]
        [InlineData(3.0, 4.0, 7.0)]
        public void AttDefInsertAndTable_Typed2dPoints_LieOnConstructionPlane(
            double ucsZ,
            double elev,
            double expectedZ
        )
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "-ATTDEF", Enter, "TAG1", "Prompt1", "Val1", "5,5", "2.5", "0");
            Assert.Equal(expectedZ, Assert.Single(All<DxfAttributeDefinition>(doc.ModelSpace)).Position.Z, 6);

            Run(s, "LINE", "0,0", "10,0", Enter);
            Run(s, "-BLOCK", "BLK1", "0,0", "L", Enter);
            Run(s, "-INSERT", "BLK1", "5,5", "1", "1", "0");
            Assert.Equal(expectedZ, Assert.Single(All<DxfBlockReference>(doc.ModelSpace)).Position.Z, 6);

            Run(s, "-TABLE", "2", "2", "5,5");
            Assert.Equal(expectedZ, Assert.Single(All<DxfTable>(doc.ModelSpace)).Position.Z, 6);
        }

        [Fact]
        public void PaperSpace_ElevationReadsAndWritesPelevation_SeparateFromModelSpaceElevation()
        {
            CadDocument doc = Blank();
            CadCommandSession s = Session(doc);
            s.Tolerance = Tolerance.Default;

            // Model space: ELEVATION 4 -> $ELEVATION = 4, LINE at Z = 4.
            Run(s, "ELEVATION", "4");
            Assert.Equal(4.0, doc.Database.Elevation, 6);
            Assert.Equal(0.0, doc.Database.Pelevation, 6);
            Run(s, "LINE", "0,0", "10,0", Enter);
            Assert.Equal(4.0, Assert.Single(All<DxfLine>(doc.ModelSpace)).StartPoint.Z, 6);

            // Switch to paper space (Layout1): ELEVATION starts at 0 ($PELEVATION), setting 6 writes $PELEVATION only.
            doc.CurrentSpace = doc.Spaces[1];
            Assert.Equal("0.0000", s.Registry.FindVariable("ELEVATION").GetValue(s));
            Run(s, "ELEVATION", "6");
            Assert.Equal(6.0, doc.Database.Pelevation, 6);
            Assert.Equal(4.0, doc.Database.Elevation, 6);

            Run(s, "LINE", "0,0", "10,0", Enter);
            Run(s, "CIRCLE", "5,5", "2");
            Run(s, "PLINE", "0,0", "10,0", Enter);
            Assert.Equal(6.0, Assert.Single(All<DxfLine>(doc.CurrentSpace)).StartPoint.Z, 6);
            Assert.Equal(6.0, Assert.Single(All<DxfCircle>(doc.CurrentSpace)).Center.Z, 6);
            Assert.Equal(6.0, Assert.Single(All<DxfPolyline>(doc.CurrentSpace)).Elevation, 6);

            // Paper space UCS Z = 2 + $PELEVATION 6 = 8.
            doc.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0.0, 0.0, 2.0), GeoVector3.XAxis, GeoVector3.YAxis));
            Run(s, "LINE", "20,0", "30,0", Enter);
            Assert.Equal(8.0, All<DxfLine>(doc.CurrentSpace).Last().StartPoint.Z, 6);

            // Enter MSPACE through a viewport on Layout1 -> ELEVATION reads model space's 4.
            doc.Ucs.SetCurrent(CadUcs.World);
            Run(s, "MVIEW", "0,0", "50,50");
            Run(s, "MSPACE");
            Assert.Equal("4.0000", s.Registry.FindVariable("ELEVATION").GetValue(s));
            Run(s, "LINE", "0,10", "10,10", Enter);
            Assert.Equal(4.0, All<DxfLine>(doc.ModelSpace).Last().StartPoint.Z, 6);

            // Return to PSPACE -> ELEVATION reads paper space's 6 again.
            Run(s, "PSPACE");
            Assert.Equal("6.0000", s.Registry.FindVariable("ELEVATION").GetValue(s));
            Run(s, "LINE", "0,20", "10,20", Enter);
            Assert.Equal(6.0, All<DxfLine>(doc.CurrentSpace).Last().StartPoint.Z, 6);
        }

        [Fact]
        public void SnappedPoints_KeepSnappedObjectZ_WhenOsnapzIsZero_AndUseConstructionPlaneWhenOsnapzIsOne()
        {
            // Canvas snap (Feed(CadSnapResult)) on a line at Z = 5 while UCS Z = 3 + ELEVATION 4 (plane Z = 7).
            CadCommandSession s = WithSnapLineAtZ5(out CadDocument doc, out DxfLine target);

            // LINE: snap-to-typed (5 -> 7), typed-to-snap (7 -> 5), snap-to-snap (5 -> 5).
            Run(s, "LINE");
            s.Feed(EndSnap(target, false), false);
            Run(s, "10,10", Enter);
            DxfLine line1 = All<DxfLine>(doc.ModelSpace).Last();
            Assert.Equal(5.0, line1.StartPoint.Z, 6);
            Assert.Equal(7.0, line1.EndPoint.Z, 6);

            Run(s, "LINE", "10,10");
            s.Feed(EndSnap(target, true), false);
            Run(s, Enter);
            DxfLine line2 = All<DxfLine>(doc.ModelSpace).Last();
            Assert.Equal(7.0, line2.StartPoint.Z, 6);
            Assert.Equal(5.0, line2.EndPoint.Z, 6);

            // Typed snap override (_end via SnapOverride): PLINE snap-first -> 5, typed-first -> 7.
            Run(s, "PLINE");
            s.SnapOverride = CadSnapModes.Endpoint;
            Run(s, "0,0", "10,10", Enter);
            Assert.Equal(5.0, All<DxfPolyline>(doc.ModelSpace).Last().Elevation, 6);

            Run(s, "PLINE", "10,10");
            s.SnapOverride = CadSnapModes.Endpoint;
            Run(s, "20,0", Enter);
            Assert.Equal(7.0, All<DxfPolyline>(doc.ModelSpace).Last().Elevation, 6);

            // CIRCLE, ARC, RECTANG, ELLIPSE, POINT, SPLINE, TEXT, XLINE, RAY, 3DPOLY with snap to Z = 5.
            Run(s, "CIRCLE");
            s.Feed(EndSnap(target, false), false);
            Run(s, "3");
            Assert.Equal(5.0, Assert.Single(All<DxfCircle>(doc.ModelSpace)).Center.Z, 6);

            Run(s, "ARC");
            s.Feed(EndSnap(target, false), false);
            Run(s, "5,5", "10,0");
            Assert.Equal(5.0, Assert.Single(All<DxfArc>(doc.ModelSpace)).Center.Z, 6);

            Run(s, "RECTANG");
            s.Feed(EndSnap(target, false), false);
            Run(s, "10,10");
            Assert.Equal(5.0, All<DxfPolyline>(doc.ModelSpace).Last().Elevation, 6);

            Run(s, "ELLIPSE");
            s.Feed(EndSnap(target, false), false);
            Run(s, "10,0", "3");
            Assert.Equal(5.0, Assert.Single(All<DxfEllipse>(doc.ModelSpace)).Center.Z, 6);

            Run(s, "POINT");
            s.Feed(EndSnap(target, false), false);
            Assert.Equal(5.0, Assert.Single(All<DxfDBPoint>(doc.ModelSpace)).Position.Z, 6);

            Run(s, "SPLINE");
            s.Feed(EndSnap(target, false), false);
            Run(s, "5,5", "10,0", Enter);
            GeoPoint3[] fitPts = Assert.Single(All<DxfSpline>(doc.ModelSpace)).FitData.GetFitPoints().ToArray();
            Assert.Equal(5.0, fitPts[0].Z, 6);
            Assert.Equal(7.0, fitPts[1].Z, 6);
            Assert.Equal(7.0, fitPts[2].Z, 6);

            Run(s, "-TEXT");
            s.Feed(EndSnap(target, false), false);
            Run(s, "2.5", "0", "Hi");
            Assert.Equal(5.0, Assert.Single(All<DxfDBText>(doc.ModelSpace)).Position.Z, 6);

            Run(s, "XLINE");
            s.Feed(EndSnap(target, false), false);
            Run(s, "10,10", Enter);
            DxfXline xl = Assert.Single(All<DxfXline>(doc.ModelSpace));
            Assert.Equal(5.0, xl.BasePoint.Z, 6);
            Assert.Equal(2.0 / Math.Sqrt(204.0), xl.UnitDir.Z, 5);

            Run(s, "RAY");
            s.Feed(EndSnap(target, false), false);
            Run(s, "10,10", Enter);
            DxfRay ray = Assert.Single(All<DxfRay>(doc.ModelSpace));
            Assert.Equal(5.0, ray.BasePoint.Z, 6);
            Assert.Equal(2.0 / Math.Sqrt(204.0), ray.UnitDir.Z, 5);

            Run(s, "3DPOLY");
            s.Feed(EndSnap(target, false), false);
            Run(s, "10,10", Enter);
            GeoPoint3[] p3d = Assert.Single(All<DxfPolyline3d>(doc.ModelSpace)).Select(v => v.Position).ToArray();
            Assert.Equal(5.0, p3d[0].Z, 6);
            Assert.Equal(7.0, p3d[1].Z, 6);

            // OSNAPZ = 1 replaces snapped Z with construction plane Z (7.0).
            Run(s, "OSNAPZ", "1");
            Run(s, "LINE");
            s.Feed(EndSnap(target, false), false);
            Run(s, "10,10", Enter);
            DxfLine lineOsnapz = All<DxfLine>(doc.ModelSpace).Last();
            Assert.Equal(7.0, lineOsnapz.StartPoint.Z, 6);
            Assert.Equal(7.0, lineOsnapz.EndPoint.Z, 6);

            Run(s, "POINT");
            s.Feed(EndSnap(target, false), false);
            Assert.Equal(7.0, All<DxfDBPoint>(doc.ModelSpace).Last().Position.Z, 6);
        }

        [Fact]
        public void PlineUndo_KeepsElevationForNextLineEnter()
        {
            CadCommandSession s = Elevated(out CadDocument doc, 0.0, 4.0);
            Run(s, "PLINE", "0,0", "10,0", "20,0", "U", Enter);
            Run(s, "LINE", Enter, "30,5", Enter);

            DxfLine line = Assert.Single(All<DxfLine>(doc.ModelSpace));
            Assert.Equal(10.0, line.StartPoint.X, 6);
            Assert.Equal(0.0, line.StartPoint.Y, 6);
            Assert.Equal(4.0, line.StartPoint.Z, 6);
            Assert.Equal(30.0, line.EndPoint.X, 6);
            Assert.Equal(5.0, line.EndPoint.Y, 6);
            Assert.Equal(4.0, line.EndPoint.Z, 6);
        }

        [Fact]
        public void SnappedPointOn3dSpline_UsesSplineZAbovePlanPoint()
        {
            CadCommandSession s = Elevated(out CadDocument doc, 0.0, 0.0);
            string splineHandle = null;
            doc.ApplyEdit("Add 3D fit spline", null, st =>
            {
                var fit = new[]
                {
                    new GeoPoint3(0.0, 0.0, 0.0),
                    new GeoPoint3(5.0, 5.0, 0.0),
                    new GeoPoint3(10.0, 0.0, 50.0),
                };
                var spline = new DxfSpline { FitData = new DxfFitData(fit, 3, 0.0) };
                st.Append(doc.ModelSpace, spline);
                splineHandle = spline.Handle;
            });

            Run(s, "POINT");
            s.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(10.0, 0.0), splineHandle), false);
            DxfDBPoint atEnd = Assert.Single(All<DxfDBPoint>(doc.ModelSpace));
            Assert.Equal(10.0, atEnd.Position.X, 6);
            Assert.Equal(0.0, atEnd.Position.Y, 6);
            Assert.Equal(50.0, atEnd.Position.Z, 6);

            // Typed _end override at (10, 0) also resolves to Z = 50, not the 3D closest point to (10, 0, 0).
            Run(s, "POINT");
            s.SnapOverride = CadSnapModes.Endpoint;
            Run(s, "10,0");
            DxfDBPoint typedEnd = All<DxfDBPoint>(doc.ModelSpace).Last();
            Assert.Equal(50.0, typedEnd.Position.Z, 6);

            // Interior point (5, 5) on the same spline resolves to Z = 0.
            Run(s, "POINT");
            s.Feed(new CadSnapResult(CadSnapKind.Nearest, new GeoPoint2(5.0, 5.0), splineHandle), false);
            DxfDBPoint atMid = All<DxfDBPoint>(doc.ModelSpace).Last();
            Assert.Equal(0.0, atMid.Position.Z, 4);
        }

        [Fact]
        public void XlineOffset_DistanceKeepsSourceZAndDirection_ThroughUsesThroughPointElevation()
        {
            // Distance offset of a line at Z = 5 under ELEVATION = 4 keeps Z = 5.
            CadCommandSession s = Elevated(out CadDocument doc, 0.0, 4.0);
            string lineZ5 = null;
            string lineZ9 = null;
            string tilted = null;
            string polyZ5 = null;
            doc.ApplyEdit("Add sources", null, st =>
            {
                var l5 = new DxfLine(new GeoPoint3(0.0, 0.0, 5.0), new GeoPoint3(20.0, 0.0, 5.0));
                st.Append(doc.ModelSpace, l5);
                lineZ5 = l5.Handle;

                var l9 = new DxfLine(new GeoPoint3(10.0, 8.0, 9.0), new GeoPoint3(20.0, 8.0, 9.0));
                st.Append(doc.ModelSpace, l9);
                lineZ9 = l9.Handle;

                var lt = new DxfLine(new GeoPoint3(0.0, 20.0, 5.0), new GeoPoint3(20.0, 20.0, 9.0));
                st.Append(doc.ModelSpace, lt);
                tilted = lt.Handle;

                var pl = new DxfPolyline { Elevation = 5.0 };
                pl.AddVertexAt(0, new GeoPoint2(0.0, 40.0), 0.0, 0.0, 0.0);
                pl.AddVertexAt(1, new GeoPoint2(20.0, 40.0), 0.0, 0.0, 0.0);
                st.Append(doc.ModelSpace, pl);
                polyZ5 = pl.Handle;
            });

            Run(s, "XLINE", "O", "2");
            s.FeedSelection(new[] { lineZ5 });
            Run(s, "10,5", Enter);
            DxfXline offDist = Assert.Single(All<DxfXline>(doc.ModelSpace));
            Assert.Equal(5.0, offDist.BasePoint.Z, 6);
            Assert.Equal(0.0, offDist.UnitDir.Z, 6);

            // Distance offset on a LWPOLYLINE at Z = 5 keeps Z = 5.
            Run(s, "XLINE", "O", "2");
            s.FeedSelection(new[] { polyZ5 });
            Run(s, "10,45", Enter);
            DxfXline offPoly = All<DxfXline>(doc.ModelSpace).Last();
            Assert.Equal(5.0, offPoly.BasePoint.Z, 6);

            // Distance offset on a tilted 3D line (0,20,5)-(20,20,9) keeps Z = 5 and 3D unit direction.
            Run(s, "XLINE", "O", "2");
            s.FeedSelection(new[] { tilted });
            Run(s, "10,25", Enter);
            DxfXline offTilted = All<DxfXline>(doc.ModelSpace).Last();
            Assert.Equal(0.0, offTilted.BasePoint.X, 6);
            Assert.Equal(22.0, offTilted.BasePoint.Y, 6);
            Assert.Equal(5.0, offTilted.BasePoint.Z, 6);
            Assert.Equal(4.0 / Math.Sqrt(416.0), offTilted.UnitDir.Z, 5);

            // Through with a typed point uses construction plane Z = 4.
            Run(s, "XLINE", "O", "T");
            s.FeedSelection(new[] { lineZ5 });
            Run(s, "10,8", Enter);
            DxfXline offThruTyped = All<DxfXline>(doc.ModelSpace).Last();
            Assert.Equal(4.0, offThruTyped.BasePoint.Z, 6);

            // Through with a snapped point at Z = 9 uses Z = 9.
            Run(s, "XLINE", "O", "T");
            s.FeedSelection(new[] { lineZ5 });
            s.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(10.0, 8.0), lineZ9), false);
            Run(s, Enter);
            DxfXline offThruSnap = All<DxfXline>(doc.ModelSpace).Last();
            Assert.Equal(9.0, offThruSnap.BasePoint.Z, 6);

            // Distance offset under UCS Z = 3 + ELEVATION = 4 still keeps source line's Z = 5.
            doc.Ucs.SetCurrent(new CadUcs(new GeoPoint3(0.0, 0.0, 3.0), GeoVector3.XAxis, GeoVector3.YAxis));
            Run(s, "XLINE", "O", "2");
            s.FeedSelection(new[] { lineZ5 });
            Run(s, "10,5", Enter);
            DxfXline offUcs = All<DxfXline>(doc.ModelSpace).Last();
            Assert.Equal(5.0, offUcs.BasePoint.Z, 6);
        }

        [Fact]
        public void DimLinearAndDim_TypedEndSnapOverride_CreateAssociativeDimension()
        {
            CadDocument doc = Blank();
            CadCommandSession s = Session(doc);
            s.Tolerance = Tolerance.Default;
            Run(s, "LINE", "0,0", "20,0", Enter);
            string lineHandle = Assert.Single(All<DxfLine>(doc.ModelSpace)).Handle;

            Run(s, "DIMLINEAR");
            s.SnapOverride = CadSnapModes.Endpoint;
            Run(s, "1,0");
            s.SnapOverride = CadSnapModes.Endpoint;
            Run(s, "19,0", "10,5");
            DxfRotatedDimension dimLinear = Assert.Single(All<DxfRotatedDimension>(doc.ModelSpace));
            Assert.Equal(0.0, dimLinear.XLine1Point.X, 6);
            Assert.Equal(0.0, dimLinear.XLine1Point.Y, 6);
            Assert.Equal(20.0, dimLinear.XLine2Point.X, 6);
            Assert.Equal(0.0, dimLinear.XLine2Point.Y, 6);
            Assert.NotNull(dimLinear.DimAssoc);
            Assert.Equal(3, dimLinear.DimAssoc.AssociativityFlags);
            Assert.Equal(
                new[] { DxfOsnapType.StartPoint, DxfOsnapType.Endpoint },
                dimLinear.DimAssoc.PointReferences.Select(r => r.OsnapType)
            );
            Assert.All(dimLinear.DimAssoc.PointReferences, r => Assert.Equal(lineHandle, r.ObjectHandle));

            Run(s, "DIM");
            s.SnapOverride = CadSnapModes.Endpoint;
            Run(s, "1,0");
            s.SnapOverride = CadSnapModes.Endpoint;
            Run(s, "19,0", "10,10", Enter);
            DxfRotatedDimension dimCmd = All<DxfRotatedDimension>(doc.ModelSpace).Last();
            Assert.Equal(0.0, dimCmd.XLine1Point.X, 6);
            Assert.Equal(0.0, dimCmd.XLine1Point.Y, 6);
            Assert.Equal(20.0, dimCmd.XLine2Point.X, 6);
            Assert.Equal(0.0, dimCmd.XLine2Point.Y, 6);
            Assert.NotNull(dimCmd.DimAssoc);
            Assert.Equal(3, dimCmd.DimAssoc.AssociativityFlags);
            Assert.All(dimCmd.DimAssoc.PointReferences, r => Assert.Equal(lineHandle, r.ObjectHandle));

            // Plain typed points without an object-snap override stay non-associative.
            Run(s, "DIMLINEAR", "0,0", "20,0", "10,15");
            DxfRotatedDimension plainLinear = All<DxfRotatedDimension>(doc.ModelSpace).Last();
            Assert.Null(plainLinear.DimAssoc);

            Run(s, "DIM", "0,0", "20,0", "10,20", Enter);
            DxfRotatedDimension plainDim = All<DxfRotatedDimension>(doc.ModelSpace).Last();
            Assert.Null(plainDim.DimAssoc);
        }

        [Theory]
        [InlineData(0.0, 4.0, "Zero length line created at (10.0000, 0.0000, 4.0000)")]
        [InlineData(3.0, 4.0, "Zero length line created at (10.0000, 0.0000, 7.0000)")]
        public void LineZeroLengthAfterArc_PrintsWorldElevationZ(double ucsZ, double elev, string expectedMessage)
        {
            CadCommandSession s = Elevated(out CadDocument doc, ucsZ, elev);
            Run(s, "ARC", "0,0", "5,5", "10,0");
            Run(s, "LINE", Enter, "0", Enter);
            Assert.Contains(expectedMessage, s.History);
        }
    }
}
