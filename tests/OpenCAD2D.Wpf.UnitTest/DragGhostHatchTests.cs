using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    public class DragGhostHatchTests
    {
        // A preview of a paste moves its items at each cursor point: numbers made for each would be 2.4 MB a wall.
        [Fact]
        public void TheOutlinesOfALargeHatchAreWalked_AndNoNumbersMade()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var hatch = new DxfHatch();
            database.ModelSpace.AppendEntity(hatch);
            hatch.SetHatchPattern(DxfHatchPatternType.UserDefined, "_USER");
            hatch.PatternSpace = 0.02;
            hatch.AppendLoop(
                DxfHatchLoopTypes.Default,
                new[] { new GeoPoint2(0, 0), new GeoPoint2(100, 0), new GeoPoint2(100, 100), new GeoPoint2(0, 100) },
                new double[4]
            );
            CadDocument document = CadDocument.From(database, "dense.dxf");
            DisplaySegments2 segments = document
                .GetDisplay(document.ModelSpace)
                .Items.OfType<DisplaySegments2>()
                .Single();
            var paths = new List<double[]>();

            CadGhost.Outline(segments, 0.1, paths, new List<int>(), new List<DisplayRay2>());

            Assert.False(segments.HasNumbers);
            Assert.True(paths.Count > 4096);
            Assert.Equal(segments.Count, paths.Count);
            Assert.Equal(segments.Xy, paths.SelectMany(p => p));
        }
    }
}
