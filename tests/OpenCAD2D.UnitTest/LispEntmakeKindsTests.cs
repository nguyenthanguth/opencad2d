using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmake</c> and <c>entmakex</c> make the kinds AutoCAD 2021 makes: a MLINE, a WIPEOUT, a TOLERANCE, a MULTILEADER,
    /// an IMAGE with its IMAGEDEF, an ACAD_TABLE and a REGION, each from the list its <c>entget</c> gives, with AutoCAD's
    /// defaults (console, 2026-12-23).
    /// </summary>
    public sealed class LispEntmakeKindsTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession NewSession()
        {
            var session = new CadCommandSession(CadDocument.From(new DxfDatabase("AC1032"), "em2.dxf"));
            session.Feed(
                "(defun bare (e) (vl-remove-if '(lambda (p) (member (car p) '(-1 5 330 360 102 92 160 310))) (entget e)))"
            );
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        private static string Count(CadCommandSession session) =>
            Ask(session, "(if (ssget \"_X\") (sslength (ssget \"_X\")) 0)");

        private static string Saved(CadCommandSession session)
        {
            using (var stream = new MemoryStream())
            {
                session.Document.Database.Save(stream);
                return Encoding.UTF8.GetString(stream.ToArray()).Replace("\r", string.Empty);
            }
        }

        [Theory]
        [InlineData("(command \"_.MLINE\" \"0,0\" \"10,0\" \"10,10\" \"\")", "MLINE")]
        [InlineData("(command \"_.WIPEOUT\" \"20,0\" \"30,0\" \"30,10\" \"\")", "WIPEOUT")]
        [InlineData("(command \"_.MLEADER\" \"40,0\" \"50,10\" \"hello\" \"\")", "MULTILEADER")]
        [InlineData(
            "(entmake '((0 . \"TOLERANCE\") (100 . \"AcDbEntity\") (100 . \"AcDbFcf\") (10 120.0 0.0 0.0) (1 . \"a\")))",
            "TOLERANCE"
        )]
        public void TheListOfAnEntity_MakesAnotherOfTheSameGroups(string maker, string type)
        {
            CadCommandSession session = NewSession();
            session.Feed(maker);
            session.Feed("(setq old (entlast))");
            Assert.Equal("\"" + type + "\"", Ask(session, "(cdr (assoc 0 (entget old)))"));
            string before = Count(session);

            Assert.Equal("T", Ask(session, "(and (entmake (entget old)) (not (equal old (entlast))))"));

            Assert.Equal("T", Ask(session, "(equal (bare old) (bare (entlast)) 1e-9)"));
            Assert.NotEqual(before, Count(session));
        }

        [Theory]
        [InlineData(
            "MLINE",
            "AcDbMline",
            "((0 . \"MLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbMline\") (2 . \"STANDARD\"))"
        )]
        [InlineData("IMAGE", "AcDbRasterImage", "((0 . \"IMAGE\") (100 . \"AcDbEntity\") (100 . \"AcDbRasterImage\"))")]
        [InlineData("TOLERANCE", "AcDbFcf", "((0 . \"TOLERANCE\") (100 . \"AcDbEntity\") (100 . \"AcDbFcf\"))")]
        public void TheMarkersAlone_MakeWhatAutoCadMakes(string type, string marker, string list)
        {
            CadCommandSession session = NewSession();

            Assert.Equal("\"" + type + "\"", Ask(session, "(cdr (assoc 0 (entget (entmakex '" + list + "))))"));
            Assert.Equal("\"" + marker + "\"", Ask(session, "(cdr (assoc 100 (reverse (entget (entlast)))))"));
        }

        [Fact]
        public void AWipeoutOfABoundaryAndNoOtherGroup_HasAutoCadsDefaults()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"WIPEOUT\") (100 . \"AcDbEntity\") (100 . \"AcDbWipeout\") (71 . 2) (91 . 3) (14 -0.5 0.5) (14 0.5 0.5) (14 0.5 -0.5)))"
            );

            foreach (
                string expected in new[]
                {
                    "(90 . 0)",
                    "(10 0.0 0.0 0.0)",
                    "(11 1.0 0.0 0.0)",
                    "(12 0.0 1.0 0.0)",
                    "(13 1.0 1.0 0.0)",
                    "(70 . 7)",
                    "(280 . 0)",
                    "(281 . 50)",
                    "(282 . 50)",
                    "(283 . 0)",
                    "(290 . 0)",
                }
            )
            {
                string code = expected.Substring(1, expected.IndexOf(' ') - 1);
                Assert.Equal(expected, Ask(session, "(assoc " + code + " (entget (entlast)))"));
            }
        }

        [Fact]
        public void ATableMadeFromItsList_HasABlockOfItsOwn()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.-TABLE\" \"3\" \"2\" \"80,0\")");
            session.Feed("(setq old (entlast))");

            Assert.Equal("T", Ask(session, "(and (entmake (entget old)) (not (equal old (entlast))))"));

            session.Feed("(defun cells (e) (vl-remove-if '(lambda (p) (member (car p) '(2 343))) (bare e)))");
            Assert.Equal("T", Ask(session, "(equal (cells old) (cells (entlast)) 1e-9)"));
            Assert.Equal(
                "T",
                Ask(
                    session,
                    "(= (cdr (assoc 2 (entget (entlast)))) (cdr (assoc 2 (entget (cdr (assoc 343 (entget (entlast))))))))"
                )
            );
        }

        [Fact]
        public void ARegion_KeepsTheLinesOfItsSolid()
        {
            // The circle of radius 5 at (100, 0) made a region, as AutoCAD 2021's entget lists its ACIS data.
            const string Lines =
                @"(1 . ""mmloo nm m k          "") (1 . ""ni ^*+0;:,4 ^*+0\\^[ mo ^LR mmiqoqoqijjlj QK o  "") (1 . ""mjqlfffffffffffffgjg fqfffffffffffffffjkh:roh nqooooooooooooooooli:rno "") (1 . "">,27:>;:- {rn rn _nl mmiqoqoqijjlj |"") (1 . ""=0;& {rn rn {rn {m {rn {rn |"") (1 . ""3*2/ {rn rn {rn {rn {l {n |"") (1 . "",7:33 {rn rn {rn {rn {rn {k {rn {m |"") (1 . ""9><: {rn rn {rn {rn {j {l {rn {i 90-(>-; ;0*=3: 0*+ |"") (1 . ""300/ {rn rn {rn {rn {h {k |"") (1 . ""/3>1:r,*-9><: {rn rn {rn noo o o o o n n o o 90-(>-;@) V V V V |"") (1 . ""<0:;8: {rn rn {rn {h {h {rn {g 90-(>-; {j o {rn |"") (1 . "":;8: {rn rn {rn {f rlqnknjfmijljgfhflnni {f lqnknjfmijljgfhflnni {h {no 90-(>-; _h *1410(1 |"") (1 . ""):-+:' {rn rn {rn {g m {nn |"") (1 . "":336/,:r<*-): {rn rn {rn noo o o o o n rj ro o n V V |"") (1 . ""/061+ {rn rn {rn noj iqnmlmllffjhlihiimgm:rni o |"")";
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"REGION\") (100 . \"AcDbEntity\") (100 . \"AcDbModelerGeometry\") (70 . 1) "
                    + Lines
                    + "))"
            );

            Assert.Equal(
                "T",
                Ask(
                    session,
                    "(equal (vl-remove-if-not '(lambda (p) (= (car p) 1)) (entget (entlast))) '(" + Lines + "))"
                )
            );
        }

        [Theory]
        [InlineData("((0 . \"WIPEOUT\") (100 . \"AcDbWipeout\"))")]
        [InlineData("((0 . \"WIPEOUT\") (100 . \"AcDbEntity\") (100 . \"AcDbWipeout\"))")]
        [InlineData("((0 . \"WIPEOUT\") (100 . \"AcDbEntity\") (100 . \"ACDBWIPEOUT\"))")]
        [InlineData("((0 . \"MLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbMline\"))")]
        [InlineData("((0 . \"MLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbMline\") (2 . \"none\"))")]
        [InlineData("((0 . \"MULTILEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbMLeader\") (270 . 2))")]
        [InlineData("((0 . \"ACAD_TABLE\") (100 . \"AcDbEntity\") (100 . \"AcDbBlockReference\") (10 0.0 0.0 0.0))")]
        [InlineData("((0 . \"REGION\") (100 . \"AcDbEntity\") (100 . \"AcDbModelerGeometry\") (70 . 1))")]
        public void AListThatCannotBeMade_GivesNilAndLeavesTheDrawingAsItWas(string list)
        {
            CadCommandSession session = NewSession();
            session.Feed("(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0)))");
            string before = Saved(session);

            Assert.Equal("nil", Ask(session, "(entmake '" + list + ")"));

            Assert.Equal("1", Count(session));
            Assert.Equal(before, Saved(session));
        }

        [Fact]
        public void AMlineMadeByEntmake_IsOneUndoStep()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"MLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbMline\") (2 . \"Standard\")))"
            );
            Assert.Equal("1", Count(session));

            session.Feed("(command \"_.U\")");

            Assert.Equal("0", Count(session));
        }

        [Fact]
        public void ATolerance_TakesTheCurrentStyleForOneTheDrawingLacks_AndListsItsNormalAndDirection()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"TOLERANCE\") (100 . \"AcDbEntity\") (100 . \"AcDbFcf\") (3 . \"nosuch\") (1 . \"a\")))"
            );

            Assert.Equal("T", Ask(session, "(= (cdr (assoc 3 (entget (entlast)))) (getvar \"DIMSTYLE\"))"));
            Assert.Equal("(210 0.0 0.0 1.0)", Ask(session, "(assoc 210 (entget (entlast)))"));
            Assert.Equal("(11 1.0 0.0 0.0)", Ask(session, "(assoc 11 (entget (entlast)))"));
        }

        [Fact]
        public void AnImageOfADefinitionMadeByEntmakex_HasItsReactorAndItsClassInTheFile()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(setq def (entmakex '((0 . \"IMAGEDEF\") (100 . \"AcDbRasterImageDef\") (1 . \"pic.bmp\") (10 4.0 2.0) (281 . 2))))"
            );

            Assert.Equal("(10 4.0 2.0 0.0)", Ask(session, "(assoc 10 (entget def))"));
            Assert.Equal("(11 0.0 0.0 0.0)", Ask(session, "(assoc 11 (entget def))"));
            session.Feed(
                "(dictadd (namedobjdict) \"EM2_IMAGES\" (entmakex '((0 . \"DICTIONARY\") (100 . \"AcDbDictionary\"))))"
            );
            session.Feed("(dictadd (cdr (assoc -1 (dictsearch (namedobjdict) \"EM2_IMAGES\"))) \"pic\" def)");
            session.Feed(
                "(entmake (list '(0 . \"IMAGE\") '(100 . \"AcDbEntity\") '(100 . \"AcDbRasterImage\") (cons 340 def) '(13 4.0 2.0 0.0)))"
            );

            Assert.Equal("T", Ask(session, "(equal def (cdr (assoc 340 (entget (entlast)))))"));
            Assert.Equal("(13 4.0 2.0 0.0)", Ask(session, "(assoc 13 (entget (entlast)))"));
            string saved = Saved(session);
            Assert.Contains("\nIMAGEDEF_REACTOR\n", saved);
            Assert.Contains("\nAcDbRasterImageDef\n", saved);
        }

        [Fact]
        public void AnEntityMadeFromItsList_IsTheSameAfterTheDrawingIsSavedAndRead()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.MLINE\" \"0,0\" \"10,0\" \"10,10\" \"\")");
            session.Feed("(entmake (entget (entlast)))");
            session.Feed("(command \"_.WIPEOUT\" \"20,0\" \"30,0\" \"30,10\" \"\")");
            session.Feed("(entmake (entget (entlast)))");
            session.Feed("(command \"_.-TABLE\" \"3\" \"2\" \"80,0\")");
            session.Feed("(entmake (entget (entlast)))");
            string first = Saved(session);

            var again = CadDocument.From(DxfDatabase.Parse(first), "em2.dxf");

            Assert.Equal(session.Document.Database.ModelSpace.Count(), again.Database.ModelSpace.Count());
            Assert.Equal(
                session.Document.Database.ModelSpace.Select(e => e.GetType()),
                again.Database.ModelSpace.Select(e => e.GetType())
            );
        }
    }
}
