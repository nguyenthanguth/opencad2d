using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The faults the review of the core AutoLISP (R6) found in what a routine hands to the drawing: a string with a line
    /// break given to <c>entmod</c> or <c>entmakex</c> (AutoCAD keeps it and writes it in caret form, <c>a^Jb</c>), a whole
    /// number for a scale or a turn of an INSERT, the comma form of an <c>initget</c> keyword, the layer names, colours,
    /// radii and lineweights AutoCAD refuses or corrects, and a real that is no number. Each probe was also run in AutoCAD
    /// 2021's accoreconsole, the answer written beside the test.
    /// </summary>
    public sealed class LispReviewR6Tests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Start() => Session(Blank());

        // What a form gives and writes, as the lines after its echo.
        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            string text = string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
            text = Regex.Replace(text, @"<Entity name: [0-9A-Fa-f]+>", "<Entity name: *>");
            return Regex.Replace(text, @"\(5 \. ""[0-9A-Fa-f]+""\)", "(5 . \"*\")");
        }

        // The drawing as a file holds it, read again.
        private static string Saved(CadCommandSession session) => session.Document.Database.ToText();

        private static DxfDatabase Reopened(CadCommandSession session) => DxfDatabase.Parse(Saved(session));

        #region A string with a control character

        [Fact]
        public void EntmodOfATextWithALineBreak_KeepsTheStringAndTheSavedDrawingReads()
        {
            // AutoCAD 2021 (console): the entmod gives the list, (assoc 1 (entget (entlast))) is (1 . "a\nb") and SAVEAS DXF
            // writes the words as a^Jb.
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"TEXT\") (10 0 0 0) (40 . 2.5) (1 . \"abc\")))");
            Value(session, "(setq e (entget (entlast)))");

            Assert.NotEqual("nil", Value(session, "(entmod (subst (cons 1 \"a\\nb\") (assoc 1 e) e))"));

            Assert.Equal(
                "\"same\"",
                Value(session, "(if (= (cdr (assoc 1 (entget (entlast)))) \"a\\nb\") \"same\" \"other\")")
            );
            string text = Saved(session);
            Assert.Contains("\na^Jb\n", text);
            Assert.Single(Reopened(session).ModelSpace.OfType<DxfDBText>());
        }

        [Fact]
        public void EntmodOfAnMTextWithALineBreak_KeepsTheStringAndTheSavedDrawingReads()
        {
            CadCommandSession session = Start();
            Value(
                session,
                "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0 0 0) (40 . 2.5) (1 . \"abc\")))"
            );
            Value(session, "(setq e (entget (entlast)))");

            Assert.NotEqual("nil", Value(session, "(entmod (subst (cons 1 \"c\\nd\") (assoc 1 e) e))"));

            Assert.Equal(
                "\"same\"",
                Value(session, "(if (= (cdr (assoc 1 (entget (entlast)))) \"c\\nd\") \"same\" \"other\")")
            );
            Assert.Single(Reopened(session).ModelSpace.OfType<DxfMText>());
        }

        [Fact]
        public void EntmakexOfAnXrecordWithALineBreak_KeepsItsGroupsAndTheSavedDrawingReads()
        {
            // AutoCAD 2021 (console): the XRECORD keeps (1 . "line1\nline2") (40 . 1.0).
            CadCommandSession session = Start();
            Value(
                session,
                "(setq x (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"line1\\nline2\") (40 . 1.0))))"
            );
            Value(session, "(dictadd (namedobjdict) \"PROBE\" x)");

            Assert.Equal(
                "\"same\"",
                Value(session, "(if (= (cdr (assoc 1 (entget x))) \"line1\\nline2\") \"same\" \"other\")")
            );
            Assert.Equal("1.0", Value(session, "(cdr (assoc 40 (entget x)))"));
            Assert.Contains("line1^Jline2", Saved(session));

            CadCommandSession again = Session(CadDocument.From(Reopened(session), "x.dxf"));
            Value(again, "(setq y (cdr (assoc -1 (dictsearch (namedobjdict) \"PROBE\"))))");
            Assert.Equal(
                "\"same\"",
                Value(again, "(if (= (cdr (assoc 1 (entget y))) \"line1\\nline2\") \"same\" \"other\")")
            );
        }

        [Fact]
        public void ATextWithACaretAndATab_IsWrittenInCaretFormAndGivenBackAsItWas()
        {
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"TEXT\") (10 0 0 0) (40 . 2.5) (1 . \"x^y\\tz\")))");

            Assert.Equal(
                "\"same\"",
                Value(session, "(if (= (cdr (assoc 1 (entget (entlast)))) \"x^y\\tz\") \"same\" \"other\")")
            );
            Assert.Contains("\nx^ y^Iz\n", Saved(session));

            CadCommandSession again = Session(CadDocument.From(Reopened(session), "x.dxf"));
            Assert.Equal(
                "\"same\"",
                Value(again, "(if (= (cdr (assoc 1 (entget (entnext)))) \"x^y\\tz\") \"same\" \"other\")")
            );
        }

        [Fact]
        public void EntmakeOfATextWithALineBreak_KeepsTheString()
        {
            // AutoCAD 2021 (console): entmake of a TEXT with "x\ny" keeps the string; ours gave "x y".
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"TEXT\") (10 0 0 0) (40 . 2.5) (1 . \"x\\ny\")))");

            Assert.Equal(
                "\"same\"",
                Value(session, "(if (= (cdr (assoc 1 (entget (entlast)))) \"x\\ny\") \"same\" \"other\")")
            );
        }

        [Fact]
        public void EntmodOfALayerNameWithALineBreak_GivesNilAndLeavesTheEntity()
        {
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq e (entget (entlast)))");

            Assert.Equal("nil", Value(session, "(entmod (subst (cons 8 \"A\\nB\") (assoc 8 e) e))"));

            Assert.Equal("\"0\"", Value(session, "(cdr (assoc 8 (entget (entlast))))"));
            Assert.Single(Reopened(session).ModelSpace.OfType<DxfLine>());
        }

        #endregion

        #region An INSERT with whole numbers

        private static CadCommandSession WithBlock()
        {
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BLKA\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            return session;
        }

        [Fact]
        public void EntmakeOfAnInsertWithWholeScalesAndTurn_TakesThemAsReals()
        {
            // AutoCAD 2021 (console): (41 . 2.0) and (50 . 1.0).
            CadCommandSession session = WithBlock();
            Value(
                session,
                "(entmake '((0 . \"INSERT\") (2 . \"BLKA\") (10 50 0 0) (41 . 2) (42 . 3) (43 . 4) (50 . 1)))"
            );

            Assert.Equal("2.0", Value(session, "(cdr (assoc 41 (entget (entlast))))"));
            Assert.Equal("3.0", Value(session, "(cdr (assoc 42 (entget (entlast))))"));
            Assert.Equal("4.0", Value(session, "(cdr (assoc 43 (entget (entlast))))"));
            Assert.Equal("1.0", Value(session, "(cdr (assoc 50 (entget (entlast))))"));
        }

        [Fact]
        public void EntmakeOfAnInsertWithAttributesAndWholeScales_TakesThemAsReals()
        {
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BLKB\") (70 . 2) (10 0 0 0)))");
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0 2 0) (40 . 2.5) (1 . \"D\") (3 . \"P\") (2 . \"T1\") (70 . 0)))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(
                session,
                "(entmake '((0 . \"INSERT\") (2 . \"BLKB\") (66 . 1) (10 20 0 0) (41 . 2) (42 . 2) (43 . 2) (50 . 1)))"
            );
            Value(session, "(entmake '((0 . \"ATTRIB\") (10 20 2 0) (40 . 2.5) (1 . \"V\") (2 . \"T1\") (70 . 0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");

            Assert.Equal("(0 . \"INSERT\")", Value(session, "(assoc 0 (entget (entlast)))"));
            Assert.Equal("2.0", Value(session, "(cdr (assoc 41 (entget (entlast))))"));
            Assert.Equal("1.0", Value(session, "(cdr (assoc 50 (entget (entlast))))"));
        }

        #endregion

        #region initget keywords with a comma

        private static string Answer(string keywords, string typed)
        {
            CadCommandSession session = Run(
                Start(),
                "(progn (initget \"" + keywords + "\") (getkword \"K: \"))",
                typed
            );
            return session.History.Last().TrimEnd();
        }

        [Theory]
        [InlineData("LT")]
        [InlineData("lt")]
        [InlineData("LTY")]
        [InlineData("LTYP")]
        [InlineData("LTYPE")]
        public void InitgetWithTheCommaForm_GivesTheKeywordBeforeTheComma(string typed)
        {
            // AutoCAD 2021 (console): (initget "LTYPE,LT Color") gives "LTYPE" for LT, LTY, LTYP and LTYPE.
            Assert.Equal("\"LTYPE\"", Answer("LTYPE,LT Color", typed));
        }

        [Fact]
        public void InitgetWithTheCommaForm_LeavesTheOtherKeywordsAlone()
        {
            Assert.Equal("\"Color\"", Answer("LTYPE,LT Color", "C"));
        }

        [Fact]
        public void InitgetWithTheCommaForm_DoesNotTakeThePartAfterTheCommaAsAKeyword()
        {
            // AutoCAD 2021 (console): (initget "LT,LTYPE Color") and LTY: Invalid option keyword.
            CadCommandSession session = Run(
                Start(),
                "(progn (initget \"LT,LTYPE Color\") (getkword \"K: \"))",
                "LTY",
                "LT"
            );

            Assert.Contains(session.History, l => l.TrimEnd() == "Invalid option keyword.");
            Assert.Equal("\"LT\"", session.History.Last().TrimEnd());
        }

        #endregion

        #region Values AutoCAD refuses or corrects

        [Fact]
        public void EntmakeOfALineOnALayerWithAnIllegalName_GivesNilAndMakesNoLayer()
        {
            // AutoCAD 2021 (console): nil.
            CadCommandSession session = Start();

            Assert.Equal("nil", Value(session, "(entmake '((0 . \"LINE\") (8 . \"A<B>C\") (10 0 0 0) (11 10 0 0)))"));

            Assert.False(session.Document.Database.LayerTable.Has("A<B>C"));
            Assert.Empty(All<DxfLine>(session.Document.ModelSpace));
        }

        [Fact]
        public void EntmodToALayerWithAnIllegalName_GivesNilAndTheRoutineGoesOn()
        {
            // AutoCAD 2021 (console): nil, no error. Ours ended the routine with "internal error".
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq e (entget (entlast)))");

            Assert.Equal("nil", Value(session, "(entmod (subst (cons 8 \"A<B>C\") (assoc 8 e) e))"));
            Assert.Equal("\"went on\"", Value(session, "(progn \"went on\")"));
            Assert.False(session.Document.Database.LayerTable.Has("A<B>C"));
            Assert.Equal("\"0\"", Value(session, "(cdr (assoc 8 (entget (entlast))))"));
        }

        [Fact]
        public void EntmakeOfAnAttributeOnALayerWithAnIllegalName_GivesNil()
        {
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BLKB\") (70 . 2) (10 0 0 0)))");
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0 2 0) (40 . 2.5) (1 . \"D\") (3 . \"P\") (2 . \"T1\") (70 . 0)))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, "(entmake '((0 . \"INSERT\") (2 . \"BLKB\") (66 . 1) (10 20 0 0)))");

            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"ATTRIB\") (8 . \"A<B\") (10 20 2 0) (40 . 2.5) (1 . \"V\") (2 . \"T1\") (70 . 0)))"
                )
            );
            Assert.False(session.Document.Database.LayerTable.Has("A<B"));
        }

        [Fact]
        public void EntmodWithAColourOutsideZeroTo256_GivesNil()
        {
            // AutoCAD 2021 (console): (entmod (append e '((62 . 300)))) is nil.
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq e (entget (entlast)))");

            Assert.Equal("nil", Value(session, "(entmod (append e '((62 . 300))))"));
            Assert.Equal("nil", Value(session, "(entmod (append e '((62 . -5))))"));
            Assert.Equal("nil", Value(session, "(assoc 62 (entget (entlast)))"));
            Assert.NotEqual("nil", Value(session, "(entmod (append e '((62 . 256))))"));
        }

        [Fact]
        public void EntmakeWithAColourOutsideZeroTo256_GivesNil()
        {
            CadCommandSession session = Start();

            Assert.Equal("nil", Value(session, "(entmake '((0 . \"LINE\") (62 . 300) (10 0 0 0) (11 10 0 0)))"));
            Assert.Empty(All<DxfLine>(session.Document.ModelSpace));
        }

        [Fact]
        public void EntmakeOfACircleWithANegativeRadius_MakesRadiusOneAndSaysSo()
        {
            // AutoCAD 2021 (console): "Invalid circle radius (-5.0000) defaulted to 1.0000." and a circle of radius 1.
            CadCommandSession session = Start();

            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . -5.0)))");

            Assert.Equal("1.0", Value(session, "(cdr (assoc 40 (entget (entlast))))"));
            Assert.Contains(session.History, l =>
                l.TrimEnd() == "Invalid circle radius (-5.0000) defaulted to 1.0000."
            );
        }

        [Fact]
        public void EntmodWithALineweightNotInTheList_StoresMinusThree()
        {
            // AutoCAD 2021 (console): (370 . 7) is stored as (370 . -3).
            CadCommandSession session = Start();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq e (entget (entlast)))");

            Value(session, "(entmod (append e '((370 . 7))))");

            Assert.Equal("-3", Value(session, "(cdr (assoc 370 (entget (entlast))))"));

            Value(session, "(entmod (append (entget (entlast)) '((370 . 25))))");
            Assert.Equal("25", Value(session, "(cdr (assoc 370 (entget (entlast))))"));
        }

        #endregion

        #region A real that is no number

        [Fact]
        public void EntmakeWithARealThatIsNotFinite_GivesNilSoTheSavedFileHasNoInfinityOrNan()
        {
            CadCommandSession session = Start();

            Assert.Equal("nil", Value(session, "(entmake (list '(0 . \"CIRCLE\") '(10 0 0 0) (cons 40 (exp 1000))))"));
            Assert.Equal(
                "nil",
                Value(session, "(entmake (list '(0 . \"LINE\") (list 10 (- (exp 1000) (exp 1000)) 0 0) '(11 1 1 0)))")
            );
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq e (entget (entlast)))");
            Assert.Equal("nil", Value(session, "(entmod (subst (list 11 (exp 1000) 0 0) (assoc 11 e) e))"));

            string text = Saved(session);
            Assert.DoesNotContain("Infinity", text);
            Assert.DoesNotContain("NaN", text);
            Assert.Single(Reopened(session).ModelSpace.OfType<DxfLine>());
        }

        #endregion
    }

    /// <summary>The <c>wcmatch</c> of a pattern with many stars: it answers in milliseconds, not in the time every split of the text takes.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LispWildcardSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        [Trait("Category", "Timing")]
        public void WcmatchOfSixStarsOnALongText_AnswersAtOnce()
        {
            CadCommandSession session = Session(Blank());
            string text = new string('a', 200);
            var watch = Stopwatch.StartNew();

            session.Feed("(wcmatch \"" + text + "\" \"*a*a*a*a*a*a*b\")");

            watch.Stop();
            Assert.Equal("nil", session.History.Last().TrimEnd());
            Assert.True(watch.ElapsedMilliseconds < 1000, "wcmatch took " + watch.ElapsedMilliseconds + " ms");
        }

        [Fact]
        public void WcmatchOfSixStarsOnALongText_StillFindsAMatch()
        {
            CadCommandSession session = Session(Blank());
            string text = new string('a', 200) + "b";

            session.Feed("(wcmatch \"" + text + "\" \"*a*a*a*a*a*a*b\")");

            Assert.Equal("T", session.History.Last().TrimEnd());
        }
    }
}
