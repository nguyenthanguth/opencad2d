using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Where the next LINE and ARC go on from, and LASTANGLE, undone and redone as AutoCAD 2021 does (accoreconsole): put back
    /// after a LINE, an ARC and a 3DPOLY, left after a PLINE. Each case follows a line up from (100, 100) to (100, 110).
    /// </summary>
    public class UndoneLastDrawnTests
    {
        private static CadDocument AfterALineUp(out CadCommandSession session)
        {
            CadDocument document = Blank();
            session = Session(document);
            Run(session, "LINE", P(100, 100), P(100, 110), Enter);
            return document;
        }

        private static string LastAngle(CadCommandSession session)
        {
            Run(session, "(rtos (* 180.0 (/ (getvar \"LASTANGLE\") pi)) 2 1)");
            return session.History[session.History.Count - 1];
        }

        private static GeoPoint3 StartOfTheNextLine(CadDocument document, CadCommandSession session)
        {
            Run(session, "LINE", Enter, P(30, 40), Enter);
            return All<DxfLine>(document.ModelSpace).Last().StartPoint;
        }

        [Theory]
        [InlineData("(command \"LINE\" \"0,0\" \"10,0\" \"\")")]
        [InlineData("(command \"ARC\" \"0,0\" \"5,2\" \"10,0\")")]
        [InlineData("(command \"3DPOLY\" \"0,0\" \"10,0\" \"\")")]
        public void ALineAnArcAnd3dpoly_Undone_LeaveTheNextLineGoingOnFromBefore(string drawn)
        {
            CadDocument document = AfterALineUp(out CadCommandSession session);
            Run(session, drawn);

            Run(session, "U");

            Assert.Equal("\"90\"", LastAngle(session));
            Near(new GeoPoint3(100, 110, 0), StartOfTheNextLine(document, session));
        }

        [Fact]
        public void APline_Undone_LeavesTheNextLineGoingOnFromItsEnd()
        {
            CadDocument document = AfterALineUp(out CadCommandSession session);
            Run(session, "PLINE", P(0, 0), P(10, 0), Enter);

            Run(session, "U");

            Assert.Equal("\"0\"", LastAngle(session));
            Near(new GeoPoint3(10, 0, 0), StartOfTheNextLine(document, session));
        }

        [Fact]
        public void Redo_PutsTheUndoneLineBackAsWhatIsGoneOnFrom()
        {
            CadDocument document = AfterALineUp(out CadCommandSession session);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            Run(session, "U");
            Run(session, "REDO");

            Near(new GeoPoint3(10, 0, 0), StartOfTheNextLine(document, session));
        }

        [Fact]
        public void TwoUndos_OverAPlineAndALine_GoBackToBeforeTheLine()
        {
            CadDocument document = AfterALineUp(out CadCommandSession session);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "PLINE", P(0, 0), P(5, 5), Enter);

            Run(session, "U");
            Run(session, "U");

            Near(new GeoPoint3(100, 110, 0), StartOfTheNextLine(document, session));
        }

        [Fact]
        public void ALineByLengthAfterAnArc_Undone_LeavesTheNextLineAskingALengthAgain()
        {
            AfterALineUp(out CadCommandSession session);
            Run(session, "ARC", P(100, 0), P(110, 10), P(120, 0));
            Run(session, "LINE", Enter, "7", Enter);

            Run(session, "U");
            Run(session, "LINE", Enter);

            Assert.Equal("Length of line:", session.PromptText);
        }
    }
}
