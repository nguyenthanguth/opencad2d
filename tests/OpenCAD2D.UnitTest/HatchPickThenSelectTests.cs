using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -HATCH: points picked, then Select objects. The flags of the loops are those of AutoCAD 2021's accoreconsole, on a
    /// rectangle with a text and a circle of 4 inside, a second rectangle with a text, and a circle of 10 beside them: Select
    /// objects takes the islands round texts out of the areas picked before it, and leaves every other island.
    /// </summary>
    public sealed class HatchPickThenSelectTests
    {
        private static string Flags(params object[] answers)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = GeometryHelper.Tolerance.Default;
            Run(session, "RECTANG", "0,0", "40,30");
            Run(session, "TEXT", "10,10", "5", "0", "AB", Enter);
            Run(session, "RECTANG", "100,0", "140,30");
            Run(session, "TEXT", "110,10", "5", "0", "CD", Enter);
            Run(session, "CIRCLE", "20,22", "4");
            Run(session, "CIRCLE", "70,20", "10");
            string far = All<DxfCircle>(document.ModelSpace).Single(x => x.Radius > 5).Handle;
            Run(session, "-HATCH", "P", "ANSI31", "1", "0");

            foreach (object answer in answers)
            {
                if (answer is string s && s == "S+")
                {
                    Run(session, "S", new[] { far }, Enter);
                }
                else if (answer is string none && none == "S-")
                {
                    Run(session, "S", Enter);
                }
                else
                {
                    Run(session, answer);
                }
            }

            Run(session, Enter);
            DxfHatch hatch = All<DxfHatch>(document.ModelSpace).Single();
            return string.Join(
                " ",
                Enumerable.Range(0, hatch.NumberOfLoops).Select(i => (int)hatch.GetLoopAt(i).LoopType).OrderBy(f => f)
            );
        }

        [Fact]
        public void SelectObjects_TakesTheTextIslandsOfThePointsPickedBeforeIt()
        {
            GeoPoint2 first = P(35, 25);
            GeoPoint2 second = P(135, 25);

            Assert.Equal("1 7 22", Flags(first, "S+"));
            Assert.Equal("1 7 7 22", Flags(first, second, "S+"));
            Assert.Equal("1 7 7 22 24", Flags(first, "S+", second));
            Assert.Equal("7 22", Flags(first, "S-"));
            Assert.Equal("7 7 22 24 24", Flags(first, second));
        }
    }
}
