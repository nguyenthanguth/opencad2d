using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A dimension of a picked object at a height, as AutoCAD 2021 (accoreconsole, 2026-12-27, ELEVATION 5): the points on the
    /// object stand at the object's heights, the line and the words at the elevation.
    /// </summary>
    public sealed class DimensionObjectHeightAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession, string) Start(DxfEntity entity)
        {
            CadDocument document = Blank();
            document.Database.ModelSpace.AppendEntity(entity);
            CadCommandSession session = Run(Session(document), "ELEVATION", "5");
            return (document, session, entity.Handle);
        }

        private static T Made<T>(CadDocument document)
            where T : DxfDimension => document.ModelSpace.Block.OfType<T>().Last(d => !d.IsErased);

        [Theory]
        [InlineData("DIMLINEAR")]
        [InlineData("DIMALIGNED")]
        public void ALineFromSevenToNine_KeepsItsOriginsThere(string command)
        {
            (CadDocument document, CadCommandSession session, string line) = Start(
                new DxfLine(new GeoPoint3(0, 0, 7), new GeoPoint3(50, 0, 9))
            );
            Run(session, command, Enter, new[] { line }, P(20, 30));

            DxfDimension made = Made<DxfDimension>(document);
            (GeoPoint3 first, GeoPoint3 second) = made is DxfRotatedDimension rotated
                ? (rotated.XLine1Point, rotated.XLine2Point)
                : (((DxfAlignedDimension)made).XLine1Point, ((DxfAlignedDimension)made).XLine2Point);
            Assert.Equal(7.0, first.Z, 6);
            Assert.Equal(9.0, second.Z, 6);
            Assert.Equal(5.0, made.TextPosition.Z, 6);
        }

        [Theory]
        [InlineData("DIMLINEAR")]
        [InlineData("DIMALIGNED")]
        public void ACircleAtSeven_HasTheOriginsOfItsDiameterThere(string command)
        {
            (CadDocument document, CadCommandSession session, string circle) = Start(
                new DxfCircle(new GeoPoint3(100, 0, 7), GeoVector3.ZAxis, 10.0)
            );
            Run(session, command, Enter, new[] { circle }, P(100, 30));

            DxfDimension made = Made<DxfDimension>(document);
            (GeoPoint3 first, GeoPoint3 second) = made is DxfRotatedDimension rotated
                ? (rotated.XLine1Point, rotated.XLine2Point)
                : (((DxfAlignedDimension)made).XLine1Point, ((DxfAlignedDimension)made).XLine2Point);
            Assert.Equal(7.0, first.Z, 6);
            Assert.Equal(7.0, second.Z, 6);
            Assert.Equal(5.0, made.TextPosition.Z, 6);
        }

        [Theory]
        [InlineData("DIMRADIUS")]
        [InlineData("DIMDIAMETER")]
        public void ACircleAtSeven_HasItsDimensionPointsThere(string command)
        {
            (CadDocument document, CadCommandSession session, string circle) = Start(
                new DxfCircle(new GeoPoint3(100, 0, 7), GeoVector3.ZAxis, 10.0)
            );
            Run(session, command, new[] { circle }, P(120, 5));

            DxfDimension made = Made<DxfDimension>(document);

            if (made is DxfRadialDimension radial)
            {
                Assert.Equal(7.0, radial.Center.Z, 6);
                Assert.Equal(7.0, radial.ChordPoint.Z, 6);
            }
            else
            {
                Assert.Equal(7.0, ((DxfDiametricDimension)made).ChordPoint.Z, 6);
                Assert.Equal(7.0, ((DxfDiametricDimension)made).FarChordPoint.Z, 6);
            }

            Assert.Equal(5.0, made.TextPosition.Z, 6);
        }

        [Fact]
        public void AnArcAtSeven_HasTheOriginsOfItsLengthThere()
        {
            (CadDocument document, CadCommandSession session, string arc) = Start(
                new DxfArc(new GeoPoint3(160, 0, 7), GeoVector3.ZAxis, 10.0, 0.0, Math.PI / 2.0)
            );
            Run(session, "DIMARC", new[] { arc }, P(175, 12));

            DxfArcDimension made = Made<DxfArcDimension>(document);
            Assert.Equal(7.0, made.CenterPoint.Z, 6);
            Assert.Equal(7.0, made.XLine1Point.Z, 6);
            Assert.Equal(7.0, made.XLine2Point.Z, 6);
            Assert.Equal(5.0, made.TextPosition.Z, 6);
        }

        [Fact]
        public void TheAngleOfAnArcAtSeven_HasItsThreePointsThere()
        {
            (CadDocument document, CadCommandSession session, string arc) = Start(
                new DxfArc(new GeoPoint3(160, 0, 7), GeoVector3.ZAxis, 10.0, 0.0, Math.PI / 2.0)
            );
            Run(session, "DIMANGULAR", new[] { arc }, P(175, 14));

            DxfPoint3AngularDimension made = Made<DxfPoint3AngularDimension>(document);
            Assert.Equal(7.0, made.CenterPoint.Z, 6);
            Assert.Equal(7.0, made.XLine1Point.Z, 6);
            Assert.Equal(7.0, made.XLine2Point.Z, 6);
        }
    }
}
