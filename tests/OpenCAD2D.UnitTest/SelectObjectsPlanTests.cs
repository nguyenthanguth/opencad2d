using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Select objects of -HATCH takes objects as AutoCAD 2021's does (accoreconsole, 2026-12-27): what tilts or climbs in its
    /// plan, and open objects apart in height only where they were selected head to tail all round.
    /// </summary>
    public sealed class SelectObjectsPlanTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Add(CadDocument document, DxfEntity entity)
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity.Handle;
        }

        private static string Line(CadDocument d, double x1, double y1, double z1, double x2, double y2, double z2) =>
            Add(d, new DxfLine(new GeoPoint3(x1, y1, z1), new GeoPoint3(x2, y2, z2)));

        private static DxfHatch Hatched(CadDocument document, params string[] handles)
        {
            Run(Session(document), "-HATCH", "Properties", "SOLID", "Select objects", handles, Enter, Enter, Esc);
            return All<DxfHatch>(document.ModelSpace).SingleOrDefault();
        }

        private static DxfCircle Tilted(double z)
        {
            // A circle of radius 30 about (50, 50, z), its plane turned 30 degrees about the X axis.
            double lean = Math.PI / 6.0;
            var circle = new DxfCircle { Radius = 30.0, Normal = new GeoVector3(0.0, -Math.Sin(lean), Math.Cos(lean)) };
            circle.Center = new GeoPoint3(50.0, 50.0, z);
            return circle;
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(7.0)]
        public void ATiltedCircleIsHatchedAsTheEllipseItLooksLike(double z)
        {
            CadDocument document = Blank();
            DxfHatch hatch = Hatched(document, Add(document, Tilted(z)));

            Assert.NotNull(hatch);
            Assert.Equal(Math.PI * 30.0 * 30.0 * Math.Cos(Math.PI / 6.0), hatch.Area, 3);
            Assert.Equal(0.0, hatch.Elevation, 9);
            AssertReopens(document);
        }

        [Fact]
        public void AClimbing3dPolylineIsHatchedInPlan()
        {
            CadDocument document = Blank();
            var space = new DxfPolyline3d { Closed = true };
            document.Database.ModelSpace.AppendEntity(space);

            foreach (GeoPoint3 p in new[] { P3(0, 0, 0), P3(100, 0, 10), P3(100, 100, 30), P3(0, 100, 5) })
            {
                space.AppendVertex(new DxfPolylineVertex3d(p));
            }

            Assert.Equal(10000.0, Hatched(document, space.Handle).Area, 6);
        }

        [Fact]
        public void LinesThatMeetInSpaceWithoutLyingFlatAreHatched()
        {
            CadDocument d = Blank();
            DxfHatch hatch = Hatched(
                d,
                Line(d, 0, 0, 0, 100, 0, 7),
                Line(d, 100, 100, 0, 100, 0, 7),
                Line(d, 100, 100, 0, 0, 100, 7),
                Line(d, 0, 0, 0, 0, 100, 7)
            );

            Assert.Equal(10000.0, hatch.Area, 6);
        }

        // Four level lines round a square at heights 0, 5, 9 and 2.
        private static string[] Stepped(CadDocument d) =>
            new[]
            {
                Line(d, 0, 0, 0, 100, 0, 0),
                Line(d, 100, 0, 5, 100, 100, 5),
                Line(d, 100, 100, 9, 0, 100, 9),
                Line(d, 0, 100, 2, 0, 0, 2),
            };

        [Theory]
        [InlineData("0123", true)]
        [InlineData("1230", true)]
        [InlineData("3210", false)]
        [InlineData("0213", false)]
        public void LinesApartInHeightCloseOnlySelectedHeadToTail(string order, bool hatched)
        {
            CadDocument d = Blank();
            string[] lines = Stepped(d);
            DxfHatch hatch = Hatched(d, order.Select(i => lines[i - '0']).ToArray());

            Assert.Equal(hatched, hatch != null);
        }

        [Theory]
        [InlineData(5E-7, true)]
        [InlineData(2E-6, false)]
        public void AStepOfLessThanAMillionthIsJoinedOutOfOrder(double step, bool hatched)
        {
            CadDocument d = Blank();
            DxfHatch hatch = Hatched(
                d,
                Line(d, 0, 100, 0, 0, 0, 0),
                Line(d, 100, 100, step, 0, 100, 0),
                Line(d, 100, 0, 0, 100, 100, 0),
                Line(d, 0, 0, 0, 100, 0, 0)
            );

            Assert.Equal(hatched, hatch != null);
        }

        [Fact]
        public void A3dPolylineIsJoinedOverNoStep()
        {
            CadDocument d = Blank();
            var space = new DxfPolyline3d();
            d.Database.ModelSpace.AppendEntity(space);

            foreach (GeoPoint3 p in new[] { P3(0, 0, 0), P3(100, 0, 0), P3(50, 80, 0) })
            {
                space.AppendVertex(new DxfPolylineVertex3d(p));
            }

            Assert.Null(Hatched(d, space.Handle, Line(d, 50, 80, 5, 0, 0, 5)));
        }

        [Fact]
        public void ATiltedPolylineWithAnArcIsHatched()
        {
            // AutoCAD 2021: (0,0) (100,0) bulge .5, (100,80) (0,80) in a plane turned 30 degrees about X covers 7896.626.
            CadDocument d = Blank();
            double lean = Math.PI / 6.0;
            var polyline = new DxfPolyline(4)
            {
                Closed = true,
                Normal = new GeoVector3(0.0, -Math.Sin(lean), Math.Cos(lean)),
                Elevation = 4.0,
            };
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0, 0, 0);
            polyline.AddVertexAt(1, new GeoPoint2(100, 0), 0.5, 0, 0);
            polyline.AddVertexAt(2, new GeoPoint2(100, 80), 0, 0, 0);
            polyline.AddVertexAt(3, new GeoPoint2(0, 80), 0, 0, 0);

            Assert.Equal(7896.626, Hatched(d, Add(d, polyline)).Area, 2);
        }

        [Fact]
        public void TheHatchOfATiltedCircleFollowsItsMoveAndUndo()
        {
            CadDocument d = Blank();
            string circle = Add(d, Tilted(0.0));
            DxfHatch hatch = Hatched(d, circle);
            Assert.True(hatch.Associative);
            CadCommandSession session = Session(d);

            Run(session, "MOVE", new[] { circle }, Enter, "0,0", "10,20");
            Assert.Equal(60.0, Middle(d).X, 3);
            Assert.Equal(50.0, Middle(d).Y - 20.0, 3);

            Run(session, "U");
            Assert.Equal(50.0, Middle(d).X, 3);
        }

        private static GeoPoint3 P3(double x, double y, double z) => new GeoPoint3(x, y, z);

        private static GeoPoint3 Middle(CadDocument d)
        {
            GeoAabb3 box = All<DxfHatch>(d.ModelSpace).Single().GeometricExtents;
            return new GeoPoint3((box.Min.X + box.Max.X) / 2.0, (box.Min.Y + box.Max.Y) / 2.0, 0.0);
        }
    }
}
