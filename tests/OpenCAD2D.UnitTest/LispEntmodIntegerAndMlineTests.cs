using System;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What AutoCAD 2021's console does with a real where a group holds a 32-bit integer, and with an <c>entmod</c> of a MLINE
    /// whose element data no longer fit or of a table without its style (2026-12-24).
    /// </summary>
    public sealed class LispEntmodIntegerAndMlineTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession()
        {
            var session = new CadCommandSession(CadDocument.From(new DxfDatabase("AC1032"), "em2b.dxf"));
            session.Feed(
                "(defun first-of (code l / i r) (setq i 0) (foreach p l (if (and (not r) (= (car p) code)) (setq r i)) (setq i (1+ i))) r)"
            );
            session.Feed(
                "(defun without (n l / i) (setq i -1) (vl-remove-if '(lambda (p) (setq i (1+ i)) (= i n)) l))"
            );
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        [Theory]
        [InlineData("100.7", "(420 . 100)")]
        [InlineData("255.0", "(420 . 255)")]
        [InlineData("-0.7", "(420 . 0)")]
        [InlineData("3.0e10", "(420 . 0)")]
        [InlineData("-5.9", "(420 . 16777211)")]
        [InlineData("-5", "(420 . 16777211)")]
        [InlineData("-2147483648.0", "(420 . 0)")]
        [InlineData("16777216", "(420 . 0)")]
        public void ARealForA32BitInteger_IsCutTowardsNought(string given, string listed)
        {
            CadCommandSession session = NewSession();
            session.Feed("(entmake '((0 . \"LINE\") (420 . " + given + ") (10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))");

            Assert.Equal(listed, Ask(session, "(assoc 420 (entget (entlast)))"));
        }

        [Fact]
        public void ARealForTheNumberOfVerticesAndForExtendedData_IsTaken()
        {
            CadCommandSession session = NewSession();
            session.Feed("(regapp \"GH\")");
            session.Feed(
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2.0) (70 . 1) (10 0.0 0.0) (10 1.0 1.0) (-3 (\"GH\" (1071 . -5.7)))))"
            );

            Assert.Equal("(90 . 2)", Ask(session, "(assoc 90 (entget (entlast)))"));
            Assert.Equal("(-3 (\"GH\" (1071 . -5)))", Ask(session, "(assoc -3 (entget (entlast) '(\"GH\")))"));
        }

        // AutoCAD 2021 never finishes opening the file saved with such a count.
        [Theory]
        [InlineData("-3.0")]
        [InlineData("-3")]
        public void ANegativeNumberOfVerticesOfAnLwpolyline_GivesNil(string count)
        {
            CadCommandSession session = NewSession();
            const string Points = "(10 0.0 0.0) (10 1.0 1.0)";
            string list =
                "'((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . "
                + count
                + ") (70 . 0) "
                + Points
                + ")";

            Assert.Equal("nil", Ask(session, "(entmake " + list + ")"));

            session.Feed("(entmake " + list.Replace("(90 . " + count + ")", "(90 . 2)") + ")");
            session.Feed("(setq l (entget (entlast)))");

            Assert.Equal("nil", Ask(session, "(entmod (subst '(90 . " + count + ") (assoc 90 l) l))"));
            Assert.Equal("T", Ask(session, "(equal l (entget (entlast)) 1e-9)"));
        }

        [Fact]
        public void ARealForA16BitInteger_IsStillABadGroup()
        {
            CadCommandSession session = NewSession();

            Assert.Contains(
                "bad DXF group",
                Ask(session, "(entmake '((0 . \"LINE\") (62 . 2.0) (10 0.0 0.0 0.0) (11 1.0 1.0 0.0)))")
            );
        }

        // AutoCAD 2021 reads past what the list holds, lists what was in memory, and crashes with every 74 and 41 taken away.
        [Theory]
        [InlineData("(without (first-of 41 l) l)")]
        [InlineData("(without (first-of 74 l) l)")]
        [InlineData("(vl-remove-if '(lambda (p) (member (car p) '(74 41))) l)")]
        [InlineData("(subst '(72 . 4) (assoc 72 l) l)")]
        public void EntmodOfAMlineWhoseElementDataDoesNotFit_GivesNilAndLeavesIt(string change)
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.MLINE\" \"0,0\" \"10,0\" \"10,10\" \"\")");
            session.Feed("(setq l (entget (entlast)))");

            Assert.Equal("nil", Ask(session, "(entmod " + change + ")"));
            Assert.Equal("T", Ask(session, "(equal l (entget (entlast)) 1e-9)"));
        }

        [Fact]
        public void EntmodOfAMlineWithoutACountOfFillParameters_KeepsItsElements()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.MLINE\" \"0,0\" \"10,0\" \"10,10\" \"\")");
            session.Feed("(setq l (entget (entlast)))");

            Assert.Equal("T", Ask(session, "(and (entmod (without (first-of 75 l) l)) t)"));
            Assert.Equal("T", Ask(session, "(equal l (entget (entlast)) 1e-9)"));
        }

        [Fact]
        public void EntmodOfATableWithoutItsStyle_KeepsTheStyle()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.-TABLE\" \"3\" \"2\" \"20,20\")");
            session.Feed("(setq l (entget (entlast)))");
            session.Feed("(entmod (vl-remove-if '(lambda (p) (= (car p) 342)) l))");

            Assert.Equal("T", Ask(session, "(equal (assoc 342 l) (assoc 342 (entget (entlast))))"));
        }
    }
}
