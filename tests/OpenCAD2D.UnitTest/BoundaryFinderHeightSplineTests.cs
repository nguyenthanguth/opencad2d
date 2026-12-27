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

        private static readonly double[] RationalWeights = { 1.0, 2.0, 2.0, 1.0 };

        /// <summary>The cubic of four control points of weights 1, 2, 2 and 1, at heights of 0, 30, -30 and 0, or on the floor.</summary>
        private static DxfSpline RationalControls(bool flat) =>
            new DxfSpline(
                3,
                true,
                false,
                false,
                new[] { P3(20, -20, 0), P3(40, 40, flat ? 0 : 30), P3(80, 70, flat ? 0 : -30), P3(70, 130, 0) },
                CubicKnots,
                RationalWeights,
                1E-10,
                1E-9
            );

        /// <summary>
        /// The area left of a curve AutoCAD 2021 made the edge of its hatch from, bottom to top across the square, as the hatch
        /// gave it: its control points, knots and weights (accoreconsole, a pick at (10, 50)). The area to its right is the
        /// rest of the square of 100.
        /// </summary>
        private static double AutoCadLeft(GeoPoint2[] edge, double[] knots, double[] weights)
        {
            var curve = new GeoSpline2(3, edge, knots, weights);
            const int Steps = 4000;
            var outline = new List<GeoPoint2>();

            for (int i = 0; i <= Steps; i++)
            {
                outline.Add(curve.GetPointAtParameter((double)i / Steps));
            }

            outline.Add(new GeoPoint2(0, 100));
            outline.Add(new GeoPoint2(0, 0));
            double twice = 0.0;

            for (int i = 0; i < outline.Count; i++)
            {
                GeoPoint2 a = outline[i];
                GeoPoint2 b = outline[(i + 1) % outline.Count];
                twice += a.X * b.Y - b.X * a.Y;
            }

            return Math.Abs(twice) / 2.0;
        }

        /// <summary>What AutoCAD made of the spline of a kind: the area left of its curve in the square (hatch edge data of accoreconsole, 2026-12-19).</summary>
        private static double AutoCadArea(string kind)
        {
            switch (kind)
            {
                case "control points":
                    return AutoCadLeft(
                        new[]
                        {
                            new GeoPoint2(27.7627, 0),
                            new GeoPoint2(44.4101, 37.7236),
                            new GeoPoint2(66.852, 64.1543),
                            new GeoPoint2(70.9295, 100),
                        },
                        new[] { 0.11747, 0.11747, 0.11747, 0.11747, 0.818917, 0.818917, 0.818917, 0.818917 },
                        null
                    );
                case "rational control points":
                    return AutoCadLeft(
                        new[]
                        {
                            new GeoPoint2(27.3284, 0),
                            new GeoPoint2(43.7972, 40.6119),
                            new GeoPoint2(71.4103, 65.139),
                            new GeoPoint2(72.4637, 100),
                        },
                        new[] { 0.0685802, 0.0685802, 0.0685802, 0.0685802, 0.884251, 0.884251, 0.884251, 0.884251 },
                        new[] { 1.19163, 1.89542, 1.9339, 1.30705 }
                    );
                default:
                    return AutoCadLeft(
                        new[]
                        {
                            new GeoPoint2(23.8373, 0),
                            new GeoPoint2(27.3091, 16.2191),
                            new GeoPoint2(38.8866, 53.748),
                            new GeoPoint2(85.0748, 55.5145),
                            new GeoPoint2(81.5388, 87.9031),
                            new GeoPoint2(78.6899, 100),
                        },
                        new[] { 20.023, 20.023, 20.023, 20.023, 70.0, 148.102, 186.254, 186.254, 186.254, 186.254 },
                        null
                    );
            }
        }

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
            foreach (string kind in new[] { "control points", "rational control points", "fit points" })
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

        private static DxfSpline Open(string kind, bool flat) =>
            kind == "fit points" ? OpenFit()
            : kind == "rational control points" ? RationalControls(flat)
            : OpenControls(flat);

        [Theory]
        [MemberData(nameof(OpenCases))]
        public void AnOpenSplineAtDifferentHeights_CutsTheSquareAsAutoCADDoes(
            string kind,
            string placement,
            bool right,
            bool viewed
        )
        {
            GeoPoint2 at = Placed(placement, right ? 90 : 10, 50);
            double whole = 10000.0 * Stretch(placement);
            double left = AutoCadArea(kind) * Stretch(placement);

            double actual = PickArea(Draw(placement, Open(kind, false)), at, viewed);

            // The area AutoCAD's hatch edge closes (a spline of fit points to 0.5, as AutoCAD fits it, the others to 0.05).
            Assert.InRange(
                Math.Abs(actual - (right ? whole - left : left)),
                0.0,
                (kind == "fit points" ? 0.5 : 0.05) * Stretch(placement)
            );

            // And, but for the fit, the area of the same spline on the floor.
            if (kind != "fit points")
            {
                Assert.Equal(PickArea(Draw(placement, Open(kind, true)), at, viewed), actual, 3);
            }
        }

        public static IEnumerable<object[]> LeftOutCases()
        {
            foreach (
                string kind in new[]
                {
                    "a cubic in a tilted plane",
                    "a cubic in the vertical plane x = 50",
                    "a conic of three control points in a tilted plane",
                    "a degree-1 spline of three control points",
                }
            )
            {
                foreach (string placement in new[] { "space", "block" })
                {
                    foreach (bool viewed in new[] { false, true })
                    {
                        yield return new object[] { kind, placement, viewed };
                    }
                }
            }
        }

        private static DxfSpline Planar(string kind)
        {
            switch (kind)
            {
                case "a cubic in a tilted plane":
                    return Controls(
                        new[] { P3(20, -20, 30), P3(40, 40, 10), P3(80, 70, -30), P3(70, 130, -20) },
                        CubicKnots,
                        false
                    );
                case "a cubic in the vertical plane x = 50":
                    return Controls(
                        new[] { P3(50, -20, 0), P3(50, 40, 30), P3(50, 70, -30), P3(50, 130, 0) },
                        CubicKnots,
                        false
                    );
                case "a conic of three control points in a tilted plane":
                    return new DxfSpline(
                        2,
                        false,
                        false,
                        false,
                        new[] { P3(20, -20, 30), P3(40, 60, 10), P3(80, 70, -30) },
                        new[] { 0.0, 0.0, 0.0, 1.0, 1.0, 1.0 },
                        null,
                        1E-10,
                        1E-9
                    );
                default:
                    return new DxfSpline(
                        1,
                        false,
                        false,
                        false,
                        new[] { P3(30, -20, 0), P3(60, 60, 40), P3(80, 130, 10) },
                        new[] { 0.0, 0.0, 0.5, 1.0, 1.0 },
                        null,
                        1E-10,
                        1E-9
                    );
            }
        }

        [Theory]
        [MemberData(nameof(LeftOutCases))]
        public void ASplineOnAPlaneThatIsNotTheFloors_IsLeftOutAndTheSquareCloses(
            string kind,
            string placement,
            bool viewed
        )
        {
            // AutoCAD 2021 leaves out a planar spline off the floor's plane, as a circle in a tilted plane: the square closes whole.
            Assert.Equal(10000.0, PickArea(Draw(placement, Planar(kind)), new GeoPoint2(10, 50), viewed), 3);
        }

        [Theory]
        [InlineData("space", false)]
        [InlineData("space", true)]
        [InlineData("block", false)]
        [InlineData("block", true)]
        public void ADegree1SplineThatClimbsMoreThanALineMay_IsProjectedAndCutsTheSquare(string placement, bool viewed)
        {
            // AutoCAD 2021 takes a straight spline from (50, -10, 0) to (50, 110, 200) where the line is left out.
            CadDocument document = Draw(
                placement,
                new DxfSpline(
                    1,
                    false,
                    false,
                    false,
                    new[] { P3(50, -10, 0), P3(50, 110, 200) },
                    new[] { 0.0, 0.0, 1.0, 1.0 },
                    null,
                    1E-10,
                    1E-9
                )
            );

            Assert.Equal(5000.0, PickArea(document, new GeoPoint2(10, 50), viewed), 3);
            Assert.Equal(5000.0, PickArea(document, new GeoPoint2(90, 50), viewed), 3);
        }

        // AutoCAD 2021 (accoreconsole, -HATCH Select objects, 2026-12-27): the two close their area in plan where they are
        // selected head to tail, the chord running from the spline's end to its start, and not the chord run the other way,
        // their ends standing 30 and 20 apart in height, for a solid or gradient fill. FromObjects takes no fill, and for a
        // pattern, the default, AutoCAD does not mind the heights: they close either way round.
        [Theory]
        [InlineData(false, 1)]
        [InlineData(true, 1)]
        public void APlanarSplineOffTheFloorAndALineBetweenItsEnds_SelectedTogether_LoopOnlyHeadToTail(
            bool back,
            int made
        )
        {
            var db = new DxfDatabase("AC1027");
            DxfSpline spline = Planar("a cubic in a tilted plane");
            var chord = back
                ? new DxfLine(P3(20, -20, 0), P3(70, 130, 0))
                : new DxfLine(P3(70, 130, 0), P3(20, -20, 0));
            db.ModelSpace.AppendEntity(spline);
            db.ModelSpace.AppendEntity(chord);
            CadDocument document = CadDocument.From(db, "heights.dxf");

            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.FromObjects(
                document,
                new[] { spline.Handle, chord.Handle },
                Tol,
                out _
            );

            Assert.Equal(made, loops.Count);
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
