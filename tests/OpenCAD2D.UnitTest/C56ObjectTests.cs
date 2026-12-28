using System;
using System.IO;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The dictionary objects <c>entmake</c> and <c>entmakex</c> make (package c56): LAYOUT, VISUALSTYLE, IDBUFFER and
    /// LAYER_FILTER, from the lists AutoCAD 2021's console took.
    /// </summary>
    public sealed class C56ObjectTests
    {
        private const string Layout =
            "(entmakex '((0 . \"LAYOUT\") (100 . \"AcDbPlotSettings\") (100 . \"AcDbLayout\") (1 . \"Added\")))";

        private const string Style =
            "(entmakex '((0 . \"VISUALSTYLE\") (100 . \"AcDbVisualStyle\") (2 . \"mine\") (70 . 0)))";

        private static CadCommandSession Drawn() => Session(CadDocument.From(CadTemplate.CreateMetric(), "c56.dxf"));

        [Theory]
        // A LAYOUT needs both markers and takes the groups of the two; a VISUALSTYLE its name and type alone.
        [InlineData("(0 . \"LAYOUT\")")]
        [InlineData("(0 . \"LAYOUT\") (100 . \"AcDbPlotSettings\")")]
        [InlineData("(0 . \"LAYOUT\") (100 . \"AcDbLayout\") (1 . \"Only\")")]
        [InlineData("(0 . \"LAYOUT\") (100 . \"AcDbPlotSettings\") (100 . \"AcDbLayout\") (999 . \"x\")")]
        [InlineData("(0 . \"VISUALSTYLE\")")]
        [InlineData("(0 . \"VISUALSTYLE\") (100 . \"AcDbVisualStyle\") (2 . \"v\") (70 . 0) (999 . \"x\")")]
        [InlineData("(0 . \"VISUALSTYLE\") (100 . \"AcDbVisualStyle\") (2 . \"v\") (70 . 4) (291 . 1)")]
        [InlineData("(0 . \"LAYER_FILTER\") (100 . \"AcDbFilter\")")]
        [InlineData("(0 . \"IDBUFFER\") (100 . \"AcDbIdBuffer\") (8 . \"x\")")]
        public void AListThatMakesNothing(string groups)
        {
            Assert.Equal("nil", Value(Drawn(), "(entmakex '(" + groups + "))"));
        }

        [Fact]
        public void ALayoutHasAutoCadsDefaultsAndNoBlock()
        {
            CadCommandSession session = Drawn();
            Value(session, "(setq l " + Layout + ")");

            Assert.Equal(
                "(1 70 71 10 11 12 14 15 146 13 16 17 76 330)",
                Value(session, "(mapcar 'car (cdr (member '(100 . \"AcDbLayout\") (entget l))))")
            );
            Assert.Equal(
                "(\"Added\" 1 -1 (12.0 9.0 0.0) 688)",
                Value(
                    session,
                    "(progn (setq r (cdr (member '(100 . \"AcDbLayout\") (entget l)))) (list (cdr (assoc 1 r)) (cdr (assoc 70 r)) (cdr (assoc 71 r)) (cdr (assoc 11 r)) (cdr (assoc 70 (entget l)))))"
                )
            );
        }

        [Fact]
        public void TheGroupsGivenAreKept()
        {
            CadCommandSession session = Drawn();
            Value(
                session,
                "(setq l (entmakex '((0 . \"LAYOUT\") (100 . \"AcDbPlotSettings\") (1 . \"PS\") (43 . 3.5) (70 . 5) (100 . \"AcDbLayout\") (1 . \"Given\") (70 . 0) (71 . 7) (10 1.0 2.0 0.0) (146 . 2.0))))"
            );

            Assert.Equal(
                "(\"PS\" 3.5 5 \"Given\" 0 7 (1.0 2.0 0.0) 2.0)",
                Value(
                    session,
                    "(progn (setq e (entget l) r (cdr (member '(100 . \"AcDbLayout\") e))) (list (cdr (assoc 1 e)) (cdr (assoc 43 e)) (cdr (assoc 70 e)) (cdr (assoc 1 r)) (cdr (assoc 70 r)) (cdr (assoc 71 r)) (cdr (assoc 10 r)) (cdr (assoc 146 r))))"
                )
            );
        }

        [Fact]
        public void AVisualStyleHasAutoCadsDefaults()
        {
            CadCommandSession session = Drawn();
            Value(session, "(setq v (entmakex '((0 . \"VISUALSTYLE\") (100 . \"AcDbVisualStyle\"))))");

            // 2 markers, the name and type, and AutoCAD's 122 groups after them.
            Assert.Equal(
                "(\"\" 7 124)",
                Value(
                    session,
                    "(progn (setq r (cdr (member '(100 . \"AcDbVisualStyle\") (entget v)))) (list (cdr (assoc 2 r)) (cdr (assoc 70 r)) (length r)))"
                )
            );
        }

        [Fact]
        public void IdBufferAndLayerFilterAreMade()
        {
            CadCommandSession session = Drawn();
            Value(session, "(command \"_.LINE\" \"0,0\" \"1,0\" \"\")");

            Assert.Equal(
                "T",
                Value(
                    session,
                    "(progn (setq b (entmakex (list '(0 . \"IDBUFFER\") '(100 . \"AcDbIdBuffer\") (cons 330 (entlast))))) (equal (cdr (assoc 330 (cdr (member '(100 . \"AcDbIdBuffer\") (entget b))))) (entlast)))"
                )
            );
            Assert.Equal(
                "(\"0\" \"A*\")",
                Value(
                    session,
                    "(progn (setq f (entmakex '((0 . \"LAYER_FILTER\") (100 . \"AcDbFilter\") (100 . \"AcDbLayerFilter\") (8 . \"0\") (8 . \"A*\")))) (mapcar 'cdr (vl-remove-if-not '(lambda (g) (= (car g) 8)) (entget f))))"
                )
            );
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void TheyAreAddedAndSaved(string extension)
        {
            CadCommandSession session = Drawn();
            Value(session, "(setq d (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_LAYOUT\"))))");
            Assert.Equal("T", Value(session, "(if (dictadd d \"Added\" " + Layout + ") T)"));
            // A new drawing of ours has no ACAD_VISUALSTYLE dictionary: the program makes it.
            Value(
                session,
                "(setq s (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_VISUALSTYLE\"))))(if (not s) (setq s (dictadd (namedobjdict) \"ACAD_VISUALSTYLE\" (entmakex '((0 . \"DICTIONARY\") (100 . \"AcDbDictionary\"))))))"
            );
            Assert.Equal("T", Value(session, "(if (dictadd s \"mine\" " + Style + ") T)"));
            string path = Path.Combine(Path.GetTempPath(), "c56-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                session.Document.SaveAs(path);
                session = Session(CadDocument.From(CadDrawingFile.Open(path), path));

                Assert.Equal(
                    "\"Added\"",
                    Value(
                        session,
                        "(cdr (assoc 1 (reverse (dictsearch (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_LAYOUT\"))) \"Added\"))))"
                    )
                );
                Assert.Equal(
                    "\"mine\"",
                    Value(
                        session,
                        "(cdr (assoc 2 (dictsearch (cdr (assoc -1 (dictsearch (namedobjdict) \"ACAD_VISUALSTYLE\"))) \"mine\")))"
                    )
                );
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
