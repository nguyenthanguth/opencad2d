using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    public class TrimFenceWholeDrawingTests
    {
        // The fence of two stretches cuts an object, then cuts a piece of it away again: the piece has no handle any more when
        // the drawing order is written.
        [Fact]
        public void AFenceThatCutsAPieceItMadeIsTrimmed()
        {
            string[] drawing =
            {
                "LINE|0,0|100,0|100,80|",
                "CIRCLE|50,40|20",
                "PLINE|10,10|60,10|60,60|C",
                "TEXT|20,20|5|0|hello",
                "-BLOCK|name1|0,0|ALL|",
                "-INSERT|name1|30,30|1|1|0",
                "LINE|0,90|120,90|",
                "ARC|0,0|10,10|20,0",
                "ELLIPSE|100,100|140,100|10",
                "SPLINE|0,120|20,130|40,110|60,125||",
                "XLINE|0,0|1,1|",
                "RAY|5,5|20,9|",
                "POINT|3,3",
                "MLINE|0,130|50,130|50,150|",
                "-MTEXT|70,70|110,50|words here|",
                "DIMLINEAR|0,0|100,0|50,-10",
                "-HATCH|P|SOLID|S|150,0|||",
            };
            var database = new DxfDatabase("AC1027") { Measurement = DxfMeasurementValue.Metric };
            CadDocument document = CadDocument.From(database, "fence.dxf");
            var session = new CadCommandSession(document, CadCommandRegistry.CreateDefault());

            foreach (string line in drawing)
            {
                Type(session, line);
            }

            int before = database.ModelSpace.Count();
            Type(session, "TRIM|45,101|190,28|49,143||");

            Assert.DoesNotContain(session.History, line => line.Contains("null"));
            Assert.NotEqual(before, database.ModelSpace.Count());
        }

        private static void Type(CadCommandSession session, string line)
        {
            foreach (string part in line.Split('|'))
            {
                if (session.Prompt == null)
                {
                    session.Start(part);
                }
                else
                {
                    session.Feed(part);
                }
            }

            if (session.Prompt != null)
            {
                session.Escape();
            }
        }
    }
}
