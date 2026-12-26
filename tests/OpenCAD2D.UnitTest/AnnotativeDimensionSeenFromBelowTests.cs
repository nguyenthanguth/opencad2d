using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// An annotative dimension in a plane seen from below is given its picture of a second scale as drawing it again draws
    /// that picture.
    /// </summary>
    public class AnnotativeDimensionSeenFromBelowTests
    {
        private static double[] Picture(DxfBlockTableRecord block) =>
            block
                .Where(e => !e.IsErased)
                .OfType<DxfLine>()
                .SelectMany(l => new[] { l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y })
                .Select(v => Math.Round(v, 6))
                .ToArray();

        [Fact]
        public void TheScaleAddedIsDrawnAsDrawingAgainDrawsIt()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            DxfDimension dimension = AnnotativeDimensionTests.Linear(document);
            dimension.TransformBy(GeoTransform3.RotationX(Math.PI));
            Assert.True(dimension.Normal.Z < 0.0);

            Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:100", Enter);
            DxfBlockTableRecord second = document.Database.BlockTable.Single(b =>
                b.Name.StartsWith("*D", StringComparison.Ordinal) && b.Name != dimension.DimBlock.Name
            );
            double[] added = Picture(second);
            Assert.True(CadDimensionPicture.Redraw(dimension));

            Assert.Equal(Picture(second), added);
        }
    }
}
