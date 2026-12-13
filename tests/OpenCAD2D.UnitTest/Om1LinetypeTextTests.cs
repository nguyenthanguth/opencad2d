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

            // 17.78, 41.91, 66.04 and 90.17 along the line, less the offset of 2.54.
            Assert.Equal(new[] { 15.24, 39.37, 63.5, 87.63 }, texts.Select(t => Math.Round(t.X, 9)).ToArray());
        }

        [Fact]
        public void AVerticalLine_TurnsItsTextsAndTheirOffsetWithIt()
        {
            DisplayList2 list = Drawn(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 30, 0)));

            DisplayText2 text = Assert.Single(list.Items.OfType<DisplayText2>());

            // The point 17.78 up, less 2.54 along the line and 1.27 to its left (to the east, as the line runs north... its left is west, and Y is -1.27).
            Assert.Equal(1.27, text.X, 9);
            Assert.Equal(15.24, text.Y, 9);
            Assert.Equal(Math.PI / 2.0, text.Rotation, 9);
        }

        [Fact]
        public void AClosedPolylineRectangle_CarriesThePatternAroundItsCorners()
        {
            var ring = new DxfPolyline();
            ring.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            ring.AddVertexAt(1, new GeoPoint2(40, 0), 0.0, 0.0, 0.0);
            ring.AddVertexAt(2, new GeoPoint2(40, 30), 0.0, 0.0, 0.0);
            ring.AddVertexAt(3, new GeoPoint2(0, 30), 0.0, 0.0, 0.0);
            ring.Closed = true;

            DisplayList2 list = Drawn(ring);

            // The ring is 140 round: GAS at 17.78, 41.91, 66.04, 90.17, 114.3 and 138.43 along it.
            Assert.Equal(6, list.Items.OfType<DisplayText2>().Count());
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
