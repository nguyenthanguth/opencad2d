using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmake</c> of a spline of fit points and the flags of its group 70, as AutoCAD 2021 answered it in accoreconsole (R.47,
    /// psp2 probes, control points to 9 digits): the flags are taken for nothing. The spline is a clamped cubic through the
    /// points, closed where the last point is the first again and open where not, however bits 1, 2 and 2048 are set, and never
    /// periodic. Both tangents (12 and 13) given at a closed one are its seam tangents, none gives AutoCAD's bent-no-more seam.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispFitSplineFlagsTests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private const string Square4 = "(11 30 30 0) (11 70 30 0) (11 70 70 0) (11 30 70 0)";
        private const string Square5 = Square4 + " (11 30 30 0)";
        private const string Seam = "(12 0.707106781187 -0.707106781187 0.0) (13 0.707106781187 -0.707106781187 0.0)";

        private static DxfSpline Make(string groups, int flags, int count)
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            string made = session
                .Lisp.Run(
                    $"(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . {flags}) (71 . 3) (74 . {count}) {groups}))"
                )
                .Output;
            Assert.NotEqual("nil", made);
            return session.Document.Database.ModelSpace.OfType<DxfSpline>().Single();
        }

        private static void IsClampedCubic(DxfSpline spline, bool closed, double[] knots, double[][] controlPoints)
        {
            Assert.Equal(closed, spline.Closed);
            Assert.False(spline.IsPeriodic);
            Assert.Equal(3, spline.Degree);
            Assert.Equal(knots.Length, spline.Knots.Count);

            for (int i = 0; i < knots.Length; i++)
            {
                Assert.Equal(knots[i], spline.Knots[i], 6);
            }

            Assert.Equal(controlPoints.Length, spline.ControlPoints.Count);

            for (int i = 0; i < controlPoints.Length; i++)
            {
                Assert.Equal(controlPoints[i][0], spline.ControlPoints[i].X, 6);
                Assert.Equal(controlPoints[i][1], spline.ControlPoints[i].Y, 6);
                Assert.Equal(controlPoints[i][2], spline.ControlPoints[i].Z, 6);
            }
        }

        private static readonly double[] SquareClosedKnots = { 0, 0, 0, 0, 40, 80, 120, 160, 160, 160, 160 };
        private static readonly double[] SquareOpenKnots = { 0, 0, 0, 0, 40, 80, 120, 120, 120, 120 };

        // AutoCAD: entmake of 4 points, 70 1064 (a1064/m1064): the open cubic whatever the flags say.
        private static readonly double[][] SquareOpen =
        {
            new[] { 30.0, 30.0, 0.0 },
            new[] { 46.0, 25.555555556, 0.0 },
            new[] { 78.0, 16.666666667, 0.0 },
            new[] { 78.0, 83.333333333, 0.0 },
            new[] { 46.0, 74.444444444, 0.0 },
            new[] { 30.0, 70.0, 0.0 },
        };

        // AutoCAD: 5 points, the first again, no tangents (70 1065 written).
        private static readonly double[][] SquareClosedNoTangents =
        {
            new[] { 30.0, 30.0, 0.0 },
            new[] { 45.714285714, 25.714285714, 0.0 },
            new[] { 77.142857143, 17.142857143, 0.0 },
            new[] { 81.428571429, 81.428571429, 0.0 },
            new[] { 17.142857143, 77.142857143, 0.0 },
            new[] { 25.714285714, 45.714285714, 0.0 },
            new[] { 30.0, 30.0, 0.0 },
        };

        // AutoCAD: 5 points, the first again, both tangents (0.7071, -0.7071) (70 1067 written).
        private static readonly double[][] SquareClosedTangents =
        {
            new[] { 30.0, 30.0, 0.0 },
            new[] { 39.428090416, 20.571909584, 0.0 },
            new[] { 80.245104108, 19.754895892, 0.0 },
            new[] { 80.0, 80.0, 0.0 },
            new[] { 19.754895892, 80.245104108, 0.0 },
            new[] { 20.571909584, 39.428090416, 0.0 },
            new[] { 30.0, 30.0, 0.0 },
        };

        [Theory]
        [InlineData(1067)]
        [InlineData(1059)]
        [InlineData(1027)]
        [InlineData(3115)]
        [InlineData(1065)]
        [InlineData(1064)]
        [InlineData(1024)]
        [InlineData(0)]
        public void Entmake_FivePointsFirstAgainNoTangents_IsTheClosedClampedCubicWhateverTheFlags(int flags)
        {
            DxfSpline spline = Make(Square5, flags, 5);

            IsClampedCubic(spline, true, SquareClosedKnots, SquareClosedNoTangents);
            Assert.Equal(5, spline.NumFitPoints);
            Assert.False(spline.FitData.TangentsExist);
        }

        [Theory]
        [InlineData(1067)]
        [InlineData(3115)]
        [InlineData(1035)]
        [InlineData(1065)]
        public void Entmake_FivePointsFirstAgainAndBothTangents_IsTheClosedClampedCubicOfThoseTangents(int flags)
        {
            DxfSpline spline = Make(Square5 + " " + Seam, flags, 5);

            IsClampedCubic(spline, true, SquareClosedKnots, SquareClosedTangents);
            DxfFitData data = spline.FitData;
            Assert.True(data.TangentsExist);
            Assert.Equal(0.707107, data.StartTangent.X, 5);
            Assert.Equal(-0.707107, data.StartTangent.Y, 5);
            Assert.Equal(0.707107, data.EndTangent.X, 5);
            Assert.Equal(-0.707107, data.EndTangent.Y, 5);
        }

        [Theory]
        [InlineData(1067)]
        [InlineData(1065)]
        [InlineData(1035)]
        [InlineData(1027)]
        [InlineData(3115)]
        [InlineData(1033)]
        [InlineData(1)]
        public void Entmake_FourPointsWithTheClosedBitsSet_IsTheOpenCubicAsAutoCadMakesIt(int flags)
        {
            DxfSpline spline = Make(Square4, flags, 4);

            IsClampedCubic(spline, false, SquareOpenKnots, SquareOpen);
            Assert.Equal(4, spline.NumFitPoints);
        }

        [Fact]
        public void Entmake_FourPointsWithBothTangentsAndTheClosedBits_IsTheOpenCubicOfThoseEndTangents()
        {
            // AutoCAD (c1067_4_t): open, the tangents kept at its ends, the control points of the open fit.
            DxfSpline spline = Make(Square4 + " " + Seam, 1067, 4);

            IsClampedCubic(
                spline,
                false,
                SquareOpenKnots,
                new[]
                {
                    new[] { 30.0, 30.0, 0.0 },
                    new[] { 39.428090416, 20.571909584, 0.0 },
                    new[] { 77.676479084, 19.656854249, 0.0 },
                    new[] { 88.990187583, 80.343145751, 0.0 },
                    new[] { 20.571909584, 79.428090416, 0.0 },
                    new[] { 30.0, 70.0, 0.0 },
                }
            );
        }

        [Fact]
        public void Entmake_ClosedWithTheStartTangentOnly_FollowsItAtTheStartAndLeavesTheEndFree()
        {
            // AutoCAD (l1035_5_t0only, h_sq5_t0only_1067): 70 1065 written whatever the flags, only group 12 kept.
            DxfSpline spline = Make(Square5 + " (12 0.707106781187 -0.707106781187 0.0)", 1067, 5);

            IsClampedCubic(
                spline,
                true,
                SquareClosedKnots,
                new[]
                {
                    new[] { 30.0, 30.0, 0.0 },
                    new[] { 39.428090416, 20.571909584, 0.0 },
                    new[] { 80.059133312, 19.528495554, 0.0 },
                    new[] { 80.650897783, 80.792401186, 0.0 },
                    new[] { 17.337275554, 77.301899704, 0.0 },
                    new[] { 25.779091851, 45.767299901, 0.0 },
                    new[] { 30.0, 30.0, 0.0 },
                }
            );
        }

        [Fact]
        public void Entmake_ClosedIrregularRingWithTheSeamTangent_IsAutoCadsKnotsAndControlPoints()
        {
            // AutoCAD (i_chord_closed_t, 70 1067 in and out): chord knots 100, 136.0555, 240.4586, 303.7041.
            DxfSpline spline = Make(
                "(12 0.8 -0.6 0.0) (13 0.8 -0.6 0.0) (11 0 0 0) (11 100 0 0) (11 120 30 0) (11 20 60 0) (11 0 0 0)",
                1067,
                5
            );

            IsClampedCubic(
                spline,
                true,
                new[]
                {
                    0,
                    0,
                    0,
                    0,
                    100,
                    136.055512755,
                    240.458577844,
                    303.704131047,
                    303.704131047,
                    303.704131047,
                    303.704131047,
                },
                new[]
                {
                    new[] { 0.0, 0.0, 0.0 },
                    new[] { 26.666666667, -20.0, 0.0 },
                    new[] { 86.547559460, -23.364957082, 0.0 },
                    new[] { 144.316194769, 52.302050666, 0.0 },
                    new[] { 19.467052560, 98.915060174, 0.0 },
                    new[] { -16.865480854, 12.649110641, 0.0 },
                    new[] { 0.0, 0.0, 0.0 },
                }
            );
        }

        [Fact]
        public void Entmake_ClosedNonPlanarRingWithBit2AndTheSeamTangent_IsClampedAndNotPeriodic()
        {
            // AutoCAD (j_nonplanar_1059): 70 1059 in and out, tangent (0.6, 0, 0.8) at both ends.
            DxfSpline spline = Make(
                "(12 0.6 0.0 0.8) (13 0.6 0.0 0.8) (11 0 0 5) (11 40 10 -5) (11 70 50 20) (11 55 90 0) (11 0 0 5)",
                1059,
                5
            );

            IsClampedCubic(
                spline,
                true,
                new[]
                {
                    0,
                    0,
                    0,
                    0,
                    42.426406871,
                    98.328106309,
                    145.498011969,
                    251.091572379,
                    251.091572379,
                    251.091572379,
                    251.091572379,
                },
                new[]
                {
                    new[] { 0.0, 0.0, 5.0 },
                    new[] { 8.485281374, 0.0, 16.313708499 },
                    new[] { 49.916110650, 8.817044050, -27.368132479 },
                    new[] { 77.536104969, 40.869883029, 38.198785639 },
                    new[] { 53.872803899, 136.436365794, -20.101174944 },
                    new[] { -21.118712082, 0.0, -23.158282776 },
                    new[] { 0.0, 0.0, 5.0 },
                }
            );
        }

        [Fact]
        public void Entmake_TriangleRingOfFourPointsWithNoFlags_IsClosedBecauseTheLastPointIsTheFirst()
        {
            // AutoCAD (c_ABCA_0): 70 0 in, 1065 out, closed with 6 control points.
            DxfSpline spline = Make("(11 0 0 0) (11 60 0 0) (11 30 52 0) (11 0 0 0)", 0, 4);

            IsClampedCubic(
                spline,
                true,
                new[] { 0, 0, 0, 0, 60, 120.033324079, 180.066648158, 180.066648158, 180.066648158, 180.066648158 },
                new[]
                {
                    new[] { 0.0, 0.0, 0.0 },
                    new[] { 27.996447175, -6.927689119, 0.0 },
                    new[] { 84.004890787, -20.786915006, 0.0 },
                    new[] { 23.996000913, 83.201539914, 0.0 },
                    new[] { 7.998666971, 27.733846638, 0.0 },
                    new[] { 0.0, 0.0, 0.0 },
                }
            );
        }

        [Theory]
        [InlineData(
            "(72 . 8) (73 . 4) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (10 0.0 0.0 0.0) (10 10.0 50.0 0.0) (10 20.0 50.0 0.0) (10 30.0 0.0 0.0) "
        )]
        [InlineData("(10 0.0 0.0 0.0) (10 10.0 50.0 0.0) (10 20.0 50.0 0.0) (10 30.0 0.0 0.0) ")]
        public void Entmake_FitPointsWithControlPointsOfAnotherCurve_IsTheCubicThroughTheFitPoints(string stale)
        {
            // AutoCAD (stale_10_40, stale_10_no40): two fit points or more win over the control points and knots of the list.
            DxfSpline spline = Make(stale + Square4, 1064, 4);

            IsClampedCubic(spline, false, SquareOpenKnots, SquareOpen);
            Assert.Equal(4, spline.NumFitPoints);
        }

        [Theory]
        [InlineData(3115)]
        [InlineData(1064)]
        public void Entget_AfterEntmakeOfFitPointsWithOldControlPoints_ListsTheRefitKnotsAndControlPoints(int flags)
        {
            // AutoCAD (stale_10_40): the old 72, 73, 10 and 40 of the list are dropped, the cubic through the points is listed.
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            string made = session
                .Lisp.Run(
                    $"(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . {flags}) (71 . 3) (72 . 8) (73 . 4) (74 . 4) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (10 0.0 0.0 0.0) (10 10.0 50.0 0.0) (10 20.0 50.0 0.0) (10 30.0 0.0 0.0) {Square4}))"
                )
                .Output;
            Assert.NotEqual("nil", made);

            Assert.Equal(
                "(10 6 4)",
                session
                    .Lisp.Run(
                        "(list (cdr (assoc 72 (entget (entlast)))) (cdr (assoc 73 (entget (entlast)))) (cdr (assoc 74 (entget (entlast)))))"
                    )
                    .Output
            );
            Assert.Equal(
                "(30.0 30.0 0.0)",
                session
                    .Lisp.Run("(cdr (nth 0 (vl-remove-if-not '(lambda (g) (= (car g) 10)) (entget (entlast)))))")
                    .Output
            );
            Assert.Equal(
                "(78.0 83.3333 0.0)",
                session
                    .Lisp.Run("(cdr (nth 3 (vl-remove-if-not '(lambda (g) (= (car g) 10)) (entget (entlast)))))")
                    .Output
            );
            Assert.Equal(
                "(0.0 0.0 0.0 0.0 40.0 80.0 120.0 120.0 120.0 120.0)",
                session
                    .Lisp.Run("(mapcar 'cdr (vl-remove-if-not '(lambda (g) (= (car g) 40)) (entget (entlast))))")
                    .Output
            );
        }

        [Fact]
        public void Entget_AfterEntmakeOfFitPointsWithControlPointsAndNoKnots_ListsTheRefitCubic()
        {
            // AutoCAD (stale_10_no40): made, not nil; 6 control points, the second (46, 25.5556), 10 knots.
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            string made = session
                .Lisp.Run(
                    $"(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 1064) (71 . 3) (74 . 4) (10 0.0 0.0 0.0) (10 10.0 50.0 0.0) (10 20.0 50.0 0.0) (10 30.0 0.0 0.0) {Square4}))"
                )
                .Output;
            Assert.NotEqual("nil", made);

            Assert.Equal(
                "(10 6 4)",
                session.Lisp.Run("(mapcar '(lambda (c) (cdr (assoc c (entget (entlast))))) '(72 73 74))").Output
            );
            Assert.Equal(
                "(46.0 25.5556 0.0)",
                session
                    .Lisp.Run("(cdr (nth 1 (vl-remove-if-not '(lambda (g) (= (car g) 10)) (entget (entlast)))))")
                    .Output
            );
        }

        [Fact]
        public void Entmake_AutoCadsOwnClosedFitSplineList_KeepsItsClosedClampedCubic()
        {
            // The list AutoCAD gave for a closed fit spline (SPLINE with Close), with its control points, knots and tangents:
            // entmake of it again is the same spline, closed and not periodic.
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), null));
            string made = session
                .Lisp.Run(
                    "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 1067) (71 . 3) (72 . 11) (73 . 7) (74 . 5) (42 . 1.0e-09) (43 . 1.0e-10) (44 . 1.0e-10) (12 0.789352 -0.613941 0.0) (13 0.789352 -0.613941 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 40.0) (40 . 80.0) (40 . 120.0) (40 . 160.0) (40 . 160.0) (40 . 160.0) (40 . 160.0) (10 30.0 30.0 0.0) (10 40.5247 21.8141 0.0) (10 79.7751 19.2225 0.0) (10 80.0 80.0 0.0) (10 20.2249 80.7775 0.0) (10 19.4753 38.1859 0.0) (10 30.0 30.0 0.0) (11 30.0 30.0 0.0) (11 70.0 30.0 0.0) (11 70.0 70.0 0.0) (11 30.0 70.0 0.0) (11 30.0 30.0 0.0)))"
                )
                .Output;
            Assert.NotEqual("nil", made);
            DxfSpline spline = session.Document.Database.ModelSpace.OfType<DxfSpline>().Single();

            Assert.True(spline.Closed);
            Assert.False(spline.IsPeriodic);
            Assert.Equal(7, spline.ControlPoints.Count);
            Assert.Equal(5, spline.NumFitPoints);
            Assert.Equal(40.5247, spline.ControlPoints[1].X, 4);
            Assert.Equal(21.8141, spline.ControlPoints[1].Y, 4);
        }
    }
}
