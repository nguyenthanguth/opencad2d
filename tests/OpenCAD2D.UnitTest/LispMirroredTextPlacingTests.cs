using System.Globalization;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The first point <c>entmake</c> and <c>entmod</c> work out for a justified TEXT, ATTDEF or ATTRIB, written backwards or
    /// upside down, against AutoCAD 2021 (accoreconsole): "Hello jy" of tahoma.ttf 10 high held at (200, 0).
    /// </summary>
    public class LispMirroredTextPlacingTests
    {
        private const string Style =
            "(progn (entmake (list (quote (0 . \"STYLE\")) (quote (100 . \"AcDbSymbolTableRecord\")) "
            + "(quote (100 . \"AcDbTextStyleTableRecord\")) (cons 2 \"Tah\") (quote (70 . 0)) (quote (40 . 0.0)) "
            + "(quote (41 . 1.0)) (quote (50 . 0.0)) (quote (71 . 0)) (quote (42 . 2.5)) (cons 3 \"tahoma.ttf\") "
            + "(quote (4 . \"\")))) (princ))";

        private const string Words =
            "(quote (10 100.0 0.0 0.0)) (quote (11 200.0 0.0 0.0)) (cons 40 10.0) (cons 1 \"Hello jy\") (cons 7 \"Tah\")";

        private static (double X, double Y) Made(string kind, string extra)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, Style);
            string list = "(list (quote (0 . \"" + kind + "\")) " + Words + " " + extra + ")";
            Run(session, "(progn (entmake " + list + ") (princ))");
            return Printed(session, "(entlast)");
        }

        private static (double X, double Y) Printed(CadCommandSession session, string name)
        {
            Run(
                session,
                "(progn (setq p (cdr (assoc 10 (entget "
                    + name
                    + ")))) (princ (strcat (rtos (car p) 2 3) \" \" (rtos (cadr p) 2 3))) (princ))"
            );
            string[] parts = session.History[session.History.Count - 1].Split(' ');
            return (
                double.Parse(parts[0], CultureInfo.InvariantCulture),
                double.Parse(parts[1], CultureInfo.InvariantCulture)
            );
        }

        private static void Near((double X, double Y) read, double x, double y)
        {
            Assert.InRange(read.X, x - 0.002, x + 0.002);
            Assert.InRange(read.Y, y - 0.002, y + 0.002);
        }

        [Theory]
        [InlineData("(cons 72 2) (cons 71 2)", 245.306, 0.0)]
        [InlineData("(cons 72 1) (cons 71 2)", 222.653, 0.0)]
        [InlineData("(cons 72 1) (cons 73 2) (cons 71 4)", 177.347, 5.0)]
        [InlineData("(cons 72 2) (cons 73 3) (cons 71 6)", 245.306, 10.0)]
        [InlineData("(cons 73 1) (cons 71 4)", 200.0, -2.841)]
        [InlineData("(cons 72 4) (cons 73 1)", 177.347, -3.805)]
        [InlineData("(cons 72 4) (cons 71 2)", 222.653, -3.805)]
        [InlineData("(cons 72 2) (cons 73 2) (cons 50 0.5) (cons 71 2)", 242.157, 17.333)]
        [InlineData("(cons 72 2) (cons 73 2) (cons 51 0.3) (cons 41 0.7) (cons 71 2)", 231.714, -5.0)]
        [InlineData("(cons 72 3) (cons 71 2)", 100.0, 0.0)]
        public void Entmake_PlacesAMirroredTextAsAutoCad(string extra, double x, double y) =>
            Near(Made("TEXT", extra), x, y);

        [Theory]
        [InlineData("(cons 72 1)", 177.347, 0.0)]
        [InlineData("(cons 72 2) (cons 74 2) (cons 71 2)", 245.306, -5.0)]
        public void Entmake_PlacesAJustifiedAttribute_AsAutoCad(string extra, double x, double y)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, Style);
            Run(session, "(command \"_.LINE\" \"0,0\" \"1,0\" \"\")");
            Run(session, "(command \"_.-BLOCK\" \"BB\" \"0,0\" (entlast) \"\")");
            Run(
                session,
                "(progn (entmake (list (quote (0 . \"INSERT\")) (quote (66 . 1)) (cons 2 \"BB\") (quote (10 0.0 0.0 0.0))))"
                    + " (entmake (list (quote (0 . \"ATTRIB\")) "
                    + Words
                    + " (quote (2 . \"T\")) (quote (70 . 0)) "
                    + extra
                    + ")) (entmake (quote ((0 . \"SEQEND\")))) (princ))"
            );

            Near(Printed(session, "(entnext (entlast))"), x, y);
        }

        [Fact]
        public void Entmod_PlacesAMirroredTextAsAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, Style);
            Run(
                session,
                "(progn (entmake (list (quote (0 . \"TEXT\")) (quote (10 100.0 0.0 0.0)) (cons 40 10.0) "
                    + "(cons 1 \"Hello jy\") (cons 7 \"Tah\") (cons 71 2))) (setq e (entlast)) "
                    + "(entmod (append (entget e) (list (cons 72 2) (cons 73 2) (cons 11 (list 200.0 0.0 0.0))))) (princ))"
            );

            Near(Printed(session, "e"), 245.306, -5.0);
        }
    }
}
