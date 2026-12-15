using System;
using System.Diagnostics;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// MEASUREGEOM Quick with the cursor over a gap looks the layer of each object up before it asks what the object is: two
    /// scans of the layer table each, 0.18 ms an object on 355 layers, so that each mouse move over a gap of a drawing of
    /// 309,000 objects took 60 s. The layer table is read once for the whole walk, and what is read is the same.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class MeasureGeomQuickSpeedTests
    {
        private static string Degrees(double radians) =>
            (radians * 180.0 / Math.PI).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + "°";

        private static CadQuickMeasure.Reading Read(CadDocument document, double x, double y) =>
            CadQuickMeasure.Read(document, P(x, y), 0.6, Degrees);

        private static void AddRoom(DxfDatabase database, double x0, double y0, double x1, double y1, string layer)
        {
            var room = new DxfPolyline { Layer = layer };
            room.AddVertexAt(0, P(x0, y0), 0, 0, 0);
            room.AddVertexAt(1, P(x1, y0), 0, 0, 0);
            room.AddVertexAt(2, P(x1, y1), 0, 0, 0);
            room.AddVertexAt(3, P(x0, y1), 0, 0, 0);
            room.Closed = true;
            database.ModelSpace.AppendEntity(room);
        }

        /// <summary>
        /// Three rectangles round (50, 30): 20 by 20 on a frozen layer, 60 by 40 on a layer that is off, and 100 by 60 on a layer
        /// that is on; only the last is drawn, so it is the room.
        /// </summary>
        [Fact]
        public void TheRoomIsTheSmallestBoundaryThatIsDrawn_OneOnAFrozenOrOffLayerIsNotAsked()
        {
            string layers =
                TestDrawings.Layer("FROZEN", 1) + TestDrawings.Layer("OFFLAYER", 2) + TestDrawings.Layer("SHOWN", 3);
            DxfDatabase database = TestDrawings.Drawing(layers, null);
            database.LayerTable["FROZEN"].IsFrozen = true;
            database.LayerTable["OFFLAYER"].IsOff = true;
            AddRoom(database, 40, 20, 60, 40, "FROZEN");
            AddRoom(database, 20, 10, 80, 50, "offlayer");
            AddRoom(database, 0, 0, 100, 60, "SHOWN");
            CadDocument document = CadDocument.From(database, "rooms.dxf");

            CadQuickMeasure.Reading reading = Read(document, 50, 30);

            Assert.Equal(new[] { "Area = 6000.0000", "Perimeter = 320.0000" }, reading.Report);
        }

        /// <summary>Only the first 20,000 objects that are drawn are asked for a room: a room after them is not found, as before.</summary>
        [Fact]
        public void ARoomAfterTheTwentyThousandthObjectDrawn_IsNotFound_AsBefore()
        {
            var lines = new string[20000];

            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = TestDrawings.Line(1000, i, 1010, i);
            }

            DxfDatabase database = TestDrawings.Drawing(string.Empty, null, lines);
            AddRoom(database, 0, 0, 100, 60, "0");
            CadDocument document = CadDocument.From(database, "late.dxf");

            Assert.Empty(Read(document, 50, 30).Report);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AHoverOverAGapOfAnEightHundredLayerDrawing_WalksTheObjectsWithoutScanningTheLayerTableForEach()
        {
            const int Layers = 800;
            var layers = new StringBuilder();
            var lines = new string[8000];

            for (int i = 0; i < Layers; i++)
            {
                layers.Append(TestDrawings.Layer("L" + i.ToString("D3"), 1 + i % 7));
            }

            for (int i = 0; i < lines.Length; i++)
            {
                lines[i] = TestDrawings.Line(1000, i, 1010, i, "L" + (i % Layers).ToString("D3"));
            }

            DxfDatabase database = TestDrawings.Drawing(layers.ToString(), null, lines);
            AddRoom(database, 0, 0, 100, 60, "L000");
            CadDocument document = CadDocument.From(database, "gap.dxf");
            Assert.Equal(new[] { "Area = 6000.0000", "Perimeter = 320.0000" }, Read(document, 50, 30).Report);

            double best = double.MaxValue;

            for (int run = 0; run < 3; run++)
            {
                var watch = Stopwatch.StartNew();
                CadQuickMeasure.Reading reading = Read(document, 50, 30);
                watch.Stop();
                Assert.Equal(new[] { "Area = 6000.0000", "Perimeter = 320.0000" }, reading.Report);
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
            }

            // About 1.7 s before: 8,000 objects, each asked of the layer table twice. About 20 ms now.
            Assert.True(best < 400.0, "a hover over a gap took " + best.ToString("F0") + " ms");
        }
    }
}
