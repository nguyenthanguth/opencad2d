using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmake</c> and <c>entmakex</c> make the multileader styles and table styles a routine copies with <c>entget</c> and
    /// puts in its dictionary with <c>dictadd</c>, with AutoCAD 2021's defaults for what the list leaves out (console,
    /// 2026-12-24).
    /// </summary>
    public sealed class LispEntmakeStyleObjectTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private const string Mleader = "(0 . \"MLEADERSTYLE\") (100 . \"AcDbMLeaderStyle\")";

        private const string Table = "(0 . \"TABLESTYLE\") (100 . \"AcDbTableStyle\")";

        private static CadCommandSession NewSession() =>
            Define(new CadCommandSession(CadDocument.From(CadTemplate.CreateMetric(), "em2c.dxf")));

        private static CadCommandSession Define(CadCommandSession session)
        {
            session.Feed("(defun body (e) (cdr (member (assoc 100 (entget e)) (entget e))))");
            session.Feed("(defun val (e c) (mapcar 'cdr (vl-remove-if-not '(lambda (g) (= (car g) c)) (entget e))))");
            session.Feed("(defun style (d n) (dictsearch (cdr (assoc -1 (dictsearch (namedobjdict) d))) n))");
            session.Feed("(defun add (d n e) (dictadd (cdr (assoc -1 (dictsearch (namedobjdict) d))) n e))");
            return session;
        }

        private static string Ask(CadCommandSession session, string form)
        {
            session.Feed(form);
            return session.History[session.History.Count - 1];
        }

        private static string Values(CadCommandSession session, string groups, string codes) =>
            Ask(
                session,
                "(progn (setq e (entmakex '(" + groups + "))) (mapcar '(lambda (c) (val e c)) '(" + codes + ")))"
            );

        [Fact]
        public void AMultileaderStyleOfItsMarkerAlone_HasAutoCadsDefaults()
        {
            CadCommandSession session = NewSession();

            Assert.Equal(
                "((179 . 2) (170 . 2) (171 . 1) (172 . 0) (90 . 2) (40 . 0.0) (41 . 0.0) (173 . 1) (91 . -1073741824) "
                    + "(340 . <Entity name: 0>) (92 . -2) (290 . 1) (42 . 0.4) (291 . 1) (43 . 2.0) (3 . \"\") "
                    + "(341 . <Entity name: 0>) (44 . 0.18) (300 . \"\") (342 . <Entity name: 0>) (174 . 7) (178 . 6) "
                    + "(175 . 0) (176 . 0) (93 . -1073741824) (45 . 0.2) (292 . 0) (297 . 0) (46 . 5.0) "
                    + "(343 . <Entity name: 0>) (94 . -1073741824) (47 . 1.0) (49 . 1.0) (140 . 1.0) (293 . 1) (141 . 0.0) "
                    + "(294 . 1) (177 . 0) (142 . 1.0) (295 . 0) (296 . 0) (143 . 0.125) (271 . 0) (272 . 9) (273 . 9) "
                    + "(298 . 1))",
                Ask(session, "(body (entmakex '(" + Mleader + ")))")
            );
        }

        [Theory]
        // A description (3) sets 295, which a later 295 sets again; a repeated group has its last value.
        [InlineData("(3 . \"x\")", "295", "((1))")]
        [InlineData("(295 . 0) (3 . \"x\")", "295", "((1))")]
        [InlineData("(3 . \"x\") (295 . 0)", "295", "((0))")]
        [InlineData("(44 . 5.0) (44 . 7.0) (298 . 0) (179 . 1)", "44 298 179", "((7.0) (0) (1))")]
        [InlineData("(1 . \"x\") (10 1.0 2.0 3.0)", "1 10", "(nil nil)")]
        [InlineData("(290 . 7) (90 . 2.0) (91 . 5.0)", "290 90 91", "((1) (2) (-1073741824))")]
        [InlineData("(91 . -1023410175) (93 . 256) (92 . 100)", "91 93 92", "((-1023410175) (-1073741824) (100))")]
        public void AMultileaderStyle_TakesTheGroupsAsAutoCadDoes(string groups, string codes, string expected)
        {
            Assert.Equal(expected, Values(NewSession(), Mleader + " " + groups, codes));
        }

        [Fact]
        public void ATableStyleOfItsMarkerAlone_HasThreeCellsOfAutoCadsDefaults()
        {
            CadCommandSession session = NewSession();
            const string borders =
                "(274 . -2) (284 . 1) (64 . 0) (275 . -2) (285 . 1) (65 . 0) (276 . -2) (286 . 1) (66 . 0) (277 . -2) "
                + "(287 . 1) (67 . 0) (278 . -2) (288 . 1) (68 . 0) (279 . -2) (289 . 1) (69 . 0)";
            string Cell(string height, int alignment) =>
                " (140 . "
                + height
                + ") (170 . "
                + alignment
                + ") (62 . 0) (63 . 7) (283 . 0) (90 . 512) (91 . 0) "
                + "(1 . \"\") "
                + borders;

            Assert.Equal(
                "((280 . 0) (3 . \"\") (70 . 0) (71 . 0) (40 . 0.06) (41 . 0.06) (280 . 0) (281 . 0)"
                    + Cell("0.18", 2)
                    + Cell("0.25", 5)
                    + Cell("0.18", 5)
                    + ")",
                Ask(session, "(body (entmakex '(" + Table + ")))")
            );
        }

        [Theory]
        // A cell starts at its 7: what comes before the first belongs to none, a fourth is left out.
        [InlineData("(140 . 0.5)", "140 7", "((0.18 0.25 0.18) nil)")]
        [InlineData(
            "(7 . \"standard\") (140 . 0.5) (7 . \"Nope\") (140 . 0.7)",
            "140 7",
            "((0.5 0.7 0.18) (\"Standard\"))"
        )]
        [InlineData(
            "(7 . \"Standard\") (140 . 1.0) (7 . \"Standard\") (140 . 2.0) (7 . \"Standard\") (140 . 3.0) (7 . \"Standard\") (140 . 4.0)",
            "140",
            "((1.0 2.0 3.0))"
        )]
        // The head's groups count wherever they are; the first 280 is the version, the second the title's flag.
        [InlineData(
            "(7 . \"Standard\") (3 . \"late\") (40 . 0.9) (280 . 0) (280 . 1)",
            "3 40 280",
            "((\"late\") (0.9) (0 1))"
        )]
        [InlineData("(70 . 5) (40 . -1.0)", "70 40", "((0) (0.06))")]
        // A true colour gives the colour before it its nearest index.
        [InlineData(
            "(7 . \"Standard\") (62 . 1) (420 . 255) (63 . 2) (421 . 65280)",
            "62 420 63 421",
            "((5 0 0) (255) (3 7 7) (65280))"
        )]
        [InlineData("(7 . \"Standard\") (62 . 300) (284 . 7) (283 . 7)", "62 284 283", "((256 0 0) (1 1 1) (1 0 0))")]
        [InlineData("(7 . \"Standard\") (62 . 257)", "62", "((257 0 0))")]
        // The true colour counts right after its colour alone, the first of two.
        [InlineData("(7 . \"Standard\") (420 . 255)", "62 420", "((0 0 0) nil)")]
        [InlineData("(7 . \"Standard\") (62 . 1) (63 . 2) (420 . 255)", "62 420", "((1 0 0) nil)")]
        [InlineData("(7 . \"Standard\") (62 . 1) (420 . 255) (420 . 65280)", "62 420", "((5 0 0) (255))")]
        // A description, a margin or upwards sets the bit 8 of the flags.
        [InlineData("(3 . \"a\")", "71", "((8))")]
        [InlineData("(71 . 0) (40 . 0.5)", "71", "((8))")]
        [InlineData("(70 . 1)", "71", "((8))")]
        [InlineData("(3 . \"a\") (71 . 0)", "71", "((0))")]
        [InlineData("(70 . 0) (281 . 1) (7 . \"Standard\")", "71", "((0))")]
        [InlineData("(7 . \"Standard\") (63 . 2)", "283", "((1 0 0))")]
        [InlineData("(7 . \"Standard\") (283 . 0) (63 . 2)", "283", "((0 0 0))")]
        public void ATableStyle_TakesTheGroupsAsAutoCadDoes(string groups, string codes, string expected)
        {
            Assert.Equal(expected, Values(NewSession(), Table + " " + groups, codes));
        }

        [Theory]
        [InlineData("((0 . \"MLEADERSTYLE\"))")]
        [InlineData("((0 . \"TABLESTYLE\"))")]
        [InlineData("((0 . \"MLEADERSTYLE\") (100 . \"AcDbMLeaderStyle\") (999 . \"c\"))")]
        [InlineData("((0 . \"TABLESTYLE\") (100 . \"AcDbTableStyle\") (999 . \"c\"))")]
        [InlineData("((0 . \"TABLESTYLE\") (100 . \"AcDbTableStyle\") (280 . 1))")]
        public void AListAutoCadTakesNoStyleFrom_IsNil(string list)
        {
            Assert.Equal("nil", Ask(NewSession(), "(entmakex '" + list + ")"));
        }

        [Theory]
        [InlineData("ACAD_MLEADERSTYLE", Mleader)]
        [InlineData("ACAD_TABLESTYLE", Table)]
        public void AStyleErased_GoesFromBothItsNames(string dictionary, string groups)
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(setq s (entmakex '("
                    + groups
                    + ")) d (cdr (assoc -1 (dictsearch (namedobjdict) \""
                    + dictionary
                    + "\"))))"
            );
            session.Feed("(defun names () (mapcar 'cdr (vl-remove-if-not '(lambda (g) (= (car g) 3)) (entget d))))");
            string names = Ask(session, "(names)");
            session.Feed("(progn (dictadd d \"A1\" s) (dictadd d \"A2\" s) (dictrename d \"A1\" \"B1\"))");
            Assert.Equal("(T T)", Ask(session, "(list (if (member \"B1\" (names)) T) (if (member \"A2\" (names)) T))"));
            Assert.Equal(names, Ask(session, "(progn (entdel s) (names))"));

            Assert.Equal("(nil nil)", Ask(session, "(list (dictsearch d \"A2\") (dictsearch d \"B1\"))"));
            Assert.Equal(names, Ask(session, "(names)"));

            using (var stream = new MemoryStream())
            {
                session.Document.Database.Save(stream);
                string[] file = Encoding.UTF8.GetString(stream.ToArray()).Split('\n').Select(l => l.Trim()).ToArray();
                Assert.DoesNotContain("A2", file);
                Assert.DoesNotContain("B1", file);
            }
        }

        [Theory]
        [InlineData("ACAD_MLEADERSTYLE", "(44 . 5.0)", "(3 . \"mine\")")]
        [InlineData("ACAD_TABLESTYLE", "(40 . 0.5)", "(3 . \"mine\")")]
        public void AStyleCopiedFromItsList_IsInTheDrawingAfterASaveAndGoesWithUndo(
            string dictionary,
            string changed,
            string said
        )
        {
            CadCommandSession session = NewSession();
            string code = changed.Substring(1, changed.IndexOf(' ') - 1);
            session.Feed(
                "(progn (setq l (vl-remove-if '(lambda (g) (member (car g) '(-1 5 102 330))) (style \""
                    + dictionary
                    + "\" \"Standard\"))) (foreach g '("
                    + changed
                    + " "
                    + said
                    + ") (setq l (subst g (assoc (car g) l) l))) (setq new (entmakex l)) (add \""
                    + dictionary
                    + "\" \"New\" new))"
            );
            string list = "(body (cdr (assoc -1 (style \"" + dictionary + "\" \"New\"))))";
            string made = Ask(session, list);
            Assert.Contains(changed, made);
            Assert.Contains(said, made);

            using (var stream = new MemoryStream())
            {
                session.Document.Database.Save(stream);
                DxfDatabase read = DxfDatabase.Parse(Encoding.UTF8.GetString(stream.ToArray()));
                CadCommandSession again = Define(new CadCommandSession(CadDocument.From(read, "again.dxf")));

                // The handles of the styles and linetypes the groups name print as they did.
                Assert.Equal(made, Ask(again, list));
            }

            session.Feed("U");
            Assert.Equal("nil", Ask(session, "(style \"" + dictionary + "\" \"New\")"));
        }
    }
}
