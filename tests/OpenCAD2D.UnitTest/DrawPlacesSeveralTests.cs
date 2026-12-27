using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Several objects exploded at once take their places in the draw order, few of them by a move each and many by one
    /// writing of the order: the order is the same either way, what UNDO, REDO and a save read back.
    /// </summary>
    public sealed class DrawPlacesSeveralTests
    {
        private static IEnumerable<DxfEntity> Order(DxfBlockTableRecord block) =>
            block.DrawOrderTable?.GetFullDrawOrder() ?? (IEnumerable<DxfEntity>)block;

        // Where each entity starts, by x: the polyline at k starts at k * 10, and so do its pieces, and a circle stands there.
        private static string Drawn(DxfBlockTableRecord block) =>
            string.Join(
                " ",
                Order(block)
                    .Select(e =>
                        e is DxfCircle circle ? "c" + (int)circle.Center.X
                        : e is DxfPolyline polyline ? "p" + (int)polyline.StartPoint.X
                        : "l" + (int)((DxfLine)e).StartPoint.X
                    )
            );

        // A pattern of polylines (p) and circles (c) in the order drawn: every polyline is exploded.
        [Theory]
        [InlineData("ppc")]
        [InlineData("pcpcp")]
        [InlineData("cppcpc")]
        [InlineData("pppc")]
        [InlineData("many40")]
        [InlineData("many150")]
        public void ExplodedTogetherEachIsReplacedInItsPlace(string pattern)
        {
            // 80 stretches are moved one by one, 300 written with the whole order.
            if (pattern.StartsWith("many", StringComparison.Ordinal))
            {
                pattern = string.Concat(Enumerable.Repeat("pcppc", int.Parse(pattern.Substring(4))));
            }

            CadDocument document = Blank();
            var handles = new List<string>();
            var expected = new List<string>();

            for (int k = 0; k < pattern.Length; k++)
            {
                double x = k * 10;

                if (pattern[k] == 'c')
                {
                    document.Database.ModelSpace.AppendEntity(
                        new DxfCircle(new GeoPoint3(x, 0, 0), GeoVector3.ZAxis, 3)
                    );
                    expected.Add("c" + x);
                    continue;
                }

                var polyline = new DxfPolyline();
                polyline.AddVertexAt(0, P(x, 0), 0, 0, 0);
                polyline.AddVertexAt(1, P(x + 5, 0), 0, 0, 0);
                polyline.AddVertexAt(2, P(x + 5, 5), 0, 0, 0);
                document.Database.ModelSpace.AppendEntity(polyline);
                handles.Add(polyline.Handle);
                expected.Add("l" + x);
                expected.Add("l" + (x + 5));
            }

            string before = Drawn(document.ModelSpace.Block);
            string after = string.Join(" ", expected);
            CadCommandSession session = Session(document);

            Run(session, "EXPLODE", handles.ToArray(), Enter);

            Assert.Equal(after, Drawn(document.ModelSpace.Block));
            Assert.True(document.Undo());
            Assert.Equal(before, Drawn(document.ModelSpace.Block));
            Assert.True(document.Redo());
            Assert.Equal(after, Drawn(document.ModelSpace.Block));
            Assert.Equal(after, Drawn(DxfDatabase.Parse(document.Database.ToText()).ModelSpace));
        }
    }
}
