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

        // AutoCAD 2021 (probe c14/review1/ac/q): the last entity erased, one made after it, entnext of the erased one gives it.
        [Fact]
        public void EntnextOfTheErasedLastEntity_IsTheOneMadeAfterIt()
        {
            CadCommandSession session = ThreeLines();
            session.Feed("(entdel e3)");
            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 5.0 0.0) (11 10.0 5.0 0.0)))");

            Assert.Equal("T", Value(session, "(equal (entnext e3) (entlast))"));

            session.Feed("(entdel (entlast))");

            Assert.Equal("nil", Value(session, "(entnext e3)"));
        }

        // An entity brought back stands last here, though AutoCAD has it in its place: it is not one made after.
        [Fact]
        public void EntnextOfTheErasedLastEntity_IsNotOneBroughtBack()
        {
            CadCommandSession session = ThreeLines();
            session.Feed("(entdel e3)");
            session.Feed("(entdel e2)");
            session.Feed("(entdel e2)");

            Assert.Equal("nil", Value(session, "(entnext e3)"));
        }

        // The same of lines read from a file: erased ones in their places, one made since after them all.
        [Fact]
        public void EntnextOfAnErasedEntityReadFromAFile_WalksOnFromItsPlace()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".dxf");
            ThreeLines().Document.SaveAs(path, "AC1032", null);
            CadCommandSession session = Session(CadDocument.Open(path));
            System.IO.File.Delete(path);
            session.Feed("(setq e1 (entnext) e2 (entnext e1) e3 (entnext e2))");

            session.Feed("(entdel e2)");
            Assert.Equal("T", Value(session, "(equal (entnext e2) e3)"));

            // An erased one that stands before the erased one asked about, brought back, is not what follows.
            session.Feed("(entdel e3)");
            session.Feed("(entdel e2)");
            Assert.Equal("nil", Value(session, "(entnext e3)"));

            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 5.0 0.0) (11 10.0 5.0 0.0)))");
            session.Feed("(setq e4 (entlast))");
            Assert.Equal("T", Value(session, "(equal (entnext e3) e4)"));

            // Brought back, e2 has its old place for an erased one before it, as AutoCAD 2021 has it.
            session.Feed("(entdel e1)");
            // Its name here is that of the copy brought back, so the two are told by their handles.
            Assert.Equal("T", Value(session, "(equal (assoc 5 (entget (entnext e1))) (assoc 5 (entget e2)))"));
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
