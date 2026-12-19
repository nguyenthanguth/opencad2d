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
    /// A spline of fit points closed, as AutoCAD 2021 answered it in accoreconsole (to 12 digits): one clamped cubic through
    /// the points and the first again, closed and not periodic, the same unit tangent at both ends. SPLINE with Close takes
    /// the derivative at the start of the cubic through the first four points of the ring; SPLINEDIT Close takes the unit
    /// vector from the last point to the second.
    /// </summary>
    public class SplineClosedFitParityTests
    {
        private static GeoPoint3 P3(double x, double y, double z) => new GeoPoint3(x, y, z);

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfSpline OpenFitSpline(CadDocument document, params GeoPoint3[] points)
        {
            var spline = new DxfSpline();
            document.Database.ModelSpace.AppendEntity(spline);
            spline.FitData = new DxfFitData(points, 3, 0.0);
            return spline;
        }

        private static void Same(IReadOnlyList<GeoPoint3> expected, IReadOnlyList<GeoPoint3> actual)
        {
            Assert.Equal(expected.Count, actual.Count);

            for (int i = 0; i < expected.Count; i++)
            {
                Assert.Equal(expected[i].X, actual[i].X, 6);
                Assert.Equal(expected[i].Y, actual[i].Y, 6);
                Assert.Equal(expected[i].Z, actual[i].Z, 6);
            }
        }

        private static void IsAutoCadsClosedCubic(
            DxfSpline spline,
            GeoVector3 tangent,
            double[] knots,
            GeoPoint3[] controlPoints,
            int fitPoints
        )
        {
            Assert.True(spline.Closed);
            Assert.False(spline.IsPeriodic);
            Assert.True(spline.HasFitData);
            Assert.Equal(fitPoints, spline.NumFitPoints);
            DxfFitData data = spline.FitData;
            Assert.True(data.TangentsExist);
            Assert.Equal(tangent.X, data.StartTangent.X, 6);
            Assert.Equal(tangent.Y, data.StartTangent.Y, 6);
            Assert.Equal(tangent.Z, data.StartTangent.Z, 6);
            Assert.Equal(tangent.X, data.EndTangent.X, 6);
            Assert.Equal(tangent.Y, data.EndTangent.Y, 6);
            Assert.Equal(tangent.Z, data.EndTangent.Z, 6);
            Assert.Equal(knots.Length, spline.Knots.Count);

            for (int i = 0; i < knots.Length; i++)
            {
                Assert.Equal(knots[i], spline.Knots[i], 6);
            }

            Same(controlPoints, spline.ControlPoints);
        }

        private static readonly GeoPoint3[] Four =
        {
            P3(0.0, 0.0, 0.0),
            P3(100.0, 0.0, 0.0),
            P3(120.0, 30.0, 0.0),
            P3(20.0, 60.0, 0.0),
        };

        private static readonly double[] ChordKnots =
        {
            0.0,
            0.0,
            0.0,
            0.0,
            100.0,
            136.05551275464,
            240.458577843746,
            303.704131047113,
            303.704131047113,
            303.704131047113,
            303.704131047113,
        };

        private static readonly GeoPoint3[] CommandPoints =
        {
            P3(0.0, 0.0, 0.0),
            P3(29.900567048062, -14.733200647362, 0.0),
            P3(86.136444580615, -24.034507571009, 0.0),
            P3(144.412606291757, 52.459068535119, 0.0),
            P3(21.046488626073, 101.487363543998, 0.0),
            P3(-18.910779040491, 9.318094253986, 0.0),
            P3(0.0, 0.0, 0.0),
        };

        [Fact]
        public void SplineEdit_Close_OfAFitSpline_MakesTheClosedClampedCubicNotThePeriodicOne()
        {
            CadDocument document = Blank();
            DxfSpline spline = OpenFitSpline(document, Four);
            Start(document, "SPLINEDIT", new[] { spline.Handle }, "C");

            IsAutoCadsClosedCubic(
                spline,
                new GeoVector3(0.8, -0.6, 0.0),
                ChordKnots,
                new[]
                {
                    P3(0.0, 0.0, 0.0),
                    P3(26.666666666667, -20.0, 0.0),
                    P3(86.547559460136, -23.364957082139, 0.0),
                    P3(144.31619476857, 52.302050665667, 0.0),
                    P3(19.467052560375, 98.915060174293, 0.0),
                    P3(-16.865480854231, 12.649110640674, 0.0),
                    P3(0.0, 0.0, 0.0),
                },
                5
            );
        }

        [Fact]
        public void SplineEdit_Close_OfAFitSplineInSpace_TakesTheTangentFromTheLastPointToTheSecond()
        {
            CadDocument document = Blank();
            DxfSpline spline = OpenFitSpline(
                document,
                P3(30.0, 30.0, 0.0),
                P3(70.0, 30.0, 25.0),
                P3(70.0, 70.0, -25.0),
                P3(30.0, 70.0, 10.0)
            );
            Start(document, "SPLINEDIT", new[] { spline.Handle }, "C");

            IsAutoCadsClosedCubic(
                spline,
                new GeoVector3(0.6834861261734074, -0.6834861261734073, 0.2563072973150357),
                new[]
                {
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    47.169905660283,
                    111.201148034612,
                    164.351877098285,
                    205.582933354461,
                    205.582933354461,
                    205.582933354461,
                    205.582933354461,
                },
                new[]
                {
                    P3(30.0, 30.0, 0.0),
                    P3(40.746658697237, 19.253341302763, 4.029997011464),
                    P3(85.000036430337, 26.627665096281, 57.577991310918),
                    P3(82.311772019527, 74.411569005473, -64.181923325606),
                    P3(24.783672708292, 86.172316687183, 32.354077529018),
                    P3(20.606381693809, 39.393618306191, -3.522606864822),
                    P3(30.0, 30.0, 0.0),
                },
                5
            );
        }

        [Fact]
        public void SplineEdit_Close_UndoGivesTheOpenSplineBack_AndRedoTheClosedOneExactly()
        {
            CadDocument document = Blank();
            DxfSpline spline = OpenFitSpline(document, Four);
            List<GeoPoint3> openPoints = spline.ControlPoints.ToList();
            List<double> openKnots = spline.Knots.ToList();
            CadCommandSession session = Start(document, "SPLINEDIT", new[] { spline.Handle }, "C");
            Run(session, Enter);
            List<GeoPoint3> closedPoints = ((DxfSpline)document.FindEntity(spline.Handle)).ControlPoints.ToList();
            List<double> closedKnots = ((DxfSpline)document.FindEntity(spline.Handle)).Knots.ToList();
            Assert.Equal("SPLINEDIT", document.NextUndo.Name);

            document.Undo();
            var undone = (DxfSpline)document.FindEntity(spline.Handle);
            Assert.False(undone.Closed);
            Assert.Equal(openKnots, undone.Knots.ToList());
            Same(openPoints, undone.ControlPoints);

            document.Redo();
            var redone = (DxfSpline)document.FindEntity(spline.Handle);
            Assert.True(redone.Closed);
            Assert.False(redone.IsPeriodic);
            Assert.Equal(closedKnots, redone.Knots.ToList());

            for (int i = 0; i < closedPoints.Count; i++)
            {
                Assert.Equal(closedPoints[i].X, redone.ControlPoints[i].X);
                Assert.Equal(closedPoints[i].Y, redone.ControlPoints[i].Y);
                Assert.Equal(closedPoints[i].Z, redone.ControlPoints[i].Z);
            }
        }

        [Fact]
        public void Spline_Close_TakesTheCubicThroughTheFirstFourPointsForItsTangent()
        {
            CadDocument document = Blank();
            Start(document, "SPLINE", P(0, 0), P(100, 0), P(120, 30), P(20, 60), "C", Enter);
            DxfSpline spline = Assert.Single(All<DxfSpline>(document.ModelSpace));

            IsAutoCadsClosedCubic(
                spline,
                new GeoVector3(0.897017011441873, -0.44199601942086636, 0.0),
                ChordKnots,
                CommandPoints,
                5
            );
        }

        [Fact]
        public void Spline_Close_AndSplineEdit_GiveTwoDifferentSeamTangents()
        {
            CadDocument document = Blank();
            Start(document, "SPLINE", P(0, 0), P(100, 0), P(120, 30), P(20, 60), "C", Enter);
            DxfSpline command = Assert.Single(All<DxfSpline>(document.ModelSpace));
            DxfSpline edit = OpenFitSpline(document, Four);
            Start(document, "SPLINEDIT", new[] { edit.Handle }, "C");

            Assert.True(
                Math.Abs(command.FitData.StartTangent.X - edit.FitData.StartTangent.X) > 0.05,
                "SPLINE's seam tangent is the cubic's, SPLINEDIT's the chord from the last point to the second."
            );
        }
    }
}
