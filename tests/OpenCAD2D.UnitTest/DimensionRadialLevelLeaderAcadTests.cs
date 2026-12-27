using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIMTEDIT of a radius with level words under DIMTMOVE 1, as AutoCAD 2021 records them: the leader runs to where the
    /// landing through the point given meets the radius's line, no nearer the circle than two arrowheads.
    /// </summary>
    public class DimensionRadialLevelLeaderAcadTests
    {
        [Theory]
        // 35.3 along a radius of 33.69: taken out to 38.69.
        [InlineData(6.611, -6.4019, 33.6904, 17.3232, 56.0647, 9.0232, 18.7586, 4.1025, 43.5464, 5.1186)]
        // 27.49 along a radius of 30: taken in to 25.
        [InlineData(-27.1084, 22.9999, 30.0, 52.4, -15.4319, 38.1622, 16.7865, 44.783, -11.8548, 42.8071)]
        public void TheLeaderRunsToTheLandingThroughThePoint(
            double x,
            double y,
            double radius,
            double degrees,
            double atX,
            double atY,
            double toX,
            double toY,
            double recordedX,
            double recordedY
        )
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 0;
            style.Dimtih = true;
            style.Dimtoh = true;
            style.Dimtofl = true;
            style.Dimtmove = 1;
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "CIRCLE", P(x, y), radius.ToString(System.Globalization.CultureInfo.InvariantCulture));
            DxfCircle circle = document.ModelSpace.Block.OfType<DxfCircle>().Last();
            double turn = degrees * Math.PI / 180.0;
            Run(session, "DIMRADIUS", P(x + radius * Math.Cos(turn), y + radius * Math.Sin(turn)), P(atX, atY));
            Run(session, "ERASE", new[] { circle.Handle }, Enter);
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Last();

            Run(session, "DIMTEDIT", new[] { dimension.Handle }, P(toX, toY));

            dimension = document.ModelSpace.Block.OfType<DxfDimension>().Last(d => !d.IsErased);
            Assert.InRange(dimension.TextPosition.X, recordedX - 0.01, recordedX + 0.01);
            Assert.InRange(dimension.TextPosition.Y, recordedY - 0.01, recordedY + 0.01);
        }
    }
}
