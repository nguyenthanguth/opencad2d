using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The object snaps of circles, arcs and ellipses inside block references, as AutoCAD 2021 gives them in accoreconsole.
    /// The block holds a circle, an arc from 20 to 250 degrees or an ellipse about (3, 2), radius 6.
    /// </summary>
    public class BlockSnapFrameTests
    {
        private const string Circle = "(entmake (list '(0 . \"CIRCLE\") '(10 3.0 2.0 0.0) '(40 . 6.0)))";

        private const string Arc =
            "(entmake (list '(0 . \"ARC\") '(10 3.0 2.0 0.0) '(40 . 6.0) (cons 50 (/ (* 20.0 pi) 180.0)) (cons 51 (/ (* 250.0 pi) 180.0))))";

        private const string Ellipse =
            "(entmake (list '(0 . \"ELLIPSE\") '(100 . \"AcDbEntity\") '(100 . \"AcDbEllipse\") '(10 3.0 2.0 0.0) '(11 7.0 2.0 0.0) '(40 . 0.5) '(41 . 0.0) (cons 42 (* 2.0 pi))))";

        // The edge (-4,-3) to (6,-3) of bulge 0.6, its lowest point (1, -6).
        private const string Polyline =
            "(entmake (list '(0 . \"LWPOLYLINE\") '(100 . \"AcDbEntity\") '(100 . \"AcDbPolyline\") '(90 . 2) '(70 . 0) '(10 -4.0 -3.0) '(42 . 0.6) '(10 6.0 -3.0)))";

        private static string N(double value) => value.ToString("0.#########", CultureInfo.InvariantCulture);

        private static CadCommandSession Drawn()
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), "snap.dxf"));
            session.Feed("(setvar \"OSMODE\" 0)");
            return session;
        }

        private static void Block(CadCommandSession session, string name, string body) =>
            session.Feed(
                "(progn (entmake '((0 . \"BLOCK\") (2 . \""
                    + name
                    + "\") (70 . 0) (10 0.0 0.0 0.0))) "
                    + body
                    + " (entmake '((0 . \"ENDBLK\"))) (princ))"
            );

        private static string Insert(
            string name,
            double x,
            double y,
            double sx,
            double sy,
            double sz,
            double degrees,
            string normal = "0.0 0.0 1.0"
        ) =>
            "(entmake (list '(0 . \"INSERT\") '(2 . \""
            + name
            + "\") '(10 "
            + N(x)
            + " "
            + N(y)
            + " 0.0) '(41 . "
            + N(sx)
            + ") '(42 . "
            + N(sy)
            + ") '(43 . "
            + N(sz)
            + ") (cons 50 (/ (* "
            + N(degrees)
            + " pi) 180.0)) '(210 "
            + normal
            + ")))";

        // The point of the block through the reference: scaled, turned and moved.
        private static (double X, double Y) Placed(
            double x,
            double y,
            double atX,
            double atY,
            double sx,
            double sy,
            double degrees
        )
        {
            double c = Math.Cos(degrees * Math.PI / 180.0);
            double s = Math.Sin(degrees * Math.PI / 180.0);
            return (atX + c * sx * x - s * sy * y, atY + s * sx * x + c * sy * y);
        }

        private static (double X, double Y) OnCircle(double degrees) =>
            (3 + 6 * Math.Cos(degrees * Math.PI / 180.0), 2 + 6 * Math.Sin(degrees * Math.PI / 180.0));

        private static string Snap(CadCommandSession session, (double X, double Y) at, string mode)
        {
            // The point is typed in the current UCS, and the answer given back to the world.
            int before = session.History.Count;
            session.Feed(
                "(progn (command \"_.ZOOM\" \"_C\" (trans (list "
                    + N(at.X)
                    + " "
                    + N(at.Y)
                    + " 0.0) 0 1) 40) (setq r (osnap (trans (list "
                    + N(at.X)
                    + " "
                    + N(at.Y)
                    + " 0.0) 0 1) \""
                    + mode
                    + "\")) (princ (strcat \"\\n#S \" (if r (strcat (rtos (car (trans r 1 0)) 2 3) \" \" (rtos (cadr (trans r 1 0)) 2 3)) \"nil\"))) (princ))"
            );
            string line = session.History.Skip(before).Last(l => l.StartsWith("#S ", StringComparison.Ordinal));
            return line.Substring(3);
        }

        private static void Near((double X, double Y) expected, string got)
        {
            Assert.NotEqual("nil", got);
            double[] xy = got.Split(' ').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            Assert.True(
                Math.Abs(xy[0] - expected.X) <= 0.002 && Math.Abs(xy[1] - expected.Y) <= 0.002,
                "expected " + N(expected.X) + " " + N(expected.Y) + " got " + got
            );
        }

        private static void Ucs(CadCommandSession session, int degrees)
        {
            session.Feed("UCS");
            session.Feed("Z");
            session.Feed(degrees.ToString(CultureInfo.InvariantCulture));
        }

        // The angle of the block's circle the snap is at, for a pick near it: a turned reference takes the block's own axes
        // whatever the UCS, one not turned the UCS angle measured in the block.
        [Theory]
        [InlineData(1, 1, 1, 30, 0, 0)]
        [InlineData(1, 1, 1, 30, 20, 0)]
        [InlineData(1, 1, 1, 0, 0, 0)]
        [InlineData(1, 1, 1, 0, 20, 20)]
        [InlineData(2, 2, 2, 0, 20, 20)]
        [InlineData(1, -1, 1, 0, 20, 20)]
        [InlineData(-1, 1, 1, 0, 20, 0)]
        [InlineData(-1, -1, 1, 0, 20, 0)]
        [InlineData(-1, -1, -1, 0, 20, 20)]
        [InlineData(1, 1, -1, 0, 20, 0)]
        [InlineData(1, 1, 1, 90, 20, 0)]
        [InlineData(1, 1, 1, 180, 20, 0)]
        public void Qua_OfACircleInAReference_TakesTheBlocksAxesWhereItIsTurned(
            double sx,
            double sy,
            double sz,
            double turned,
            int ucs,
            double axis
        )
        {
            CadCommandSession session = Drawn();
            Block(session, "BC", Circle);
            session.Feed(Insert("BC", 100, 100, sx, sy, sz, turned));
            Ucs(session, ucs);

            for (int q = 0; q < 4; q++)
            {
                (double X, double Y) quadrant = OnCircle(axis + 90 * q);
                (double X, double Y) pick = OnCircle(axis + 90 * q + 7);
                Near(
                    Placed(quadrant.X, quadrant.Y, 100, 100, sx, sy, turned),
                    Snap(session, Placed(pick.X, pick.Y, 100, 100, sx, sy, turned), "_qua")
                );
            }
        }

        [Fact]
        public void Qua_OfNestedReferences_GoesByTheTurnOfBothTogether()
        {
            CadCommandSession session = Drawn();
            Block(session, "BC", Circle);
            Block(session, "IN", Insert("BC", 0, 0, 1, 1, 1, 30));
            session.Feed(Insert("IN", 100, 100, 1, 1, 1, -30));
            Block(session, "IN2", Insert("BC", 0, 0, 1, 1, 1, 30));
            session.Feed(Insert("IN2", 200, 100, 1, 1, 1, 10));
            Ucs(session, 20);

            (double X, double Y) quadrant = OnCircle(20);
            Near(
                (100 + quadrant.X, 100 + quadrant.Y),
                Snap(session, (100 + quadrant.X, 100 + quadrant.Y + 0.5), "_qua")
            );
            (double X, double Y) turned = Placed(OnCircle(0).X, OnCircle(0).Y, 200, 100, 1, 1, 40);
            Near(turned, Snap(session, Placed(OnCircle(8).X, OnCircle(8).Y, 200, 100, 1, 1, 40), "_qua"));
        }

        [Fact]
        public void Qua_OfACircleOfTheModelSpaceMirroredByItsNormal_TakesTheUcsAngleInItsOwnSystem()
        {
            CadCommandSession session = Drawn();
            session.Feed("(entmake '((0 . \"CIRCLE\") (10 -100.0 100.0 0.0) (40 . 6.0) (210 0.0 0.0 -1.0)))");
            Ucs(session, 20);

            // AutoCAD 2021: the centre at (100, 100), the quadrants at 160, 70, 250 and 340 degrees of the world.
            (double X, double Y) quadrant = (
                100 + 6 * Math.Cos(160 * Math.PI / 180),
                100 + 6 * Math.Sin(160 * Math.PI / 180)
            );
            Near(quadrant, Snap(session, (quadrant.X, quadrant.Y + 0.4), "_qua"));
        }

        [Fact]
        public void Qua_OfAnArcAndAPolylineArcInATurnedReference_TakesTheBlocksAxes()
        {
            CadCommandSession session = Drawn();
            Block(session, "BA", Arc);
            Block(session, "BP", Polyline);
            session.Feed(Insert("BA", 100, 100, 1, 1, 1, 30));
            session.Feed(Insert("BP", 200, 100, 1, 1, 1, 30));

            (double X, double Y) top = OnCircle(90);
            Near(
                Placed(top.X, top.Y, 100, 100, 1, 1, 30),
                Snap(session, Placed(OnCircle(97).X, OnCircle(97).Y, 100, 100, 1, 1, 30), "_qua")
            );
            Near(Placed(1, -6, 200, 100, 1, 1, 30), Snap(session, Placed(1, -6, 200, 100, 1, 1, 30), "_qua"));
        }

        // A circle drawn as an ellipse has its centre still: AutoCAD 2021 gives CEN and no QUA.
        [Theory]
        [InlineData(2, 1, 1, 30, "0.0 0.0 1.0")]
        [InlineData(-2, 0.7, 1, 40, "0.0 0.0 1.0")]
        [InlineData(1, 1, 1, 30, "0.3 0.2 0.932737905")]
        public void Cen_OfCurvesAReferenceDrawsAsEllipses_IsTheirCentrePlaced(
            double sx,
            double sy,
            double sz,
            double turned,
            string normal
        )
        {
            foreach (string body in new[] { Circle, Arc })
            {
                CadCommandSession session = Drawn();
                Block(session, "B", body);
                session.Feed(Insert("B", 0, 0, sx, sy, sz, turned, normal));
                var insert = (DxfBlockReference)session.Document.ModelSpace.Block.Single();
                GeometryHelper.Geometry.GeoPoint3 Seen(double degrees) =>
                    insert.BlockTransform.Transform(
                        new GeometryHelper.Geometry.GeoPoint3(OnCircle(degrees).X, OnCircle(degrees).Y, 0)
                    );
                GeometryHelper.Geometry.GeoPoint3 centre = insert.BlockTransform.Transform(
                    new GeometryHelper.Geometry.GeoPoint3(3, 2, 0)
                );

                Near((centre.X, centre.Y), Snap(session, (Seen(57).X, Seen(57).Y), "_cen"));
                Assert.Equal("nil", Snap(session, (Seen(57).X, Seen(57).Y), "_qua"));
            }
        }

        [Fact]
        public void Cen_OfAPolylineArcInAReferenceNotUniformlyScaled_IsItsArcsCentre()
        {
            CadCommandSession session = Drawn();
            Block(session, "BP", Polyline);
            session.Feed(Insert("BP", 100, 100, 2, 1, 1, 0));

            // The arc's centre is (1, -3 + r cos(half)) with half = 2 atan 0.6 and r = 5 / sin(half): (1, -0.3333).
            Near((102, 100 - 1.0 / 3.0), Snap(session, (102, 94), "_cen"));
            Assert.Equal("nil", Snap(session, (102, 94), "_qua"));
        }

        [Fact]
        public void Qua_OfAPolylineArcInATiltedReference_IsOnItsArc()
        {
            CadCommandSession session = Drawn();
            Block(session, "BP", Polyline);
            session.Feed(Insert("BP", 0, 0, 1, 1, 1, 30, "0.3 0.2 0.932737905"));
            var insert = (DxfBlockReference)session.Document.ModelSpace.Block.Single();
            GeometryHelper.Geometry.GeoPoint3 low = insert.BlockTransform.Transform(
                new GeometryHelper.Geometry.GeoPoint3(1, -6, 0)
            );

            Near((low.X, low.Y), Snap(session, (low.X, low.Y), "_qua"));
        }

        // AutoCAD 2021 gives the ellipse of a reference not uniformly scaled its centre alone.
        [Fact]
        public void Qua_OfAnEllipseInAReferenceNotUniformlyScaled_IsNone()
        {
            CadCommandSession session = Drawn();
            Block(session, "BE", Ellipse);
            session.Feed(Insert("BE", 100, 100, 2, 1, 1, 30));
            (double X, double Y) end = Placed(10, 4, 100, 100, 2, 1, 30);

            Assert.Equal("nil", Snap(session, end, "_qua"));
            Near(Placed(3, 2, 100, 100, 2, 1, 30), Snap(session, end, "_cen"));
        }

        [Fact]
        public void Cen_OfATiltedCircleOfTheModelSpace_IsItsCentre()
        {
            CadCommandSession session = Drawn();
            session.Feed("(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 6.0) (210 0.3 0.2 0.932737905)))");
            var circle = (DxfCircle)session.Document.ModelSpace.Block.Single();
            GeometryHelper.Geometry.GeoPoint3 on = circle.GetPointAtParameter(Math.PI / 4);

            Near((circle.Center.X, circle.Center.Y), Snap(session, (on.X, on.Y), "_cen"));
        }

        [Fact]
        public void Quadrants_AreKeptWithACopyOfTheDisplayMovedOrSaved()
        {
            CadCommandSession session = Drawn();
            Block(session, "BC", Circle);
            session.Feed(Insert("BC", 100, 100, 1, 1, 1, 30));
            (double X, double Y) quadrant = Placed(OnCircle(0).X, OnCircle(0).Y, 100, 100, 1, 1, 30);
            Near(quadrant, Snap(session, quadrant, "_qua"));

            Run(session, "MOVE", new[] { session.Document.ModelSpace.Block.Single().Handle }, Enter, "0,0", "50,0");
            Near((quadrant.X + 50, quadrant.Y), Snap(session, (quadrant.X + 50, quadrant.Y), "_qua"));

            foreach (string version in new[] { "AC1024", "AC1032" })
            {
                foreach (string extension in new[] { ".dxf", ".dwg" })
                {
                    string path = Path.Combine(Path.GetTempPath(), "c38-" + Guid.NewGuid().ToString("N") + extension);

                    try
                    {
                        session.Document.SaveAs(path, version, null);
                        CadCommandSession read = Session(CadDocument.Open(path));
                        read.Feed("(setvar \"OSMODE\" 0)");
                        Near((quadrant.X + 50, quadrant.Y), Snap(read, (quadrant.X + 50, quadrant.Y), "_qua"));
                        Assert.Empty(read.Document.Database.Audit(false).Repairs);
                    }
                    finally
                    {
                        File.Delete(path);
                    }
                }
            }
        }
    }
}
