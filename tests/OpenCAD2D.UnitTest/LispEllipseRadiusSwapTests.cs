using System;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>vla-put-MajorRadius</c> below the minor radius and <c>vla-put-MinorRadius</c> above the major one turn the major axis
    /// onto the old minor axis (feedback F-10): an elliptical arc keeps the directions it ran between, as a whole ellipse stays whole.
    /// </summary>
    public sealed class LispEllipseRadiusSwapTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static DxfEllipse Arc(string put, double start, double end, out CadDocument doc)
        {
            doc = CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf");
            var ellipse = new DxfEllipse(
                new GeoPoint3(0, 0, 0),
                new GeoVector3(0, 0, 1),
                new GeoVector3(10, 0, 0),
                0.5,
                start,
                end
            );
            doc.Database.ModelSpace.AppendEntity(ellipse);
            var session = new CadCommandSession(doc);
            session.Feed("(vl-load-com)");
            session.Feed("(setq ell (vlax-ename->vla-object (handent \"" + ellipse.Handle + "\")))");
            session.Feed(put);
            return ellipse;
        }

        [Fact]
        public void AMajorRadiusBelowTheMinorOne_KeepsTheFirstQuadrantArcInTheFirstQuadrant()
        {
            DxfEllipse ellipse = Arc("(vla-put-MajorRadius ell 3.0)", 0.0, Math.PI / 2.0, out _);

            Assert.Equal(5.0, ellipse.MajorRadius, 9);
            Assert.Equal(3.0, ellipse.MinorRadius, 9);
            // The start was on the old major axis (towards +X), the end on the old minor one (towards +Y).
            Assert.Equal(3.0, ellipse.StartPoint.X, 9);
            Assert.Equal(0.0, ellipse.StartPoint.Y, 9);
            Assert.Equal(0.0, ellipse.EndPoint.X, 9);
            Assert.Equal(5.0, ellipse.EndPoint.Y, 9);
        }

        [Fact]
        public void AMinorRadiusAboveTheMajorOne_KeepsTheArcBetweenItsDirections()
        {
            DxfEllipse ellipse = Arc("(vla-put-MinorRadius ell 20.0)", 0.5, 2.5, out _);
            double startAt = Math.Atan2(ellipse.StartPoint.Y, ellipse.StartPoint.X);
            double endAt = Math.Atan2(ellipse.EndPoint.Y, ellipse.EndPoint.X);

            Assert.Equal(20.0, ellipse.MajorRadius, 9);
            Assert.Equal(10.0, ellipse.MinorRadius, 9);
            // The directions from the centre to the ends are those of the arc before: 0.5 and 2.5 radians from the world X axis.
            Assert.Equal(0.5, startAt, 9);
            Assert.Equal(2.5, endAt, 9);
        }

        [Fact]
        public void AWholeEllipse_StaysWholeWhenItsAxesChange()
        {
            DxfEllipse ellipse = Arc("(vla-put-MajorRadius ell 3.0)", 0.0, 2.0 * Math.PI, out _);

            Assert.True(ellipse.Closed);
            Assert.Equal(5.0, ellipse.MajorRadius, 9);
        }

        [Fact]
        public void AMajorRadiusAboveTheMinorOne_ChangesNoAngle()
        {
            DxfEllipse ellipse = Arc("(vla-put-MajorRadius ell 20.0)", 0.5, 2.5, out _);

            Assert.Equal(20.0, ellipse.MajorRadius, 9);
            Assert.Equal(0.5, ellipse.StartAngle, 9);
            Assert.Equal(2.5, ellipse.EndAngle, 9);
        }
    }
}
