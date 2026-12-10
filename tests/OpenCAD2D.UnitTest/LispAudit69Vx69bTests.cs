using System;
using System.Text.RegularExpressions;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit69 rows 6, 7, 8, 9 (LINE, ARC, XLINE, RAY), 12 and 13, pinned to AutoCAD 2021 headless
    /// <c>accoreconsole.exe</c> measurements and COM interop interface definitions.
    /// </summary>
    public sealed class LispAudit69Vx69bTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string V(CadCommandSession session, string form) =>
            Regex.Replace(Value(session, form), @"AcDbCurve \d+", "AcDbCurve *");

        private static CadCommandSession LoadedSession()
        {
            CadCommandSession session = Session(Blank());
            V(session, "(vl-load-com)");
            return session;
        }

        [Fact]
        public void Row6_OnCurveTolerance_UsesAbsolute1e10ForLineXlineAndRayAtOriginAnd1e6()
        {
            CadCommandSession session = LoadedSession();
            V(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)))");
            V(session, "(setq eL10 (entlast))");
            V(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 100000.0 0.0 0.0)))");
            V(session, "(setq eL100k (entlast))");
            V(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 0.001 0.0 0.0)))");
            V(session, "(setq eLSmall (entlast))");
            V(session, "(entmake '((0 . \"LINE\") (10 1000000.0 1000000.0 0.0) (11 1000010.0 1000000.0 0.0)))");
            V(session, "(setq eL1e6 (entlast))");
            V(
                session,
                "(entmake '((0 . \"XLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbXline\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))"
            );
            V(session, "(setq eXl0 (entlast))");
            V(
                session,
                "(entmake '((0 . \"XLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbXline\") (10 1000000.0 1000000.0 0.0) (11 1.0 0.0 0.0)))"
            );
            V(session, "(setq eXl1e6 (entlast))");
            V(
                session,
                "(entmake '((0 . \"RAY\") (100 . \"AcDbEntity\") (100 . \"AcDbRay\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))"
            );
            V(session, "(setq eRay0 (entlast))");
            V(
                session,
                "(entmake '((0 . \"RAY\") (100 . \"AcDbEntity\") (100 . \"AcDbRay\") (10 1000000.0 1000000.0 0.0) (11 1.0 0.0 0.0)))"
            );
            V(session, "(setq eRay1e6 (entlast))");

            // AutoCAD 2021: LINE, XLINE and RAY use absolute 1e-10 tolerance (5e-11 accepted, 2e-10 refused at origin and 1e6)
            Assert.Equal("5.0", V(session, "(vlax-curve-getDistAtPoint eL10 '(5.0 5e-11 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getDistAtPoint eL10 '(5.0 2e-10 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getDistAtPoint eL10 '(5.0 1e-8 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eL10 '(5.0 1e-8 0.0))"));
            Assert.Equal("50000.0", V(session, "(vlax-curve-getDistAtPoint eL100k '(50000.0 5e-11 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getDistAtPoint eL100k '(50000.0 2e-10 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getDistAtPoint eL100k '(50000.0 1e-6 0.0))"));
            Assert.Equal("0.0005", V(session, "(vlax-curve-getDistAtPoint eLSmall '(0.0005 5e-11 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getDistAtPoint eLSmall '(0.0005 2e-10 0.0))"));
            Assert.Equal("5.0", V(session, "(vlax-curve-getParamAtPoint eL1e6 '(1000005.0 1000000.00000000005 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eL1e6 '(1000005.0 1000000.0000000002 0.0))"));

            Assert.Equal("5.0", V(session, "(vlax-curve-getParamAtPoint eXl0 '(5.0 5e-11 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eXl0 '(5.0 2e-10 0.0))"));
            Assert.Equal("5.0", V(session, "(vlax-curve-getParamAtPoint eXl1e6 '(1000005.0 1000000.00000000005 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eXl1e6 '(1000005.0 1000000.0000000002 0.0))"));

            Assert.Equal("5.0", V(session, "(vlax-curve-getParamAtPoint eRay0 '(5.0 5e-11 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eRay0 '(5.0 2e-10 0.0))"));
            Assert.Equal(
                "5.0",
                V(session, "(vlax-curve-getParamAtPoint eRay1e6 '(1000005.0 1000000.00000000005 0.0))")
            );
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eRay1e6 '(1000005.0 1000000.0000000002 0.0))"));
        }

        [Fact]
        public void Row6_OnCurveTolerance_MatchesAutoCadPerCurveRulesAtOriginAnd1e6_AndRoundTrips50Points()
        {
            CadCommandSession session = LoadedSession();

            // CIRCLE & ARC: <= 1e-10 * max(1, max|coord|) (AutoCAD 2021)
            V(session, "(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 0.001)))");
            V(session, "(setq eCSmall (entlast))");
            V(session, "(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 5.0)))");
            V(session, "(setq eC5z (entlast))");
            V(session, "(entmake '((0 . \"CIRCLE\") (10 10.0 20.0 0.0) (40 . 5.0)))");
            V(session, "(setq eC5 (entlast))");
            V(session, "(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 100.0)))");
            V(session, "(setq eC100 (entlast))");
            V(session, "(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 100000.0)))");
            V(session, "(setq eC100k (entlast))");
            V(session, "(entmake '((0 . \"CIRCLE\") (10 1000000.0 1000000.0 0.0) (40 . 0.01)))");
            V(session, "(setq eCt1e6 (entlast))");
            V(session, "(entmake '((0 . \"ARC\") (10 0.0 0.0 0.0) (40 . 10.0) (50 . 0.0) (51 . 1.5707963267948966)))");
            V(session, "(setq eA10 (entlast))");
            V(
                session,
                "(entmake '((0 . \"ARC\") (10 0.0 0.0 0.0) (40 . 100000.0) (50 . 0.0) (51 . 1.5707963267948966)))"
            );
            V(session, "(setq eA100k (entlast))");
            V(
                session,
                "(entmake '((0 . \"ARC\") (10 1000000.0 1000000.0 0.0) (40 . 7.3) (50 . 0.0) (51 . 1.5707963267948966)))"
            );
            V(session, "(setq eA1e6 (entlast))");

            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eCSmall '(0.00100000005 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eCSmall '(0.0010000002 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eC5z '(5.0000000004 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eC5z '(5.0000000005 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eC5 '(15.000000001 20.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eC5 '(15.000000002 20.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eC100 '(100.000000008 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eC100 '(100.000000012 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eC100k '(100000.000007 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eC100k '(100000.000009 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eC100k '(100000.00001 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eCt1e6 '(1000000.0101 1000000.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eCt1e6 '(1000000.0102 1000000.0 0.0))"));

            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eA10 '(10.0000000008 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eA10 '(10.0000000012 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eA100k '(100000.000009 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eA100k '(100000.00001 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eA1e6 '(1000007.30008 1000000.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eA1e6 '(1000007.30012 1000000.0 0.0))"));

            // LWPOLYLINE (straight & bulged), SPLINE, ELLIPSE, fixed distance < 1e-6 at origin and 1e6; 2D/3D POLYLINE: <= 1e-10 as LINE
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 0.0 0.0) (10 0.001 0.0)))"
            );
            V(session, "(setq ePlSmall (entlast))");
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 0.0 0.0) (10 10.0 0.0)))"
            );
            V(session, "(setq ePl10 (entlast))");
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 0.0 0.0) (42 . 1.0) (10 10.0 0.0)))"
            );
            V(session, "(setq ePlBulge (entlast))");
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 0.0 0.0) (10 100000.0 0.0)))"
            );
            V(session, "(setq ePl100k (entlast))");
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 1000000.0 1000000.0) (10 1000010.0 1000000.0)))"
            );
            V(session, "(setq ePl1e6 (entlast))");
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0) (10 0.0 1000000.0) (10 100000.0 1000000.0)))"
            );
            V(session, "(setq ePlLong1e6 (entlast))");

            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePlSmall '(0.0005 1e-9 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePlSmall '(0.0005 9e-7 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint ePlSmall '(0.0005 1e-6 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePl10 '(5.0 2e-10 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePl10 '(5.0 1e-9 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePl10 '(5.0 1e-8 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePl10 '(5.0 5e-7 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePl10 '(5.0 9.9e-7 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint ePl10 '(5.0 1e-6 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePlBulge '(5.0 -5.000000001 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePlBulge '(5.0 -5.0000009 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint ePlBulge '(5.0 -5.0000011 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePl100k '(50000.0 2e-10 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePl100k '(50000.0 5e-7 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint ePl100k '(50000.0 1e-6 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint ePl1e6 '(1000005.0 1000000.00000000005 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint ePl1e6 '(1000005.0 1000000.000001 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint ePl1e6 '(1000005.0 1000000.000014 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint ePlLong1e6 '(50000.0 1000000.000001 0.0))"));

            V(
                session,
                "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 8) (71 . 3) (72 . 8) (73 . 4) (74 . 0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (10 0.0 0.0 0.0) (10 3.0 0.0 0.0) (10 7.0 0.0 0.0) (10 10.0 0.0 0.0)))"
            );
            V(session, "(setq eSp10 (entlast))");
            V(
                session,
                "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 8) (71 . 3) (72 . 8) (73 . 4) (74 . 0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (10 1000000.0 1000000.0 0.0) (10 1000003.0 1000000.0 0.0) (10 1000007.0 1000000.0 0.0) (10 1000010.0 1000000.0 0.0)))"
            );
            V(session, "(setq eSp1e6 (entlast))");

            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint eSp10 '(5.0 1e-9 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint eSp10 '(5.0 9e-11 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eSp10 '(5.0 1e-6 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint eSp1e6 '(1000005.0 1000000.00000000005 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eSp1e6 '(1000005.0 1000000.000001 0.0))"));

            V(
                session,
                "(entmake '((0 . \"POLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDb2dPolyline\") (66 . 1) (70 . 0)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb2dVertex\") (10 0.0 0.0 0.0)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb2dVertex\") (10 10.0 0.0 0.0)))"
            );
            V(session, "(entmake '((0 . \"SEQEND\")))");
            V(session, "(setq eP20 (entlast))");
            V(
                session,
                "(entmake '((0 . \"POLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDb2dPolyline\") (66 . 1) (70 . 0)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb2dVertex\") (10 1000000.0 1000000.0 0.0)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb2dVertex\") (10 1000010.0 1000000.0 0.0)))"
            );
            V(session, "(entmake '((0 . \"SEQEND\")))");
            V(session, "(setq eP21e6 (entlast))");
            V(
                session,
                "(entmake '((0 . \"POLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDb3dPolyline\") (66 . 1) (70 . 8)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb3dPolylineVertex\") (10 0.0 0.0 0.0) (70 . 32)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb3dPolylineVertex\") (10 10.0 0.0 0.0) (70 . 32)))"
            );
            V(session, "(entmake '((0 . \"SEQEND\")))");
            V(session, "(setq eP30 (entlast))");
            V(
                session,
                "(entmake '((0 . \"POLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDb3dPolyline\") (66 . 1) (70 . 8)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb3dPolylineVertex\") (10 1000000.0 1000000.0 0.0) (70 . 32)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb3dPolylineVertex\") (10 1000010.0 1000000.0 0.0) (70 . 32)))"
            );
            V(session, "(entmake '((0 . \"SEQEND\")))");
            V(session, "(setq eP31e6 (entlast))");

            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint eP20 '(5.0 9e-11 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eP20 '(5.0 1.1e-10 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint eP21e6 '(1000005.0 1000000.00000000005 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eP21e6 '(1000005.0 1000000.0000000002 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint eP30 '(5.0 9e-11 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eP30 '(5.0 1.1e-10 0.0))"));
            Assert.Equal("0.5", V(session, "(vlax-curve-getParamAtPoint eP31e6 '(1000005.0 1000000.00000000005 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eP31e6 '(1000005.0 1000000.0000000002 0.0))"));

            V(
                session,
                "(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEntity\") (100 . \"AcDbEllipse\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0) (210 0.0 0.0 1.0) (40 . 0.5) (41 . 0.0) (42 . 6.283185307179586)))"
            );
            V(session, "(setq eE10 (entlast))");
            V(
                session,
                "(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEntity\") (100 . \"AcDbEllipse\") (10 0.0 0.0 0.0) (11 100000.0 0.0 0.0) (210 0.0 0.0 1.0) (40 . 0.5) (41 . 0.0) (42 . 6.283185307179586)))"
            );
            V(session, "(setq eE100k (entlast))");
            V(
                session,
                "(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEntity\") (100 . \"AcDbEllipse\") (10 1000000.0 1000000.0 0.0) (11 7.3 0.0 0.0) (210 0.0 0.0 1.0) (40 . 0.5) (41 . 0.0) (42 . 6.283185307179586)))"
            );
            V(session, "(setq eE1e6 (entlast))");

            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eE10 '(10.000000001 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eE10 '(10.00000001 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eE10 '(10.0000009 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eE10 '(10.0000011 0.0 0.0))"));
            Assert.Equal("1.5708", V(session, "(vlax-curve-getParamAtPoint eE10 '(0.0 5.0000009 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eE10 '(0.0 5.000001 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eE100k '(100000.000001 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eE100k '(100000.0000015 0.0 0.0))"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getParamAtPoint eE1e6 '(1000007.3000009 1000000.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eE1e6 '(1000007.300001 1000000.0 0.0))"));

            // Round-trip 50 getPointAtParam points back into getParamAtPoint at (1e6, 1e6) (AutoCAD 2021: 50/50)
            V(
                session,
                "(defun rt50 (e / s f i n ok p) (setq s (vlax-curve-getStartParam e) f (vlax-curve-getEndParam e) i 0 n 50 ok 0) (while (< i n) (setq p (vlax-curve-getPointAtParam e (+ s (* (- f s) (/ (+ i 0.5) n))))) (if (vlax-curve-getParamAtPoint e p) (setq ok (1+ ok))) (setq i (1+ i))) ok)"
            );
            V(session, "(entmake '((0 . \"CIRCLE\") (10 1000000.0 1000000.0 0.0) (40 . 7.3)))");
            Assert.Equal("50", V(session, "(rt50 (entlast))"));
            V(session, "(entmake '((0 . \"ARC\") (10 1000000.0 1000000.0 0.0) (40 . 7.3) (50 . 0.3) (51 . 2.9)))");
            Assert.Equal("50", V(session, "(rt50 (entlast))"));
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 3) (70 . 0) (10 1000000.0 1000000.0) (42 . 0.6) (10 1000010.0 1000000.0) (10 1000015.0 1000008.0)))"
            );
            Assert.Equal("50", V(session, "(rt50 (entlast))"));
            Assert.Equal("50", V(session, "(rt50 eE1e6)"));
            Assert.Equal("50", V(session, "(rt50 eSp1e6)"));
        }

        [Fact]
        public void Row7_CirclePeriodicWrap_HandlesNegativeAndOverTwoPiForAllFunctions()
        {
            CadCommandSession session = LoadedSession();
            V(session, "(entmake '((0 . \"CIRCLE\") (10 10.0 20.0 0.0) (40 . 5.0)))");
            V(session, "(setq eC (entlast))");

            // AutoCAD 2021 measured values for CIRCLE center (10,20,0) radius 5
            Assert.Equal("(12.7015 15.7926 0.0)", V(session, "(vlax-curve-getPointAtParam eC -1.0)"));
            Assert.Equal("(13.7695 16.7151 0.0)", V(session, "(vlax-curve-getPointAtParam eC -7.0)"));
            Assert.Equal("(13.7695 23.2849 0.0)", V(session, "(vlax-curve-getPointAtParam eC 7.0)"));
            Assert.Equal("-5.0", V(session, "(vlax-curve-getDistAtParam eC -1.0)"));
            Assert.Equal("-35.0", V(session, "(vlax-curve-getDistAtParam eC -7.0)"));
            Assert.Equal("35.0", V(session, "(vlax-curve-getDistAtParam eC 7.0)"));
            Assert.Equal("(14.9003 19.0067 0.0)", V(session, "(vlax-curve-getPointAtDist eC -1.0)"));
            Assert.Equal("(9.2725 15.0532 0.0)", V(session, "(vlax-curve-getPointAtDist eC -40.0)"));
            Assert.Equal("(9.2725 24.9468 0.0)", V(session, "(vlax-curve-getPointAtDist eC 40.0)"));
            Assert.Equal("6.08319", V(session, "(vlax-curve-getParamAtDist eC -1.0)"));
            Assert.Equal("4.56637", V(session, "(vlax-curve-getParamAtDist eC -40.0)"));
            Assert.Equal("1.71681", V(session, "(vlax-curve-getParamAtDist eC 40.0)"));
            Assert.Equal("(4.20735 2.70151 0.0)", V(session, "(vlax-curve-getFirstDeriv eC -1.0)"));
            Assert.Equal("(-3.28493 3.76951 0.0)", V(session, "(vlax-curve-getFirstDeriv eC 7.0)"));
            Assert.Equal("(-2.70151 4.20735 0.0)", V(session, "(vlax-curve-getSecondDeriv eC -1.0)"));
            Assert.Equal("(-3.76951 -3.28493 0.0)", V(session, "(vlax-curve-getSecondDeriv eC 7.0)"));
        }

        [Fact]
        public void Row7_FullEllipsePeriodicWrap_MatchesAutoCadForNegativeAndOverTwoPi()
        {
            CadCommandSession session = LoadedSession();
            V(
                session,
                "(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEntity\") (100 . \"AcDbEllipse\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0) (210 0.0 0.0 1.0) (40 . 0.5) (41 . 0.0) (42 . 6.283185307179586)))"
            );
            V(session, "(setq eEF (entlast))");

            // AutoCAD 2021 measured values for full ELLIPSE a=10, b=5
            Assert.Equal("(8.77583 -2.39713 0.0)", V(session, "(vlax-curve-getPointAtParam eEF -0.5)"));
            Assert.Equal("(7.53902 -3.28493 0.0)", V(session, "(vlax-curve-getPointAtParam eEF -7.0)"));
            Assert.Equal("(7.53902 3.28493 0.0)", V(session, "(vlax-curve-getPointAtParam eEF 7.0)"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getDistAtParam eEF -0.5)"));
            Assert.Equal("48.4422", V(session, "(vlax-curve-getDistAtParam eEF 7.0)"));
            Assert.Equal("48.4422", V(session, "(vlax-curve-getDistAtParam eEF 13.0)"));
            Assert.Equal("(9.80793 -0.97525 0.0)", V(session, "(vlax-curve-getPointAtDist eEF -1.0)"));
            Assert.Equal("(6.91686 -3.61099 0.0)", V(session, "(vlax-curve-getPointAtDist eEF -5.0)"));
            Assert.Equal("(0.552731 -4.99236 0.0)", V(session, "(vlax-curve-getPointAtDist eEF -60.0)"));
            Assert.Equal("-0.196308", V(session, "(vlax-curve-getParamAtDist eEF -1.0)"));
            Assert.Equal("-0.806975", V(session, "(vlax-curve-getParamAtDist eEF -5.0)"));
            Assert.Equal("-1.5155", V(session, "(vlax-curve-getParamAtDist eEF -60.0)"));
            Assert.Equal("1.5155", V(session, "(vlax-curve-getParamAtDist eEF 60.0)"));
            Assert.Equal("0.551859", V(session, "(vlax-curve-getParamAtDist eEF 100.0)"));
            Assert.Equal("(4.79426 4.38791 0.0)", V(session, "(vlax-curve-getFirstDeriv eEF -0.5)"));
            Assert.Equal("(-6.56987 3.76951 0.0)", V(session, "(vlax-curve-getFirstDeriv eEF 7.0)"));
            Assert.Equal("(-8.77583 2.39713 0.0)", V(session, "(vlax-curve-getSecondDeriv eEF -0.5)"));
            Assert.Equal("(-7.53902 -3.28493 0.0)", V(session, "(vlax-curve-getSecondDeriv eEF 7.0)"));
        }

        [Fact]
        public void Row8_IsPeriodic_TrueForClosedLwPolylineAndPartialEllipse_FalseFor2dAnd3dPolyline()
        {
            CadCommandSession session = LoadedSession();
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 4) (70 . 1) (10 0.0 0.0) (10 10.0 0.0) (10 10.0 10.0) (10 0.0 10.0)))"
            );
            V(session, "(setq ePlCS (entlast))");
            V(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 1) (10 0.0 0.0) (42 . 1.0) (10 10.0 0.0) (42 . 1.0)))"
            );
            V(session, "(setq ePlCB (entlast))");
            V(
                session,
                "(entmake '((0 . \"POLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDb2dPolyline\") (66 . 1) (70 . 1)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb2dVertex\") (10 0.0 0.0 0.0)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb2dVertex\") (10 10.0 0.0 0.0)))"
            );
            V(
                session,
                "(entmake '((0 . \"VERTEX\") (100 . \"AcDbEntity\") (100 . \"AcDbVertex\") (100 . \"AcDb2dVertex\") (10 10.0 10.0 0.0)))"
            );
            V(session, "(entmake '((0 . \"SEQEND\")))");
            V(session, "(setq eP2C (entlast))");

            // AutoCAD 2021: closed LWPOLYLINE (straight & bulged) is periodic, out-of-range still nil; closed 2D POLYLINE is not periodic
            Assert.Equal("T", V(session, "(vlax-curve-isPeriodic ePlCS)"));
            Assert.Equal("T", V(session, "(vlax-curve-isPeriodic ePlCB)"));
            Assert.Equal("nil", V(session, "(vlax-curve-getPointAtParam ePlCS -0.5)"));
            Assert.Equal("nil", V(session, "(vlax-curve-getPointAtParam ePlCS 4.5)"));
            Assert.Equal("nil", V(session, "(vlax-curve-getDistAtParam ePlCB 2.5)"));
            Assert.Equal("nil", V(session, "(vlax-curve-isPeriodic eP2C)"));
        }

        [Fact]
        public void Row8_PartialEllipse_IsPeriodicAndEvaluatesOutOfRangeParametersAndDistances()
        {
            CadCommandSession session = LoadedSession();
            V(
                session,
                "(entmake '((0 . \"ELLIPSE\") (100 . \"AcDbEntity\") (100 . \"AcDbEllipse\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0) (210 0.0 0.0 1.0) (40 . 0.5) (41 . 0.5) (42 . 2.5)))"
            );
            V(session, "(setq eEP (entlast))");

            // AutoCAD 2021 measured values for partial ELLIPSE a=10, b=5, 41=0.5, 42=2.5
            Assert.Equal("T", V(session, "(vlax-curve-isPeriodic eEP)"));
            Assert.Equal("nil", V(session, "(vlax-curve-isClosed eEP)"));
            Assert.Equal("(10.0 0.0 0.0)", V(session, "(vlax-curve-getPointAtParam eEP 0.0)"));
            Assert.Equal("(8.77583 -2.39713 0.0)", V(session, "(vlax-curve-getPointAtParam eEP -0.5)"));
            Assert.Equal("(-9.89992 0.7056 0.0)", V(session, "(vlax-curve-getPointAtParam eEP 3.0)"));
            Assert.Equal("(0.0 5.0 0.0)", V(session, "(vlax-curve-getFirstDeriv eEP 0.0)"));
            Assert.Equal("(-10.0 0.0 0.0)", V(session, "(vlax-curve-getSecondDeriv eEP 0.0)"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getDistAtParam eEP 0.4)"));
            Assert.Equal("0.0", V(session, "(vlax-curve-getDistAtParam eEP 0.0)"));
            Assert.Equal("17.7076", V(session, "(vlax-curve-getDistAtParam eEP 3.0)"));
            Assert.Equal("(9.43893 1.65126 0.0)", V(session, "(vlax-curve-getPointAtDist eEP -1.0)"));
            Assert.Equal("(7.51103 3.30093 0.0)", V(session, "(vlax-curve-getPointAtDist eEP 50.0)"));
            Assert.Equal("0.336571", V(session, "(vlax-curve-getParamAtDist eEP -1.0)"));
            Assert.Equal("-0.413591", V(session, "(vlax-curve-getParamAtDist eEP -5.0)"));
            Assert.Equal("-2.10068", V(session, "(vlax-curve-getParamAtDist eEP -20.0)"));
            Assert.Equal("6.71334", V(session, "(vlax-curve-getParamAtDist eEP 48.0)"));
            Assert.Equal("0.721066", V(session, "(vlax-curve-getParamAtDist eEP 50.0)"));
        }

        [Fact]
        public void Row9_Line_AllowsOutOfRangeParamAtDistAndDerivatives()
        {
            CadCommandSession session = LoadedSession();
            V(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)))");
            V(session, "(setq eL (entlast))");
            V(session, "(entmake '((0 . \"LINE\") (10 1.0 2.0 0.0) (11 1.0 2.0 0.0)))");
            V(session, "(setq eL0 (entlast))");

            // AutoCAD 2021 measured values
            Assert.Equal("-1.0", V(session, "(vlax-curve-getParamAtDist eL -1.0)"));
            Assert.Equal("15.0", V(session, "(vlax-curve-getParamAtDist eL 15.0)"));
            Assert.Equal("(10.0 0.0 0.0)", V(session, "(vlax-curve-getFirstDeriv eL -1.0)"));
            Assert.Equal("(10.0 0.0 0.0)", V(session, "(vlax-curve-getFirstDeriv eL 15.0)"));
            Assert.Equal("(0.0 0.0 0.0)", V(session, "(vlax-curve-getSecondDeriv eL -1.0)"));
            Assert.Equal("(0.0 0.0 0.0)", V(session, "(vlax-curve-getSecondDeriv eL 15.0)"));

            Assert.Equal("-1.0", V(session, "(vlax-curve-getParamAtDist eL0 -1.0)"));
            Assert.Equal("5.0", V(session, "(vlax-curve-getParamAtDist eL0 5.0)"));
            Assert.Equal("(0.0 0.0 0.0)", V(session, "(vlax-curve-getFirstDeriv eL0 -1.0)"));
            Assert.Equal("(0.0 0.0 0.0)", V(session, "(vlax-curve-getSecondDeriv eL0 -1.0)"));
        }

        [Fact]
        public void Row9_Arc_AcceptsModTwoPiParametersAndLinearDistAndParamMapping()
        {
            CadCommandSession session = LoadedSession();
            V(session, "(entmake '((0 . \"ARC\") (10 0.0 0.0 0.0) (40 . 10.0) (50 . 5.0) (51 . 1.0)))");
            V(session, "(setq eArcW (entlast))");
            V(session, "(entmake '((0 . \"ARC\") (10 0.0 0.0 0.0) (40 . 10.0) (50 . 0.5) (51 . 1.5)))");
            V(session, "(setq eArcN (entlast))");

            // AutoCAD 2021 measured values for wrapping ARC (5.0..1.0) and normal ARC (0.5..1.5)
            Assert.Equal("(10.0 0.0 0.0)", V(session, "(vlax-curve-getPointAtParam eArcW 0.0)"));
            Assert.Equal("(8.77583 4.79426 0.0)", V(session, "(vlax-curve-getPointAtParam eArcW 0.5)"));
            Assert.Equal("(8.77583 -4.79426 0.0)", V(session, "(vlax-curve-getPointAtParam eArcW -0.5)"));
            Assert.Equal("nil", V(session, "(vlax-curve-getPointAtParam eArcW 1.5)"));
            Assert.Equal("nil", V(session, "(vlax-curve-getPointAtParam eArcW 4.5)"));
            Assert.Equal("(-4.79426 8.77583 0.0)", V(session, "(vlax-curve-getFirstDeriv eArcW 0.5)"));
            Assert.Equal("(-8.77583 -4.79426 0.0)", V(session, "(vlax-curve-getSecondDeriv eArcW 0.5)"));
            Assert.Equal("-45.0", V(session, "(vlax-curve-getDistAtParam eArcW 0.5)"));
            Assert.Equal("-55.0", V(session, "(vlax-curve-getDistAtParam eArcW -0.5)"));
            Assert.Equal("4.9", V(session, "(vlax-curve-getParamAtDist eArcW -1.0)"));
            Assert.Equal("8.0", V(session, "(vlax-curve-getParamAtDist eArcW 30.0)"));
            Assert.Equal("nil", V(session, "(vlax-curve-getPointAtDist eArcW -1.0)"));

            Assert.Equal("(8.77583 4.79426 0.0)", V(session, "(vlax-curve-getPointAtParam eArcN (+ 0.5 (* 2.0 pi)))"));
            Assert.Equal("(-4.79426 8.77583 0.0)", V(session, "(vlax-curve-getFirstDeriv eArcN (+ 0.5 (* 2.0 pi)))"));
            Assert.Equal("-3.0", V(session, "(vlax-curve-getDistAtParam eArcN 0.2)"));
            Assert.Equal("0.4", V(session, "(vlax-curve-getParamAtDist eArcN -1.0)"));
        }

        [Fact]
        public void Row9_XlineAndRay_HandleNegativeParametersAndAbsoluteDistances()
        {
            CadCommandSession session = LoadedSession();
            V(
                session,
                "(entmake '((0 . \"XLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbXline\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))"
            );
            V(session, "(setq eXl (entlast))");
            V(
                session,
                "(entmake '((0 . \"RAY\") (100 . \"AcDbEntity\") (100 . \"AcDbRay\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))"
            );
            V(session, "(setq eRay (entlast))");

            // AutoCAD 2021 measured values for XLINE
            Assert.Equal("5.0", V(session, "(vlax-curve-getDistAtParam eXl -5.0)"));
            Assert.Equal("5.0", V(session, "(vlax-curve-getDistAtPoint eXl '(-5.0 0.0 0.0))"));
            Assert.Equal("-5.0", V(session, "(vlax-curve-getParamAtPoint eXl '(-5.0 0.0 0.0))"));
            Assert.Equal("(-5.0 0.0 0.0)", V(session, "(vlax-curve-getPointAtDist eXl -5.0)"));
            Assert.Equal("-5.0", V(session, "(vlax-curve-getParamAtDist eXl -5.0)"));

            // AutoCAD 2021 measured values for RAY
            Assert.Equal("(-5.0 0.0 0.0)", V(session, "(vlax-curve-getPointAtParam eRay -5.0)"));
            Assert.Equal("5.0", V(session, "(vlax-curve-getDistAtParam eRay -5.0)"));
            Assert.Equal("(-5.0 0.0 0.0)", V(session, "(vlax-curve-getPointAtDist eRay -5.0)"));
            Assert.Equal("-5.0", V(session, "(vlax-curve-getParamAtDist eRay -5.0)"));
            Assert.Equal("(1.0 0.0 0.0)", V(session, "(vlax-curve-getFirstDeriv eRay -5.0)"));
            Assert.Equal("(0.0 0.0 0.0)", V(session, "(vlax-curve-getSecondDeriv eRay -5.0)"));
            Assert.Equal("nil", V(session, "(vlax-curve-getParamAtPoint eRay '(-5.0 0.0 0.0))"));
            Assert.Equal("nil", V(session, "(vlax-curve-getDistAtPoint eRay '(-5.0 0.0 0.0))"));
        }

        [Fact]
        public void Row12_NonEntityObjects_SupportVlaxErasedReadWriteEnabledPredicates()
        {
            CadCommandSession session = LoadedSession();
            V(session, "(setq d (vlax-ename->vla-object (namedobjdict)))");

            Assert.Equal("nil", V(session, "(vlax-erased-p d)"));
            Assert.Equal("T", V(session, "(vlax-read-enabled-p d)"));
            Assert.Equal("T", V(session, "(vlax-write-enabled-p d)"));
            // HasHandle stays narrowed so vlax-ldata-* on a dictionary VLA-object keeps its previous refusal (unmeasured in accoreconsole)
            Assert.StartsWith(
                "; error: bad argument type: must be VLA-OBJECT/lentity or dictionary name:",
                V(session, "(vlax-ldata-put d \"vx69b\" 1)")
            );

            V(session, "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"hi\"))))");
            V(session, "(dictadd (namedobjdict) \"VX69B_XR\" xr)");
            V(session, "(setq oxr (vlax-ename->vla-object xr))");
            Assert.Equal("nil", V(session, "(vlax-erased-p oxr)"));
            Assert.Equal("T", V(session, "(vlax-read-enabled-p oxr)"));
            Assert.Equal("T", V(session, "(vlax-write-enabled-p oxr)"));

            V(session, "(entdel xr)");
            Assert.Equal("T", V(session, "(vlax-erased-p oxr)"));
            Assert.Equal("nil", V(session, "(vlax-read-enabled-p oxr)"));
            Assert.Equal("nil", V(session, "(vlax-write-enabled-p oxr)"));
        }

        [Fact]
        public void Row13_VlaUpdateOnAppAndSelectionSet_AndActiveSpaceReadWrite()
        {
            CadCommandSession session = LoadedSession();
            V(session, "(setq app (vlax-get-acad-object))");
            V(session, "(setq doc (vla-get-ActiveDocument app))");
            V(session, "(setq ss (vla-Add (vla-get-SelectionSets doc) \"VX69B_SS\"))");

            // AutoCAD 2021 COM interop & accoreconsole: Update on IAcadApplication/IAcadSelectionSet; ActiveSpace [RW], vla-put-ActiveSpace is SUBR
            Assert.Equal("T", V(session, "(vlax-method-applicable-p app 'Update)"));
            Assert.Equal("T", V(session, "(vlax-method-applicable-p ss 'Update)"));
            Assert.Equal("nil", V(session, "(vla-Update app)"));
            Assert.Equal("nil", V(session, "(vla-Update ss)"));

            Assert.Equal("SUBR", V(session, "(type vla-put-ActiveSpace)"));
            Assert.Equal("T", V(session, "(vlax-property-available-p doc 'ActiveSpace T)"));
            Assert.Equal("1", V(session, "(vla-get-ActiveSpace doc)"));

            // ours: runtime vla-put-ActiveSpace delegates to TILEMODE (unmeasured in headless accoreconsole) and refuses values outside 0/1
            Assert.Equal("nil", V(session, "(vla-put-ActiveSpace doc acPaperSpace)"));
            Assert.Equal("0", V(session, "(vla-get-ActiveSpace doc)"));
            Assert.Equal("0", V(session, "(getvar \"TILEMODE\")"));

            Assert.Equal("nil", V(session, "(vla-put-ActiveSpace doc acModelSpace)"));
            Assert.Equal("1", V(session, "(vla-get-ActiveSpace doc)"));
            Assert.Equal("1", V(session, "(getvar \"TILEMODE\")"));

            Assert.Equal("; error: Automation Error. Invalid argument", V(session, "(vla-put-ActiveSpace doc 2)"));
        }
    }
}
