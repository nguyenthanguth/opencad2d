using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The lists <c>entmod</c> answers <c>nil</c> to for their subclass markers or their plot style, as AutoCAD 2021's console
    /// does, and the obliquing of a TEXT brought into one turn.
    /// </summary>
    public class EntmodMarkerRefusalTests
    {
        private const string Xdata = "'(-3 (\"EMAPP\" (1000 . \"x\")))";

        private static CadCommandSession Start()
        {
            CadCommandSession session = Session(Blank());
            session.Lisp.Run(
                "(regapp \"EMAPP\") (defun strip (g) (vl-remove-if '(lambda (q) (= (car q) 100)) g))"
                    + " (defun last-list () (entget (entlast)))"
            );
            return session;
        }

        private static string Value(CadCommandSession session, string form) =>
            session.Lisp.Run("(vl-prin1-to-string " + form + ")").Output.Trim('"');

        // "nil" where entmod answered nil, "list" where it answered the list.
        private static string Modified(CadCommandSession session, string list) =>
            Value(session, "(if (entmod " + list + ") \"list\" \"nil\")").Trim('\\', '"');

        private const string Spline =
            "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 8) (71 . 3) (72 . 8) (73 . 4)"
            + " (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0)"
            + " (10 0.0 0.0 0.0) (10 3.0 5.0 0.0) (10 7.0 5.0 0.0) (10 10.0 0.0 0.0)))";

        private const string Polyline =
            "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (70 . 0)"
            + " (10 0.0 0.0) (10 5.0 5.0)))";

        private const string Line = "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)))";

        private const string Circle = "(entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 5.0)))";

        [Theory]
        [InlineData(Spline)]
        [InlineData(Polyline)]
        public void AWholeListWithoutItsMarkers_AndWithXdata_IsRefusedOnTheNewerKinds(string make)
        {
            CadCommandSession session = Start();
            session.Lisp.Run(make);

            Assert.Equal("nil", Modified(session, "(append (strip (last-list)) (list " + Xdata + "))"));
            Assert.Equal("list", Modified(session, "(list (assoc -1 (last-list)) " + Xdata + ")"));
            Assert.Equal("list", Modified(session, "(append (last-list) (list " + Xdata + "))"));
        }

        [Fact]
        public void AWholeListWithoutItsMarkers_AndWithXdata_IsTakenOnTheOlderKinds()
        {
            CadCommandSession session = Start();
            session.Lisp.Run(Line);

            Assert.Equal("list", Modified(session, "(append (strip (last-list)) (list " + Xdata + "))"));
        }

        [Theory]
        [InlineData(Line)]
        [InlineData(Circle)]
        public void APlotStyleWithNoMarker_IsRefusedOnTheOlderKinds(string make)
        {
            CadCommandSession session = Start();
            session.Lisp.Run(make);

            Assert.Equal(
                "nil",
                Modified(session, "(list (assoc -1 (last-list)) (cons 390 (cdr (assoc -1 (last-list)))))")
            );
            Assert.Equal(
                "nil",
                Modified(session, "(list (assoc -1 (last-list)) (cons 390 (cdr (assoc -1 (last-list)))) '(62 . 2))")
            );
        }

        [Fact]
        public void ADimensionListWithAMarkerTwice_IsRefused()
        {
            CadCommandSession session = Start();
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), P(5, 5));

            Assert.Equal("list", Modified(session, "(append (last-list) (list " + Xdata + "))"));
            Assert.Equal("nil", Modified(session, "(append (last-list) '((100 . \"AcDbDimension\")))"));
            Assert.Equal("nil", Modified(session, "(append (last-list) (list '(100 . \"AcDbEntity\") " + Xdata + "))"));
        }

        [Theory]
        [InlineData("90.0", "2.03541")]
        [InlineData("-1.0", "5.28319")]
        [InlineData("1.0", "1.0")]
        public void TheObliquingOfAText_IsBroughtIntoOneTurn(string given, string kept)
        {
            CadCommandSession session = Start();

            session.Lisp.Run(
                "(entmake (list '(0 . \"TEXT\") '(10 0.0 0.0 0.0) '(40 . 2.5) '(1 . \"abc\") (cons 51 " + given + ")))"
            );
            Assert.Equal("(51 . " + kept + ")", Value(session, "(assoc 51 (last-list))"));

            session.Lisp.Run("(entmod (subst '(51 . 0.5) (assoc 51 (last-list)) (last-list)))");
            session.Lisp.Run("(entmod (subst (cons 51 " + given + ") (assoc 51 (last-list)) (last-list)))");
            Assert.Equal("(51 . " + kept + ")", Value(session, "(assoc 51 (last-list))"));
        }
    }
}
