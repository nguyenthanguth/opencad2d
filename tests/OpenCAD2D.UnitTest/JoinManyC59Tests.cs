using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What JOIN and PEDIT Multiple do is the same where each curve is handed only what could join it: lines with gaps far
    /// apart on one line, a line grown by a join met by another, arcs of one circle, and the places of lines turned into
    /// polylines in the draw order.
    /// </summary>
    public sealed class JoinManyC59Tests
    {
        private static DxfLine Line(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        private static string[] All(CadDocument document) =>
            document.ModelSpace.Block.Where(e => !e.IsErased).Select(e => e.Handle).ToArray();

        private static void Feed(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);

            foreach (object input in inputs)
            {
                Run(session, input);
            }
        }

        private static string Point(GeoPoint3 p) =>
            p.X.ToString("0.###", CultureInfo.InvariantCulture)
            + ","
            + p.Y.ToString("0.###", CultureInfo.InvariantCulture);

        private static List<string> Curves(CadDocument document) =>
            document
                .ModelSpace.Block.Where(e => !e.IsErased)
                .Cast<DxfCurve>()
                .Select(c => c.GetType().Name + " " + Point(c.StartPoint) + " " + Point(c.EndPoint))
                .OrderBy(t => t, System.StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void Join_AmongOtherObjects_FillsNoGap_AndJoinsWhatMeets()
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(Line(0, 0, 1, 0));
            database.ModelSpace.AppendEntity(Line(50000, 0, 50001, 0));
            database.ModelSpace.AppendEntity(Line(50001, 0, 50001, 5));
            database.ModelSpace.AppendEntity(Line(200, 7, 201, 7.5));
            database.ModelSpace.AppendEntity(new DxfArc(new GeoPoint3(300, 300, 0), 2, 0, 1));
            database.ModelSpace.AppendEntity(new DxfArc(new GeoPoint3(300, 300, 0), 2, 3, 4));
            var document = CadDocument.From(database, "join.dxf");

            Feed(document, "JOIN", All(document), Enter);

            List<string> curves = Curves(document);
            // AutoCAD 2021, on this set drawn nearer together: "2 objects converted to 1 polyline, 4 objects discarded from
            // the operation". Gaps are filled only where every object picked is of one line or one circle.
            Assert.Equal(5, curves.Count);
            Assert.StartsWith("DxfArc", curves[0]);
            Assert.StartsWith("DxfArc", curves[1]);
            Assert.Equal("DxfLine 0,0 1,0", curves[2]);
            Assert.Equal("DxfLine 200,7 201,7.5", curves[3]);
            Assert.Equal("DxfPolyline 50000,0 50001,5", curves[4]);
        }

        [Fact]
        public void PeditMultiple_LinesMadePolylines_KeepTheirPlacesInTheDrawOrder()
        {
            var database = new DxfDatabase("AC1027");

            for (int i = 0; i < 30; i++)
            {
                database.ModelSpace.AppendEntity(Line(i * 3, 0, i * 3 + 1, 1));

                if (i % 7 == 3)
                {
                    database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(i * 3, 9, 0), GeoVector3.ZAxis, 1));
                }
            }

            var document = CadDocument.From(database, "order.dxf");
            DxfBlockTableRecord block = database.ModelSpace;
            block.CreateDrawOrderTable().MoveAbove(new DxfEntity[] { block.First() }, block.Last());
            List<string> before = Order(block);

            Feed(document, "PEDIT", "M", All(document).Where(h => IsLine(document, h)).ToArray(), Enter, "Y", "X");

            Assert.Equal(30, block.Count(e => !e.IsErased && e is DxfPolyline));
            Assert.Equal(before, Order(block));
        }

        private static bool IsLine(CadDocument document, string handle) => document.FindEntity(handle) is DxfLine;

        // Each object in the draw order as where it starts: a line and the polyline made of it say the same.
        private static List<string> Order(DxfBlockTableRecord block)
        {
            DxfDrawOrderTable table = block.DrawOrderTable;
            IEnumerable<DxfEntity> order = table != null ? table.GetFullDrawOrder() : (IEnumerable<DxfEntity>)block;
            return order
                .Where(e => !e.IsErased)
                .Select(e => e is DxfCircle circle ? "circle " + Point(circle.Center) : Point(((DxfCurve)e).StartPoint))
                .ToList();
        }
    }
}
