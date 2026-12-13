using System;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The words of a complex linetype are set along the line in the display list, so that the canvas and every plot draw them.
    /// GAS_LINE of a metric drawing is a dash of 12.7, a gap of 5.08 that carries GAS (a text 2.54 high, offset -2.54 along the
    /// line and -1.27 across it) and a gap of 6.35: a pattern of 24.13, GAS set at 17.78 of each.
    /// </summary>
    public class Om1LinetypeTextTests
    {
        private static DisplayList2 Drawn(DxfEntity entity, string linetype = "GAS_LINE")
        {
            CadDocument document = Blank();
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == linetype),
                CadLinetypeFile.BuiltInName
            );
            entity.Linetype = linetype;
            document.Database.ModelSpace.AppendEntity(entity);
            return new DisplayBuilder(document.Database, document).Build(document.Database.ModelSpace, true);
        }

        [Fact]
        public void AHorizontalLineOneHundredLong_GetsFourGasTextsAtTheEndsOfItsGaps()
        {
            DisplayList2 list = Drawn(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));

            DisplayText2[] texts = list.Items.OfType<DisplayText2>().OrderBy(t => t.X).ToArray();

            Assert.Equal(4, texts.Length);
            Assert.All(texts, t => Assert.Equal("GAS", t.Text));
            Assert.All(texts, t => Assert.Equal(2.54, t.Height, 9));
            Assert.All(texts, t => Assert.Equal(-1.27, t.Y, 9));
            Assert.All(texts, t => Assert.Equal(0.0, t.Rotation, 9));

            // (The phase of a pattern is kept to 1/4096 of its length, 0.006, so a text is a few thousandths off: 10.627 ... 83.017.)
            // AutoCAD lays the pattern out from the middle: 100 is four patterns of 24.13 and 3.48, so the pattern starts
            // (3.48 - 12.7) / 2 = 4.61 before the line and GAS is at 17.78 - 4.61 = 13.17, 37.3, 61.43 and 85.56 along it, less
            // the offset of 2.54. AutoCAD 2021's plot has them at 10.62, 34.75, 58.88 and 83.01 (a plot is 0.01 short).
            Assert.Equal(new[] { 10.63, 34.76, 58.89, 83.02 }, texts.Select(t => Math.Round(t.X, 2)).ToArray());
        }

        [Fact]
        public void AVerticalLine_TurnsItsTextsAndTheirOffsetWithIt()
        {
            DisplayList2 list = Drawn(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 30, 0)));

            DisplayText2 text = Assert.Single(list.Items.OfType<DisplayText2>());

            // 30 is a pattern of 24.13 and 5.87, so the pattern starts (5.87 - 12.7) / 2 = 3.415 before the line: GAS is at 14.365 up,
            // less 2.54 along the line and 1.27 to its left (to the east, as the line runs north... its left is west, and Y is -1.27).
            Assert.Equal(1.27, text.X, 9);
            Assert.InRange(text.Y, 11.825 - 0.005, 11.825 + 0.005);
            Assert.Equal(Math.PI / 2.0, text.Rotation, 9);
        }

        [Fact]
        public void AClosedPolylineRectangleWithPlinegenOff_HasTheTextsOfEachSegmentAlone()
        {
            var ring = new DxfPolyline();
            ring.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            ring.AddVertexAt(1, new GeoPoint2(40, 0), 0.0, 0.0, 0.0);
            ring.AddVertexAt(2, new GeoPoint2(40, 30), 0.0, 0.0, 0.0);
            ring.AddVertexAt(3, new GeoPoint2(0, 30), 0.0, 0.0, 0.0);
            ring.Closed = true;

            DisplayList2 list = Drawn(ring);

            // PLINEGEN is off, so each of its segments (40, 30, 40 and 30) has its pattern laid out alone, and one GAS each.
            Assert.Equal(4, list.Items.OfType<DisplayText2>().Count());
        }

        [Fact]
        public void ACircleOfRadiusTwenty_GetsFiveTextsAroundIt()
        {
            DisplayList2 list = Drawn(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 20.0));

            // 125.66 round: GAS at 17.78, 41.91, 66.04, 90.17 and 114.3.
            Assert.Equal(5, list.Items.OfType<DisplayText2>().Count());
        }

        [Fact]
        public void ADashedLine_GetsNoText()
        {
            DisplayList2 list = Drawn(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)), "DASHED");

            Assert.Empty(list.Items.OfType<DisplayText2>());
        }

        [Fact]
        public void TheTextsOfAGasLine_ReachAPlot()
        {
            CadDocument document = Blank();
            CadLinetypes.Load(
                document,
                CadLinetypeFile.BuiltIn.Where(l => l.Name == "GAS_LINE"),
                CadLinetypeFile.BuiltInName
            );
            document.Database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)) { Linetype = "GAS_LINE" }
            );
            CadVectorPicture picture = CadVectorPicture.Of(document, document.ModelSpace, null, DisplayBox.Empty);

            // The line's two dashes of a plot, and the words in strokes or as text, whichever the font of Standard gives.
            Assert.True(picture.Items.Count > 1, picture.Items.Count + " items");
            string svg = Encoding.UTF8.GetString(CadSvgWriter.Write(picture));
            Assert.True(
                svg.Contains(">GAS<") || svg.Split(new[] { "<polyline" }, StringSplitOptions.None).Length > 2,
                svg
            );
        }
    }
}
