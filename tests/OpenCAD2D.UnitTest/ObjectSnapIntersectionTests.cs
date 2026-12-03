using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The intersection snap crosses only the curves whose boxes (taken where they meet the aperture, grown by the point
    /// tolerance) meet, and gives what it gave when it crossed every pair: the same kind, point and handle.
    /// </summary>
    public class ObjectSnapIntersectionTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-3, 1E-5);

        private static PickIndex Index(params string[] entities)
        {
            CadDocument document = CadDocument.From(TestDrawings.Drawing(null, null, entities), "crossings.dxf");
            return document.GetPickIndex(document.ModelSpace);
        }

        private static CadSnapResult Intersection(PickIndex index, double x, double y, double aperture) =>
            new ObjectSnap(Tol) { Modes = CadSnapModes.Intersection }.Snap(index, P(x, y), aperture);

        private static string Describe(CadSnapResult result) =>
            result.Kind == CadSnapKind.None
                ? "None"
                : result.Kind
                    + "|"
                    + result.Point.X.ToString("F6", CultureInfo.InvariantCulture)
                    + "|"
                    + result.Point.Y.ToString("F6", CultureInfo.InvariantCulture)
                    + "|"
                    + result.Handle;

        [Fact]
        public void EightyScenesOfLinesCirclesArcsAndPolylines_GiveTheSnapsTheAllPairsSearchGave()
        {
            CadSnapModes everything =
                CadSnapModes.Endpoint
                | CadSnapModes.Midpoint
                | CadSnapModes.Center
                | CadSnapModes.Quadrant
                | CadSnapModes.Intersection;
            int at = 0;
            int crossings = 0;

            for (int s = 0; s < ObjectSnapIntersectionScenes.Count; s++)
            {
                ObjectSnapIntersectionScenes.Scene scene = ObjectSnapIntersectionScenes.Build(s);
                PickIndex index = Index(scene.Entities.ToArray());

                for (int c = 0; c < scene.Cursors.Count; c++)
                {
                    foreach (CadSnapModes modes in new[] { CadSnapModes.Intersection, everything })
                    {
                        if (modes != CadSnapModes.Intersection && c > 1)
                        {
                            continue;
                        }

                        CadSnapResult result = new ObjectSnap(Tol) { Modes = modes }.Snap(
                            index,
                            scene.Cursors[c],
                            scene.Aperture
                        );
                        string[] expected = ObjectSnapIntersectionGolden.Results[at].Split('|');
                        string where = "scene " + s + ", cursor " + c + ", modes " + modes;
                        Assert.True(
                            expected[0] == "None"
                                ? result.Kind == CadSnapKind.None
                                : result.Kind.ToString() == expected[0],
                            where + ": " + Describe(result) + " for " + ObjectSnapIntersectionGolden.Results[at]
                        );

                        if (expected[0] != "None")
                        {
                            Assert.Equal(expected[3], result.Handle);
                            Assert.True(
                                Math.Abs(result.Point.X - double.Parse(expected[1], CultureInfo.InvariantCulture))
                                    < 2E-6
                                    && Math.Abs(
                                        result.Point.Y - double.Parse(expected[2], CultureInfo.InvariantCulture)
                                    ) < 2E-6,
                                where + ": " + Describe(result) + " for " + ObjectSnapIntersectionGolden.Results[at]
                            );
                            crossings += result.Kind == CadSnapKind.Intersection ? 1 : 0;
                        }

                        at++;
                    }
                }
            }

            Assert.Equal(ObjectSnapIntersectionGolden.Results.Length, at);
            Assert.True(crossings > 300, "crossings " + crossings);
        }

        [Fact]
        public void AFanOfLinesAndACircle_GiveTheNearestCrossingOfThoseUnderTheAperture()
        {
            // Two level lines, 0 and 10 high, two upright ones at 20 and 70, and a circle of 25 about (45, 0), which cuts the
            // lower line at 20 and 70 as well.
            PickIndex index = Index(
                TestDrawings.Line(0, 0, 100, 0, handle: "A1"),
                TestDrawings.Line(0, 10, 100, 10, handle: "A2"),
                TestDrawings.Line(20, -10, 20, 50, handle: "B1"),
                TestDrawings.Line(70, -10, 70, 50, handle: "B2"),
                TestDrawings.Circle(45, 0, 25, handle: "C1")
            );

            CadSnapResult upper = Intersection(index, 21, 9, 3);
            Assert.Equal(CadSnapKind.Intersection, upper.Kind);
            Near(P(20, 10), upper.Point, 1E-9);
            Assert.Equal("A2", upper.Handle);

            CadSnapResult lower = Intersection(index, 69, 1, 3);
            Near(P(70, 0), lower.Point, 1E-9);
            Assert.Equal("A1", lower.Handle);

            CadSnapResult top = Intersection(index, 45.5, 25.5, 3);
            Assert.Equal(CadSnapKind.None, top.Kind);
        }

        [Fact]
        public void ALineEndingAShortWayFromAnother_CrossesItWithinThePointTolerance_AndNotBeyondIt()
        {
            // A level line from (0, 0) to (10, 0), and upright ones that end 0.0004 and 0.002 short of it, and 0.0004 past it.
            PickIndex index = Index(
                TestDrawings.Line(0, 0, 10, 0, handle: "L"),
                TestDrawings.Line(2, -5, 2, -0.0004, handle: "SHORT"),
                TestDrawings.Line(5, -5, 5, -0.002, handle: "FAR"),
                TestDrawings.Line(8, -5, 8, 0.0004, handle: "PAST")
            );

            Near(P(2, 0), Intersection(index, 2.2, 0.2, 1).Point, 1E-9);
            Assert.Equal(CadSnapKind.None, Intersection(index, 5.2, 0.2, 1).Kind);
            Near(P(8, 0), Intersection(index, 8.2, 0.2, 1).Point, 1E-9);
        }

        [Fact]
        public void ARayCrossesALineAheadOfItsBaseButNotBehindIt()
        {
            string ray = TestDrawings.Entity(
                "RAY",
                "0",
                256,
                "R1",
                100,
                "AcDbRay",
                10,
                0.0,
                20,
                0.0,
                30,
                0.0,
                11,
                1.0,
                21,
                0.0,
                31,
                0.0
            );
            PickIndex index = Index(
                ray,
                TestDrawings.Line(50, -5, 50, 5, handle: "A1"),
                TestDrawings.Line(-50, -5, -50, 5, handle: "A2")
            );

            CadSnapResult ahead = Intersection(index, 50.3, 0.2, 1);
            Near(P(50, 0), ahead.Point, 1E-9);
            Assert.Equal("A1", ahead.Handle);
            Assert.Equal(CadSnapKind.None, Intersection(index, -50.3, 0.2, 1).Kind);
        }

        [Fact]
        public void TwoCirclesTouching_MeetWhereTheyTouch_AndNotWhenTheyAreFurtherApartThanThePointTolerance()
        {
            PickIndex touching = Index(
                TestDrawings.Circle(0, 0, 10, handle: "A1"),
                TestDrawings.Circle(20, 0, 10, handle: "A2")
            );
            PickIndex apart = Index(
                TestDrawings.Circle(0, 0, 10, handle: "A1"),
                TestDrawings.Circle(20.002, 0, 10, handle: "A2")
            );

            Near(P(10, 0), Intersection(touching, 10.1, 0.1, 1).Point, 1E-9);
            Assert.Equal(CadSnapKind.None, Intersection(apart, 10.1, 0.1, 1).Kind);
        }
    }
}
