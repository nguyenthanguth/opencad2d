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
        public void ATableCopyWithoutItsStyle_GetsTheCurrentOne()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.-TABLE\" \"3\" \"2\" \"80,0\")");
            session.Feed("(setq old (entget (entlast)))");

            Assert.Equal("T", Ask(session, "(and (entmake (vl-remove (assoc 342 old) old)) t)"));

            Assert.Equal("T", Ask(session, "(equal (assoc 342 (entget (entlast))) (assoc 342 old))"));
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

            // The library writes the solid anew, -0 as 0 in it: the head of the data and the count of lines stay.
            Assert.Equal(
                "T",
                Ask(
                    session,
                    "(progn (setq lines (vl-remove-if-not '(lambda (p) (= (car p) 1)) (entget (entlast))) given '("
                        + Lines
                        + ")) (and (= (length lines) (length given)) (equal (car lines) (car given))))"
                )
            );
        }

        [Theory]
        [InlineData("((0 . \"WIPEOUT\") (100 . \"AcDbWipeout\"))")]
        [InlineData("((0 . \"IMAGE\") (100 . \"AcDbEntity\") (100 . \"AcDbRasterImage\"))")]
        [InlineData(
            "((0 . \"MLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbMline\") (2 . \"STANDARD\") (11 0.0 0.0 0.0) (11 1.0 0.0 0.0))"
        )]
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

        // AutoCAD 2021 reads the element data of a MLINE in order: a group left out makes it read what is not there, crash in
        // entmake, or crash opening the file that was saved.
        [Theory]
        [InlineData("(without (first-of 41 l) l)")]
        [InlineData("(without (first-of 74 l) l)")]
        [InlineData("(without (first-of 72 l) l)")]
        [InlineData("(without (first-of 73 l) l)")]
        [InlineData("(subst '(72 . 4) (assoc 72 l) l)")]
        [InlineData("(subst '(73 . 3) (assoc 73 l) l)")]
        [InlineData("(vl-remove-if '(lambda (p) (member (car p) '(74 41 75 42))) l)")]
        public void AMlineWhoseElementDataDoesNotFit_GivesNil(string change)
        {
            CadCommandSession session = MlineList();

            Assert.Equal("nil", Ask(session, "(entmake " + change + ")"));

            Assert.Equal("1", Count(session));
        }

        [Fact]
        public void AMlineListWithoutACountOfFillParameters_GetsNone()
        {
            CadCommandSession session = MlineList();

            Assert.Equal("T", Ask(session, "(and (entmake (without (first-of 75 l) l)) t)"));

            Assert.Equal("T", Ask(session, "(equal (bare old) (bare (entlast)) 1e-9)"));
        }

        private static CadCommandSession MlineList()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.MLINE\" \"0,0\" \"10,0\" \"10,10\" \"\")");
            session.Feed("(setq old (entlast) l (entget old))");
            session.Feed(
                "(defun first-of (code l / i r) (setq i 0) (foreach p l (if (and (not r) (= (car p) code)) (setq r i)) (setq i (1+ i))) r)"
            );
            session.Feed(
                "(defun without (n l / i) (setq i -1) (vl-remove-if '(lambda (p) (setq i (1+ i)) (= i n)) l))"
            );
            return session;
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
            Assert.Equal(6, again.Database.ModelSpace.Count());

            Assert.Equal(session.Document.Database.ModelSpace.Count(), again.Database.ModelSpace.Count());
            Assert.Equal(
                session.Document.Database.ModelSpace.Select(e => e.GetType()),
                again.Database.ModelSpace.Select(e => e.GetType())
            );
        }

        [Theory]
        [InlineData("(command \"_.MLINE\" \"0,0\" \"10,0\" \"10,10\" \"\")")]
        [InlineData("(command \"_.WIPEOUT\" \"20,0\" \"30,0\" \"30,10\" \"\")")]
        [InlineData("(command \"_.MLEADER\" \"40,0\" \"50,10\" \"hello\" \"\")")]
        [InlineData("(command \"_.-TABLE\" \"3\" \"2\" \"80,0\")")]
        [InlineData("(command \"_.CIRCLE\" \"100,0\" \"5\") (command \"_.REGION\" (entlast) \"\")")]
        public void ACopyOfAnEntityWithALinetypeOfItsOwn_IsMadeWithIt(string maker)
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"LTYPE\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLinetypeTableRecord\") (2 . \"DD\") (70 . 0) (3 . \"dd\") (72 . 65) (73 . 2) (40 . 3.0) (49 . 2.0) (74 . 0) (49 . -1.0) (74 . 0)))"
            );
            session.Feed(maker);
            session.Feed("(entmod (append (entget (entlast)) '((6 . \"DD\"))))");
            session.Feed("(setq old (entlast))");
            Assert.Equal("(6 . \"DD\")", Ask(session, "(assoc 6 (entget old))"));

            Assert.Equal("T", Ask(session, "(if (entmake (entget old)) T)"));

            Assert.Equal("nil", Ask(session, "(equal old (entlast))"));
            Assert.Equal("(6 . \"DD\")", Ask(session, "(assoc 6 (entget (entlast)))"));
        }

        [Fact]
        public void ATableOfABlockNameTheDrawingLacks_GetsABlockOfItsOwn()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.-TABLE\" \"3\" \"2\" \"80,0\")");
            session.Feed("(setq l (entget (entlast)))");

            session.Feed("(entmake (subst '(2 . \"*T99\") (assoc 2 l) l))");

            Assert.Equal("2", Count(session));
            Assert.Equal(
                "T",
                Ask(
                    session,
                    "(= (cdr (assoc 2 (entget (entlast)))) (cdr (assoc 2 (entget (cdr (assoc 343 (entget (entlast))))))))"
                )
            );
        }

        // AutoCAD 2021 makes such a flag 1, and refuses a DXF that holds the other number.
        [Fact]
        public void AFlagOtherThanNoughtOrOne_IsMadeOne()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.MLEADER\" \"40,0\" \"50,10\" \"hello\" \"\")");
            session.Feed("(setq l (entget (entlast)))");
            Assert.Equal("T", Ask(session, "(if (assoc 290 l) T)"));

            Assert.Equal("T", Ask(session, "(if (entmake (subst '(290 . 7) (assoc 290 l) l)) T)"));

            Assert.Equal("(290 . 1)", Ask(session, "(assoc 290 (entget (entlast)))"));
        }

        [Fact]
        public void ACopyMadeInPaperSpace_IsInPaperSpaceWhenTheDrawingIsReadAgain()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"MLINE\") (67 . 1) (100 . \"AcDbEntity\") (100 . \"AcDbMline\") (2 . \"Standard\")))"
            );
            session.Feed(
                "(entmake '((0 . \"WIPEOUT\") (67 . 1) (100 . \"AcDbEntity\") (100 . \"AcDbWipeout\") (71 . 2) (14 0.0 0.0) (14 1.0 0.0) (14 1.0 1.0)))"
            );
            session.Feed(
                "(entmake '((0 . \"TOLERANCE\") (67 . 1) (100 . \"AcDbEntity\") (100 . \"AcDbFcf\") (1 . \"a\")))"
            );

            var again = CadDocument.From(DxfDatabase.Parse(Saved(session)), "em2.dxf");

            Assert.Empty(again.Database.ModelSpace);
            Assert.Equal(3, again.Database.PaperSpace.Count());
        }

        [Fact]
        public void AnUnevenTableList_IsNilAndTheRoutineGoesOn()
        {
            CadCommandSession session = NewSession();

            session.Feed(
                "(progn (entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 1.0))) (setq r (entmake '((0 . \"ACAD_TABLE\") (100 . \"AcDbEntity\") (100 . \"AcDbBlockReference\") (10 0.0 100.0 0.0) (100 . \"AcDbTable\") (91 . 7) (92 . 2) (141 . 9.0) (142 . 40.0) (142 . 40.0) (171 . 1) (172 . 0) (173 . 0) (174 . 0) (175 . 1) (176 . 1) (91 . 0) (178 . 0) (145 . 0.0) (1 . \"A\") (171 . 1) (172 . 0) (173 . 0) (174 . 0) (175 . 1) (176 . 1) (91 . 0) (178 . 0) (145 . 0.0) (1 . \"A\")))) (entmake '((0 . \"CIRCLE\") (10 0.0 0.0 0.0) (40 . 1.0))))"
            );

            Assert.Equal("T", Ask(session, "(null r)"));
            Assert.Equal("2", Count(session));
        }

        [Fact]
        public void AHandMadeTable_IsGivenABlockAndDrawn()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"ACAD_TABLE\") (100 . \"AcDbEntity\") (100 . \"AcDbBlockReference\") (10 0.0 100.0 0.0) (100 . \"AcDbTable\") (91 . 1) (92 . 2) (141 . 9.0) (142 . 40.0) (142 . 40.0) (171 . 1) (172 . 0) (173 . 0) (174 . 0) (175 . 1) (176 . 1) (91 . 0) (178 . 0) (145 . 0.0) (1 . \"A\") (171 . 1) (172 . 0) (173 . 0) (174 . 0) (175 . 1) (176 . 1) (91 . 0) (178 . 0) (145 . 0.0) (1 . \"A\")))"
            );

            Assert.Equal("\"ACAD_TABLE\"", Ask(session, "(cdr (assoc 0 (entget (entlast))))"));
            Assert.Equal("(91 . 1)", Ask(session, "(assoc 91 (entget (entlast)))"));
            Assert.Equal(
                "T",
                Ask(
                    session,
                    "(and (tblsearch \"BLOCK\" (cdr (assoc 2 (entget (entlast))))) (cdr (assoc -2 (tblsearch \"BLOCK\" (cdr (assoc 2 (entget (entlast))))))) T)"
                )
            );
        }

        [Theory]
        [InlineData("AC1024")]
        [InlineData("AC1027")]
        [InlineData("AC1032")]
        public void ARegionOfItsList_IsWrittenAsItsDrawingsVersionWritesIt(string version)
        {
            var session = new CadCommandSession(CadDocument.From(new DxfDatabase(version), "em2.dxf"));
            session.Feed("(command \"_.CIRCLE\" \"100,0\" \"5\") (command \"_.REGION\" (entlast) \"\")");
            session.Feed("(setq old (entlast))");

            Assert.Equal("(70 . 1)", Ask(session, "(assoc 70 (entget old))"));
            Assert.Equal("T", Ask(session, "(if (entmake (entget old)) T)"));

            string saved = Saved(session);
            string record = saved.Substring(saved.LastIndexOf("\nREGION\n", StringComparison.Ordinal));
            record = record.Substring(0, record.IndexOf("\n  0\n", StringComparison.Ordinal));
            Assert.Equal(version == "AC1024", record.Contains("\n  1\n"));
            var again = CadDocument.From(DxfDatabase.Parse(saved), "em2.dxf");
            Assert.Equal(2, again.Database.ModelSpace.Count());
        }

        [Fact]
        public void EntmodOfARegionOfADataStore_WritesNoSolidLines()
        {
            CadCommandSession session = NewSession();
            session.Feed("(command \"_.CIRCLE\" \"100,0\" \"5\") (command \"_.REGION\" (entlast) \"\")");
            string before = Saved(session);

            Assert.Equal("T", Ask(session, "(if (entmod (entget (entlast))) T)"));

            Assert.Equal(before, Saved(session));
        }

        [Fact]
        public void AnImageOfADefinitionWithNoBoundary_GetsTheRectangleOfItsPixels()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(setq def (entmakex '((0 . \"IMAGEDEF\") (100 . \"AcDbRasterImageDef\") (1 . \"pic.bmp\") (10 4.0 2.0))))"
            );
            session.Feed(
                "(entmake (list '(0 . \"IMAGE\") '(100 . \"AcDbEntity\") '(100 . \"AcDbRasterImage\") (cons 340 def)))"
            );

            Assert.Equal("(71 . 1)", Ask(session, "(assoc 71 (entget (entlast)))"));
            Assert.Equal("(91 . 2)", Ask(session, "(assoc 91 (entget (entlast)))"));
            Assert.Equal(
                "((14 -0.5 -0.5 0.0) (14 3.5 1.5 0.0))",
                Ask(session, "(vl-remove-if-not '(lambda (p) (= (car p) 14)) (entget (entlast)))")
            );
        }

        [Fact]
        public void TheRasterGroupsInAnyOrder_AreWrittenInTheirOwn()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"WIPEOUT\") (100 . \"AcDbEntity\") (100 . \"AcDbWipeout\") (14 -0.5 -0.5) (14 0.5 -0.5) (14 0.5 0.5) (91 . 7) (71 . 2) (12 0.0 10.0 0.0) (11 10.0 0.0 0.0) (10 5.0 5.0 0.0)))"
            );

            Assert.Equal(
                "(90 10 11 12 13 340 70 280 281 282 283 290 360 71 91 14 14 14)",
                Ask(
                    session,
                    "(mapcar 'car (vl-remove-if '(lambda (p) (member (car p) '(-1 0 330 5 100 67 410 8 6))) (entget (entlast))))"
                )
            );
            Assert.Equal("(91 . 3)", Ask(session, "(assoc 91 (entget (entlast)))"));
            Assert.Equal("(10 5.0 5.0 0.0)", Ask(session, "(assoc 10 (entget (entlast)))"));
        }

        [Fact]
        public void AToleranceDirection_IsOfLengthOne_AndAMlineTakesTheNameOfItsStyle()
        {
            CadCommandSession session = NewSession();
            session.Feed(
                "(entmake '((0 . \"TOLERANCE\") (100 . \"AcDbEntity\") (100 . \"AcDbFcf\") (11 3.0 4.0 0.0)))"
            );

            Assert.Equal("(11 0.6 0.8 0.0)", Ask(session, "(assoc 11 (entget (entlast)))"));

            session.Feed(
                "(entmake '((0 . \"MLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbMline\") (2 . \"Standard\")))"
            );
            session.Feed("(setq st (cdr (assoc 340 (entget (entlast)))))");
            session.Feed(
                "(entmake (list '(0 . \"MLINE\") '(100 . \"AcDbEntity\") '(100 . \"AcDbMline\") '(2 . \"other\") (cons 340 st)))"
            );
            Assert.Equal("(2 . \"STANDARD\")", Ask(session, "(assoc 2 (entget (entlast)))"));
        }

        [Fact]
        public void AShortMultileaderList_GetsTheDefaultsOfItsSections()
        {
            CadCommandSession session = NewSession();

            session.Feed(
                "(entmake '((0 . \"MULTILEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbMLeader\") (300 . \"CONTEXT_DATA{\") (10 20.0 60.0 0.0) (290 . 1) (304 . \"HAND\") (12 20.0 60.0 0.0) (302 . \"LEADER{\") (10 20.0 60.0 0.0) (304 . \"LEADER_LINE{\") (10 0.0 50.0 0.0) (305 . \"}\") (303 . \"}\") (301 . \"}\")))"
            );

            foreach (string expected in new[] { "(172 . 2)", "(95 . 6)", "(174 . 1)", "(295 . 1)" })
            {
                string code = expected.Substring(1, expected.IndexOf(' ') - 1);
                Assert.Equal(
                    expected,
                    Ask(session, "(assoc " + code + " (cdr (member '(301 . \"}\") (entget (entlast)))))").Trim()
                );
            }

            Assert.Equal("(40 . 1.0)", Ask(session, "(assoc 40 (entget (entlast)))"));
            Assert.Equal("(270 . 2)", Ask(session, "(assoc 270 (entget (entlast)))"));
            Assert.Equal("(91 . 0)", Ask(session, "(assoc 91 (member '(304 . \"LEADER_LINE{\") (entget (entlast))))"));
        }

        [Theory]
        [InlineData(" (305 . \"}\") (303 . \"}\")")]
        [InlineData(" (303 . \"}\") (305 . \"}\") (301 . \"}\")")]
        [InlineData(" (305 . \"}\") (303 . \"}\") (301 . \"}\") (301 . \"}\")")]
        public void AMultileaderWhoseSectionsDoNotClose_IsNil(string ending)
        {
            CadCommandSession session = NewSession();

            Assert.Equal(
                "nil",
                Ask(
                    session,
                    "(entmake '((0 . \"MULTILEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbMLeader\") (300 . \"CONTEXT_DATA{\") (10 20.0 60.0 0.0) (290 . 1) (304 . \"HAND\") (12 20.0 60.0 0.0) (302 . \"LEADER{\") (10 20.0 60.0 0.0) (304 . \"LEADER_LINE{\") (10 0.0 50.0 0.0)"
                        + ending
                        + "))"
                )
            );
            Assert.Equal("0", Count(session));
        }

        [Fact]
        public void AMultileaderWithNoWords_IsNil()
        {
            CadCommandSession session = NewSession();

            Assert.Equal(
                "nil",
                Ask(
                    session,
                    "(entmake '((0 . \"MULTILEADER\") (100 . \"AcDbEntity\") (100 . \"AcDbMLeader\") (300 . \"CONTEXT_DATA{\") (290 . 1) (301 . \"}\")))"
                )
            );
        }
    }
}
