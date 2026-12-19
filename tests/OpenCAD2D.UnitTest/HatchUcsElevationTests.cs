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
    /// The height HATCH, -HATCH and BOUNDARY make the hatch and the boundary they keep at, as AutoCAD 2021 makes them
    /// (accoreconsole, <c>-HATCH</c> with Retain boundary on, 2026-12-19): in the plane of the construction plane, the UCS
    /// origin's Z plus <c>ELEVATION</c>, whatever the height of the objects that close the area (a square of lines at 0 or at 5
    /// under a UCS whose origin is (0, 0, 5): HATCH group 10 is (0 0 5), the retained LWPOLYLINE is at elevation 5; in the world
    /// UCS the square at 5 gives a hatch and a polyline at 0, <c>ELEVATION 3</c> gives 3 and UCS 5 with <c>ELEVATION 3</c> gives
    /// 8). A hatch made by Select objects, a hatch of <c>HPSEPARATE</c> and one that follows its objects keep that height.
    /// </summary>
    public sealed class HatchUcsElevationTests
    {
        private static readonly GeoVector3 Up = new GeoVector3(0, 0, 1);

        private static CadDocument Square(double height = 0.0, double side = 100.0)
        {
            var database = new DxfDatabase("AC1027");
            GeoPoint3[] corners =
            {
                new GeoPoint3(0, 0, height),
                new GeoPoint3(side, 0, height),
                new GeoPoint3(side, side, height),
                new GeoPoint3(0, side, height),
            };

            for (int i = 0; i < 4; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            return CadDocument.From(database, "square.dxf");
        }

        private static CadCommandSession Start(CadDocument document, double ucsHeight = 0.0, bool turned = false)
        {
            if (ucsHeight != 0.0 || turned)
            {
                document.Ucs.SetCurrent(
                    turned
                        ? new CadUcs(new GeoPoint3(0, 0, ucsHeight), GeoVector3.YAxis, -GeoVector3.XAxis)
                        : new CadUcs(new GeoPoint3(0, 0, ucsHeight), GeoVector3.XAxis, GeoVector3.YAxis)
                );
            }

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return session;
        }

        private static DxfHatch OnlyHatch(CadDocument document) => Assert.Single(All<DxfHatch>(document.ModelSpace));

        private static DxfPolyline OnlyPolyline(CadDocument document) =>
            Assert.Single(All<DxfPolyline>(document.ModelSpace));

        [Theory]
        [InlineData(0.0, 5.0, false)]
        [InlineData(5.0, 5.0, false)]
        [InlineData(0.0, 5.0, true)]
        public void PickPointUnderAUcsRaisedTo5_MakesTheHatchAndTheKeptPolylineAt5_WhateverTheHeightOfTheLines(
            double lineHeight,
            double ucsHeight,
            bool turned
        )
        {
            // e1, e2 and p7 of the probes: HATCH group 10 (0 0 5), group 210 (0 0 1), the retained LWPOLYLINE at 38 5.
            CadDocument document = Square(lineHeight);
            CadCommandSession session = Start(document, ucsHeight, turned);

            Run(session, "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);

            DxfHatch hatch = OnlyHatch(document);
            Assert.Equal(5.0, hatch.Elevation, 9);
            Assert.Equal(0.0, (hatch.Normal - Up).Length, 9);
            Assert.Equal(5.0, OnlyPolyline(document).Elevation, 9);
            Assert.Equal(10000.0, hatch.Area, 4);
            Assert.Same(OnlyPolyline(document), Assert.Single(hatch.GetAssociatedObjectsAt(0)));
        }

        [Fact]
        public void PickPointInTheWorldUcs_StaysAtNought_WhateverTheHeightOfTheLines()
        {
            // e3 of the probes: the square at 5 in the world UCS gives a hatch and a polyline at 0.
            CadDocument document = Square(5.0);
            CadCommandSession session = Start(document);

            Run(session, "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);

            Assert.Equal(0.0, OnlyHatch(document).Elevation, 9);
            Assert.Equal(0.0, OnlyPolyline(document).Elevation, 9);
        }

        [Theory]
        [InlineData(0.0, 3.0, 3.0)]
        [InlineData(5.0, 3.0, 8.0)]
        public void TheConstructionPlaneIsTheUcsHeightPlusElevation(double ucsHeight, double elevation, double expected)
        {
            // p1 and p2 of the probes: ELEVATION 3 gives 3 in the world UCS; UCS 5 with ELEVATION 3 gives 8.
            CadDocument document = Square(2.0);
            document.Database.Elevation = elevation;
            CadCommandSession session = Start(document, ucsHeight);

            Run(session, "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);

            Assert.Equal(expected, OnlyHatch(document).Elevation, 9);
            Assert.Equal(expected, OnlyPolyline(document).Elevation, 9);
        }

        [Fact]
        public void PickPointWithoutRetain_MakesTheHatchAt5UnderAUcsRaisedTo5()
        {
            // p5 of the probes.
            CadDocument document = Square();
            CadCommandSession session = Start(document, 5.0);

            Run(session, "-HATCH", P(50, 50), Enter);

            Assert.Equal(5.0, OnlyHatch(document).Elevation, 9);
            Assert.Empty(All<DxfPolyline>(document.ModelSpace));
        }

        [Theory]
        [InlineData(0.0, 5.0, 5.0)]
        [InlineData(5.0, 5.0, 5.0)]
        [InlineData(5.0, 0.0, 0.0)]
        public void SelectObjects_MakesTheHatchAtTheUcsPlane_WhateverTheHeightOfTheLines(
            double lineHeight,
            double ucsHeight,
            double expected
        )
        {
            // p3, p3b and p3c of the probes.
            CadDocument document = Square(lineHeight);
            CadCommandSession session = Start(document, ucsHeight);
            string[] handles = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();

            Run(session, "-HATCH", "S", handles, Enter, Enter);

            Assert.Equal(expected, OnlyHatch(document).Elevation, 9);
        }

        [Fact]
        public void SeparateHatches_AreEachMadeAtTheUcsPlane()
        {
            // p8 of the probes: HPSEPARATE with a square and a circle under UCS 5, both hatches at 5.
            CadDocument document = Square();
            document.Database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(300, 50, 0), Up, 30.0));
            CadCommandSession session = Start(document, 5.0);
            string[] handles = All<DxfLine>(document.ModelSpace)
                .Select(l => l.Handle)
                .Concat(All<DxfCircle>(document.ModelSpace).Select(c => c.Handle))
                .ToArray();

            Run(session, "-HATCH", "A", "H", "Y", Enter, "S", handles, Enter, Enter);

            List<DxfHatch> hatches = All<DxfHatch>(document.ModelSpace);
            Assert.Equal(2, hatches.Count);
            Assert.All(hatches, h => Assert.Equal(5.0, h.Elevation, 9));
        }

        [Fact]
        public void AnAssociativeHatch_KeepsItsHeightWhenItsBoundaryMoves_EvenInTheWorldUcsLater()
        {
            // q2 of the probes: made at UCS 5, the world UCS restored, the polyline's side moved: the hatch stays at 5.
            CadDocument document = Square();
            CadCommandSession session = Start(document, 5.0);
            Run(session, "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);
            DxfHatch hatch = OnlyHatch(document);
            DxfPolyline polyline = OnlyPolyline(document);
            Assert.Equal(5.0, hatch.Elevation, 9);

            document.Ucs.SetCurrent(CadUcs.World);
            session.Feed(
                "(setq e (entget (handent \""
                    + polyline.Handle
                    + "\"))) (entmod (subst '(10 150.0 100.0) '(10 100.0 100.0) (subst '(10 150.0 0.0) '(10 100.0 0.0) e)))"
            );

            Assert.True(hatch.Associative);
            Assert.Equal(5.0, hatch.Elevation, 9);
            Assert.Equal(15000.0, hatch.Area, 4);
        }

        [Fact]
        public void BoundaryTypedUnderAUcsRaisedTo5_MakesThePolylineAt5()
        {
            // The console's -BOUNDARY returns at once, so this follows -HATCH Retain (probe e1) through the same finder.
            CadDocument document = Square();
            CadCommandSession session = Start(document, 5.0);

            Run(session, "-BOUNDARY", P(50, 50), Enter);

            Assert.Equal(5.0, OnlyPolyline(document).Elevation, 9);
        }

        [Fact]
        public void BoundaryTypedAsARegionUnderAUcsRaisedTo5_MakesTheRegionInThePlaneOfTheUcs()
        {
            // Probe r2: HPBOUND 0 with Retain under UCS 5, the region exploded gives four lines at Z 5.
            CadDocument document = Square();
            CadCommandSession session = Start(document, 5.0);

            Run(session, "HPBOUND", "0", "-BOUNDARY", P(50, 50), Enter);

            DxfUnknownEntity region = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            DxfRegionShape shape = region.GetRegionShape();
            Assert.Equal(10000.0, shape.Area, 4);
            Assert.All(shape.Loops.SelectMany(l => l.Curves).OfType<DxfLine>(), line =>
            {
                Assert.Equal(5.0, line.StartPoint.Z, 9);
                Assert.Equal(5.0, line.EndPoint.Z, 9);
            });
        }

        [Fact]
        public void HatchRetainAsARegionUnderAUcsRaisedTo5_MakesTheRegionInThePlaneOfTheUcs()
        {
            // Probe r2: HPBOUND 0 with Retain under UCS 5, the region exploded gives four lines at Z 5.
            CadDocument document = Square();
            CadCommandSession session = Start(document, 5.0);

            Run(session, "HPBOUND", "0", "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);

            DxfUnknownEntity region = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Assert.All(region.GetRegionShape().Loops.SelectMany(l => l.Curves).OfType<DxfLine>(), line =>
                Assert.Equal(5.0, line.StartPoint.Z, 9)
            );
            Assert.Equal(5.0, OnlyHatch(document).Elevation, 9);
        }

        [Fact]
        public void DrawBoundaryUnderAUcsRaisedTo5_MakesTheHatchAndTheKeptPolylineAt5()
        {
            // Probe d1: -HATCH draW boundary, Retain Y, a square closed with C under UCS 5: HATCH 10 (0 0 5), LWPOLYLINE 38 5.
            CadDocument document = Blank();
            CadCommandSession session = Start(document, 5.0);

            Run(
                session,
                "-HATCH",
                "P",
                "SOLID",
                "W",
                "Y",
                P(0, 0),
                P(100, 0),
                P(100, 100),
                P(0, 100),
                "C",
                Enter,
                Enter
            );

            Assert.Equal(5.0, OnlyHatch(document).Elevation, 9);
            Assert.Equal(5.0, OnlyPolyline(document).Elevation, 9);
        }

        [Fact]
        public void TheKeptHeavyPolylineWithPlinetype0_IsAt5Too()
        {
            CadDocument document = Square();
            CadCommandSession session = Start(document, 5.0);

            Run(session, "PLINETYPE", "0", "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);

            Assert.Equal(5.0, Assert.Single(All<DxfPolyline2d>(document.ModelSpace)).Elevation, 9);
            Assert.Equal(5.0, OnlyHatch(document).Elevation, 9);
        }

        [Fact]
        public void AnEllipseKeptAsARegionUnderAUcsRaisedTo5_IsInThePlaneOfTheUcs()
        {
            // Probe r1: a whole ellipse retained gives "Polyline boundary could not be derived. Region created." and the hatch
            // at 5; the region exploded gives the ellipse at Z 5.
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                new DxfEllipse(new GeoPoint3(50, 50, 0), Up, new GeoVector3(40, 0, 0), 0.5, 0.0, 2.0 * Math.PI)
            );
            CadDocument document = CadDocument.From(database, "ellipse.dxf");
            CadCommandSession session = Start(document, 5.0);

            Run(session, "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);

            Assert.Equal(5.0, OnlyHatch(document).Elevation, 9);
            DxfUnknownEntity region = Assert.Single(document.ModelSpace.Block.OfType<DxfUnknownEntity>(), e =>
                e.DxfName == "REGION"
            );
            Assert.All(region.GetRegionShape().Loops.SelectMany(l => l.Curves).OfType<DxfEllipse>(), ellipse =>
                Assert.Equal(5.0, ellipse.Center.Z, 9)
            );
        }

        [Theory]
        [InlineData("a circle", false)]
        [InlineData("a circle", true)]
        [InlineData("an ellipse", false)]
        [InlineData("an ellipse", true)]
        public void ACircleOrAnEllipseUnderAUcsRaisedTo5_IsHatchedAt5WithItsLoopInThePlane(string kind, bool selected)
        {
            // The loop of an exact curve is held in the world: it moves up to the plane of the hatch with it.
            var database = new DxfDatabase("AC1027");
            DxfEntity shape =
                kind == "a circle"
                    ? new DxfCircle(new GeoPoint3(50, 50, 0), Up, 30.0)
                    : new DxfEllipse(new GeoPoint3(50, 50, 0), Up, new GeoVector3(40, 0, 0), 0.5, 0.0, 2.0 * Math.PI);
            database.ModelSpace.AppendEntity(shape);
            CadDocument document = CadDocument.From(database, "curve.dxf");
            CadCommandSession session = Start(document, 5.0);

            if (selected)
            {
                Run(session, "-HATCH", "S", new[] { shape.Handle }, Enter, Enter);
            }
            else
            {
                Run(session, "-HATCH", P(50, 50), Enter);
            }

            DxfHatch hatch = OnlyHatch(document);
            Assert.Equal(5.0, hatch.Elevation, 9);
            Assert.Equal(kind == "a circle" ? Math.PI * 900.0 : Math.PI * 40.0 * 20.0, hatch.Area, 1);
        }

        private static DxfEntity Ellipse(double x = 50.0) =>
            new DxfEllipse(new GeoPoint3(x, 50, 0), Up, new GeoVector3(40, 0, 0), 0.5, 0.0, 2.0 * Math.PI);

        private static DxfEntity ClosedSpline() =>
            new DxfSpline(
                3,
                false,
                true,
                false,
                new[]
                {
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100, 0, 0),
                    new GeoPoint3(100, 100, 0),
                    new GeoPoint3(0, 100, 0),
                    new GeoPoint3(0, 0, 0),
                },
                new double[] { 0, 0, 0, 0, 1, 2, 2, 2, 2 },
                null,
                1E-10,
                1E-10
            );

        private static void AssertFollowed(DxfHatch hatch, double area)
        {
            Assert.True(hatch.Associative);
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(5.0, hatch.Elevation, 9);
            Assert.Equal(area, hatch.Area, 2);
        }

        [Theory]
        [InlineData("ellipse", false)]
        [InlineData("ellipse", true)]
        [InlineData("spline", true)]
        public void AnAssociativeHatchOfAnExactCurveUnderAUcsRaisedTo5_FollowsItsObjectWhenItMoves(
            string kind,
            bool selected
        )
        {
            // The rebuilt loop of an ellipse or a spline is made on the floor and moves up with the plane of the hatch.
            var database = new DxfDatabase("AC1027");
            DxfEntity shape = kind == "ellipse" ? Ellipse() : ClosedSpline();
            database.ModelSpace.AppendEntity(shape);
            CadDocument document = CadDocument.From(database, "curve.dxf");
            CadCommandSession session = Start(document, 5.0);

            if (selected)
            {
                Run(session, "-HATCH", "S", new[] { shape.Handle }, Enter, Enter);
            }
            else
            {
                Run(session, "-HATCH", P(50, 50), Enter);
            }

            DxfHatch hatch = OnlyHatch(document);
            double area = hatch.Area;
            Assert.True(hatch.Associative);

            Run(session, "MOVE", new[] { shape.Handle }, Enter, P(0, 0), P(30, 0));

            AssertFollowed(OnlyHatch(document), area);
        }

        [Fact]
        public void AHatchWhoseElevationWasSetTo5Afterwards_FollowsAMovedEllipse()
        {
            // A hatch made at 0 whose height was then set in Properties or read from a file at 5.
            var database = new DxfDatabase("AC1027");
            DxfEntity shape = Ellipse();
            database.ModelSpace.AppendEntity(shape);
            CadDocument document = CadDocument.From(database, "curve.dxf");
            CadCommandSession session = Start(document);
            Run(session, "-HATCH", P(50, 50), Enter);
            DxfHatch hatch = OnlyHatch(document);
            double area = hatch.Area;
            hatch.Elevation = 5.0;

            Run(session, "MOVE", new[] { shape.Handle }, Enter, P(0, 0), P(30, 0));

            AssertFollowed(OnlyHatch(document), area);
        }

        private static CadDocument SquareAndEllipse(out DxfEntity ellipse)
        {
            CadDocument document = Square();
            ellipse = Ellipse(300);
            document.Database.ModelSpace.AppendEntity(ellipse);
            return document;
        }

        [Fact]
        public void HatchSetBoundaryOfAnEllipseOntoAHatchAt5_TakesTheEllipse()
        {
            CadDocument document = SquareAndEllipse(out DxfEntity ellipse);
            CadCommandSession session = Start(document, 5.0);
            Run(session, "-HATCH", P(50, 50), Enter);
            DxfHatch hatch = OnlyHatch(document);

            Run(session, "HATCHSETBOUNDARY", new[] { hatch.Handle }, new[] { ellipse.Handle }, Enter, Enter);

            hatch = OnlyHatch(document);
            Assert.Equal(1, hatch.NumberOfLoops);
            Assert.Equal(5.0, hatch.Elevation, 9);
            Assert.Equal(Math.PI * 40.0 * 20.0, hatch.Area, 2);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void HatchEditAddOfAnEllipseOntoAHatchAt5_TakesTheEllipse(bool selected)
        {
            CadDocument document = SquareAndEllipse(out DxfEntity ellipse);
            CadCommandSession session = Start(document, 5.0);
            Run(session, "-HATCH", P(50, 50), Enter);
            DxfHatch hatch = OnlyHatch(document);

            if (selected)
            {
                Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "AD", "S", new[] { ellipse.Handle }, Enter, Enter);
            }
            else
            {
                Run(session, "-HATCHEDIT", new[] { hatch.Handle }, "AD", P(300, 50), Enter);
            }

            hatch = OnlyHatch(document);
            Assert.Equal(2, hatch.NumberOfLoops);
            Assert.Equal(5.0, hatch.Elevation, 9);
            Assert.Equal(10000.0 + Math.PI * 40.0 * 20.0, hatch.Area, 2);
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(7.0)]
        public void DrawBoundaryWithItsFirstPointSnappedToAnObject_KeepsThePolylineAtTheHeightOfThatObject_AndTheHatchAt5(
            double objectHeight
        )
        {
            // Probe s1: under UCS 5 the first point snapped (END) to a line at 0 or at 7 gives the polyline at 0 or 7, as the first
            // point's height, while the hatch stands at 5; a second point snapped does not change it (probe s2).
            CadDocument document = Square(objectHeight);
            CadCommandSession session = Start(document, 5.0);
            string line = All<DxfLine>(document.ModelSpace)
                .First(l => l.StartPoint.X == 0 && l.StartPoint.Y == 0)
                .Handle;

            Run(session, "-HATCH", "P", "SOLID", "W", "Y");
            session.Feed(new CadSnapResult(CadSnapKind.Endpoint, new GeoPoint2(0, 0), line), false);
            Run(session, P(100, 0), P(100, 100), P(0, 100), "C", Enter, Enter);

            Assert.Equal(objectHeight, OnlyPolyline(document).Elevation, 9);
            Assert.Equal(5.0, OnlyHatch(document).Elevation, 9);
        }

        [Fact]
        public void UndoAndRedo_OfAHatchUnderAUcsRaisedTo5_TakeItBackAndPutItBackExactly()
        {
            CadDocument document = Square();
            CadCommandSession session = Start(document, 5.0);
            string before = document.Database.ToText();

            Run(session, "-HATCH", "A", "R", "Y", Enter, P(50, 50), Enter);
            string after = document.Database.ToText();
            Assert.NotEqual(before, after);

            document.Undo();
            Assert.Equal(before, document.Database.ToText());

            document.Redo();
            Assert.Equal(after, document.Database.ToText());
            Assert.Equal(5.0, OnlyHatch(document).Elevation, 9);
        }
    }
}
