using System;
using System.IO;
using System.Text;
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

        private static CadCommandSession NewSession(string version = null)
        {
            var session = new CadCommandSession(
                CadDocument.From(version == null ? CadTemplate.CreateMetric() : new DxfDatabase(version), "em2c.dxf")
            );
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

        [Fact]
        public void ASolidMarkedAsOneWithoutIts350_IsNil()
        {
            CadCommandSession session = NewSession();

            Assert.Equal("nil", Make(session, "3DSOLID", "'(100 . \"AcDb3dSolid\") '(2 . \"{x}\")"));

            Assert.Equal("1", Ask(session, "(sslength (ssget \"_X\"))"));
        }

        // The list of a solid of a drawing of R2007 or R2010 has its marker and 350 without a 2.
        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1018")]
        [InlineData("AC1021")]
        [InlineData("AC1024")]
        [InlineData("AC1027")]
        [InlineData("AC1032")]
        public void ASolidOfADrawingOfAnyVersion_IsMadeAgainOfItsOwnList(string version)
        {
            foreach (string type in new[] { "3DSOLID", "BODY", "REGION" })
            {
                CadCommandSession session = NewSession(version);

                Assert.Equal("T", Make(session, type));
                Assert.Equal("T", Ask(session, "(if (entmake (entget (setq a (entlast)))) T)"));
                Assert.Equal("(T T)", Ask(session, "(list (equal (sat a) (sat (entlast))) (> (length (sat a)) 13))"));
            }
        }

        // Two of the lines changed about, one taken out, a newer modeler (23100): AutoCAD 2021 makes a solid of nothing, and
        // opens no DWG with the first two.
        [Theory]
        [InlineData("(append (take 6 l) (list (nth 7 l) (nth 6 l)) (after 8 l))")]
        [InlineData("(append (take 6 l) (after 7 l))")]
        [InlineData("(take (1- (length l)) l)")]
        [InlineData("(take 3 l)")]
        [InlineData("(cons '(1 . \"mlnoo nm m k          \") (cdr l))")]
        [InlineData("'((1 . \"hello world\") (1 . \"abc\") (1 . \"def\") (1 . \"ghi\"))")]
        public void ASolidOfDamagedLines_IsNilInADrawingOfAnyVersion(string lines)
        {
            foreach (string version in new[] { "AC1015", "AC1018", "AC1024", "AC1032" })
            {
                foreach (string type in new[] { "3DSOLID", "BODY", "REGION" })
                {
                    CadCommandSession session = NewSession(version);
                    session.Feed("(defun take (n l / r) (repeat n (setq r (cons (car l) r) l (cdr l))) (reverse r))");
                    session.Feed("(defun after (n l) (repeat n (setq l (cdr l))) l)");
                    session.Feed("(setq l '(" + Lines + ") h '((0 . \"" + type + "\") " + Modeler + "))");

                    Assert.Equal("T", Ask(session, "(if (entmake (append h l)) T)"));
                    Assert.Equal("nil", Ask(session, "(entmake (append h " + lines + "))"));
                    Assert.Equal("2", Ask(session, "(sslength (ssget \"_X\"))"));
                }
            }
        }

        // AutoCAD 2021 gives a solid the lines of another, passes over lines given without their marker, and answers nil for
        // lines it reads no solid from.
        [Theory]
        [InlineData("AC1015")]
        [InlineData("AC1024")]
        [InlineData("AC1032")]
        public void EntmodOfASolid_TakesLinesThatAreASolidAndNoOthers(string version)
        {
            foreach (string type in new[] { "3DSOLID", "BODY", "REGION" })
            {
                CadCommandSession session = NewSession(version);
                Make(session, type);
                session.Feed("(progn (setq a (entlast)) (entmake (entget a)) (setq b (entlast)))");
                session.Feed("(command \"_.MOVE\" b \"\" \"0,0\" \"100,0\")");
                session.Feed("(setq was (sat a) other (sat b))");
                session.Feed(
                    "(defun given (l / r d) (foreach g (entget a) (if (= (car g) 1) (if (not d) (setq d T r (append "
                        + "(reverse (mapcar '(lambda (x) (cons 1 x)) l)) r))) (setq r (cons g r)))) (reverse r))"
                );

                Assert.Equal("nil", Ask(session, "(equal was other)"));
                Assert.Equal("nil", Ask(session, "(entmod (given '(\"zzz\")))"));
                Assert.Equal("nil", Ask(session, "(entmod (given nil))"));
                Assert.Equal("nil", Ask(session, "(entmod (given (reverse (cdr (reverse other)))))"));
                // Lines alone, with no marker: taken on a 3DSOLID and changing nothing, nil on a BODY and a REGION (console,
                // 2026-12-25).
                Assert.Equal(
                    type == "3DSOLID" ? "(T T)" : "(nil T)",
                    Ask(session, "(list (if (entmod (list (cons -1 a) '(1 . \"zzz\"))) T) (equal was (sat a)))")
                );
                Assert.Equal("(T T)", Ask(session, "(list (if (entmod (given other)) T) (equal other (sat a)))"));
                Assert.Equal("3", Ask(session, "(sslength (ssget \"_X\"))"));

                session.Feed("(command \"_.UNDO\" \"1\")");

                Assert.Equal("(T 3)", Ask(session, "(list (equal was (sat a)) (sslength (ssget \"_X\")))"));
            }
        }

        // AutoCAD 2021 discards a DXF of R2010 that has a 3DSOLID without: "Class separator for class AcDb3dSolid expected".
        [Theory]
        [InlineData("AC1015", 0)]
        [InlineData("AC1024", 1)]
        [InlineData("AC1032", 1)]
        public void ASolidOfAListWithoutItsMarker_HasItInTheFile(string version, int markers)
        {
            CadCommandSession session = NewSession(version);
            Make(session, "3DSOLID");
            var file = new MemoryStream();
            session.Document.Database.Save(file);

            Assert.Equal(
                markers,
                Encoding.UTF8.GetString(file.ToArray()).Split(new[] { "AcDb3dSolid" }, StringSplitOptions.None).Length
                    - 1
            );
        }

        [Theory]
        [InlineData("BODY")]
        [InlineData("REGION")]
        public void ABodyMarkedAsASolid_IsNil(string type)
        {
            Assert.Equal(
                "nil",
                Make(NewSession(), type, "'(100 . \"AcDb3dSolid\") '(2 . \"{x}\") (cons 350 (entlast))")
            );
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
