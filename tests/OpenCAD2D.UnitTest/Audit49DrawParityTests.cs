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
    /// AutoCAD 2021 parity tests for audit49 package dr49a (rows 1, 2, 4, 10 and the REGION part of row 12):
    /// PELLIPSE and ELLIPSE polyline mode, SPLINE Fit Close tangent prompt, DELOBJ in REGION and SPLINE Object,
    /// SPLINE Object prompt by method, and REGION collinear open-edge message.
    /// </summary>
    public sealed class Audit49DrawParityTests
    {
        private static readonly Tolerance GeomTol = new Tolerance(1E-4, 1E-4);
        private static readonly Tolerance TightTol = new Tolerance(1E-6, 1E-6);

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfPolyline2d SplineFitted(CadDocument document, bool closed, params double[] xy)
        {
            var points = new List<GeoPoint3>();

            for (int i = 0; i + 1 < xy.Length; i += 2)
            {
                points.Add(new GeoPoint3(xy[i], xy[i + 1], 0.0));
            }

            var heavy = new DxfPolyline2d(
                DxfPoly2dType.SimplePoly,
                points,
                0.0,
                closed,
                0.0,
                0.0,
                new double[points.Count]
            );
            document.Database.ModelSpace.AppendEntity(heavy);
            heavy.ConvertToPolyType(DxfPoly2dType.CubicSplinePoly);
            return heavy;
        }

        private static List<DxfUnknownEntity> Regions(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfUnknownEntity>().Where(e => e.DxfName == "REGION").ToList();

        private static string LispValue(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        #region Row 1 - PELLIPSE and ELLIPSE polyline mode

        [Fact]
        public void Row01_PellipseVariable_DefaultsZeroValidatesBoundsPersistsAndWorksInLisp()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SETVAR", "PELLIPSE");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter new value for PELLIPSE <0>:", session.PromptText);
            Assert.False(document.Database.PlineEllipse);

            Run(session, "2");
            Assert.Contains("Requires 0 or 1 only.", session.History);
            Assert.Equal("Enter new value for PELLIPSE <0>:", session.PromptText);

            Run(session, "-1");
            Assert.Equal("Requires 0 or 1 only.", session.History.Last());

            Run(session, "1");
            Assert.False(session.IsRunning);
            Assert.True(document.Database.PlineEllipse);

            // SETVAR change is undone and redone cleanly.
            Run(session, "U");
            Assert.False(document.Database.PlineEllipse);
            Assert.True(document.Redo());
            Assert.True(document.Database.PlineEllipse);

            // AutoLISP getvar/setvar reads and writes PELLIPSE, and U undoes a standalone LISP setvar.
            Assert.Equal("1", LispValue(session, "(getvar \"PELLIPSE\")"));
            CadDocument lispDoc = Blank();
            CadCommandSession lispSession = Session(lispDoc);
            Assert.Equal("1", LispValue(lispSession, "(setvar \"PELLIPSE\" 1)"));
            Assert.True(lispDoc.Database.PlineEllipse);
            Run(lispSession, "U");
            Assert.False(lispDoc.Database.PlineEllipse);
        }

        [Fact]
        public void Row01_EllipseWithPellipseOne_PromptsWithoutArcAndCreatesAutoCad16VertexPolyline2d()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "PELLIPSE",
                "1",
                "PLINETYPE",
                "2",
                "PLINEGEN",
                "1",
                "PLINEWID",
                "2",
                "ELLIPSE"
            );

            // AutoCAD 2021 (dr49a-measure.utf8.txt:165-169): hides Arc option and refuses _A.
            Assert.Equal("Specify axis endpoint of elliptical arc or [Center]:", session.PromptText);
            Run(session, "A");
            Assert.True(session.IsRunning);
            Assert.Equal("Point or option keyword required.", session.History.Last());
            Assert.Equal("Specify axis endpoint of elliptical arc or [Center]:", session.PromptText);

            // Axis (0,0)-(20,0), distance 5 -> heavy 2D POLYLINE (70=1, widths 0, 16 biarc vertices).
            Run(session, P(0, 0), P(20, 0), "5");
            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfEllipse>(document.ModelSpace));

            DxfPolyline2d poly = Assert.Single(All<DxfPolyline2d>(document.ModelSpace));
            Assert.True(poly.Closed);
            Assert.Equal(DxfPoly2dType.SimplePoly, poly.PolyType);
            Assert.False(poly.LinetypeGenerationOn);
            Assert.Equal(0.0, poly.DefaultStartWidth, 9);
            Assert.Equal(0.0, poly.DefaultEndWidth, 9);

            List<DxfVertex2d> vertices = poly.Cast<DxfVertex2d>().ToList();
            Assert.Equal(16, vertices.Count);

            // AutoCAD 2021 measured vertices and bulges (dr49a-measure.utf8.txt:177-185).
            Assert.True(vertices[0].Position.IsEqualTo(new GeoPoint3(0.0, 0.0, 0.0), GeomTol));
            Assert.Equal(0.174705, vertices[0].Bulge, 4);
            Assert.False(vertices[0].TangentUsed);

            Assert.True(vertices[1].Position.IsEqualTo(new GeoPoint3(0.610456, -1.69379, 0.0), GeomTol));
            Assert.Equal(0.104203, vertices[1].Bulge, 4);
            Assert.False(vertices[1].TangentUsed);

            Assert.True(vertices[2].Position.IsEqualTo(new GeoPoint3(2.92893, -3.53553, 0.0), GeomTol));
            Assert.Equal(0.0649481, vertices[2].Bulge, 4);
            Assert.True(vertices[2].TangentUsed);
            Assert.Equal(5.81954, vertices[2].Tangent, 4);

            Assert.True(vertices[3].Position.IsEqualTo(new GeoPoint3(5.95569, -4.5856, 0.0), GeomTol));
            Assert.Equal(0.0510993, vertices[3].Bulge, 4);
            Assert.False(vertices[3].TangentUsed);
            Assert.Equal(5.81954, vertices[3].Tangent, 4);

            Assert.True(vertices[4].Position.IsEqualTo(new GeoPoint3(10.0, -5.0, 0.0), GeomTol));
            Assert.Equal(0.0510993, vertices[4].Bulge, 4);
            Assert.False(vertices[4].TangentUsed);

            Assert.True(vertices[8].Position.IsEqualTo(new GeoPoint3(20.0, 0.0, 0.0), GeomTol));
            Assert.True(vertices[12].Position.IsEqualTo(new GeoPoint3(10.0, 5.0, 0.0), GeomTol));
        }

        [Fact]
        public void Row01_EllipseWithPellipseOne_CenterRotationAndElevationAndCircleMatchAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "PELLIPSE",
                "1",
                "ELEVATION",
                "5",
                "ELLIPSE",
                "C",
                P(0, 0),
                P(10, 0),
                "R",
                "60"
            );
            Assert.False(session.IsRunning);

            DxfPolyline2d rotated = Assert.Single(All<DxfPolyline2d>(document.ModelSpace));
            Assert.Equal(5.0, rotated.Elevation, 9);
            List<DxfVertex2d> v = rotated.Cast<DxfVertex2d>().ToList();
            Assert.Equal(16, v.Count);
            // AutoCAD 2021 (dr49a-measure2.utf8.txt:105-109).
            Assert.True(v[0].Position.IsEqualTo(new GeoPoint3(10.0, 0.0, 5.0), GeomTol));
            Assert.Equal(0.174705, v[0].Bulge, 4);
            Assert.True(v[1].Position.IsEqualTo(new GeoPoint3(9.38954, 1.69379, 5.0), GeomTol));
            Assert.Equal(0.104203, v[1].Bulge, 4);
            Assert.True(v[2].Position.IsEqualTo(new GeoPoint3(7.07107, 3.53553, 5.0), GeomTol));
            Assert.Equal(0.0649481, v[2].Bulge, 4);
            Assert.True(v[2].TangentUsed);
            Assert.Equal(Math.PI - Math.Atan2(0.5, 1.0), v[2].Tangent, 6);

            // Equal axes (circle): 16 equal bulges of tan(22.5 deg / 4) = 0.0984914 (dr49a-measure.utf8.txt:286-303).
            Run(session, "ELEVATION", "0", "ELLIPSE", "C", P(50, 100), P(60, 100), "10");
            DxfPolyline2d circlePoly = All<DxfPolyline2d>(document.ModelSpace).Last();
            List<DxfVertex2d> cv = circlePoly.Cast<DxfVertex2d>().ToList();
            Assert.Equal(16, cv.Count);
            Assert.True(cv[0].Position.IsEqualTo(new GeoPoint3(60.0, 100.0, 0.0), GeomTol));
            Assert.All(cv, vertex => Assert.Equal(0.0984914, vertex.Bulge, 5));
        }

        #endregion

        #region Row 2 - SPLINE Fit Close Specify tangent

        [Fact]
        public void Row02_SplineFitClose_PromptsSpecifyTangentRefusesBadTextAndMatchesAutoCadGeometry()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SPLINE", P(0, 0), P(10, 0), P(10, 10), P(0, 10), "C");

            // AutoCAD 2021 (dr49a-measure2.utf8.txt:150-156, 205-215): Close asks "Specify tangent:".
            Assert.True(session.IsRunning);
            Assert.Equal("Specify tangent:", session.PromptText);

            Run(session, "badtext");
            Assert.True(session.IsRunning);
            Assert.Equal("Invalid point.", session.History.Last());
            Assert.Equal("Specify tangent:", session.PromptText);

            Run(session, P(3, 4));
            Assert.False(session.IsRunning);

            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.True(spline.Closed);
            Assert.True(spline.HasFitData);
            Assert.Equal(5, spline.NumFitPoints);
            // Tangent is (p0 - picked).Normalized = (-0.6, -0.8, 0).
            Assert.True(spline.StartFitTangent.IsEqualTo(new GeoVector3(-0.6, -0.8, 0.0), TightTol));
            Assert.True(spline.EndFitTangent.IsEqualTo(new GeoVector3(-0.6, -0.8, 0.0), TightTol));

            GeoPoint3[] expectedCv =
            {
                new GeoPoint3(0.0, 0.0, 0.0),
                new GeoPoint3(-2.0, -2.6666667, 0.0),
                new GeoPoint3(14.4285714, -2.4285714, 0.0),
                new GeoPoint3(12.5, 12.5, 0.0),
                new GeoPoint3(-4.4285714, 12.4285714, 0.0),
                new GeoPoint3(2.0, 2.6666667, 0.0),
                new GeoPoint3(0.0, 0.0, 0.0),
            };
            Assert.Equal(expectedCv.Length, spline.ControlPoints.Count);

            for (int i = 0; i < expectedCv.Length; i++)
            {
                Assert.True(spline.ControlPoints[i].IsEqualTo(expectedCv[i], GeomTol));
            }
        }

        [Fact]
        public void Row02_SplineFitClose_OverridesPriorStartTangentAndSupportsSqrtKnotsAndEnter()
        {
            // Prior start Tangency is overridden by Close's Specify tangent (dr49a-measure.utf8.txt:413-434).
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "SPLINE",
                P(0, 320),
                "T",
                P(0, 330),
                P(10, 320),
                P(10, 330),
                P(0, 330),
                "C"
            );
            Assert.Equal("Specify tangent:", session.PromptText);
            Run(session, P(10, 320));
            Assert.False(session.IsRunning);

            DxfSpline overridden = Assert.Single(All<DxfSpline>(document.ModelSpace));
            Assert.True(overridden.Closed);
            Assert.True(overridden.StartFitTangent.IsEqualTo(new GeoVector3(-1.0, 0.0, 0.0), TightTol));
            Assert.True(overridden.EndFitTangent.IsEqualTo(new GeoVector3(-1.0, 0.0, 0.0), TightTol));

            // Square root knots with explicit Close tangent (dr49a-measure.utf8.txt:462-497).
            CadDocument sqrtDoc = Blank();
            Start(sqrtDoc, "SPLINE", "K", "S", P(0, 370), P(10, 370), P(10, 380), P(0, 380), "C", P(10, 370));
            DxfSpline sqrtSpline = Assert.Single(All<DxfSpline>(sqrtDoc.ModelSpace));
            Assert.True(sqrtSpline.Closed);
            Assert.True(sqrtSpline.ControlPoints[1].IsEqualTo(new GeoPoint3(-1.0540926, 370.0, 0.0), GeomTol));

            // Enter at Specify tangent closes the spline as AutoCAD 2021 does: non-periodic closed fit spline with
            // seam tangent equal to the unit derivative at t=0 of the centripetal cubic through the first 4 ring points.
            CadDocument enterDoc = Blank();
            CadCommandSession enterSession = Start(
                enterDoc,
                "SPLINE",
                P(0, 20),
                P(10, 20),
                P(10, 30),
                P(0, 30),
                "C",
                Enter
            );
            Assert.False(enterSession.IsRunning);
            DxfSpline enterSpline = Assert.Single(All<DxfSpline>(enterDoc.ModelSpace));
            Assert.True(enterSpline.Closed);
            Assert.False(enterSpline.IsPeriodic);
            Assert.Equal(5, enterSpline.NumFitPoints);
            var sqTan = new GeoVector3(0.7893522174, -0.6139406135, 0.0);
            Assert.True(enterSpline.StartFitTangent.IsEqualTo(sqTan, GeomTol));
            Assert.True(enterSpline.EndFitTangent.IsEqualTo(sqTan, GeomTol));
            GeoPoint3[] expectedSqCv =
            {
                new GeoPoint3(0.0, 20.0, 0.0),
                new GeoPoint3(2.6311740579, 17.9535312883, 0.0),
                new GeoPoint3(12.4437825466, 17.3056294479, 0.0),
                new GeoPoint3(12.5, 32.5, 0.0),
                new GeoPoint3(-2.4437825466, 32.6943705521, 0.0),
                new GeoPoint3(-2.6311740579, 22.0464687117, 0.0),
                new GeoPoint3(0.0, 20.0, 0.0),
            };
            Assert.Equal(expectedSqCv.Length, enterSpline.ControlPoints.Count);

            for (int i = 0; i < expectedSqCv.Length; i++)
            {
                Assert.True(enterSpline.ControlPoints[i].IsEqualTo(expectedSqCv[i], GeomTol));
            }

            // Square root and Uniform knot parameterizations keep the exact same centripetal default seam tangent.
            CadDocument sqrtCloseDoc = Blank();
            Start(sqrtCloseDoc, "SPLINE", "K", "S", P(0, 20), P(10, 20), P(10, 30), P(0, 30), "C", Enter);
            DxfSpline sqrtClose = Assert.Single(All<DxfSpline>(sqrtCloseDoc.ModelSpace));
            Assert.True(sqrtClose.Closed);
            Assert.False(sqrtClose.IsPeriodic);
            Assert.True(sqrtClose.ControlPoints[1].IsEqualTo(new GeoPoint3(0.8320502943, 19.3528497711, 0.0), GeomTol));

            CadDocument unifCloseDoc = Blank();
            Start(unifCloseDoc, "SPLINE", "K", "U", P(0, 20), P(10, 20), P(10, 30), P(0, 30), "C", Enter);
            DxfSpline unifClose = Assert.Single(All<DxfSpline>(unifCloseDoc.ModelSpace));
            Assert.True(unifClose.Closed);
            Assert.False(unifClose.IsPeriodic);
            Assert.True(unifClose.ControlPoints[1].IsEqualTo(new GeoPoint3(0.2631174058, 19.7953531288, 0.0), GeomTol));

            // Asymmetric quad (0,0)-(10,0)-(15,8)-(2,12) and 3-point triangle (0,0)-(10,0)-(5,8) match AutoCAD 2021.
            CadDocument asymDoc = Blank();
            Start(asymDoc, "SPLINE", P(0, 0), P(10, 0), P(15, 8), P(2, 12), "C", Enter);
            DxfSpline asym = Assert.Single(All<DxfSpline>(asymDoc.ModelSpace));
            Assert.True(asym.StartFitTangent.IsEqualTo(new GeoVector3(0.7465214080, -0.6653613960, 0.0), GeomTol));
            Assert.True(asym.ControlPoints[1].IsEqualTo(new GeoPoint3(2.4884046935, -2.2178713201, 0.0), GeomTol));

            CadDocument triDoc = Blank();
            Start(triDoc, "SPLINE", P(0, 0), P(10, 0), P(5, 8), "C", Enter);
            DxfSpline tri = Assert.Single(All<DxfSpline>(triDoc.ModelSpace));
            Assert.True(tri.StartFitTangent.IsEqualTo(new GeoVector3(0.8745837610, -0.4848744631, 0.0), GeomTol));
            Assert.True(tri.ControlPoints[1].IsEqualTo(new GeoPoint3(2.9152792034, -1.6162482104, 0.0), GeomTol));

            // 3D points use 3D centripetal chord lengths for the default seam tangent.
            CadDocument threeDDoc = Blank();
            Start(threeDDoc, "SPLINE", "0,0,0", "10,0,5", "10,10,2", "0,10,8", "C", Enter);
            DxfSpline threeD = Assert.Single(All<DxfSpline>(threeDDoc.ModelSpace));
            Assert.True(
                threeD.StartFitTangent.IsEqualTo(new GeoVector3(0.6213374648, -0.4970938135, 0.6056711116), GeomTol)
            );
        }

        #endregion

        #region Row 4 - DELOBJ in REGION and SPLINE Object

        [Fact]
        public void Row04_DelobjVariable_DefaultsThreeValidatesRangeAndWorksInLisp()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SETVAR", "DELOBJ");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter new value for DELOBJ <3>:", session.PromptText);

            Run(session, "4");
            Assert.Equal("Requires an integer between -3 and 3.", session.History.Last());

            Run(session, "-4");
            Assert.Equal("Requires an integer between -3 and 3.", session.History.Last());

            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.Equal("0", LispValue(session, "(getvar \"DELOBJ\")"));

            Assert.Equal("-3", LispValue(session, "(setvar \"DELOBJ\" -3)"));
            Assert.Equal("-3", LispValue(session, "(getvar \"DELOBJ\")"));
        }

        [Fact]
        public void Row04_RegionHonoursDelobj_ZeroKeepsSourceAndNonZeroErasesSource()
        {
            CadDocument document = Blank();
            var cKeep = new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0);
            var cDelPos = new DxfCircle(new GeoPoint3(30, 0, 0), new GeoVector3(0, 0, 1), 5.0);
            var cDelNeg = new DxfCircle(new GeoPoint3(60, 0, 0), new GeoVector3(0, 0, 1), 5.0);
            document.Database.ModelSpace.AppendEntity(cKeep);
            document.Database.ModelSpace.AppendEntity(cDelPos);
            document.Database.ModelSpace.AppendEntity(cDelNeg);

            // DELOBJ = 0 keeps the defining circle (dr49a-measure.utf8.txt:520-534).
            CadCommandSession session = Start(document, "DELOBJ", "0", "REGION", new[] { cKeep.Handle }, Enter);
            Assert.False(session.IsRunning);
            Assert.False(cKeep.IsErased);
            Assert.Single(Regions(document));

            // Undo removes only the region; source circle stays intact.
            Assert.True(document.Undo());
            Assert.Empty(Regions(document));
            Assert.NotNull(document.FindEntity(cKeep.Handle));

            // DELOBJ = 1 and DELOBJ = -1 erase the defining circle without extra prompts (dr49a-measure.utf8.txt:536-617).
            Run(session, "DELOBJ", "1", "REGION", new[] { cDelPos.Handle }, Enter);
            Assert.False(session.IsRunning);
            Assert.Null(document.FindEntity(cDelPos.Handle));
            Assert.Single(Regions(document));

            Run(session, "DELOBJ", "-1", "REGION", new[] { cDelNeg.Handle }, Enter);
            Assert.False(session.IsRunning);
            Assert.Null(document.FindEntity(cDelNeg.Handle));
            Assert.Equal(2, Regions(document).Count);
        }

        [Fact]
        public void Row04_SplineObjectHonoursDelobj_ZeroKeepsPolylineAndNonZeroErasesPolyline()
        {
            CadDocument document = Blank();
            DxfPolyline2d keepPoly = SplineFitted(document, false, 0, 0, 5, 5, 10, 0, 15, 5);
            DxfPolyline2d erasePoly = SplineFitted(document, false, 0, 20, 5, 25, 10, 20, 15, 25);

            // DELOBJ = 0 keeps the spline-fit polyline (13-final-verify.utf8.txt:156-201).
            CadCommandSession session = Start(document, "DELOBJ", "0", "SPLINE", "O", new[] { keepPoly.Handle }, Enter);
            Assert.False(session.IsRunning);
            Assert.False(keepPoly.IsErased);
            Assert.Single(All<DxfSpline>(document.ModelSpace));

            // Undo removes only the spline; polyline remains.
            Assert.True(document.Undo());
            Assert.Empty(All<DxfSpline>(document.ModelSpace));
            Assert.NotNull(document.FindEntity(keepPoly.Handle));

            // DELOBJ = -1 erases the polyline without extra prompts (dr49a-measure2.utf8.txt:221-263).
            Run(session, "DELOBJ", "-1", "SPLINE", "O", new[] { erasePoly.Handle }, Enter);
            Assert.False(session.IsRunning);
            Assert.Null(document.FindEntity(erasePoly.Handle));
            Assert.Single(All<DxfSpline>(document.ModelSpace));
        }

        #endregion

        #region Row 10 - SPLINE Object prompt by method

        [Fact]
        public void Row10_SplineObjectPrompt_MatchesMethodFitAndCv()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "SPLMETHOD", "0", "SPLINE", "O");
            Assert.True(session.IsRunning);
            Assert.Equal("Select spline-fit polyline:", session.PromptText);
            Run(session, Esc);

            Run(session, "SPLMETHOD", "1", "SPLINE", "O");
            Assert.True(session.IsRunning);
            Assert.Equal("Select polyline:", session.PromptText);
            Run(session, Esc);
        }

        #endregion

        #region Row 12 (REGION part) - Collinear open edges message

        [Fact]
        public void Row12_RegionMessages_WritesAllOpenEdgesCannotBeColinearOnlyForCollinearOpenLines()
        {
            // 1. Single open line -> "All open edges cannot be colinear." before "0 loops extracted."
            CadDocument doc1 = Blank();
            var singleLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            doc1.Database.ModelSpace.AppendEntity(singleLine);
            CadCommandSession s1 = Start(doc1, "REGION", new[] { singleLine.Handle }, Enter);
            List<string> h1 = s1.History.ToList();
            int colinearIdx = h1.IndexOf("All open edges cannot be colinear.");
            int loopsIdx = h1.IndexOf("0 loops extracted.");
            Assert.True(colinearIdx >= 0);
            Assert.True(loopsIdx > colinearIdx);
            Assert.Contains("0 Regions created.", h1);

            // 2. Two collinear open lines -> writes "All open edges cannot be colinear."
            CadDocument doc2 = Blank();
            var col1 = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            var col2 = new DxfLine(new GeoPoint3(20, 20, 0), new GeoPoint3(30, 20, 0));
            doc2.Database.ModelSpace.AppendEntity(col1);
            doc2.Database.ModelSpace.AppendEntity(col2);
            CadCommandSession s2 = Start(doc2, "REGION", new[] { col1.Handle, col2.Handle }, Enter);
            Assert.Contains("All open edges cannot be colinear.", s2.History);

            // 3. Closed circle + 1 open line -> writes "All open edges cannot be colinear." and still creates the circle's region.
            CadDocument doc3 = Blank();
            var circle = new DxfCircle(new GeoPoint3(0, 100, 0), new GeoVector3(0, 0, 1), 5.0);
            var openLine = new DxfLine(new GeoPoint3(20, 100, 0), new GeoPoint3(30, 100, 0));
            doc3.Database.ModelSpace.AppendEntity(circle);
            doc3.Database.ModelSpace.AppendEntity(openLine);
            CadCommandSession s3 = Start(doc3, "REGION", new[] { circle.Handle, openLine.Handle }, Enter);
            List<string> h3 = s3.History.ToList();
            Assert.True(h3.IndexOf("All open edges cannot be colinear.") >= 0);
            Assert.True(h3.IndexOf("1 loop extracted.") > h3.IndexOf("All open edges cannot be colinear."));
            Assert.Single(Regions(doc3));

            // 4. Two parallel non-collinear lines -> does NOT write colinear message.
            CadDocument doc4 = Blank();
            var par1 = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            var par2 = new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(10, 10, 0));
            doc4.Database.ModelSpace.AppendEntity(par1);
            doc4.Database.ModelSpace.AppendEntity(par2);
            CadCommandSession s4 = Start(doc4, "REGION", new[] { par1.Handle, par2.Handle }, Enter);
            Assert.DoesNotContain("All open edges cannot be colinear.", s4.History);

            // 5. Two L-shape non-collinear lines -> does NOT write colinear message.
            CadDocument doc5 = Blank();
            var l1 = new DxfLine(new GeoPoint3(0, 40, 0), new GeoPoint3(10, 40, 0));
            var l2 = new DxfLine(new GeoPoint3(10, 40, 0), new GeoPoint3(10, 50, 0));
            doc5.Database.ModelSpace.AppendEntity(l1);
            doc5.Database.ModelSpace.AppendEntity(l2);
            CadCommandSession s5 = Start(doc5, "REGION", new[] { l1.Handle, l2.Handle }, Enter);
            Assert.DoesNotContain("All open edges cannot be colinear.", s5.History);

            // 6. Single open arc -> does NOT write colinear message.
            CadDocument doc6 = Blank();
            var arc = new DxfArc(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0, 0.0, Math.PI);
            doc6.Database.ModelSpace.AppendEntity(arc);
            CadCommandSession s6 = Start(doc6, "REGION", new[] { arc.Handle }, Enter);
            Assert.DoesNotContain("All open edges cannot be colinear.", s6.History);

            // 7. Single open 2-vertex lwpolyline -> does NOT write colinear message (dr49a-measure.utf8.txt:1093-1104).
            CadDocument doc7 = Blank();
            var pline = new DxfPolyline();
            pline.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            pline.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 0.0, 0.0);
            doc7.Database.ModelSpace.AppendEntity(pline);
            CadCommandSession s7 = Start(doc7, "REGION", new[] { pline.Handle }, Enter);
            Assert.DoesNotContain("All open edges cannot be colinear.", s7.History);
        }

        #endregion
    }
}
