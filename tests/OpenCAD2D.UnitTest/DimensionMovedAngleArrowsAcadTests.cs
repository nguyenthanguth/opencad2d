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
    /// The arrowheads of an angle whose words DIMTEDIT moved, as AutoCAD 2021 drew them in accoreconsole: judged with the
    /// words as at their default place, so an angle of 60 degrees about (0, 0) with its arc put 10.6 out, long enough for
    /// the arrowheads alone, has them outside. So has one 8 out whose words were moved under DIMUPT.
    /// </summary>
    public class DimensionMovedAngleArrowsAcadTests
    {
        private static string Polar(double degrees, double radius) =>
            string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1}",
                radius * Math.Cos(degrees * Math.PI / 180.0),
                radius * Math.Sin(degrees * Math.PI / 180.0)
            );

        [Theory]
        [InlineData(false, 6.0, 38.0, 10.6)]
        [InlineData(true, 8.0, 29.0, 8.0)]
        public void TheArrowheadsStayOutsideWhereWordsAndHeadsDoNotBothFit(
            bool userPositioned,
            double radius,
            double degrees,
            double movedTo
        )
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimtad = 1;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimupt = userPositioned;
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "DIMANGULAR", Enter, "0,0", Polar(20, 20), Polar(80, 20), Polar(50, radius));
            var handle = document.ModelSpace.Block.OfType<DxfDimension>().Single().Handle;
            Run(session, "DIMTEDIT", new[] { handle }, Polar(degrees, movedTo));
            DxfDimension made = document.ModelSpace.Block.OfType<DxfDimension>().Single();

            foreach (DxfSolid head in made.DimBlock.OfType<DxfSolid>().Where(s => !s.IsErased))
            {
                GeoPoint3 a = head.GetPointAt(0),
                    b = head.GetPointAt(1),
                    c = head.GetPointAt(2);
                double middle = Math.Atan2(a.Y + b.Y + c.Y, a.X + b.X + c.X) * 180.0 / Math.PI;
                Assert.True(middle < 20.0 || middle > 80.0, $"an arrowhead at {middle} degrees");
            }

            Assert.Equal(2, made.DimBlock.OfType<DxfSolid>().Count(s => !s.IsErased));
        }
    }
}
