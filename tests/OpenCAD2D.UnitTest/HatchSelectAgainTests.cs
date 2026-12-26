using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -HATCH's Select objects chosen a second time. The expected values are those of AutoCAD 2021's accoreconsole: the objects
    /// selected last take the place of the ones selected before, beside the points picked.
    /// </summary>
    public sealed class HatchSelectAgainTests
    {
        private const string Made =
            "(progn (command \"_.RECTANG\" \"0,0\" \"100,100\") (setq r (entlast))"
            + " (command \"_.TEXT\" \"40,45\" \"10\" \"0\" \"AB\") (setq w (entlast))"
            + " (command \"_.CIRCLE\" \"200,200\" \"5\") (setq c (entlast))"
            + " (command \"_.ZOOM\" \"_W\" \"-10,-10\" \"210,210\"))";

        private static CadCommandSession Hatched(string answers)
        {
            CadCommandSession session = Session(Blank());
            session.Tolerance = Tolerance.Default;
            session.Feed(Made);
            session.Feed("(command \"_.-HATCH\" \"_P\" \"ANSI31\" \"1\" \"0\" " + answers + " \"\")");
            return session;
        }

        [Theory]
        // The answers, and how many loops the hatch has; 0 where there is none.
        [InlineData("\"_S\" r w \"\"", 2)]
        [InlineData("\"_S\" r w w \"\"", 2)]
        [InlineData("\"_S\" r \"\" \"_S\" r \"\"", 1)]
        [InlineData("\"_S\" r \"\" \"_S\" c \"\"", 1)]
        [InlineData("\"_S\" r w \"\" \"_S\" r \"\"", 1)]
        [InlineData("\"_S\" r w \"\" \"_S\" w \"\"", 0)]
        [InlineData("\"_S\" r \"\" \"_S\" w \"\"", 0)]
        public void TheObjectsSelectedLast_AreTheOnesHatched(string answers, int loops)
        {
            CadCommandSession session = Hatched(answers);

            DxfHatch hatch = All<DxfHatch>(session.Document.ModelSpace).SingleOrDefault();

            Assert.Equal(loops, hatch?.NumberOfLoops ?? 0);
        }

        [Fact]
        public void TheTextSelectedAlone_IsSaidToHatchNothing()
        {
            CadCommandSession session = Hatched("\"_S\" r \"\" \"_S\" w \"\"");

            Assert.Contains(session.History, line => line.Contains("Unable to hatch the boundary."));
        }
    }
}
