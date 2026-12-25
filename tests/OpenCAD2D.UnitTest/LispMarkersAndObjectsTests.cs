using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>entmod</c> of a whole list with a marker repeated, with no marker, or of a few groups, with xdata, and <c>entmakex</c> of
    /// a FIELD and a SORTENTSTABLE. The expected values are those of AutoCAD 2021's accoreconsole.
    /// </summary>
    public sealed class LispMarkersAndObjectsTests
    {
        private const string Define =
            @"
(regapp ""A6"")
(setq xd '(-3 (""A6"" (1000 . ""v""))))
(defun mk (kind)
  (cond
    ((= kind ""LINE"") (entmake '((0 . ""LINE"") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0))))
    ((= kind ""SPLINE"") (entmake '((0 . ""SPLINE"") (100 . ""AcDbEntity"") (100 . ""AcDbSpline"") (70 . 8) (71 . 3) (72 . 8) (73 . 4) (74 . 0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (10 0.0 0.0 0.0) (10 1.0 2.0 0.0) (10 3.0 2.0 0.0) (10 4.0 0.0 0.0))))
    ((= kind ""LWPOLYLINE"") (entmake '((0 . ""LWPOLYLINE"") (100 . ""AcDbEntity"") (100 . ""AcDbPolyline"") (90 . 2) (10 0.0 0.0) (10 5.0 5.0))))
    ((= kind ""MTEXT"") (entmake '((0 . ""MTEXT"") (100 . ""AcDbEntity"") (100 . ""AcDbMText"") (10 0.0 0.0 0.0) (40 . 2.5) (1 . ""abc""))))
    ((= kind ""ELLIPSE"") (entmake '((0 . ""ELLIPSE"") (100 . ""AcDbEntity"") (100 . ""AcDbEllipse"") (10 0.0 0.0 0.0) (11 5.0 0.0 0.0) (40 . 0.5))))
    ((= kind ""RAY"") (entmake '((0 . ""RAY"") (100 . ""AcDbEntity"") (100 . ""AcDbRay"") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0))))
    ((= kind ""XLINE"") (entmake '((0 . ""XLINE"") (100 . ""AcDbEntity"") (100 . ""AcDbXline"") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0))))
    ((= kind ""ATTDEF"") (entmake '((0 . ""ATTDEF"") (10 0.0 0.0 0.0) (40 . 2.5) (1 . ""d"") (3 . ""p"") (2 . ""T"") (70 . 0))))
  )
  (entlast))
(defun recolor (l) (if (assoc 62 l) (subst '(62 . 1) (assoc 62 l) l) (append l '((62 . 1)))))
(defun nx (l) (vl-remove-if '(lambda (p) (= (car p) -3)) l))
(defun variant (e v / l)
  (setq l (nx (entget e)))
  (cond
    ((= v 1) (append (recolor l) (list '(100 . ""AcDbEntity"") xd)))
    ((= v 2) (append (recolor (cons (car l) (vl-remove-if '(lambda (p) (and (= (car p) 100) (/= (cdr p) ""AcDbEntity""))) (cdr l)))) (list xd)))
    ((= v 3) (append (recolor (vl-remove-if '(lambda (p) (= (car p) 100)) l)) (list xd)))
    ((= v 4) (list (cons -1 e) '(62 . 1) xd))
    ((= v 5) (append (recolor l) (list xd)))
    ((= v 6) (append (recolor l) (list '(100 . ""AcDbEntity""))))
    ((= v 7) (list (cons -1 e) '(100 . ""AcDbEntity"") '(62 . 1) xd))
    ((= v 8) (list (cons -1 e) (quote (100 . ""AcDbEntity"")) (quote (62 . 1))))
    ((= v 9) (recolor (cons (car l) (vl-remove-if (function (lambda (p) (and (= (car p) 100) (/= (cdr p) ""AcDbEntity"")))) (cdr l)))))
    ((= v 10) (list (cons -1 e) (quote (62 . 1))))
    ((= v 11) (append (recolor l) (list (cons 100 (cdr (assoc 100 (reverse l)))))))
    ((= v 12) (list (cons -1 e) (cons 100 (cdr (assoc 100 (reverse (entget e))))) (quote (62 . 1)) xd))
  ))";

        // Each answer: the variant's number, T or nil, the colour the entity has after, and x where it has the xdata.
        private const string Run =
            @"(setq s """")
(foreach v '(1 2 3 4 5 6 7 8 9 10 11 12)
  (setq e (mk k) r (entmod (variant e v)) g (entget e '(""*"")))
  (setq s (strcat s (if (= s """") """" "" | "") (itoa v) (if r "" T"" "" nil"") "" c""
    (if (assoc 62 g) (itoa (cdr (assoc 62 g))) ""-"") (if (assoc -3 g) "" x"" """"))))";

        [Theory]
        [InlineData(
            "LINE",
            "1 T c1 x | 2 T c1 x | 3 T c1 x | 4 T c1 x | 5 T c1 x | 6 T c1 | 7 T c1 x | 8 T c1 | 9 T c1 | 10 T c1 | 11 T c1 | 12 T c1 x"
        )]
        [InlineData(
            "SPLINE",
            "1 nil c- | 2 nil c- | 3 nil c- | 4 T c- x | 5 T c1 x | 6 nil c- | 7 nil c- | 8 T c1 | 9 T c1 | 10 T c- | 11 nil c- | 12 nil c-"
        )]
        [InlineData(
            "LWPOLYLINE",
            "1 nil c- | 2 nil c- | 3 nil c- | 4 T c- x | 5 T c1 x | 6 nil c- | 7 nil c- | 8 T c1 | 9 T c1 | 10 T c- | 11 nil c- | 12 nil c-"
        )]
        [InlineData(
            "MTEXT",
            "1 nil c- | 2 nil c- | 3 nil c- | 4 T c- x | 5 T c1 x | 6 nil c- | 7 nil c- | 8 T c1 | 9 T c1 | 10 T c- | 11 nil c- | 12 nil c-"
        )]
        [InlineData(
            "ELLIPSE",
            "1 nil c- | 2 nil c- | 3 nil c- | 4 T c- x | 5 T c1 x | 6 nil c- | 7 nil c- | 8 T c1 | 9 T c1 | 10 T c- | 11 nil c- | 12 nil c-"
        )]
        [InlineData(
            "RAY",
            "1 nil c- | 2 nil c- | 3 nil c- | 4 T c- x | 5 T c1 x | 6 nil c- | 7 nil c- | 8 T c1 | 9 T c1 | 10 T c- | 11 nil c- | 12 nil c-"
        )]
        [InlineData(
            "XLINE",
            "1 nil c- | 2 nil c- | 3 nil c- | 4 T c- x | 5 T c1 x | 6 nil c- | 7 nil c- | 8 T c1 | 9 T c1 | 10 T c- | 11 nil c- | 12 nil c-"
        )]
        [InlineData(
            "ATTDEF",
            "1 nil c- | 2 nil c- | 3 T c1 x | 4 T c1 x | 5 T c1 x | 6 nil c- | 7 nil c- | 8 nil c- | 9 nil c- | 10 T c1 | 11 nil c- | 12 nil c-"
        )]
        public void EntmodOfAList_IsAnsweredAsAutoCadAnswersIt(string kind, string answers)
        {
            CadCommandSession session = Session(Blank());
            session.Feed(Define);
            session.Feed("(setq k \"" + kind + "\")");
            session.Feed(Run);

            session.Feed("(princ s)");

            Assert.Contains(session.History, line => line.Contains(answers));
        }

        // What entget lists after the marker.
        private static string AfterMarker(CadCommandSession session, string made)
        {
            int before = session.History.Count;
            session.Feed(
                "(progn (setq el (entget "
                    + made
                    + ")) (princ (vl-prin1-to-string (cdr (member (assoc 100 el) el)))) (princ))"
            );
            return session.History[before + 1];
        }

        [Theory]
        [InlineData(
            "((0 . \"FIELD\") (100 . \"AcDbField\"))",
            "((1 . \"\") (2 . \"\") (90 . 0) (97 . 0) (91 . 63) (92 . 0) (94 . 0) (95 . 1) (96 . 0) (300 . \"\") (93 . 0) (7 . \"ACFD_FIELD_VALUE\") (93 . 3) (90 . 0) (94 . 0) (300 . \"\") (302 . \"\") (304 . \"ACVALUE_END\") (301 . \"\") (98 . 0))"
        )]
        [InlineData(
            "((0 . \"FIELD\") (100 . \"AcDbField\") (1 . \"_text\") (2 . \"%<\\\\AcVar Date \\\\f \\\"yyyy\\\">%\"))",
            "((1 . \"_text\") (2 . \"%<\\\\AcVar Date \\\\f \\\"yyyy\\\">%\") (90 . 0) (97 . 0) (91 . 63) (92 . 0) (94 . 0) (95 . 1) (96 . 0) (300 . \"\") (93 . 0) (7 . \"ACFD_FIELD_VALUE\") (93 . 3) (90 . 0) (94 . 0) (300 . \"\") (302 . \"\") (304 . \"ACVALUE_END\") (301 . \"\") (98 . 0))"
        )]
        [InlineData(
            "((0 . \"FIELD\") (100 . \"AcDbField\") (1 . \"AcVar\") (2 . \"\\\\AcVar Date\") (90 . 0) (97 . 0) (91 . 63) (92 . 0) (94 . 8) (95 . 2) (96 . 0) (300 . \"\") (93 . 0) (7 . \"ACFD_FIELD_VALUE\") (90 . 4) (91 . 0) (140 . 0.0) (301 . \"x\") (98 . 1))",
            "((1 . \"AcVar\") (2 . \"\\\\AcVar Date\") (90 . 0) (97 . 0) (91 . 63) (92 . 0) (94 . 8) (95 . 2) (96 . 0) (300 . \"\") (93 . 0) (7 . \"ACFD_FIELD_VALUE\") (93 . 0) (90 . 4) (1 . \"\") (94 . 0) (300 . \"\") (302 . \"\") (304 . \"ACVALUE_END\") (301 . \"x\") (98 . 1))"
        )]
        public void EntmakexOfAField_IsMadeWithAutoCadsDefaults(string list, string listed)
        {
            CadCommandSession session = Session(Blank());
            session.Feed("(setq o (entmakex '" + list + "))");

            Assert.Equal(listed, AfterMarker(session, "o"));
        }

        // AutoCAD lists the block's own pairs for a list that names the block, whatever pairs it gives.
        [Fact]
        public void EntmakexOfASortentsTable_ListsTheBlocksOwnPairs()
        {
            CadCommandSession session = Session(Blank());
            session.Feed(
                "(progn (command \"_.LINE\" \"0,0\" \"10,0\" \"\") (setq a (entlast)) (command \"_.LINE\" \"0,1\" \"10,1\" \"\") (setq b (entlast)))"
            );
            session.Feed("(command \"_.DRAWORDER\" b \"\" \"_Back\")");
            session.Feed(
                "(setq br (cdr (assoc 330 (entget a))) x (cdr (assoc 360 (entget br))) t1 (cdr (assoc -1 (dictsearch x \"ACAD_SORTENTS\"))))"
            );
            session.Feed(
                "(setq o (entmakex (list '(0 . \"SORTENTSTABLE\") '(100 . \"AcDbSortentsTable\") (cons 330 br) (cons 331 a) '(5 . \"1F\"))))"
            );

            string own = AfterMarker(session, "t1");

            Assert.Contains("(331 . ", own);
            Assert.Equal(own, AfterMarker(session, "o"));
        }

        [Fact]
        public void EntmakexOfASortentsTableWithNoBlock_ListsAnOwnerOfZeroAlone()
        {
            CadCommandSession session = Session(Blank());
            session.Feed("(setq o (entmakex '((0 . \"SORTENTSTABLE\") (100 . \"AcDbSortentsTable\"))))");

            Assert.Equal("((330 . <Entity name: 0>))", AfterMarker(session, "o"));
        }
    }
}
