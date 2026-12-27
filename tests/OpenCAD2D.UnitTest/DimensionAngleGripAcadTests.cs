using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of an angle and of an arc length dragged by their grip, as AutoCAD 2021 (accoreconsole, C19's review sets):
    /// under DIMTMOVE 0 the arc goes through the point and the words stand above it there.
    /// </summary>
    public sealed class DimensionAngleGripAcadTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static (CadDocument, CadCommandSession) Start()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "grip.dxf");
            return (document, Session(document));
        }

        private static DxfDimension Last(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfDimension>().Last(d => !d.IsErased);

        private static void Drag(CadDocument document, double x, double y)
        {
            DxfDimension dimension = Last(document);
            Assert.True(CadGrips.Drag(document, dimension.Handle, CadGrips.Of(dimension).Count - 1, P(x, y)).Succeeded);
        }

        private static void Near(double x, double y, GeoPoint3 at)
        {
            Assert.InRange(at.X, x - 2e-3, x + 2e-3);
            Assert.InRange(at.Y, y - 2e-3, y + 2e-3);
        }

        [Fact]
        public void TheWordsOfAnAngleDragged_PutTheArcThroughThePoint_AndStandAboveIt()
        {
            (CadDocument document, CadCommandSession session) = Start();
            Run(
                session,
                "DIMANGULAR",
                Enter,
                P(0.5265, 22.6999),
                P(-24.4628, 35.0231),
                P(-32.8842, -2.6269),
                P(-39.1577, 23.2606)
            );
            Drag(document, 7.0874, 24.5133);

            var dimension = (DxfPoint3AngularDimension)Last(document);
            Near(7.0874, 24.5133, dimension.TextPosition);
            GeoPoint3 centre = dimension.CenterPoint;
            double radius = Math.Sqrt(
                Math.Pow(dimension.ArcPoint.X - centre.X, 2) + Math.Pow(dimension.ArcPoint.Y - centre.Y, 2)
            );
            Assert.InRange(radius, 6.805, 6.809);
            Assert.InRange(dimension.ArcPoint.X, -6.018, -6.014);
            Assert.InRange(dimension.ArcPoint.Y, 20.819, 20.823);
        }

        [Fact]
        public void TheWordsOfAnArcLengthDragged_GoAsAutoCadPutsThem()
        {
            (CadDocument document, CadCommandSession session) = Start();
            var centre = new GeoPoint2(2.2235, -28.5572);
            GeoPoint2 On(double degrees) =>
                P(
                    centre.X + 36.2044 * Math.Cos(degrees * Math.PI / 180.0),
                    centre.Y + 36.2044 * Math.Sin(degrees * Math.PI / 180.0)
                );
            Run(session, "ARC", "C", centre, On(269.9364), On(32.0960));
            Run(session, "DIMARC", On(269.9364 + (32.0960 + 360.0 - 269.9364) / 2.0), P(46.3139, -52.9806));
            Drag(document, 7.7086, -72.6404);

            var dimension = (DxfArcDimension)Last(document);
            Near(7.7086, -72.6404, dimension.TextPosition);
            Near(46.144, -35.218, dimension.ArcPoint);
        }
    }
}
