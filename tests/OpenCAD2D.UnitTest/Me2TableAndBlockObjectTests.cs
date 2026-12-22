using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entget</c> and <c>entmod</c> of the symbol tables and of the BLOCK and ENDBLK of a block, as AutoCAD 2021's console
    /// answered (2026-12-22): a table has a list of its own, the extension dictionary is listed wherever there is one, and
    /// <c>entmod</c> of the list of a BLOCK is nil.
    /// </summary>
    public sealed class Me2TableAndBlockObjectTests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadCommandSession Metric()
        {
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "me2.dxf"));
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B\") (70 . 0) (10 1.0 2.0 0.0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, "(setq be (tblobjname \"BLOCK\" \"B\"))");
            Value(session, "(defun tb (table name) (cdr (assoc 330 (entget (tblobjname table name)))))");
            Value(session, "(defun codes (e) (mapcar 'car (entget e)))");
            Value(session, "(defun g (c e) (cdr (assoc c (entget e))))");
            Value(session, "(defun ch (e new) (entmod (list (assoc -1 (entget e)) new)))");
            return session;
        }

        // What a form gives, as the lines after it.
        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        [Theory]
        [InlineData("LAYER", "0")]
        [InlineData("LTYPE", "Continuous")]
        [InlineData("STYLE", "Standard")]
        [InlineData("APPID", "ACAD")]
        [InlineData("VPORT", "*Active")]
        public void EntgetOfASymbolTableListsItAsATable(string table, string record)
        {
            CadCommandSession session = Metric();
            Value(session, $"(setq t1 (tb \"{table}\" \"{record}\"))");

            Assert.Equal("(-1 0 2 330 5 100 70)", Value(session, "(codes t1)"));
            Assert.Equal(
                $"(\"TABLE\" \"{table}\" \"AcDbSymbolTable\")",
                Value(session, "(list (g 0 t1) (g 2 t1) (g 100 t1))")
            );
        }

        [Fact]
        public void ATableCountsTheRecordsItHasNow()
        {
            CadCommandSession session = Metric();
            Value(session, "(setq t1 (tb \"LAYER\" \"0\"))");
            string before = Value(session, "(g 70 t1)");

            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"N\") (70 . 0)))"
            );

            Assert.Equal((int.Parse(before) + 1).ToString(), Value(session, "(g 70 t1)"));
            // The blocks of model space and paper space are not counted, and ByBlock and ByLayer are no linetypes of the count.
            Assert.Equal("1", Value(session, "(g 70 (cdr (assoc 330 (entget (cdr (assoc 330 (entget be)))))))"));
            Assert.Equal("1", Value(session, "(g 70 (tb \"LTYPE\" \"Continuous\"))"));
        }

        [Fact]
        public void ATableIsNoEntityToEraseOrToWalkFrom()
        {
            CadCommandSession session = Metric();
            Value(session, "(setq t1 (tb \"STYLE\" \"Standard\"))");

            Assert.Equal("nil", Value(session, "(entdel t1)"));
            Assert.Equal("nil", Value(session, "(entnext t1)"));
            Assert.Equal("nil", Value(session, "(ssadd t1)"));
            Assert.Equal("T", Value(session, "(equal t1 (handent (g 5 t1)))"));
        }

        [Fact]
        public void ATableIsNoActiveXObjectAndIsNotUpdated()
        {
            CadCommandSession session = Metric();
            Value(session, "(vl-load-com)");
            Value(session, "(setq t1 (tb \"LAYER\" \"0\"))");

            Assert.Equal("nil", Value(session, "(vlax-ename->vla-object t1)"));
            Assert.Equal("nil", Value(session, "(entupd t1)"));
        }

        [Fact]
        public void ATableListsItsExtensionDictionaryAfterItsHandleAndBeforeItsOwner()
        {
            CadCommandSession session = Metric();
            Value(session, "(setq t1 (tb \"STYLE\" \"Standard\"))");
            Value(session, "(vlax-ldata-put t1 \"K\" 1)");

            Assert.Equal("(-1 0 2 5 102 360 102 330 100 70)", Value(session, "(codes t1)"));
            Assert.Equal("\"{ACAD_XDICTIONARY\"", Value(session, "(g 102 t1)"));
            Assert.Equal("\"DICTIONARY\"", Value(session, "(g 0 (g 360 t1))"));
            Assert.Equal("1", Value(session, "(vlax-ldata-get t1 \"K\")"));
        }

        [Theory]
        [InlineData("be", "BLOCK")]
        [InlineData("(cdr (assoc -2 (entget (tblobjname \"BLOCK\" \"E\"))))", "ENDBLK")]
        public void TheBlockAndTheEndblkListTheirExtensionDictionary(string name, string type)
        {
            CadCommandSession session = Metric();
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"E\") (70 . 0) (10 0.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, $"(setq e {name})");
            Assert.Equal($"\"{type}\"", Value(session, "(g 0 e)"));
            Value(session, "(setq owner (g 330 e))");

            Value(session, "(vlax-ldata-put e \"K\" 1)");

            Assert.StartsWith("(-1 0 5 102 360 102 330 100", Value(session, "(codes e)"));
            Assert.Equal("\"{ACAD_XDICTIONARY\"", Value(session, "(g 102 e)"));
            Assert.Equal("T", Value(session, "(equal owner (g 330 e))"));
            Assert.Equal("\"DICTIONARY\"", Value(session, "(g 0 (g 360 e))"));
        }

        [Fact]
        public void EntmodOfTheListOfABlockIsNilAndChangesNothing()
        {
            CadCommandSession session = Metric();
            string before = Value(session, "(entget be)");

            Assert.Equal("nil", Value(session, "(entmod (entget be))"));
            Assert.Equal(
                "nil",
                Value(session, "(entmod (subst '(10 5.0 6.0 0.0) (assoc 10 (entget be)) (entget be)))")
            );
            Assert.Equal("nil", Value(session, "(entmod (subst '(2 . \"Z\") (assoc 2 (entget be)) (entget be)))"));
            Assert.Equal(before, Value(session, "(entget be)"));
        }

        [Theory]
        [InlineData("'(70 . 0)")]
        [InlineData("'(4 . \"text\")")]
        [InlineData("'(40 . 1.0)")]
        [InlineData("(cons 330 (namedobjdict))")]
        [InlineData("(cons -2 (tblobjname \"LAYER\" \"0\"))")]
        public void EntmodOfABlockWithAGroupItDoesNotTakeIsNil(string group)
        {
            CadCommandSession session = Metric();
            string before = Value(session, "(entget be)");

            Assert.Equal("nil", Value(session, $"(ch be {group})"));
            Assert.Equal(before, Value(session, "(entget be)"));
        }

        [Fact]
        public void EntmodOfABlockTakesTheBasePointAndTheLayerOfAShortListAndNoOtherGroup()
        {
            CadCommandSession session = Metric();

            Assert.NotEqual("nil", Value(session, "(ch be '(10 5.0 6.0 0.0))"));
            Assert.NotEqual("nil", Value(session, "(ch be '(8 . \"NEW\"))"));
            Assert.NotEqual("nil", Value(session, "(ch be '(2 . \"Z\"))"));
            Assert.NotEqual("nil", Value(session, "(ch be '(1 . \"z.dwg\"))"));

            Assert.Equal(
                "((5.0 6.0 0.0) \"NEW\" \"B\" \"B\")",
                Value(session, "(list (g 10 be) (g 8 be) (g 2 be) (g 1 be))")
            );
            Assert.NotEqual("nil", Value(session, "(tblsearch \"LAYER\" \"NEW\")"));
        }

        [Theory]
        [InlineData("LAYER", "0")]
        [InlineData("DIMSTYLE", "Standard")]
        public void EntmodOfASymbolTableAnswersTheListAndChangesNothing(string table, string record)
        {
            CadCommandSession session = Metric();
            Value(session, $"(setq t1 (tb \"{table}\" \"{record}\"))");
            string before = Value(session, "(entget t1)");

            Assert.Equal("T", Value(session, "(progn (setq l (entget t1)) (equal l (entmod l)))"));
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(progn (setq l (subst '(70 . 99) (assoc 70 (entget t1)) (entget t1))) (equal l (entmod l)))"
                )
            );
            Assert.Equal("nil", Value(session, "(entmod (subst '(5 . \"FFF\") (assoc 5 (entget t1)) (entget t1)))"));
            Assert.Equal(before, Value(session, "(entget t1)"));
        }

        [Fact]
        public void EntmodOfASymbolTableWritesItsExtendedDataInOneUndoStep()
        {
            CadCommandSession session = Metric();
            Value(session, "(setq t1 (tb \"LAYER\" \"0\"))");
            Value(session, "(regapp \"GH\")");

            Value(session, "(entmod (append (entget t1) '((-3 (\"GH\" (1000 . \"v\"))))))");

            Assert.Equal("(-3 (\"GH\" (1000 . \"v\")))", Value(session, "(assoc -3 (entget t1 '(\"GH\")))"));
            session.Document.Undo();
            Assert.Equal("nil", Value(session, "(assoc -3 (entget t1 '(\"GH\")))"));
        }
    }
}
