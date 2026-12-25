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
    /// Pictures of dimensions drawn again as AutoCAD 2021 writes them, read from its own blocks with accoreconsole: the points
    /// on Defpoints of an angle, the middle of a radius's words, the arrowheads, words turned by an angle of their own, and
    /// the heights of a dimension off the plane.
    /// </summary>
    public class DimensionPictureRedrawAcadTests
    {
        private static CadCommandSession Metric(Action<DxfDimStyleTableRecord> set = null)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = true;
            style.Dimatfit = 3;
            set?.Invoke(style);
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static DxfDimension Made(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static List<DxfEntity> Parts(DxfDimension dimension) =>
            dimension.DimBlock.Where(e => !e.IsErased).ToList();

        private static DxfDimension Redrawn(DxfDimension dimension)
        {
            Assert.True(CadDimensionPicture.Redraw(dimension));
            return dimension;
        }

        private static void Holds(IEnumerable<GeoPoint3> expected, IEnumerable<DxfEntity> parts)
        {
            List<GeoPoint3> found = parts.OfType<DxfDBPoint>().Select(p => p.Position).ToList();
            List<GeoPoint3> wanted = expected.ToList();
            Assert.Equal(wanted.Count, found.Count);
            Assert.All(wanted, point => Assert.Contains(found, f => f.DistanceTo(point) < 1E-6));
        }

        private static string Circle(CadCommandSession session, double radius)
        {
            Run(session, "CIRCLE", P(0, 0), radius.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return session.Document.ModelSpace.Block.OfType<DxfCircle>().Last().Handle;
        }

        [Fact]
        public void AThreePointAngleDrawnAgainHoldsItsVertexItsPointsAndItsArcPointOnDefpoints()
        {
            CadCommandSession session = Metric();
            Run(session, "DIMANGULAR", Enter, P(0, 0), P(40, 0), P(30, 30), P(25, 12));

            var angle = (DxfPoint3AngularDimension)Redrawn(Made(session));

            Holds(new[] { angle.CenterPoint, angle.XLine1Point, angle.XLine2Point, angle.ArcPoint }, Parts(angle));
        }

        [Fact]
        public void ATwoLineAngleDrawnAgainHoldsItsArcPointAndTheEndsOfBothLinesOnDefpoints()
        {
            CadCommandSession session = Metric();
            Run(session, "LINE", P(5, 0), P(40, 0), Enter);
            Run(session, "LINE", P(4, 4), P(30, 30), Enter);
            List<string> lines = session.Document.ModelSpace.Block.OfType<DxfLine>().Select(l => l.Handle).ToList();
            Run(session, "DIMANGULAR", new[] { lines[0] }, new[] { lines[1] }, P(25, 12));

            var angle = (DxfLineAngularDimension2)Redrawn(Made(session));

            Holds(
                new[] { angle.ArcPoint, angle.XLine1Start, angle.XLine1End, angle.XLine2Start, angle.XLine2End },
                Parts(angle)
            );
        }

        [Theory]
        [InlineData("DIMRADIUS")]
        [InlineData("DIMDIAMETER")]
        public void ARadiusAtItsDefaultPlaceDrawnAgainRecordsTheMiddleOfItsWords(string command)
        {
            CadCommandSession session = Metric();
            string circle = Circle(session, 2);
            Run(session, command, new[] { circle }, P(2.4, 0));
            DxfDimension dimension = Made(session);
            dimension.UsingDefaultTextPosition = true;

            Redrawn(dimension);

            DxfMText words = Parts(dimension).OfType<DxfMText>().Single();
            Assert.True(dimension.TextPosition.DistanceTo(words.Location) < 1E-9);
            Assert.True(dimension.UsingDefaultTextPosition);
        }

        [Fact]
        public void AnArrowheadOfAutoCADsOwnIsInsertedAsItsBlock()
        {
            CadCommandSession session = Metric();
            session.Document.Database.DimStyleTable["Standard"].Dimblk = CadArrowheads.Ensure(
                session.Document.Database,
                "Architectural tick"
            );
            StandardCurrent(session.Document.Database);

            Run(session, "DIMLINEAR", P(0, 0), P(60, 0), P(30, 10));

            List<DxfBlockReference> arrows = Parts(Made(session)).OfType<DxfBlockReference>().ToList();
            Assert.Equal(2, arrows.Count);
            Assert.All(arrows, a => Assert.Equal("_ArchTick", a.Name));
            Assert.All(arrows, a => Assert.Equal(2.5, a.ScaleFactors.X, 9));
        }

        [Fact]
        public void ARadiusTakesTheSecondArrowheadAndADiameterTheSecondAtThePointPicked()
        {
            CadCommandSession session = Metric();
            DxfDimStyleTableRecord style = session.Document.Database.DimStyleTable["Standard"];
            style.Dimsah = true;
            style.Dimblk1 = CadArrowheads.Ensure(session.Document.Database, "Dot");
            style.Dimblk2 = CadArrowheads.Ensure(session.Document.Database, "Open 30");
            StandardCurrent(session.Document.Database);
            string circle = Circle(session, 20);

            Run(session, "DIMRADIUS", new[] { circle }, P(30, 0));

            DxfBlockReference arrow = Assert.Single(Parts(Made(session)).OfType<DxfBlockReference>());
            Assert.Equal("_Open30", arrow.Name);
        }

        [Fact]
        public void WordsOfARadiusTurnedByAnAngleStandPastALandingAsLevelOnesDo()
        {
            // AutoCAD 2021: the landing is an arrowhead long, and the words stand level with it past its end.
            CadCommandSession session = Metric();
            string circle = Circle(session, 6);
            Run(session, "DIMRADIUS", new[] { circle }, "A", "30", P(2.78, -2.29));

            DxfDimension dimension = Made(session);
            DxfMText words = Parts(dimension).OfType<DxfMText>().Single();
            DxfLine landing = Assert.Single(Parts(dimension).OfType<DxfLine>(), l =>
                Math.Abs(l.StartPoint.Y - l.EndPoint.Y) < 1E-6
            );

            Assert.Equal(2.5, Math.Abs(landing.EndPoint.X - landing.StartPoint.X), 6);
            Assert.Equal(landing.StartPoint.Y, words.Location.Y, 6);
            Assert.Equal(Math.PI / 6, words.Rotation, 6);
        }

        [Fact]
        public void ADimensionOffThePlaneDrawnAgainKeepsItsHeights()
        {
            CadCommandSession session = Metric();
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            var dimension = (DxfRotatedDimension)Made(session);
            dimension.TransformBy(GeoTransform3.Translation(new GeoVector3(0, 0, 50)));

            Redrawn(dimension);

            Assert.Equal(50.0, dimension.DimLinePoint.Z, 9);
            Assert.Equal(50.0, dimension.TextPosition.Z, 9);
            Assert.Equal(50.0, dimension.XLine1Point.Z, 9);
            // The block places what it holds at the height of the words.
            Assert.All(Parts(dimension).OfType<DxfLine>(), l => Assert.Equal(0.0, l.StartPoint.Z, 9));
            Assert.All(Parts(dimension).OfType<DxfDBPoint>(), p => Assert.Equal(0.0, p.Position.Z, 9));
        }

        [Fact]
        public void ADimensionOfATiltedPlaneDrawnAgainKeepsItsPicture()
        {
            CadCommandSession session = Metric();
            Run(session, "DIMLINEAR", P(0, 0), P(100, 0), P(50, 20));
            var dimension = (DxfRotatedDimension)Made(session);
            List<double> before = Lengths(dimension);
            dimension.TransformBy(GeoTransform3.RotationX(Math.PI / 2));
            GeoPoint3 onLine = dimension.DimLinePoint;

            Redrawn(dimension);

            Assert.Equal(before, Lengths(dimension), new Within(1E-6));
            Assert.True(dimension.DimLinePoint.DistanceTo(onLine) < 1E-6);
        }

        private static List<double> Lengths(DxfDimension dimension) =>
            Parts(dimension)
                .OfType<DxfLine>()
                .Select(l => l.StartPoint.DistanceTo(l.EndPoint))
                .OrderBy(x => x)
                .ToList();

        private sealed class Within : IEqualityComparer<double>
        {
            private readonly double _slack;

            public Within(double slack) => _slack = slack;

            public bool Equals(double x, double y) => Math.Abs(x - y) <= _slack;

            public int GetHashCode(double obj) => 0;
        }
    }
}
