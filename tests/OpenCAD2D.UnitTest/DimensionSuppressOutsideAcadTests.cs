using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIMSOXD without DIMTIX, as AutoCAD 2021 draws it: the arrowheads that would stand outside are left out, of a linear
    /// dimension while its words stay between the extension lines, of an angle wherever they would stand outside.
    /// </summary>
    public class DimensionSuppressOutsideAcadTests
    {
        private static DxfBlockTableRecord Drawn(int fit, params object[] command)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 2.5;
            style.Dimtxt = 2.5;
            style.Dimgap = 0.625;
            style.Dimdec = 2;
            style.Dimzin = 8;
            style.Dimtad = 0;
            style.Dimtih = false;
            style.Dimtoh = false;
            style.Dimtofl = true;
            style.Dimsoxd = true;
            style.Dimatfit = (short)fit;
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);
            Run(session, command);
            return document.ModelSpace.Block.OfType<DxfDimension>().Last().DimBlock;
        }

        // A line of 5 is too short for two arrowheads of 2.5 and the words: under DIMATFIT 1 and 3 the words stay between the
        // lines and the arrowheads go, under 0 and 2 the words go out too and the arrowheads are drawn.
        [Theory]
        [InlineData(1, 0)]
        [InlineData(3, 0)]
        [InlineData(0, 2)]
        [InlineData(2, 2)]
        public void ArrowheadsThatWouldStandOutsideALinearDimensionAreLeftOut(int fit, int arrows)
        {
            DxfBlockTableRecord block = Drawn(fit, "DIMALIGNED", P(0, 0), P(5, 0), P(2.5, 15));

            Assert.Equal(arrows, block.OfType<DxfSolid>().Count());
        }

        // An angle of 17.2 degrees with its arc 10 out: no arrowheads and no arcs outside, the arc between the rays alone.
        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        public void ArrowheadsThatWouldStandOutsideAnAngleAreLeftOutWithTheirArcs(int fit)
        {
            double sweep = 0.3;
            DxfBlockTableRecord block = Drawn(
                fit,
                "DIMANGULAR",
                Enter,
                P(0, 0),
                P(12, 0),
                P(12 * Math.Cos(sweep), 12 * Math.Sin(sweep)),
                P(10 * Math.Cos(sweep / 2), 10 * Math.Sin(sweep / 2))
            );

            Assert.Empty(block.OfType<DxfSolid>());
            Assert.All(block.OfType<DxfArc>().Where(a => Math.Abs(a.Radius - 10.0) < 1E-6), a =>
                Assert.InRange(a.StartAngle, -1E-6, 2.0 * Math.PI)
            );
            Assert.Contains(block.OfType<DxfArc>(), a => Math.Abs(a.Radius - 10.0) < 1E-6);
        }
    }
}
