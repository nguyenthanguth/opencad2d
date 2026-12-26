using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Level words (DIMTIH) moved off a slanting dimension line: where DIMTMOVE 2 breaks the line, and on which side of a
    /// landing DIMTAD 2 keeps them, as AutoCAD 2021 draws them in accoreconsole with arial.ttf.
    /// </summary>
    public class DimensionLevelWordsMovedBreakTests
    {
        private static DxfDimension Moved(int tmove, int tad, double x, double y, string second, string line)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "moved.dxf");
            document.Database.TextStyleTable["Standard"].FileName = "arial.ttf";
            StandardCurrent(document.Database);
            CadCommandSession session = Session(document);

            foreach (
                (string name, string value) in new[]
                {
                    ("DIMTXT", "2.5"),
                    ("DIMASZ", "2.5"),
                    ("DIMEXE", "1.25"),
                    ("DIMEXO", "0.625"),
                    ("DIMGAP", "0.625"),
                    ("DIMDEC", "2"),
                    ("DIMZIN", "8"),
                    ("DIMTIH", "1"),
                    ("DIMTOH", "1"),
                    ("DIMTMOVE", tmove.ToString()),
                    ("DIMTAD", tad.ToString()),
                }
            )
            {
                Run(session, name, value);
            }

            Run(session, "DIMALIGNED", "0,0", second, line);
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            dimension.TextPosition = new GeoPoint3(x, y, 0.0);
            dimension.UsingDefaultTextPosition = false;
            Assert.True(CadDimensionPicture.Redraw(dimension));
            return dimension;
        }

        private static bool Has(DxfDimension dimension, double x1, double y1, double x2, double y2) =>
            dimension
                .DimBlock.OfType<DxfLine>()
                .Any(l =>
                    !l.IsErased
                    && (
                        (Near(l.StartPoint, x1, y1) && Near(l.EndPoint, x2, y2))
                        || (Near(l.StartPoint, x2, y2) && Near(l.EndPoint, x1, y1))
                    )
                );

        private static bool Near(GeoPoint3 at, double x, double y) =>
            Math.Abs(at.X - x) < 0.002 && Math.Abs(at.Y - y) < 0.002;

        // "30" on a line at 60 degrees, its point 2.1 off it: the line is broken where it crosses the words' level box.
        [Fact]
        public void TheLineIsBrokenWhereItCrossesTheLevelBoxOfWordsMovedOffIt()
        {
            DxfDimension dimension = Moved(2, 2, 3.572, 17.99, "15,25.980762", "0.571797,16.990381");

            Assert.True(Has(dimension, -5.678, 6.165, 0.606, 17.05));
            Assert.True(Has(dimension, 2.803, 20.854, 6.822, 27.816));
        }

        // The same at 30 degrees, the point 0.63 off the line.
        [Fact]
        public void TheBreakIsCentredOnWhatTheLineHasOfTheBox()
        {
            DxfDimension dimension = Moved(2, 2, 11.99, 15.428, "25.980762,15", "8.990381,14.428203");

            Assert.True(Has(dimension, -1.835, 8.178, 9.388, 14.658));
            Assert.True(Has(dimension, 14.209, 17.441, 19.816, 20.678));
        }

        // Words past the end on their landing stand under it, the side the dimension line is from its points.
        [Fact]
        public void WordsOnALandingUnderDimtad2StandAwayFromThePoints()
        {
            DxfDimension dimension = Moved(0, 2, 20.572, 28.99, "15,25.980762", "0.571797,16.990381");

            DxfMText words = dimension.DimBlock.OfType<DxfMText>().Single(m => !m.IsErased);
            Assert.Equal(27.088, words.Location.Y, 3);
            Assert.Equal(20.572, words.Location.X, 3);
        }
    }
}
