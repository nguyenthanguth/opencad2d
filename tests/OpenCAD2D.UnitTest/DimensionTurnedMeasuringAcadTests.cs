using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>ROTATE of an ordinate dimension and dimension lines a hair past upright, as AutoCAD 2021 draws them.</summary>
    public class DimensionTurnedMeasuringAcadTests
    {
        [Fact]
        public void RotateOfAnOrdinateDimensionMadeInTheWorld_LeavesItMeasuringAlongTheWorldsAxes()
        {
            // AutoCAD 2021: DIMORDINATE of (20, 10) led to (22, 30) measures 20; turned 45 about the origin it measures the
            // world X of its feature, 7.07107, group 51 kept at nought.
            CadCommandSession session = Session(Blank());
            Run(session, "DIMORDINATE", P(20, 10), P(22, 30));
            var ordinate = session.Document.ModelSpace.Block.OfType<DxfOrdinateDimension>().Single();

            Run(session, "ROTATE", new[] { ordinate.Handle }, Enter, P(0, 0), "45");

            Assert.Equal(0.0, ordinate.HorizontalRotation, 9);
            Assert.Equal(7.07107, ordinate.Measurement, 5);
        }

        [Theory]
        [InlineData(1E-5, 90.0)]
        [InlineData(1E-4, 270.0)]
        [InlineData(-1E-4, 90.0)]
        public void WordsOfALineAHairPastUpright_ReadFromBelowUpToAMillionthOfARadian(double lean, double reads)
        {
            // AutoCAD 2021: DIMALIGNED from (0, 0) to (-lean, 60); its words read from below where the line leans 1E-5 past
            // upright (1.7E-7 of a radian), from above where it leans 1E-4.
            CadCommandSession session = Session(Blank());
            Run(session, "DIMALIGNED", P(0, 0), P(-lean, 60), P(-10, 30));
            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Single();

            double rotation = dimension.DimBlock.OfType<DxfMText>().Single().Rotation * 180.0 / Math.PI;

            Assert.Equal(reads, (rotation + 360.0) % 360.0, 2);
        }
    }
}
