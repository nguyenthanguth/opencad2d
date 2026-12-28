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

        // Line (-10,-3)-(-4,-3), the arc of bulge 0.6 to (6,-3), line to (6,5) and the arc of bulge -0.3 to (0,8).
        private const string Mixed =
            "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 5) (70 . 0) (10 -10.0 -3.0) (10 -4.0 -3.0) (42 . 0.6) (10 6.0 -3.0) (10 6.0 5.0) (42 . -0.3) (10 0.0 8.0)))";

        // AutoCAD 2021, the block at (1000, 0) scaled (2, 1, 1): END and MID of each segment, an arc's middle that of its angle.
        [Theory]
        [InlineData(986, -3, 980, -3, 986, -3)]
        [InlineData(1002, -6, 992, -3, 1002, -6)]
        [InlineData(1012, 2, 1012, 5, 1012, 1)]
        [InlineData(1005, 5.6, 1000, 8, 1005.1, 5.6)]
        public void EndAndMid_OfAPolylineInAReferenceNotUniformlyScaled_AreThoseOfItsSegments(
            double pickX,
            double pickY,
            double endX,
            double endY,
            double midX,
            double midY
        )
        {
            CadCommandSession session = Drawn();
            Block(session, "PM", Mixed);
            session.Feed(Insert("PM", 1000, 0, 2, 1, 1, 0));

            Near((endX, endY), Snap(session, (pickX, pickY), "_end"));
            Near((midX, midY), Snap(session, (pickX, pickY), "_mid"));
        }

        // AutoCAD 2021, the block at (1000, 200) scaled (2, 1, 1): the arc's ends and the image of the middle of its angle.
        [Theory]
        [InlineData(40, 1017.2763, 204.0521)]
        [InlineData(230, 1001.8958, 196.3618)]
        public void EndAndMid_OfAnArcInAReferenceNotUniformlyScaled_AreItsOwn(double at, double endX, double endY)
        {
            CadCommandSession session = Drawn();
            Block(session, "BA", Arc);
            session.Feed(Insert("BA", 1000, 200, 2, 1, 1, 0));
            (double X, double Y) pick = Placed(OnCircle(at).X, OnCircle(at).Y, 1000, 200, 2, 1, 0);

            Near((endX, endY), Snap(session, pick, "_end"));
            Near((997.5147, 206.2426), Snap(session, pick, "_mid"));
        }

        // AutoCAD 2021 gives a circle or an arc of a reference scaled (1, 1, 3), a circle still in plan, no QUA and no NEA.
        [Theory]
        [InlineData(Circle)]
        [InlineData(Arc)]
        public void QuaAndNea_OfACircleInAReferenceNotUniformlyScaled_AreNone(string body)
        {
            CadCommandSession session = Drawn();
            Block(session, "B", body);
            session.Feed(Insert("B", 100, 100, 1, 1, 3, 0));
            (double X, double Y) pick = Placed(OnCircle(57).X, OnCircle(57).Y, 100, 100, 1, 1, 0);

            Assert.Equal("nil", Snap(session, pick, "_qua"));
            Assert.Equal("nil", Snap(session, pick, "_nea"));
            Near((103, 102), Snap(session, pick, "_cen"));
        }

        // AutoCAD 2021 under a UCS turned 20: a reference turned by 1e-12 rad or by 4e-10 takes the block's axes, one turned
        // a whole turn or mirrored and turned a half turn (the sines 1E-16) the UCS; 3.141592654 is no half turn.
        [Theory]
        [InlineData("1e-12", 1, 0)]
        [InlineData("4e-10", 1, 0)]
        [InlineData("(* 2.0 pi)", 1, 20)]
        [InlineData("pi", -1, -20)]
        [InlineData("3.141592654", -1, 0)]
        public void Qua_GoesByTheUcs_OnlyWhereTheBlocksAxisIsTheDrawingsOwn(string turn, int sx, int axis)
        {
            CadCommandSession session = Drawn();
            Block(session, "BC", Circle);
            session.Feed(
                "(entmake (list '(0 . \"INSERT\") '(2 . \"BC\") '(10 100.0 100.0 0.0) '(41 . "
                    + N(sx)
                    + ") '(42 . 1.0) '(43 . 1.0) (cons 50 "
                    + turn
                    + ")))"
            );
            var insert = (DxfBlockReference)session.Document.ModelSpace.Block.Single();
            GeometryHelper.Geometry.GeoPoint3 centre = insert.BlockTransform.Transform(
                new GeometryHelper.Geometry.GeoPoint3(3, 2, 0)
            );
            Ucs(session, 20);
            double a = axis * Math.PI / 180;
            (double X, double Y) quadrant = (centre.X + 6 * Math.Cos(a), centre.Y + 6 * Math.Sin(a));

            Near(quadrant, Snap(session, (quadrant.X, quadrant.Y + 0.3), "_qua"));
        }

        // The centre of a circle drawn as an ellipse is read from its points: it takes no memory of its own.
        [Fact]
        public void Cen_OfACircleDrawnAsAnEllipse_KeepsNothingForIt()
        {
            CadCommandSession session = Drawn();
            Block(session, "BC", Circle);
            session.Feed(Insert("BC", 100, 100, 2, 1, 1, 30));
            DisplayList2 list = session.Document.GetPickIndex(session.Document.ModelSpace).List;

            Assert.All(list.Items, item => Assert.Null(item.SnapMeta));
            Near(Placed(3, 2, 100, 100, 2, 1, 30), Snap(session, Placed(9, 2, 100, 100, 2, 1, 30), "_cen"));
        }

        // The quadrants of MINSERT's items, of a block in REFEDIT and in the Block Editor are those of the reference's circle.
        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 1)]
        public void Qua_OfACircleOfAMinsertTurned_TakesTheBlocksAxes(int column, int row)
        {
            CadCommandSession session = Drawn();
            Block(session, "BC", Circle);
            session.Feed("(setvar \"INSUNITS\" 0)");
            Run(session, "MINSERT", "BC", "300,0", "1", "1", "30", "2", "2", "40", "50");
            (double X, double Y) at = Placed(50 * column, 40 * row, 300, 0, 1, 1, 30);
            (double X, double Y) quadrant = Placed(3, 8, at.X, at.Y, 1, 1, 30);
            Ucs(session, 20);

            Near(quadrant, Snap(session, Placed(2.5, 8, at.X, at.Y, 1, 1, 30), "_qua"));
        }

        // AutoCAD 2021 through a viewport twisted 30 degrees: the quadrants of model space, not those of the sheet.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Qua_ThroughATwistedViewport_IsThatOfModelSpace(bool inBlock)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var sheet = new DxfLayout { LayoutName = "L" };
            sheet.AddToLayoutDictionary(database, null);
            sheet.Initialize();
            var viewport = new DxfViewport
            {
                CenterPoint = new GeometryHelper.Geometry.GeoPoint3(120, 70, 0),
                Width = 200,
                Height = 100,
            };
            sheet.BlockTableRecord.AppendEntity(viewport);
            viewport.ViewCenter = new GeometryHelper.Geometry.GeoPoint2(0, 0);
            viewport.ViewHeight = 100;
            viewport.TwistAngle = Math.PI / 6;
            viewport.On = true;
            CadDocument document = CadDocument.From(database, "sheet.dxf");
            CadCommandSession session = Session(document);
            session.Feed("(setvar \"OSMODE\" 0)");

            if (inBlock)
            {
                Block(session, "BC", Circle);
                session.Feed(Insert("BC", 0, 0, 1, 1, 1, 90));
            }
            else
            {
                session.Feed("(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 10.0)))");
            }

            // The circle turned 90 with its block: its first quadrant, at the block's X, is at its top.
            var model = inBlock
                ? new GeometryHelper.Geometry.GeoPoint2(-2, 9)
                : new GeometryHelper.Geometry.GeoPoint2(10, 0);
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "L");
            session.SnapAperture = 1.0;
            GeometryHelper.Geometry.GeoPoint2 on = CadViewports.ToPaper(viewport, model);
            Run(session, "LINE");
            session.SnapOverride = CadSnapModes.Quadrant;

            Run(session, N(on.X + 0.3) + "," + N(on.Y + 0.2));

            Assert.Equal(on.X, session.LastPoint.X, 6);
            Assert.Equal(on.Y, session.LastPoint.Y, 6);
        }

        [Fact]
        public void Qua_OfABlocksCircleEditedInPlace_GoesByTheUcs()
        {
            CadCommandSession session = Drawn();
            Block(session, "BC", Circle);
            session.Feed(Insert("BC", 100, 100, 1, 1, 1, 30));
            (double X, double Y) centre = Placed(3, 2, 100, 100, 1, 1, 30);
            (double X, double Y) on = Placed(9, 2, 100, 100, 1, 1, 30);
            Run(session, "-REFEDIT", P(on.X, on.Y), "O", "A", "N");
            Assert.NotNull(session.Document.RefEdit);
            Ucs(session, 20);
            double a = 20 * Math.PI / 180;
            (double X, double Y) quadrant = (centre.X + 6 * Math.Cos(a), centre.Y + 6 * Math.Sin(a));

            Near(quadrant, Snap(session, (quadrant.X, quadrant.Y + 0.3), "_qua"));
        }

        // The cursor's snaps, which are not those of (osnap): a vertex, the middle of a segment and of an arc; no vertex of
        // the pieces an arc is drawn in.
        [Theory]
        [InlineData(1012.05, 5.05, CadSnapKind.Endpoint, 1012, 5)]
        [InlineData(1012.05, 1.05, CadSnapKind.Midpoint, 1012, 1)]
        [InlineData(1002.05, -6.05, CadSnapKind.Midpoint, 1002, -6)]
        [InlineData(992.05, -3.05, CadSnapKind.Endpoint, 992, -3)]
        public void TheCursor_OnAPolylineInAReferenceNotUniformlyScaled_TakesItsSegmentsPoints(
            double x,
            double y,
            CadSnapKind kind,
            double atX,
            double atY
        )
        {
            CadCommandSession session = Drawn();
            Block(session, "PM", Mixed);
            session.Feed(Insert("PM", 1000, 0, 2, 1, 1, 0));
            var snap = new ObjectSnap(new GeometryHelper.Tolerance(1E-6, 1E-6))
            {
                IsOn = true,
                Override = CadSnapModes.Endpoint | CadSnapModes.Midpoint,
            };
            PickIndex index = session.Document.GetPickIndex(session.Document.ModelSpace);

            CadSnapResult found = snap.SnapToObjects(
                index,
                new GeometryHelper.Geometry.GeoPoint2(x, y),
                0.2,
                null,
                null
            );

            Assert.Equal(kind, found.Kind);
            Assert.Equal(atX, found.Point.X, 6);
            Assert.Equal(atY, found.Point.Y, 6);

            // A point of the first arc that is neither its end nor its middle is none of the two.
            CadSnapResult inside = snap.SnapToObjects(
                index,
                new GeometryHelper.Geometry.GeoPoint2(1007.6, -5.2),
                0.2,
                null,
                null
            );
            Assert.True(inside == null || inside.Kind == CadSnapKind.None, inside?.Kind + " " + inside?.Point.X);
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
