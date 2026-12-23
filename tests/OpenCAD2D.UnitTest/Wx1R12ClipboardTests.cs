using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// COPYCLIP in a drawing of R12: no new drawing is made in R12, so the Clipboard's is of a later version. In the
    /// drawing's own it was refused, whatever was selected.
    /// </summary>
    public sealed class Wx1R12ClipboardTests
    {
        [Fact]
        public void CopyClip_OfADrawingOfR12_PastesIntoANewDrawing()
        {
            string dxf =
                "0|SECTION|2|HEADER|9|$ACADVER|1|AC1009|0|ENDSEC|0|SECTION|2|ENTITIES|0|LINE|8|0|10|0|20|0|11|9|21|0|0|ENDSEC|0|EOF".Replace(
                    '|',
                    '\n'
                ) + "\n";
            CadDocument source = CadDocument.From(DxfDatabase.Parse(dxf), "r12.dxf");
            CadCommandSession copy = Run(Session(source), "COPYCLIP", "ALL", Enter);
            CadDocument other = CadDocument.From(CadTemplate.CreateMetric(), "other.dxf");
            var paste = new CadCommandSession(other) { Clipboard = copy.Clipboard };

            Run(paste, "PASTECLIP", "0,0");

            DxfLine line = Assert.Single(other.Database.ModelSpace.OfType<DxfLine>());
            Assert.Equal(9.0, line.EndPoint.X - line.StartPoint.X, 9);
        }
    }
}
