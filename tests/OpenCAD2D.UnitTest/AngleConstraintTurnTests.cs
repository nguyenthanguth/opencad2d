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
    /// A lone angle constraint between two lines. The expected values are those of AutoCAD 2021's accoreconsole (DIMANGULAR,
    /// DIMCONSTRAINT Convert, then -PARAMETERS Edit): the first picked line stays, the second turns about the point where they cross
    /// and keeps its length. A drawing of AutoCAD's may keep the angle at another sector (135 for 45): it is read at that sector.
    /// Parked: OpenCAD2D's own DCANGULAR puts the lines in the order the angle runs, so with the second line picked first it
    /// turns the line the angle runs to.
    /// </summary>
    public sealed class AngleConstraintTurnTests
    {
        private static double[] Ends(DxfLine line) =>
            new[] { line.StartPoint.X, line.StartPoint.Y, line.EndPoint.X, line.EndPoint.Y };

        [Theory]
        // The two lines, the points picked on them in order, the angle typed, and where each line ends up.
        [InlineData("0,0", "100,0", "0,0", "70,70", 50, 0, 35, 35, "30", 0, 0, 100, 0, 0, 0, 85.7321, 49.4975)]
        [InlineData(
            "10,0",
            "100,0",
            "20,20",
            "70,70",
            50,
            0,
            35,
            35,
            "30",
            10,
            0,
            100,
            0,
            24.4949,
            14.1421,
            85.7321,
            49.4975
        )]
        [InlineData("0,0", "100,0", "0,0", "70,70", 50, 0, 35, 35, "100", 0, 0, 100, 0, 0, 0, -17.1903, 97.491)]
        public void ALoneAngleConstraint_TurnsTheSecondLine(
            string from1,
            string to1,
            string from2,
            string to2,
            double pickX,
            double pickY,
            double nextX,
            double nextY,
            string angle,
            double a,
            double b,
            double c,
            double d,
            double e,
            double f,
            double g,
            double h
        )
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", from1, to1, Enter);
            Run(session, "LINE", from2, to2, Enter);
            Run(session, "DCANGULAR", P(pickX, pickY), P(nextX, nextY), P(90, 20), Enter);

            Run(session, "-PARAMETERS", "E", "ang1", angle);

            DxfLine[] lines = All<DxfLine>(session.Document.ModelSpace).ToArray();
            double[] expected = { a, b, c, d, e, f, g, h };
            double[] found = Ends(lines[0]).Concat(Ends(lines[1])).ToArray();

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.InRange(found[i], expected[i] - 0.001, expected[i] + 0.001);
            }
        }

        // AutoCAD 2021 keeps the angle between the lines picked, whichever sector that is: DIMANGULAR picking the slanting line
        // first, Convert, gives ang1 = 45 from the slanting line clockwise to the flat one, and MOVE of both leaves them as they
        // are; ang1 = 30 keeps the line picked first and turns the flat one to (96.59, 25.88). The last row is a line drawn
        // toward the crossing, whose angle from the flat line is 135 by its direction.
        [Theory]
        [InlineData(0, 0, 70, 70, 0, 0, 100, 0, 96.5926, 25.8819)]
        [InlineData(70, 70, 0, 0, 0, 0, 100, 0, 96.5926, 25.8819)]
        [InlineData(0, 0, 100, 0, 70, 70, 0, 0, 0, 0)]
        public void AnAngleOfAnotherSector_StaysAsItIs_AndSolvesInIt(
            double x0,
            double y0,
            double x1,
            double y1,
            double u0,
            double v0,
            double u1,
            double v1,
            double turnedX,
            double turnedY
        )
        {
            CadDocument document = Blank();
            var first = new DxfLine(new GeoPoint3(x0, y0, 0), new GeoPoint3(x1, y1, 0));
            var second = new DxfLine(new GeoPoint3(u0, v0, 0), new GeoPoint3(u1, v1, 0));
            document.Database.ModelSpace.AppendEntity(first);
            document.Database.ModelSpace.AppendEntity(second);
            var set = new CadConstraintSet();
            set.Parameters.Add(new CadParameter("ang1", "45", 45.0, false));
            set.Dimensional.Add(
                new CadDimConstraint(
                    CadDimKind.Angular,
                    new[] { new CadRef(first.Handle, -1, CadPart.Whole), new CadRef(second.Handle, -1, CadPart.Whole) },
                    "ang1"
                )
            );
            var shapes = new Dictionary<string, CadShape>
            {
                [first.Handle] = new CadShape(first.Handle, CadShapeKind.Line, new[] { x0, y0, x1, y1 }),
                [second.Handle] = new CadShape(second.Handle, CadShapeKind.Line, new[] { u0, v0, u1, v1 }),
            };
            CadConstraintStore.Write(document.Database, document.Database.ModelSpace, set, shapes, document.FindEntity);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "MOVE", "ALL", Enter, "0,0", "10,10");

            Same(new[] { x0, y0, x1, y1, u0, v0, u1, v1 }.Select(v => v + 10).ToArray(), session);

            Run(session, "U");
            Run(session, "-PARAMETERS", "E", "ang1", "30");

            DxfLine[] lines = All<DxfLine>(document.ModelSpace).ToArray();
            Same(new[] { x0, y0, x1, y1 }.Concat(Ends(lines[1])).ToArray(), session);

            if (turnedX != 0.0)
            {
                // The second line turned about the crossing at (0, 0), its end away from it where AutoCAD puts it.
                Assert.Contains(new[] { lines[1].StartPoint, lines[1].EndPoint }, p =>
                    Math.Abs(p.X - turnedX) < 0.001 && Math.Abs(p.Y - turnedY) < 0.001
                );
            }
            else
            {
                // The line drawn toward the crossing turns to 30 degrees from the flat one and keeps its length.
                Assert.Contains(new[] { lines[1].StartPoint, lines[1].EndPoint }, p =>
                    Math.Abs(p.X - 85.7321) < 0.001 && Math.Abs(p.Y - 49.4975) < 0.001
                );
            }
        }

        // The same with an angle of three points (DIMANGULAR of a vertex and two ends, Convert): picked from the slanting end first,
        // AutoCAD 2021 keeps that line and turns the flat one to (96.59, 25.88).
        [Fact]
        public void AThreePointAngleOfAnotherSector_StaysAsItIs_AndSolvesInIt()
        {
            CadDocument document = Blank();
            var slanting = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(70, 70, 0));
            var flat = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            document.Database.ModelSpace.AppendEntity(slanting);
            document.Database.ModelSpace.AppendEntity(flat);
            var set = new CadConstraintSet();
            set.Parameters.Add(new CadParameter("ang1", "45", 45.0, false));
            set.Geometric.Add(
                new CadGeoConstraint(
                    CadGeoKind.Coincident,
                    new[] { new CadRef(slanting.Handle, -1, CadPart.Start), new CadRef(flat.Handle, -1, CadPart.Start) }
                )
            );
            set.Dimensional.Add(
                new CadDimConstraint(
                    CadDimKind.Angular,
                    new[]
                    {
                        new CadRef(slanting.Handle, -1, CadPart.Start),
                        new CadRef(slanting.Handle, -1, CadPart.End),
                        new CadRef(flat.Handle, -1, CadPart.End),
                    },
                    "ang1"
                )
            );
            var shapes = new Dictionary<string, CadShape>
            {
                [slanting.Handle] = new CadShape(slanting.Handle, CadShapeKind.Line, new[] { 0.0, 0.0, 70.0, 70.0 }),
                [flat.Handle] = new CadShape(flat.Handle, CadShapeKind.Line, new[] { 0.0, 0.0, 100.0, 0.0 }),
            };
            CadConstraintStore.Write(document.Database, document.Database.ModelSpace, set, shapes, document.FindEntity);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "MOVE", "ALL", Enter, "0,0", "10,10");

            Same(new[] { 10.0, 10, 80, 80, 10, 10, 110, 10 }, session);
        }

        private static void Same(double[] expected, CadCommandSession session)
        {
            double[] found = All<DxfLine>(session.Document.ModelSpace).SelectMany(Ends).ToArray();
            Assert.Equal(expected.Length, found.Length);

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.InRange(found[i], expected[i] - 0.001, expected[i] + 0.001);
            }
        }
    }
}
