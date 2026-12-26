using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The arc point (group 10) of angular and arc length dimensions, and their points on the Defpoints layer, as AutoCAD 2021
    /// wrote them in accoreconsole under ISO-25: a third of the way round from the first ray, two thirds where the words go
    /// out past that ray.
    /// </summary>
    public class DimensionArcPointAcadTests
    {
        private static CadCommandSession Iso(Action<DxfDimStyleTableRecord> set)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "iso.dxf");
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimexe = 1.25;
            style.Dimexo = 0.625;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = true;
            set(style);
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static DxfDimension Made(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static void At(GeoPoint3 point, double x, double y) =>
            Assert.True(
                Math.Abs(point.X - x) < 0.01 && Math.Abs(point.Y - y) < 0.01,
                string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###})", point.X, point.Y)
            );

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        public void WordsMovedOutOverTheMiddleOfTheArcKeepTheArcPointAThirdRound(int move)
        {
            CadCommandSession session = Iso(style => style.Dimtmove = move);
            Run(session, "DIMANGULAR", Enter, "0,0", "-2.999648,0.045948", "-1.510026,-2.592262", "-5.825023,-1.43844");

            var angle = (DxfPoint3AngularDimension)Made(session);
            At(angle.ArcPoint, -5.661, -1.987);
        }

        [Fact]
        public void WordsJustifiedPastTheSecondRayKeepTheArcPointAThirdRound()
        {
            CadCommandSession session = Iso(_ => { });
            Run(
                session,
                "DIMANGULAR",
                Enter,
                "0,0",
                "12.136897,-2.990943",
                "29.464314,-5.643954",
                "24.422063,-5.344422"
            );
            string handle = Made(session).Handle;
            Run(session, "DIMTEDIT", new[] { handle }, "L");

            var angle = (DxfPoint3AngularDimension)session.Document.FindEntity(handle);
            At(angle.ArcPoint, 24.374, -5.557);
        }

        [Fact]
        public void TheDefinitionPointOfAnArcLengthWithItsWordsPutByHandIsItsArcPoint()
        {
            CadCommandSession session = Iso(style => style.Dimupt = true);
            Run(session, "ARC", "C", "0,0", "-0.47,14.993", "-10.934,10.269");
            string arc = session.Document.ModelSpace.Block.OfType<DxfArc>().Single().Handle;
            Run(session, "DIMARC", new[] { arc }, "-3.746132,19.64603");

            var length = (DxfArcDimension)Made(session);
            // The record AutoCAD wrote: the arc point is not where the words put by hand would have it.
            length.ArcPoint = new GeoPoint3(-9.956, 17.346, 0.0);
            length.TextPosition = new GeoPoint3(-3.746, 19.646, 0.0);
            length.UsingDefaultTextPosition = false;
            Assert.True(CadDimensionPicture.Redraw(length));

            At(length.ArcPoint, -9.956, 17.346);
            Assert.Contains(length.DimBlock.OfType<DxfDBPoint>(), point =>
                point.Position.DistanceTo(length.ArcPoint) < 0.001
            );
        }
    }
}
