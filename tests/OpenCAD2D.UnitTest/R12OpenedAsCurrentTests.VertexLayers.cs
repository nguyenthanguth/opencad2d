using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The layers of the vertices of a POLYLINE of R12 go with them through an edit of its reference.</summary>
    public sealed partial class R12OpenedAsCurrentTests
    {
        // An open POLYLINE of three sides, 100, 40 and 10 long, its second vertex on RED.
        private const string Stepped =
            "0|POLYLINE|5|B0|8|0|66|1|10|0|20|0|30|0|0|VERTEX|5|B1|8|0|10|0|20|100|30|0|0|VERTEX|5|B2|8|RED|10|100|20|100|30|0|"
            + "0|VERTEX|5|B3|8|0|10|100|20|140|30|0|0|VERTEX|5|B5|8|0|10|110|20|140|30|0|0|SEQEND|5|B4|8|0|";

        [Theory]
        // Reversed and moved away.
        [InlineData(true, 7, 3, "0 0 RED 0")]
        // Moved by the first side: its vertex on RED comes to stand where the one after it was.
        [InlineData(false, -100, 0, "0 RED 0 0")]
        // Reversed and moved by the first side.
        [InlineData(true, 100, 0, "0 0 RED 0")]
        public void RefcloseSaveOfAReferenceOfR12_MovedKeepsEachVertexItsLayer(
            bool reversed,
            double x,
            double y,
            string layers
        )
        {
            CadCommandSession session = Editing(out CadDocument document, Stepped + Line);
            string drawn = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;

            if (reversed)
            {
                Run(session, "REVERSE", new[] { drawn }, Enter);
            }

            Run(session, "MOVE", new[] { drawn }, Enter, P(0, 0), P(x, y));
            DxfDatabase written = Closed(session, document);

            DxfVertex2d[] vertices = Assert.Single(written.ModelSpace.OfType<DxfPolyline2d>()).ToArray();
            Assert.Equal(layers, string.Join(" ", vertices.Select(v => v.Layer)));
        }
    }
}
