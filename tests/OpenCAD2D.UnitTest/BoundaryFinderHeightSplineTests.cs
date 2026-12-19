using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The areas HATCH and BOUNDARY find where a spline's control points (or fit points) stand at different heights, as
    /// AutoCAD 2021 finds them (accoreconsole, <c>-HATCH</c> with a pick point and Retain boundary on, 2026-12-19): the spline is
    /// projected onto the plane of the drawing, at the top level and in a block, and its curve cuts and closes areas as the
    /// spline of the same control points on the floor does. The cubic of the control points (20, -20, 0), (40, 40, 30), (80, 70, -30)
    /// and (70, 130, 0) across a square of 100 is crossed by the plan of its curve at (27.76, 0) and (70.93, 100); a spline
    /// through four fit points at different heights is the cubic AutoCAD fits in space (control points (24.28, 3.60, 19.02),
    /// (33.32, 53.54, 59.27), (93.32, 55.83, -58.70), (77.40, 106.47, -18.63)), not the one through the same points on the floor.
    /// </summary>
    public class BoundaryFinderHeightSplineTests
    {
        private static readonly DisplayBox View = new DisplayBox(-20, -20, 400, 400);
        private static readonly Tolerance Tol = Tolerance.Default;

        private static GeoPoint3 P3(double x, double y, double z) => new GeoPoint3(x, y, z);

        private static readonly double[] CubicKnots = { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 };

        private static DxfSpline Controls(GeoPoint3[] points, double[] knots, bool closed) =>
            new DxfSpline(3, false, closed, false, points, knots, null, 1E-10, 1E-9);

        /// <summary>The cubic of four control points across the square, at heights of 0, 30, -30 and 0, or on the floor.</summary>
        private static DxfSpline OpenControls(bool flat) =>
            Controls(
                new[] { P3(20, -20, 0), P3(40, 40, flat ? 0 : 30), P3(80, 70, flat ? 0 : -30), P3(70, 130, 0) },
                CubicKnots,
                false
            );

        private static readonly GeoPoint3[] FitThrough =
        {
            P3(20, -20, 0),
            P3(40, 40, 30),
            P3(80, 70, -30),
            P3(70, 130, 0),
        };

        /// <summary>A spline through the four fit points at different heights, the cubic AutoCAD fits through them in space.</summary>
        private static DxfSpline OpenFit()
        {
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(FitThrough, 3, 0.0);
            return spline;
        }

        /// <summary>The plan of that cubic, as AutoCAD 2021 gave its control points and knots (-HATCH took the spline from them).</summary>
        private static DxfSpline OpenFitPlan() =>
            Controls(
                new[]
                {
                    P3(20.0, -20.0, 0),
                    P3(24.2761, 3.60113, 0),
                    P3(33.3231, 53.5352, 0),
                    P3(93.3193, 55.8298, 0),
                    P3(77.3993, 106.466, 0),
                    P3(70.0, 130.0, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 70.0, 148.102, 215.926, 215.926, 215.926, 215.926 },
                false
            );

        /// <summary>A closed cubic round (30, 30) to (80, 80), its control points at different heights, or on the floor.</summary>
        private static DxfSpline ClosedControls(bool flat) =>
            Controls(
                new[]
                {
                    P3(30, 30, 0),
                    P3(80, 30, flat ? 0 : 12),
                    P3(80, 80, flat ? 0 : -7),
                    P3(30, 80, flat ? 0 : 5),
                    P3(30, 30, 0),
                },
                new[] { 0.0, 0.0, 0.0, 0.0, 0.5, 1.0, 1.0, 1.0, 1.0 },
                true
            );

        private static readonly GeoPoint3[] ClosedFitThrough =
        {
            P3(30, 30, 0),
            P3(70, 30, 25),
            P3(70, 70, -25),
            P3(30, 70, 10),
        };

        /// <summary>A closed spline through four fit points at different heights (the fit AutoCAD makes in space).</summary>
        private static DxfSpline ClosedFit()
        {
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(ClosedFitThrough, 3, 0.0) { Periodic = true };
            return spline;
        }

        /// <summary>
        /// The plan of that closed cubic as the library fits it in space (its control points with the heights taken off). The
        /// library's closed fit is not AutoCAD's own (AutoCAD 2021 gave the control point (37.65, 25.26, 12.89) where the library
        /// gives (38.90, 19.09, 2.24), and on the floor as well), which is no part of what the finder does with it.
        /// </summary>
        private static DxfSpline ClosedFitPlan()
        {
            GeoSpline3 curve = ClosedFit().ToGeoSpline3();
            return Controls(curve.ControlPoints.Select(p => P3(p.X, p.Y, 0)).ToArray(), curve.Knots.ToArray(), true);
        }

        /// <summary>The placings a kind of spline is drawn in. The plan of one of fit points in a block that stretches x and y but not z is not exactly the stretched plan (0.2 % of the area), which is the library's and no part of this.</summary>
        private static string[] Placements(string kind) =>
            kind == "fit points" ? new[] { "space", "block" } : new[] { "space", "block", "turned" };

        private static void Square(Action<DxfEntity> add)
        {
            GeoPoint3[] corners = { P3(0, 0, 0), P3(100, 0, 0), P3(100, 100, 0), P3(0, 100, 0) };

            for (int i = 0; i < 4; i++)
            {
                add(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }
        }

        private const double Degrees = 30.0;
        private const double Scale = 2.0;

        /// <summary>
        /// The drawing: the square of 100 and the spline in the space, in a block inserted at the origin, or in a block inserted at
        /// (100, 100) turned by 30 degrees and stretched by 2.
        /// </summary>
        private static CadDocument Draw(string placement, DxfEntity spline)
        {
            var db = new DxfDatabase("AC1027");

            if (placement == "space")
            {
                Square(e => db.ModelSpace.AppendEntity(e));
                db.ModelSpace.AppendEntity(spline);
            }
            else
            {
                var block = new DxfBlockTableRecord { Name = "BS" };
                db.BlockTable.Add(block);
                Square(e => block.AppendEntity(e));
                block.AppendEntity(spline);
                var insert = new DxfBlockReference(placement == "turned" ? P3(100, 100, 0) : P3(0, 0, 0), block);

                if (placement == "turned")
                {
                    insert.Rotation = Degrees * (Math.PI / 180.0);
                    insert.ScaleFactors = new GeoVector3(Scale, Scale, 1.0);
                }

                db.ModelSpace.AppendEntity(insert);
            }

            return CadDocument.From(db, "heights.dxf");
        }

        private static double Stretch(string placement) => placement == "turned" ? Scale * Scale : 1.0;

        /// <summary>Where a point of the block stands in the drawing.</summary>
        private static GeoPoint2 Placed(string placement, double x, double y)
        {
            if (placement != "turned")
            {
                return new GeoPoint2(x, y);
            }

            double a = Degrees * (Math.PI / 180.0);
            return new GeoPoint2(
                100 + Scale * (x * Math.Cos(a) - y * Math.Sin(a)),
                100 + Scale * (x * Math.Sin(a) + y * Math.Cos(a))
            );
        }

        /// <summary>Asserts that every spline a loop is made of lies on the floor, as the hatch and the boundary are made at elevation 0.</summary>
        private static CadBoundaryLoop OnTheFloor(CadBoundaryLoop loop)
        {
            IEnumerable<object> curves = (loop.Edges ?? new object[0]).Concat(new[] { loop.Curve });

            foreach (GeoSpline3 spline in curves.OfType<GeoSpline3>())
            {
                Assert.All(spline.ControlPoints, p => Assert.Equal(0.0, p.Z, 9));
            }

            return loop;
        }

        private static double PickArea(CadDocument document, GeoPoint2 at, bool viewed) =>
            OnTheFloor(
                Assert.Single(
                    CadBoundaryFinder.Find(document, document.ModelSpace, at, Tol, viewed ? View : (DisplayBox?)null)
                )
            ).Area;

        public static IEnumerable<object[]> OpenCases()
        {
            foreach (string kind in new[] { "control points", "fit points" })
            {
                foreach (string placement in Placements(kind))
                {
                    foreach (bool right in new[] { false, true })
                    {
                        foreach (bool viewed in new[] { false, true })
                        {
                            yield return new object[] { kind, placement, right, viewed };
                        }
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(OpenCases))]
        public void AnOpenSplineAtDifferentHeights_CutsTheSquareAsItsPlanDoes(
            string kind,
            string placement,
            bool right,
            bool viewed
        )
        {
            bool fit = kind == "fit points";
            CadDocument raised = Draw(placement, fit ? OpenFit() : OpenControls(false));
            CadDocument flat = Draw(placement, fit ? OpenFitPlan() : OpenControls(true));
            GeoPoint2 at = Placed(placement, right ? 90 : 10, 50);

            double expected = PickArea(flat, at, viewed);
            double actual = PickArea(raised, at, viewed);

            // The spline cuts the square into two, neither the whole of it.
            double whole = 10000.0 * Stretch(placement);
            Assert.InRange(expected, 0.2 * whole, 0.8 * whole);
            Assert.Equal(expected, actual, fit ? 0 : 3);
        }

        [Theory]
        [InlineData("space", false)]
        [InlineData("space", true)]
        [InlineData("block", false)]
        [InlineData("block", true)]
        public void AnOpenSplineAtDifferentHeights_FarFromTheSquare_LeavesItAlone(string placement, bool viewed)
        {
            DxfSpline far = OpenControls(false);
            far.TransformBy(GeoTransform3.Translation(new GeoVector3(200, 200, 0)));
            CadDocument document = Draw(placement, far);

            Assert.Equal(10000.0, PickArea(document, new GeoPoint2(50, 50), viewed), 3);
        }

        public static IEnumerable<object[]> ClosedCases()
        {
            foreach (string kind in new[] { "control points", "fit points" })
            {
                foreach (string placement in Placements(kind))
                {
                    foreach (bool viewed in new[] { false, true })
                    {
                        yield return new object[] { kind, placement, viewed };
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(ClosedCases))]
        public void AClosedSplineAtDifferentHeights_ClosesTheAreaItsPlanCloses(
            string kind,
            string placement,
            bool viewed
        )
        {
            bool fit = kind == "fit points";
            CadDocument raised = Draw(placement, fit ? ClosedFit() : ClosedControls(false));
            CadDocument flat = Draw(placement, fit ? ClosedFitPlan() : ClosedControls(true));
            GeoPoint2 at = Placed(placement, 55, 55);

            double expected = PickArea(flat, at, viewed);
            double actual = PickArea(raised, at, viewed);

            Assert.InRange(expected, 1000.0 * Stretch(placement), 5000.0 * Stretch(placement));
            Assert.Equal(expected, actual, fit ? 0 : 3);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AClosedSplineAtDifferentHeights_SelectedAlone_MakesTheLoopOfItsPlan(bool fit)
        {
            double[] areas = new double[2];

            for (int i = 0; i < 2; i++)
            {
                var db = new DxfDatabase("AC1027");
                DxfSpline spline =
                    i == 0
                        ? (fit ? ClosedFit() : ClosedControls(false))
                        : (fit ? ClosedFitPlan() : ClosedControls(true));
                db.ModelSpace.AppendEntity(spline);
                CadDocument document = CadDocument.From(db, "heights.dxf");

                CadBoundaryLoop loop = OnTheFloor(
                    Assert.Single(CadBoundaryFinder.FromObjects(document, new[] { spline.Handle }, Tol, out int passed))
                );
                Assert.Equal(0, passed);
                areas[i] = loop.Area;
            }

            Assert.InRange(areas[1], 1000.0, 5000.0);
            Assert.Equal(areas[1], areas[0], fit ? 0 : 3);
        }

        [Fact]
        public void AnOpenSplineAtDifferentHeightsAndALineBetweenItsEnds_SelectedTogether_MakeTheLoopOfTheirPlan()
        {
            double[] areas = new double[2];

            for (int i = 0; i < 2; i++)
            {
                var db = new DxfDatabase("AC1027");
                DxfSpline spline = OpenControls(i == 1);
                var chord = new DxfLine(P3(70, 130, 0), P3(20, -20, 0));
                db.ModelSpace.AppendEntity(spline);
                db.ModelSpace.AppendEntity(chord);
                CadDocument document = CadDocument.From(db, "heights.dxf");

                CadBoundaryLoop loop = OnTheFloor(
                    Assert.Single(
                        CadBoundaryFinder.FromObjects(document, new[] { spline.Handle, chord.Handle }, Tol, out _)
                    )
                );
                areas[i] = loop.Area;
            }

            Assert.True(areas[1] > 100.0);
            Assert.Equal(areas[1], areas[0], 3);
        }

        [Fact]
        public void ASplineWhoseControlPointsAreOnePointInThePlan_IsLeftOutAlone()
        {
            // Straight up: nothing of it to project. The square closes as it does without it.
            var db = new DxfDatabase("AC1027");
            Square(e => db.ModelSpace.AppendEntity(e));
            db.ModelSpace.AppendEntity(
                Controls(new[] { P3(50, 50, 0), P3(50, 50, 10), P3(50, 50, 20), P3(50, 50, 30) }, CubicKnots, false)
            );

            Assert.Equal(10000.0, PickArea(CadDocument.From(db, "heights.dxf"), new GeoPoint2(10, 50), false), 3);
        }
    }
}
