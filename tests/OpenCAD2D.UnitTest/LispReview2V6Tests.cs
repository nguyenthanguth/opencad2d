using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The faults Review 2 found in the core AutoLISP (area V6), each with what AutoCAD 2021's accoreconsole gave for the same
    /// forms (probes p1 to p6 of the review): <c>entmod</c> and <c>entdel</c> of an object on a locked layer, <c>entmod</c> of
    /// a dimension that cannot be drawn, <c>entmake</c> of extended data inside a block, a relation before a string in an
    /// <c>ssget</c> filter, the case of an ATTDEF prompt, <c>vl-cmdf</c> in a reactor callback and <c>vl-catch-all-apply</c>
    /// with the function alone.
    /// </summary>
    public sealed class LispReview2V6Tests : IDisposable
    {
        // Ends the routine a test left waiting, so no worker thread outlives its test.
        public void Dispose() => WaitingRoutines.EndAll();

        #region Locked layers

        // The plan drawing: A8 is a line on the locked layer Locked, A1 one on Steel, which is not.
        private static CadCommandSession OnALockedLayer()
        {
            CadCommandSession session = Session(Plan());
            Value(session, "(setq l (handent \"A8\"))");
            return session;
        }

        [Theory]
        [InlineData("(entmod (append (entget l) (list (cons 62 1))))")]
        [InlineData("(entmod (subst (list 10 1.0 40.0 0.0) (assoc 10 (entget l)) (entget l)))")]
        [InlineData("(entmod (subst (cons 8 \"NEWLAY\") (assoc 8 (entget l)) (entget l)))")]
        public void EntmodOfALineOnALockedLayer_GivesNilAndChangesNothing(string form)
        {
            CadCommandSession session = OnALockedLayer();
            string before = Value(session, "(entget l)");

            // AutoCAD 2021 (V6 p1): nil, the line as it was, and no layer NEWLAY
            Assert.Equal("nil", Value(session, form));
            Assert.Equal(before, Value(session, "(entget l)"));
            Assert.Equal("nil", Value(session, "(tblsearch \"LAYER\" \"NEWLAY\")"));
        }

        [Fact]
        public void EntdelOfALineOnALockedLayer_GivesNilAndTheLineStays()
        {
            CadCommandSession session = OnALockedLayer();
            string before = Value(session, "(entget l)");

            Assert.Equal("nil", Value(session, "(entdel l)"));
            Assert.Equal(before, Value(session, "(entget l)"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((8 . \"Locked\"))))"));
        }

        [Fact]
        public void EntmodAndEntdelOfALineOnAnUnlockedLayer_StillWork()
        {
            CadCommandSession session = Session(Plan());
            Value(session, "(setq l (handent \"A1\"))");

            Assert.NotEqual("nil", Value(session, "(entmod (append (entget l) (list (cons 62 1))))"));
            Assert.Equal("1", Value(session, "(cdr (assoc 62 (entget l)))"));
            Assert.NotEqual(
                "nil",
                Value(session, "(entmod (subst (cons 8 \"NEWLAY\") (assoc 8 (entget l)) (entget l)))")
            );
            Assert.NotEqual("nil", Value(session, "(tblsearch \"LAYER\" \"NEWLAY\")"));
            Assert.NotEqual("nil", Value(session, "(entdel l)"));
            Assert.Equal("nil", Value(session, "(entget l)"));
        }

        [Fact]
        public void EntmodOfAnAttributeWhoseBlockReferenceIsOnALockedLayer_GivesNilAndChangesNothing()
        {
            // a reference of GHB on the locked layer LK, whose attribute TAG is on layer 0
            string block = TestDrawings.Block(
                "GHB",
                TestDrawings.Entity(
                    "ATTDEF",
                    "0",
                    256,
                    null,
                    "10",
                    0.0,
                    "20",
                    0.0,
                    "30",
                    0.0,
                    "40",
                    2.5,
                    "1",
                    "D",
                    "3",
                    "P",
                    "2",
                    "TAG",
                    "70",
                    0
                )
            );
            string insert =
                "0\nINSERT\n5\nB1\n8\nLK\n66\n1\n2\nGHB\n10\n10\n20\n10\n30\n0\n"
                + TestDrawings.Entity(
                    "ATTRIB",
                    "0",
                    256,
                    "B2",
                    "10",
                    10.0,
                    "20",
                    10.0,
                    "30",
                    0.0,
                    "40",
                    2.5,
                    "1",
                    "OLD",
                    "2",
                    "TAG",
                    "70",
                    0
                )
                + "0\nSEQEND\n5\nB3\n8\n0\n";
            DxfDatabase database = TestDrawings.Drawing(TestDrawings.Layer("LK", 3), block, insert);
            database.LayerTable["LK"].IsLocked = true;
            CadCommandSession session = Session(CadDocument.From(database, "attrib.dxf"));
            Value(session, "(setq att (entnext (handent \"B1\")))");
            string before = Value(session, "(entget att)");

            Assert.Equal(
                "nil",
                Value(session, "(entmod (subst (cons 1 \"NEW\") (assoc 1 (entget att)) (entget att)))")
            );
            Assert.Equal(before, Value(session, "(entget att)"));
        }

        [Fact]
        public void EntmodOfAVertexWhosePolylineIsOnALockedLayer_GivesNilAndChangesNothing()
        {
            CadDocument document = Blank();
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "LK", ColorIndex = 3 });
            CadCommandSession session = Session(document);
            Value(session, "(entmake '((0 . \"POLYLINE\") (8 . \"LK\") (66 . 1) (10 0.0 0.0 0.0) (70 . 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (8 . \"0\") (10 0.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (8 . \"0\") (10 10.0 0.0 0.0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(setq pl (entlast) v (entnext pl))");
            document.Database.LayerTable["LK"].IsLocked = true;
            string before = Value(session, "(entget v)");

            Assert.Equal(
                "nil",
                Value(session, "(entmod (subst (cons 10 '(12.0 0.0 0.0)) (assoc 10 (entget v)) (entget v)))")
            );
            Assert.Equal(before, Value(session, "(entget v)"));
        }

        #endregion

        #region A dimension that cannot be drawn

        [Fact]
        public void EntmodOfADimensionToAZeroLength_GivesNilAndTheDimensionIsAsItWas()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,20", "10,20", "5,25");
            Value(session, "(setq d (entlast) dl (entget d))");
            string before = Value(session, "(entget d)");

            // 14 = 13: a measured length of 0, which our picture cannot draw. The answer and the drawing have to agree.
            string answer = Value(session, "(entmod (subst (cons 14 (cdr (assoc 13 dl))) (assoc 14 dl) dl))");

            Assert.Equal("nil", answer);
            Assert.Equal(before, Value(session, "(entget d)"));
            Assert.Equal("(10.0 20.0 0.0)", Value(session, "(cdr (assoc 14 (entget d)))"));
        }

        [Fact]
        public void ARefusedEntmodOfADimensionThatSharesItsPicture_LeavesItsGroupsAndTheSharedPictureAsTheyWere()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,20", "10,20", "5,25");
            Run(session, "DIMLINEAR", "0,60", "10,60", "5,65");
            DxfDimension first = All<DxfDimension>(document.ModelSpace)[0];
            DxfDimension second = All<DxfDimension>(document.ModelSpace)[1];
            second.DimBlock = first.DimBlock;
            DxfBlockTableRecord shared = first.DimBlock;
            int parts = shared.Count();
            Value(session, "(setq d (entlast) dl (entget d))");
            string before = Value(session, "(entget d)");

            string answer = Value(session, "(entmod (subst (cons 14 (cdr (assoc 13 dl))) (assoc 14 dl) dl))");

            Assert.Equal("nil", answer);
            Assert.Equal(before, Value(session, "(entget d)"));
            Assert.Same(shared, second.DimBlock);
            Assert.Same(shared, first.DimBlock);
            Assert.Equal(parts, shared.Count());
        }

        [Fact]
        public void ARefusedEntmodOfADimensionThatNamesALayer_MakesNoLayer()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "DIMLINEAR", "0,20", "10,20", "5,25");
            Value(session, "(setq d (entlast) dl (entget d))");

            string answer = Value(
                session,
                "(entmod (subst (cons 8 \"NEWLAY\") (assoc 8 dl) (subst (cons 14 (cdr (assoc 13 dl))) (assoc 14 dl) dl)))"
            );

            Assert.Equal("nil", answer);
            Assert.Equal("nil", Value(session, "(tblsearch \"LAYER\" \"NEWLAY\")"));
        }

        [Fact]
        public void EntmodOfADimensionDrawnByANamedBlock_KeepsTheChange()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMLINEAR", "0,20", "10,20", "5,25");
            // a picture that is no anonymous *D block is not ours to draw again: the change is kept, as before
            var named = new DxfBlockTableRecord { Name = "NAMED" };
            document.Database.BlockTable.Add(named);
            All<DxfDimension>(document.ModelSpace)[0].DimBlock = named;
            Value(session, "(setq d (entlast))");

            string answer = Value(session, "(entmod (append (entget d) (list (cons 62 1))))");

            Assert.NotEqual("nil", answer);
            Assert.Equal("1", Value(session, "(cdr (assoc 62 (entget d)))"));
        }

        #endregion

        #region Extended data inside a block

        [Fact]
        public void EntmakeOfALineWithExtendedDataInsideABlock_KeepsTheDataInTheBlock()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"GHAPP\")");
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BX\") (70 . 0) (10 0.0 0.0 0.0)))");
            Value(
                session,
                "(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 5.0 0.0 0.0) (-3 (\"GHAPP\" (1000 . \"inblock\")))))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            // AutoCAD 2021 (V6 p3): (-3 ("GHAPP" (1000 . "inblock")))
            Assert.Equal(
                "(-3 (\"GHAPP\" (1000 . \"inblock\")))",
                Value(session, "(assoc -3 (entget (entnext (tblobjname \"BLOCK\" \"BX\")) '(\"GHAPP\")))")
            );
        }

        #endregion

        #region ssget filters

        // The drawing of probe p2: a TEXT "Hello" on layer 0 with the style Standard, a MTEXT, an ATTDEF with a prompt.
        private static CadCommandSession Texts()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(entmake '((0 . \"TEXT\") (10 0.0 10.0 0.0) (40 . 2.5) (1 . \"Hello\") (7 . \"Standard\")))"
            );
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0.0 50.0 0.0) (40 . 2.5) (1 . \"dflt\") (2 . \"TAG1\") (3 . \"Room Name\") (70 . 0)))"
            );
            return session;
        }

        [Theory]
        [InlineData("((0 . \"TEXT\") (-4 . \"/=\") (1 . \"xyz\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"!=\") (1 . \"xyz\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"<>\") (1 . \"xyz\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"=\") (1 . \"Hello\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"*\") (1 . \"xyz\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"/=\") (8 . \"abc\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"<\") (8 . \"Z\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (-4 . \"/=\") (62 . 1))", "1")] // a number: the relation holds
        [InlineData("((-4 . \"/=\") (0 . \"TEXT\"))", "nil")] // group 0 is a string too (V6 p6)
        [InlineData("((-4 . \"!=\") (0 . \"LINE\"))", "nil")]
        [InlineData("((-4 . \"<AND\") (0 . \"TEXT\") (-4 . \"/=\") (1 . \"xyz\") (-4 . \"AND>\"))", "nil")]
        [InlineData("((0 . \"TEXT\") (1 . \"Hello\"))", "1")] // no relation: the text as written
        public void ARelationBeforeAStringGroup_SelectsNothing(string filter, string count)
        {
            CadCommandSession session = Texts();

            // AutoCAD 2021 (V6 p2 and p6): the relation is for numbers and points; before a string the test fails
            Assert.Equal(count, Value(session, "(if (setq s (ssget \"X\" '" + filter + ")) (sslength s))"));
        }

        [Theory]
        [InlineData("((0 . \"ATTDEF\") (3 . \"room*\"))", "nil")] // the prompt keeps its case (V6 p6)
        [InlineData("((0 . \"ATTDEF\") (3 . \"Room*\"))", "1")]
        [InlineData("((0 . \"TEXT\") (7 . \"standard\"))", "1")] // a style name does not
        public void TheCaseOfAnAttdefPrompt_IsKept(string filter, string count)
        {
            CadCommandSession session = Texts();

            Assert.Equal(count, Value(session, "(if (setq s (ssget \"X\" '" + filter + ")) (sslength s))"));
        }

        #endregion

        #region vl-cmdf in a callback and vl-catch-all-apply

        [Fact]
        public void VlCmdfInACallback_GivesNilStartsNothingAndTheCallbackGoesOn()
        {
            CadCommandSession session = Session(Blank());
            Run(
                session,
                "(setq res 'unset after nil)",
                "(defun pt (r a) (setq res (vl-cmdf \"_.POINT\" \"1,1\")) (setq after 1))",
                "(vlr-command-reactor nil '((:vlr-commandEnded . pt)))"
            );

            Run(session, "LINE", P(0, 0), P(10, 0), Enter);

            // AutoCAD 2021 (V6 p2): nil, no command made, no error, the rest of the callback runs
            Assert.Equal("nil", Value(session, "(eval (quote res))"));
            Assert.Equal("1", Value(session, "(eval (quote after))"));
            Assert.Empty(All<DxfDBPoint>(session.Document.ModelSpace));
            Assert.DoesNotContain(session.History, l => l.Contains("error"));
        }

        [Fact]
        public void VlCatchAllApplyWithTheFunctionAlone_CallsItWithNoArguments()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal("5", Value(session, "(vl-catch-all-apply '(lambda () 5))"));
            Assert.Equal(
                "\"divide by zero\"",
                Value(session, "(vl-catch-all-error-message (vl-catch-all-apply '(lambda () (/ 1 0))))")
            );
        }

        #endregion
    }
}
