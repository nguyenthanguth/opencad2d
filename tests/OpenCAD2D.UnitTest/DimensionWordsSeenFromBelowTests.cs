using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of a dimension in a plane seen from below (normal -Z) drawn again: the MTEXT of the block and the words'
    /// point AutoCAD 2021 writes for DIMALIGNED under UCS X 180 and Y 180, in accoreconsole with arial.ttf.
    /// </summary>
    public class DimensionWordsSeenFromBelowTests
    {
        // The points are the world's, from the first origin; the direction is the MTEXT's in the block, the point where the
        // words stand in the world.
        [Theory]
        [InlineData("X", 17.320508, 10, 7.160254, 7.598076, 0, -0.866, 0.5, 7.160, 7.598)]
        [InlineData("X", -10, 17.320508, -7.598076, 7.160254, 0, -0.5, -0.866, -7.598, 7.160)]
        [InlineData("X", 20, 0, 10, 3, 1, -1, 0, 10, 1.099)]
        [InlineData("X", 0, 20, -3, 10, 0, 0, -1, -3, 10)]
        [InlineData("X", 0, 20, -3, 10, 1, 0, -1, -4.901, 10)]
        [InlineData("Y", 20, 0, 10, 3, 1, 1, 0, 10, 4.901)]
        [InlineData("Y", 0, 20, -3, 10, 1, 0, 1, -1.099, 10)]
        public void TheWordsReadAlongTheUcsOnItsSideOfTheLine(
            string about,
            double x,
            double y,
            double lineX,
            double lineY,
            int tad,
            double alongX,
            double alongY,
            double wordsX,
            double wordsY
        )
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "below.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMEXE", "1.25"),
                    ("DIMGAP", "0.625"),
                    ("DIMTIH", "0"),
                    ("DIMTOH", "0"),
                    ("DIMTAD", tad.ToString()),
                }
            )
            {
                Run(session, name, value);
            }

            // The points mirrored, which the turn about the axis puts back.
            double sx = about == "Y" ? -1.0 : 1.0;
            double sy = about == "X" ? -1.0 : 1.0;
            Run(session, "DIMALIGNED", "0,0", Invariant(sx * x, sy * y), Invariant(sx * lineX, sy * lineY));
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            dimension.TransformBy(about == "X" ? GeoTransform3.RotationX(Math.PI) : GeoTransform3.RotationY(Math.PI));
            dimension.HorizontalRotation = about == "X" ? Math.PI : 0.0;
            Assert.True(dimension.Normal.Z < 0.0);
            Assert.True(CadDimensionPicture.Redraw(dimension));

            DxfMText words = dimension.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased);
            Assert.Equal(1.0, words.Normal.Z, 6);
            Assert.Equal(alongX, words.Direction.X, 3);
            Assert.Equal(alongY, words.Direction.Y, 3);
            Assert.Equal(wordsX, dimension.TextPosition.X, 3);
            Assert.Equal(wordsY, dimension.TextPosition.Y, 3);
        }

        private static string Invariant(double x, double y) =>
            x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            + ","
            + y.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    }
}
