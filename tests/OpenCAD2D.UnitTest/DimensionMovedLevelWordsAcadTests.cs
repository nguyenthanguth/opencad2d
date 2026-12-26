using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Words moved by DIMTEDIT under DIMTMOVE 1 off a slanting aligned dimension, as AutoCAD 2021 draws them in
    /// accoreconsole with arial.ttf: far from the line DIMTOH levels them, on a level landing from its middle.
    /// </summary>
    public class DimensionMovedLevelWordsAcadTests
    {
        private static CadDocument Moved(
            string tih,
            string toh,
            string tad,
            string move = "1",
            string to = "18.990381,28.428203"
        )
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
                    ("DIMEXO", "0.625"),
                    ("DIMEXE", "1.25"),
                    ("DIMGAP", "0.625"),
                    ("DIMDEC", "2"),
                    ("DIMZIN", "8"),
                    ("DIMTMOVE", move),
                    ("DIMTIH", tih),
                    ("DIMTOH", toh),
                    ("DIMTAD", tad),
                }
            )
            {
                Run(session, name, value);
            }

            Run(session, "DIMALIGNED", "0,0", "25.980762,15", "8.990381,14.428203");
            DxfDimension dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Run(session, "DIMTEDIT", new[] { dimension.Handle }, to);
            dimension = document.ModelSpace.Block.OfType<DxfDimension>().Single();
            Run(session, "EXPLODE", new[] { dimension.Handle }, Enter);
            return document;
        }

        [Theory]
        [InlineData("1", "1")]
        [InlineData("0", "1")]
        public void FarWordsStandLevelOnALevelLanding(string tih, string toh)
        {
            CadDocument document = Moved(tih, toh, "0");
            DxfEntity[] parts = document.ModelSpace.Block.Where(e => !e.IsErased).ToArray();

            DxfMText words = parts.OfType<DxfMText>().Single();
            Assert.Equal(0.0, words.Rotation, 6);
            Assert.Equal(20.776, words.Location.X, 2);
            Assert.Equal(28.428, words.Location.Y, 2);
            Assert.Contains(parts.OfType<DxfLine>(), l =>
                Math.Abs(l.StartPoint.Y - 28.428) < 0.01
                && Math.Abs(l.EndPoint.Y - 28.428) < 0.01
                && Math.Abs(Math.Min(l.StartPoint.X, l.EndPoint.X) - 17.115) < 0.01
                && Math.Abs(Math.Max(l.StartPoint.X, l.EndPoint.X) - 18.365) < 0.01
            );
        }

        // DIMTAD 2 and 3 keep level words off a slanting line after DIMTEDIT: out from the point given, away from the points
        // measured, by half the reach of their box across the line, which is left whole.
        [Theory]
        [InlineData("2")]
        [InlineData("3")]
        public void WordsMovedWithTheLineStandHalfTheirBoxsReachOffIt(string tad)
        {
            CadDocument document = Moved("1", "1", tad, "0", "11.990381,15.428203");
            DxfEntity[] parts = document.ModelSpace.Block.Where(e => !e.IsErased).ToArray();

            DxfMText words = parts.OfType<DxfMText>().Single();
            Assert.Equal(10.564, words.Location.X, 2);
            Assert.Equal(17.899, words.Location.Y, 2);
            Assert.Contains(parts.OfType<DxfLine>(), l => Math.Abs((l.EndPoint - l.StartPoint).Length - 25.0) < 0.01);
        }

        [Fact]
        public void FarWordsTurnWithTheLineWhereDimtohIsOff()
        {
            CadDocument document = Moved("1", "0", "0");
            DxfMText words = document.ModelSpace.Block.Where(e => !e.IsErased).OfType<DxfMText>().Single();

            Assert.Equal(30.0, words.Rotation * 180.0 / Math.PI, 3);
        }
    }
}
