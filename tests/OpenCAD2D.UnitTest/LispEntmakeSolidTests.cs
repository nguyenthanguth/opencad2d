using System;
using System.IO;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmake</c> of a BODY and a 3DSOLID from the list <c>entget</c> gives, and <c>entget</c> of their solid's lines, as
    /// AutoCAD 2021's console takes and lists them in drawings of R2004 and R2018 (2026-12-24). The lines are those of a
    /// circle of radius 5 made a region.
    /// </summary>
    public sealed class LispEntmakeSolidTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private const string Lines =
            @"(1 . ""mmloo nm m k          "") (1 . ""ni ^*+0;:,4 ^*+0\\^[ mo ^LR mmiqoqoqijjlj QK o  "") (1 . ""mjqlfffffffffffffgjg fqfffffffffffffffjkh:roh nqooooooooooooooooli:rno "") (1 . "">,27:>;:- {rn rn _nl mmiqoqoqijjlj |"") (1 . ""=0;& {rn rn {rn {m {rn {rn |"") (1 . ""3*2/ {rn rn {rn {rn {l {n |"") (1 . "",7:33 {rn rn {rn {rn {rn {k {rn {m |"") (1 . ""9><: {rn rn {rn {rn {j {l {rn {i 90-(>-; ;0*=3: 0*+ |"") (1 . ""300/ {rn rn {rn {rn {h {k |"") (1 . ""/3>1:r,*-9><: {rn rn {rn noo o o o o n n o o 90-(>-;@) V V V V |"") (1 . ""<0:;8: {rn rn {rn {h {h {rn {g 90-(>-; {j o {rn |"") (1 . "":;8: {rn rn {rn {f rlqnknjfmijljgfhflnni {f lqnknjfmijljgfhflnni {h {no 90-(>-; _h *1410(1 |"") (1 . ""):-+:' {rn rn {rn {g m {nn |"") (1 . "":336/,:r<*-): {rn rn {rn noo o o o o n rj ro o n V V |"") (1 . ""/061+ {rn rn {rn noj iqnmlmllffjhlihiimgm:rni o |"")";

        private const string Modeler = "(100 . \"AcDbEntity\") (100 . \"AcDbModelerGeometry\") (70 . 1) ";

        private const string Marked = "(100 . \"AcDb3dSolid\") (2 . \"{x}\") (cons 350 (entlast))";

        private static CadCommandSession NewSession()
        {
            var session = new CadCommandSession(CadDocument.From(CadTemplate.CreateMetric(), "em2c.dxf"));
            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))");
            session.Feed("(defun sat (e) (mapcar 'cdr (vl-remove-if-not '(lambda (p) (= (car p) 1)) (entget e))))");
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        private static string Make(CadCommandSession session, string type, string tail = "") =>
            Ask(
                session,
                "(if (entmake (append (list '(0 . \""
                    + type
                    + "\")) '("
                    + Modeler
                    + Lines
                    + ") (list "
                    + tail
                    + "))) T)"
            );

        [Theory]
        [InlineData("BODY", "")]
        [InlineData("3DSOLID", "")]
        [InlineData("3DSOLID", "'(100 . \"AcDb3dSolid\") '(2 . \"{x}\") (cons 350 (entlast))")]
        public void ASolidOfItsList_IsMadeAndListsItsLines(string type, string tail)
        {
            CadCommandSession session = NewSession();

            Assert.Equal("T", Make(session, type, tail));

            Assert.Equal("\"" + type + "\"", Ask(session, "(cdr (assoc 0 (entget (entlast))))"));
            Assert.Equal("T", Ask(session, "(= (length (sat (entlast))) (length '(" + Lines + ")))"));
            // Its own list makes it again, in a drawing of R2018, where the lines are in the data store of the file.
            Assert.Equal("T", Ask(session, "(if (entmake (entget (entlast))) T)"));
            Assert.Equal("3", Ask(session, "(sslength (ssget \"_X\"))"));
        }

        [Theory]
        [InlineData("'(100 . \"AcDb3dSolid\") (cons 350 (entlast))")]
        [InlineData("'(100 . \"AcDb3dSolid\") '(2 . \"{x}\")")]
        public void ASolidMarkedAsOneWithoutIts2Or350_IsNil(string tail)
        {
            CadCommandSession session = NewSession();

            Assert.Equal("nil", Make(session, "3DSOLID", tail));

            Assert.Equal("1", Ask(session, "(sslength (ssget \"_X\"))"));
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void ASolidMadeByEntmake_IsInASavedDrawing(string extension)
        {
            CadCommandSession session = NewSession();
            Make(session, "3DSOLID");
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + extension);

            try
            {
                if (extension == ".dwg")
                {
                    GeometryHelper.Dwg.DwgWriter.Write(session.Document.Database, path);
                }
                else
                {
                    session.Document.Database.Save(path);
                }

                var again = new CadCommandSession(CadDocument.From(CadDrawingFile.Open(path), path));
                again.Feed("(setq e (ssname (ssget \"_X\" '((0 . \"3DSOLID\"))) 0))");

                Assert.Equal("T", Ask(again, "(if (assoc 1 (entget e)) T)"));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void UndoTakesBackASolid()
        {
            CadCommandSession session = NewSession();

            foreach (string line in new[] { "LINE", "0,0", "1,1", "" })
            {
                session.Feed(line);
            }

            Make(session, "BODY");
            session.Feed("U");

            Assert.Equal("nil", Ask(session, "(ssget \"_X\" '((0 . \"BODY\")))"));
        }
    }
}
