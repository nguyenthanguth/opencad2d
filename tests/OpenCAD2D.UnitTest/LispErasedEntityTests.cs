using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What AutoLISP answers of an erased entity, as AutoCAD 2021 answers (probe c14/ac/en).</summary>
    public class LispErasedEntityTests
    {
        private static CadCommandSession ThreeLines()
        {
            CadCommandSession session = Session(Blank());

            foreach (string name in new[] { "e1", "e2", "e3" })
            {
                session.Feed("(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)))");
                session.Feed("(setq " + name + " (entlast))");
            }

            return session;
        }

        private static string Value(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        [Fact]
        public void EntnextOfAnErasedEntity_IsTheOneAfterIt()
        {
            CadCommandSession session = ThreeLines();
            session.Feed("(entdel e2)");

            Assert.Equal("T", Value(session, "(equal (entnext e2) e3)"));
            Assert.Equal("T", Value(session, "(equal (entnext e1) e3)"));

            session.Feed("(entdel e3)");

            Assert.Equal("nil", Value(session, "(entnext e3)"));
            Assert.Equal("nil", Value(session, "(entnext e2)"));
        }

        [Fact]
        public void AnErasedEntity_GivesNoData_ComesBackByASecondEntdel_AndStaysInItsSet()
        {
            CadCommandSession session = ThreeLines();
            session.Feed("(setq ss (ssadd e1 (ssadd)))");
            session.Feed("(ssadd e2 ss)");
            session.Feed("(entdel e2)");

            Assert.Equal("nil", Value(session, "(entget e2)"));
            Assert.Equal("2", Value(session, "(sslength ss)"));
            Assert.Equal("T", Value(session, "(equal (ssname ss 1) e2)"));
            Assert.Equal("T", Value(session, "(if (ssmemb e2 ss) T)"));

            session.Feed("(entdel e2)");

            // AutoCAD 2021 brings it back in its place; here it comes back last, as OOPS brings one back.
            Assert.Equal("T", Value(session, "(if (entget e2) T)"));
        }
    }
}
