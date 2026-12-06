using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Dcl;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit3 MEDIUM findings in <c>LispDrawing*.cs</c>, verified against AutoCAD 2021
    /// (<c>accoreconsole.exe</c>).
    /// </summary>
    public sealed class LispDrawingAuditMediumTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-lisp-audit-med-" + Guid.NewGuid().ToString("N")
        );

        public LispDrawingAuditMediumTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        private static string Value(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        private static string Eval(CadCommandSession session, string code)
        {
            LispResult result = session.Lisp.Run(code);
            return result.Failed ? "error: " + result.Error : LispInterpreter.Print(result.Value, true);
        }

        [Fact]
        public void Row58_EntmodCircleWithDuplicateNegativeRadius_DefaultsLastRadiusToOne()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021: Invalid circle radius (-5.0000) defaulted to 1.0000; final radius is 1.0.
            string result = Eval(
                session,
                "(setq c (entmakex '((0 . \"CIRCLE\") (10 0 0 0) (40 . 5.0)))) "
                    + "(entmod (append (entget c) '((40 . -5.0)))) "
                    + "(cdr (assoc 40 (entget c)))"
            );

            Assert.Equal("1.0", result);
        }

        [Fact]
        public void Row60_EntmakexXrecordWithCode320_StoresArbitraryHandleAsString()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021: (entmakex '((0 . "XRECORD") (100 . "AcDbXrecord") (320 . "1A"))) succeeds.
            string result = Eval(
                session,
                "(setq x (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (320 . \"1A\")))) " + "(not (null x))"
            );

            Assert.Equal("T", result);
        }

        [Fact]
        public void Row62_EntgetWithWildcardApplicationList_MatchesUsingWcmatch()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"MYAPP1\")");
            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0) (-3 (\"MYAPP1\" (1000 . \"hi\")))))) "
                    + "(list (assoc -3 (entget e '(\"MY*\"))) (assoc -3 (entget e '(\"NO*\"))))"
            );

            Assert.Equal("((-3 (\"MYAPP1\" (1000 . \"hi\"))) nil)", result);
        }

        [Fact]
        public void Row63_EntupdOnErasedEntityOrTableRecord_ReturnsNil()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))) "
                    + "(entdel e) "
                    + "(list (entupd e) (entupd (tblobjname \"LAYER\" \"0\")))"
            );

            Assert.Equal("(nil nil)", result);
        }

        [Fact]
        public void Row64_EntdelEraseAndRestore_ResolvesHandentSsmembSsdelSssetfirstAndTrans()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))) "
                    + "(setq h (cdr (assoc 5 (entget e)))) "
                    + "(setq ss (ssadd e)) "
                    + "(entdel e) "
                    + "(setq rHand (not (null (handent h)))) "
                    + "(entdel (handent h)) "
                    + "(sssetfirst nil ss) "
                    + "(setq rFirst (not (null (cadr (ssgetfirst))))) "
                    + "(setq rTrans (not (null (trans '(0 0 0) e 0)))) "
                    + "(setq rMemb (not (null (ssmemb (entlast) ss)))) "
                    + "(list rHand rFirst rTrans rMemb)"
            );

            Assert.Equal("(T T T T)", result);
        }

        [Fact]
        public void Row65_EntmakeInsertAndAttrib_PreservesNormalScaleLineweightVisibilityAndFlags()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B65\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"INSERT\") (2 . \"B65\") (10 0 0 0) (210 0.0 0.0 -1.0) (48 . 2.0) (370 . 50) (60 . 1)))) "
                    + "(setq el (entget e)) "
                    + "(list (assoc 210 el) (assoc 48 el) (assoc 370 el) (assoc 60 el))"
            );

            Assert.Equal("((210 0.0 0.0 -1.0) (48 . 2.0) (370 . 50) (60 . 1))", result);
        }

        [Fact]
        public void Row66_EntmakeBlockCommentsAndSeqendXdata_AreStoredAndValidated()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APPA\")");
            string result = Eval(
                session,
                "(entmake '((0 . \"BLOCK\") (2 . \"B66\") (70 . 0) (10 0 0 0) (4 . \"my desc\"))) "
                    + "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))) "
                    + "(entmake '((0 . \"ENDBLK\"))) "
                    + "(setq rDesc (assoc 4 (entget (tblobjname \"BLOCK\" \"B66\")))) "
                    + "(entmake '((0 . \"POLYLINE\") (66 . 1))) "
                    + "(entmake '((0 . \"VERTEX\") (10 0 0 0))) "
                    + "(setq rBad (entmake '((0 . \"SEQEND\") (-3 (\"NOAPP66\" (1000 . \"x\")))))) "
                    + "(entmake '((0 . \"POLYLINE\") (66 . 1))) "
                    + "(entmake '((0 . \"VERTEX\") (10 0 0 0))) "
                    + "(setq rOk (not (null (entmake '((0 . \"SEQEND\") (-3 (\"APPA\" (1000 . \"ok\")))))))) "
                    + "(setq sq (entnext (entnext (entlast)))) "
                    + "(list rDesc rBad rOk (assoc -3 (entget sq '(\"APPA\"))))"
            );

            Assert.Equal("((4 . \"my desc\") nil T (-3 (\"APPA\" (1000 . \"ok\"))))", result);
        }

        [Fact]
        public void Row67_EntmodInsertAndAttdefAndDimension_RejectsMissingBlockStyleOrDimstyle()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B67\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            string result = Eval(
                session,
                "(setq ins (entmakex '((0 . \"INSERT\") (2 . \"B67\") (10 0 0 0)))) "
                    + "(setq r1 (entmod (subst '(2 . \"NOSUCH_BLK\") (assoc 2 (entget ins)) (entget ins)))) "
                    + "(setq att (entmakex '((0 . \"ATTDEF\") (10 0 0 0) (40 . 2.5) (1 . \"v\") (2 . \"T\") (3 . \"P\") (70 . 0)))) "
                    + "(setq r2 (entmod (subst '(7 . \"NOSUCH_ST\") (assoc 7 (entget att)) (entget att)))) "
                    + "(list r1 r2)"
            );
            Run(session, "DIMLINEAR", "0,0", "10,0", "5,5");
            string dimMod = Eval(
                session,
                "(setq d (entlast)) (setq dl (entget d)) "
                    + "(list (entmod (subst '(3 . \"NOSUCH_DIM67\") (assoc 3 dl) dl)) (cdr (assoc 3 (entget d))))"
            );

            Assert.Equal("(nil nil)", result);
            Assert.Equal("(nil \"ISO-25\")", dimMod);
        }

        [Fact]
        public void Row68_EntmakeLayerOrBlockWithCommaOrDelChar_ReturnsNil()
        {
            CadCommandSession session = Session(Blank());
            string layComma = Eval(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") "
                    + "(100 . \"AcDbLayerTableRecord\") (2 . \"a,b\") (70 . 0) (62 . 7)))"
            );
            string entityDel = Eval(
                session,
                "(entmake (list '(0 . \"LINE\") (cons 8 (strcat \"L\" (chr 127))) '(10 0 0 0) '(11 1 0 0)))"
            );

            Assert.Equal("nil", layComma);
            Assert.Equal("nil", entityDel);
        }

        [Fact]
        public void Row71_EntlastAndEntnext_TraverseAcrossModelAndPaperSpaces()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setvar \"CTAB\" \"Layout1\")");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 5 0 0)))");
            Value(session, "(setvar \"CTAB\" \"Model\")");

            // AutoCAD 2021: with a LINE in Layout1 and empty Model space, both (entlast) and (entnext) find it.
            string result = Eval(
                session,
                "(list (not (null (entlast))) (cdr (assoc 410 (entget (entlast)))) "
                    + "(not (null (entnext))) (cdr (assoc 410 (entget (entnext)))))"
            );

            Assert.Equal("(T \"Layout1\" T \"Layout1\")", result);
        }

        [Fact]
        public void Row71_EntlastAndEntnext_WalkModelAndCurrentPaperSpaceInHandleOrderExcludingOtherLayouts()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "-LAYOUT", "N", "Layout2");

            // AutoCAD 2021 (probe-r2b R71-3spaces-Model): lines at x=1 (Model), 2 (Layout1), 3 (Layout2), 4 (Model),
            // with Layout2 the last active paper space -> entlast is ("Model" 4.0) and entnext walks
            // ("Model" 1.0), ("Layout2" 3.0), ("Model" 4.0), never walking non-current Layout1.
            Value(session, "(setvar \"CTAB\" \"Model\")");
            Value(session, "(entmake '((0 . \"LINE\") (10 1.0 0.0 0.0) (11 1.0 1.0 0.0)))");
            Value(session, "(setvar \"CTAB\" \"Layout1\")");
            Value(
                session,
                "(entmake '((0 . \"LINE\") (67 . 1) (410 . \"Layout1\") (10 2.0 0.0 0.0) (11 2.0 1.0 0.0)))"
            );
            Value(session, "(setvar \"CTAB\" \"Layout2\")");
            Value(
                session,
                "(entmake '((0 . \"LINE\") (67 . 1) (410 . \"Layout2\") (10 3.0 0.0 0.0) (11 3.0 1.0 0.0)))"
            );
            Value(session, "(setvar \"CTAB\" \"Model\")");
            Value(session, "(entmake '((0 . \"LINE\") (10 4.0 0.0 0.0) (11 4.0 1.0 0.0)))");

            const string walkFn =
                "(defun walk-lines (/ e out el) (setq e (entnext) out nil) "
                + "(while e (setq el (entget e)) (if (= (cdr (assoc 0 el)) \"LINE\") "
                + "(setq out (cons (list (cdr (assoc 410 el)) (car (cdr (assoc 10 el)))) out))) (setq e (entnext e))) (reverse out))";
            Value(session, walkFn);

            string fromModel = Eval(
                session,
                "(list (list (cdr (assoc 410 (entget (entlast)))) (car (cdr (assoc 10 (entget (entlast)))))) (walk-lines))"
            );
            Assert.Equal("((\"Model\" 4.0) ((\"Model\" 1.0) (\"Layout2\" 3.0) (\"Model\" 4.0)))", fromModel);

            // Inferred (not measured in AutoCAD 2021): switching to Layout1 then back to Model via a UI tab click
            // (CadDocument.ShowSpace) makes Layout1 the active paper space for both entnext and vla-get-PaperSpace.
            CadSpace layout1 = session.Document.Spaces.First(s =>
                string.Equals(s.Name, "Layout1", StringComparison.OrdinalIgnoreCase)
            );
            session.Document.ShowSpace(layout1);
            session.Document.ShowSpace(session.Document.ModelSpace);
            Assert.Equal("((\"Model\" 1.0) (\"Layout1\" 2.0) (\"Model\" 4.0))", Eval(session, "(walk-lines)"));

            Value(session, "(vl-load-com)");
            Assert.Equal(
                "\"" + layout1.Block.Name + "\"",
                Eval(session, "(vla-get-Name (vla-get-PaperSpace (vla-get-ActiveDocument (vlax-get-acad-object))))")
            );

            // Inferred (not measured in AutoCAD 2021): switching via the typed CTAB command (outside LISP) also updates active paper space.
            Run(session, "CTAB", "Layout2");
            Run(session, "CTAB", "Model");
            Assert.Equal("((\"Model\" 1.0) (\"Layout2\" 3.0) (\"Model\" 4.0))", Eval(session, "(walk-lines)"));
            CadSpace layout2 = session.Document.Spaces.First(s =>
                string.Equals(s.Name, "Layout2", StringComparison.OrdinalIgnoreCase)
            );
            Assert.Equal(
                "\"" + layout2.Block.Name + "\"",
                Eval(session, "(vla-get-Name (vla-get-PaperSpace (vla-get-ActiveDocument (vlax-get-acad-object))))")
            );
        }

        [Fact]
        public void Row71_EntnextWithSwappedUnsortedHandlesAcrossSpaces_VisitsAllEntitiesOnceAndTerminates()
        {
            // Model LINEs x=1, 2, 3 with unsorted handles 100, 104, 102 and Layout1 LINEs x=10, 11 with unsorted handles 103, 101.
            CadDocument source = Blank();
            CadTemplate.UseMillimetreSheet(source.Database);
            source.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(1, 0, 0), new GeoPoint3(1, 1, 0)));
            source.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(2, 0, 0), new GeoPoint3(2, 1, 0)));
            source.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(3, 0, 0), new GeoPoint3(3, 1, 0)));
            DxfBlockTableRecord paper = source.ActivePaperSpace().Block;
            paper.AppendEntity(new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(10, 1, 0)));
            paper.AppendEntity(new DxfLine(new GeoPoint3(11, 0, 0), new GeoPoint3(11, 1, 0)));

            string hM1 = source.Database.ModelSpace.OfType<DxfLine>().ElementAt(0).Handle;
            string hM2 = source.Database.ModelSpace.OfType<DxfLine>().ElementAt(1).Handle;
            string hM3 = source.Database.ModelSpace.OfType<DxfLine>().ElementAt(2).Handle;
            string hP1 = paper.OfType<DxfLine>().ElementAt(0).Handle;
            string hP2 = paper.OfType<DxfLine>().ElementAt(1).Handle;

            // Rewrite entity handles via temporary placeholders so replacements never collide (CRLF/LF and whitespace-safe).
            string dxf = source.Database.ToText();
            dxf = ReplaceDxfHandle(dxf, hM1, "__M1__");
            dxf = ReplaceDxfHandle(dxf, hM2, "__M2__");
            dxf = ReplaceDxfHandle(dxf, hM3, "__M3__");
            dxf = ReplaceDxfHandle(dxf, hP1, "__P1__");
            dxf = ReplaceDxfHandle(dxf, hP2, "__P2__");
            dxf = dxf.Replace("__M1__", "100")
                .Replace("__M2__", "104")
                .Replace("__M3__", "102")
                .Replace("__P1__", "103")
                .Replace("__P2__", "101");
            CadDocument parsed = CadDocument.From(DxfDatabase.Parse(dxf), "swapped.dxf");
            Assert.Equal(
                new[] { "100", "104", "102" },
                parsed.Database.ModelSpace.OfType<DxfLine>().Select(l => l.Handle).ToArray()
            );
            Assert.Equal(
                new[] { "103", "101" },
                parsed.ActivePaperSpace().Block.OfType<DxfLine>().Select(l => l.Handle).ToArray()
            );
            CadCommandSession session = Session(parsed);

            // Walk with a 30-step guard; AutoCAD 2021 (ent_r71_exact.out) walks DXF-loaded active paper space in its
            // own list order (103, 101) followed by model space in its own list order (100, 104, 102), with entlast = 102.
            string walk = Eval(
                session,
                "(setq e (entnext) xs nil steps 0) "
                    + "(while (and e (< steps 30)) "
                    + "(setq el (entget e) steps (1+ steps)) "
                    + "(if (= (cdr (assoc 0 el)) \"LINE\") (setq xs (cons (car (cdr (assoc 10 el))) xs))) "
                    + "(setq e (entnext e))) "
                    + "(list (null e) (reverse xs) (cdr (assoc 5 (entget (entlast)))) (entnext (entlast)))"
            );

            Assert.Equal("(T (10.0 11.0 1.0 2.0 3.0) \"102\" nil)", walk);
        }

        [Fact]
        public void EntnextAndEntlast_OutOfOrderModelHandles_DoNotReorderWhenLayoutEntityIsAdded()
        {
            // Measured in AutoCAD 2021 (ent_model_only, ent_entmake_paper, ent_erase_order, ent_paper_only):
            // DXF Model handles 100, 104, 102 with an empty layout walk 100 -> 104 -> 102 (entlast 102).
            // Adding a layout entity appends it after 102 without reordering Model handles; adding another Model entity
            // appends after that layout entity. Erasing walks entlast backwards through the exact same order.
            CadDocument source = Blank();
            CadTemplate.UseMillimetreSheet(source.Database);
            source.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(1, 0, 0), new GeoPoint3(1, 1, 0)));
            source.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(2, 0, 0), new GeoPoint3(2, 1, 0)));
            source.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(3, 0, 0), new GeoPoint3(3, 1, 0)));
            string h1 = source.Database.ModelSpace.OfType<DxfLine>().ElementAt(0).Handle;
            string h2 = source.Database.ModelSpace.OfType<DxfLine>().ElementAt(1).Handle;
            string h3 = source.Database.ModelSpace.OfType<DxfLine>().ElementAt(2).Handle;
            string dxf = source.Database.ToText();
            dxf = ReplaceDxfHandle(dxf, h1, "__M1__");
            dxf = ReplaceDxfHandle(dxf, h2, "__M2__");
            dxf = ReplaceDxfHandle(dxf, h3, "__M3__");
            dxf = dxf.Replace("__M1__", "100").Replace("__M2__", "104").Replace("__M3__", "102");

            CadCommandSession session = Session(CadDocument.From(DxfDatabase.Parse(dxf), "ooo-model.dxf"));
            const string walkHandles =
                "(defun walk-h (/ e out steps) (setq e (entnext) out nil steps 0) "
                + "(while (and e (< steps 30)) (setq out (cons (cdr (assoc 5 (entget e))) out) steps (1+ steps) e (entnext e))) "
                + "(list (null e) (reverse out) (if (entlast) (cdr (assoc 5 (entget (entlast)))) nil) (entnext (entlast))))";
            Value(session, walkHandles);

            // Empty layout: 100, 104, 102, entlast = 102.
            Assert.Equal("(T (\"100\" \"104\" \"102\") \"102\" nil)", Eval(session, "(walk-h)"));

            // Add one Layout1 entity: Model order MUST remain 100, 104, 102, followed by the new layout entity.
            Value(session, "(setvar \"CTAB\" \"Layout1\")");
            Value(
                session,
                "(entmake '((0 . \"LINE\") (67 . 1) (410 . \"Layout1\") (10 10.0 0.0 0.0) (11 11.0 0.0 0.0)))"
            );
            Assert.Equal("\"Layout1\"", Eval(session, "(cdr (assoc 410 (entget (entlast))))"));
            string pHandle = Eval(session, "(cdr (assoc 5 (entget (entlast))))");
            Assert.Equal($"(T (\"100\" \"104\" \"102\" {pHandle}) {pHandle} nil)", Eval(session, "(walk-h)"));

            // Add one more Model entity: appears after the layout entity, Model's 100, 104, 102 still untouched.
            Value(session, "(setvar \"CTAB\" \"Model\")");
            Value(session, "(entmake '((0 . \"LINE\") (10 4.0 0.0 0.0) (11 4.0 1.0 0.0)))");
            Assert.Equal("\"Model\"", Eval(session, "(cdr (assoc 410 (entget (entlast))))"));
            string mHandle = Eval(session, "(cdr (assoc 5 (entget (entlast))))");
            Assert.Equal($"(T (\"100\" \"104\" \"102\" {pHandle} {mHandle}) {mHandle} nil)", Eval(session, "(walk-h)"));

            // Erasing the added entities and then 102, 104 steps entlast backwards through the same order.
            Value(session, "(entdel (entlast))");
            Assert.Equal(pHandle, Eval(session, "(cdr (assoc 5 (entget (entlast))))"));
            Value(session, "(entdel (entlast))");
            Assert.Equal("\"102\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));
            Value(session, "(entdel (handent \"102\"))");
            Assert.Equal("\"104\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));
            Value(session, "(entdel (handent \"104\"))");
            Assert.Equal("\"100\"", Eval(session, "(cdr (assoc 5 (entget (entlast))))"));

            // Paper-only out-of-order handles 110, 114, 112 in DXF, then add one Model entity (AutoCAD ent_paper_only).
            CadDocument pSrc = Blank();
            DxfBlockTableRecord pBlock = pSrc.ActivePaperSpace().Block;
            pBlock.AppendEntity(new DxfLine(new GeoPoint3(1, 0, 0), new GeoPoint3(1, 1, 0)));
            pBlock.AppendEntity(new DxfLine(new GeoPoint3(2, 0, 0), new GeoPoint3(2, 1, 0)));
            pBlock.AppendEntity(new DxfLine(new GeoPoint3(3, 0, 0), new GeoPoint3(3, 1, 0)));
            string hp1 = pBlock.OfType<DxfLine>().ElementAt(0).Handle;
            string hp2 = pBlock.OfType<DxfLine>().ElementAt(1).Handle;
            string hp3 = pBlock.OfType<DxfLine>().ElementAt(2).Handle;
            string pDxf = pSrc.Database.ToText();
            pDxf = ReplaceDxfHandle(pDxf, hp1, "__P1__");
            pDxf = ReplaceDxfHandle(pDxf, hp2, "__P2__");
            pDxf = ReplaceDxfHandle(pDxf, hp3, "__P3__");
            pDxf = pDxf.Replace("__P1__", "110").Replace("__P2__", "114").Replace("__P3__", "112");

            CadCommandSession pSession = Session(CadDocument.From(DxfDatabase.Parse(pDxf), "ooo-paper.dxf"));
            Value(pSession, walkHandles);
            Assert.Equal("(T (\"110\" \"114\" \"112\") \"112\" nil)", Eval(pSession, "(walk-h)"));
            Value(pSession, "(entmake '((0 . \"LINE\") (10 5.0 0.0 0.0) (11 5.0 1.0 0.0)))");
            string addedM = Eval(pSession, "(cdr (assoc 5 (entget (entlast))))");
            Assert.Equal($"(T (\"110\" \"114\" \"112\" {addedM}) {addedM} nil)", Eval(pSession, "(walk-h)"));
        }

        private static string ReplaceDxfHandle(string dxf, string oldHandle, string placeholder) =>
            Regex.Replace(dxf, @"(?m)^(\s*5\r?\n)" + Regex.Escape(oldHandle) + @"(\r?\n)", "$1" + placeholder + "$2");

        [Fact]
        public void Row78_SsnameWithDoubleIndex_TruncatesToIntegerLikeAutoCad()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 2 0 0)))) "
                    + "(setq ss (ssadd e)) "
                    + "(list (equal (ssname ss 0.0) e) (equal (ssname ss 0.9) e))"
            );

            Assert.Equal("(T T)", result);
        }

        [Fact]
        public void Row79_SsgetImplied_PreservesSssetfirstOrder()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq e1 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))) "
                    + "(setq e2 (entmakex '((0 . \"LINE\") (10 0 1 0) (11 1 1 0)))) "
                    + "(setq ss (ssadd e1 (ssadd e2))) "
                    + "(sssetfirst nil ss) "
                    + "(setq si (ssget \"I\")) "
                    + "(list (equal (ssname si 0) e2) (equal (ssname si 1) e1))"
            );

            Assert.Equal("(T T)", result);
        }

        [Fact]
        public void Row80_SsgetImpliedAndInteractive_UpdateLastSetForPreviousSsnamex()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq e1 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 5 0 0)))) "
                    + "(setq e2 (entmakex '((0 . \"CIRCLE\") (10 50 50 0) (40 . 2.0)))) "
                    + "(ssget \"W\" '(-1 -1) '(6 1)) "
                    + "(sssetfirst nil (ssadd e2)) "
                    + "(ssget) "
                    + "(caar (ssnamex (ssget \"P\")))"
            );

            // Implied selection method is 0 (non-graphical), not stale 2 (window) from earlier ssget "W".
            Assert.Equal("0", result);
        }

        [Fact]
        public void Row81_SsgetPickWithFilter_SkipsNonMatchingTopEntity()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 5 0 0) (40 . 0.5)))");

            // AutoCAD 2021: CIRCLE sits on top of LINE at (5,0); (ssget '(5 0) '((0 . "LINE"))) skips CIRCLE and picks LINE.
            string result = Eval(
                session,
                "(setq ss (ssget '(5 0) '((0 . \"LINE\")))) " + "(if ss (cdr (assoc 0 (entget (ssname ss 0)))) nil)"
            );

            Assert.Equal("\"LINE\"", result);
        }

        [Fact]
        public void Row82_Sssetfirst_RestrictsSelectionToWorkingSpace()
        {
            // Configured metric layout has no initial viewport 1, so only the Layout1 CIRCLE is in WorkingSpace
            // while Model's LINE is filtered out.
            CadCommandSession session = Session(CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf"));
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 5 0 0)))");
            Value(session, "(setvar \"CTAB\" \"Layout1\")");
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 2 2 0) (40 . 1.0)))");

            string result = Eval(
                session,
                "(sssetfirst nil (ssget \"X\")) "
                    + "(setq got (cadr (ssgetfirst))) "
                    + "(list (sslength got) (cdr (assoc 0 (entget (ssname got 0)))))"
            );

            Assert.Equal("(1 \"CIRCLE\")", result);

            // AutoCAD 2021 (fu-acad/row6a.utf8.txt): on a blank drawing after TILEMODE 0, both paper-space viewport 1
            // and initial floating viewport 2 are created on Layout1 and kept by (sssetfirst nil (ssget "X")) alongside
            // Layout1 entities (while Model's LINE is filtered out).
            CadCommandSession blank = Session(Blank());
            Value(blank, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 5 0 0)))");
            Value(blank, "(setvar \"TILEMODE\" 0)");
            Value(blank, "(entmake '((0 . \"CIRCLE\") (10 2 2 0) (40 . 1.0)))");

            string blankResult = Eval(
                blank,
                "(sssetfirst nil (ssget \"X\")) "
                    + "(setq got (cadr (ssgetfirst))) "
                    + "(list (sslength got) (cdr (assoc 0 (entget (ssname got 0)))) (cdr (assoc 0 (entget (ssname got 1)))))"
            );

            Assert.Equal("(3 \"CIRCLE\" \"VIEWPORT\")", blankResult);
        }

        [Fact]
        public void Row83_VlaxCurveDerivatives_ReturnNilOnNonFiniteParameter()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq eL (entmakex '((0 . \"LINE\") (10 0 0 0) (11 10 0 0))))");
            Value(session, "(setq nan (- (exp 1000) (exp 1000)))");

            Assert.Equal("nil", Eval(session, "(vlax-curve-getFirstDeriv eL nan)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getSecondDeriv eL nan)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getFirstDeriv eL (exp 1000))"));
        }

        [Fact]
        public void Row84_VlaxCurveGetArea_ReturnsNilForRayXlineAndNonPlanar3dPolyline()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            string result = Eval(
                session,
                "(setq ray (entmakex '((0 . \"RAY\") (100 . \"AcDbEntity\") (100 . \"AcDbRay\") (10 0 0 0) (11 1 0 0)))) "
                    + "(entmake '((0 . \"POLYLINE\") (70 . 9))) "
                    + "(entmake '((0 . \"VERTEX\") (10 0 0 0) (70 . 32))) "
                    + "(entmake '((0 . \"VERTEX\") (10 10 0 0) (70 . 32))) "
                    + "(entmake '((0 . \"VERTEX\") (10 10 10 0) (70 . 32))) "
                    + "(entmake '((0 . \"VERTEX\") (10 0 10 10) (70 . 32))) "
                    + "(entmake '((0 . \"SEQEND\"))) "
                    + "(setq p3d (entlast)) "
                    + "(list (vlax-curve-getArea ray) (vlax-curve-getArea p3d))"
            );

            Assert.Equal("(nil nil)", result);
        }

        [Fact]
        public void Row85_VlaxCurveClosestPointToProjection_HandlesZeroLengthLine()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");

            // AutoCAD 2021 (probe-r3 R85-zero-line): zero-length LINE gives ((3.0 4.0 0.0) (3.0 4.0 0.0)) for extend nil and T.
            // The parallel-diagonal tolerance guard in ClosestOnStraight is unmeasured hardening (existing base behaviour also returns a finite point).
            string result = Eval(
                session,
                "(setq eZ (entmakex '((0 . \"LINE\") (10 3.0 4.0 0.0) (11 3.0 4.0 0.0)))) "
                    + "(list (vlax-curve-getClosestPointToProjection eZ '(0 0 0) '(0 0 1)) "
                    + "(vlax-curve-getClosestPointToProjection eZ '(0 0 0) '(0 0 1) T))"
            );

            Assert.Equal("((3.0 4.0 0.0) (3.0 4.0 0.0))", result);
        }

        [Fact]
        public void Row87_VlaxCurveGetStartPoint_AcceptsDxfLeader()
        {
            CadDocument doc = Blank();
            var leader = new DxfLeader();
            leader.AppendVertex(new GeometryHelper.Geometry.GeoPoint3(1.0, 2.0, 0.0));
            leader.AppendVertex(new GeometryHelper.Geometry.GeoPoint3(5.0, 6.0, 0.0));
            doc.Database.ModelSpace.AppendEntity(leader);
            CadCommandSession session = Session(doc);
            Value(session, "(vl-load-com)");

            string result = Eval(session, "(vlax-curve-getStartPoint (entlast))");

            Assert.Equal("(1.0 2.0 0.0)", result);
        }

        [Fact]
        public void Row88_EntmakexDictionary_DeduplicatesCaseInsensitiveKeys()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"a\")))) "
                    + "(setq d (entmakex (list '(0 . \"DICTIONARY\") '(100 . \"AcDbDictionary\") '(3 . \"A\") (cons 350 xr) '(3 . \"a\") (cons 350 xr)))) "
                    + "(length (vl-remove-if-not '(lambda (p) (= (car p) 3)) (entget d)))"
            );

            Assert.Equal("1", result);
        }

        [Fact]
        public void Row89_EntmodXdata1071_Stores32BitIntegerNotReal()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APPA\")");
            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))) "
                    + "(entmod (append (entget e) '((-3 (\"APPA\" (1071 . 1.5)))))) "
                    + "(type (cdr (cadr (cadr (assoc -3 (entget e '(\"APPA\")))))))"
            );

            Assert.Equal("INT", result);
        }

        [Fact]
        public void Row90_EntmodXdata_RejectsBadHex1004NonBrace1002AndNested1001Braces()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APPA\")");
            Value(session, "(regapp \"APPB\")");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");

            string badHex = Eval(session, "(entmod (append (entget e) '((-3 (\"APPA\" (1004 . \"ZZZZ\"))))))");
            string badBrace = Eval(session, "(entmod (append (entget e) '((-3 (\"APPA\" (1002 . \"foo\"))))))");
            string nested1001 = Eval(
                session,
                "(entmod (append (entget e) '((-3 (\"APPA\" (1002 . \"{\") (1001 . \"APPB\") (1002 . \"}\"))))))"
            );

            Assert.Equal("error: invalid character in 1004 group", badHex);
            Assert.Equal("nil", badBrace);
            Assert.Equal("nil", nested1001);
        }

        [Fact]
        public void Row91_VlaxLdataGetAndList_IgnoreOrdinaryUserXrecord()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))) "
                    + "(vlax-ldata-put e \"REAL\" 42) "
                    + "(setq d (cdr (assoc 360 (member '(102 . \"{ACAD_XDICTIONARY\") (entget e))))) "
                    + "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (300 . \"hello\")))) "
                    + "(dictadd d \"USERREC\" xr) "
                    + "(list (vlax-ldata-get e \"USERREC\" \"dflt\") (vlax-ldata-list e))"
            );

            Assert.Equal("(\"dflt\" ((\"REAL\" . 42)))", result);
        }

        [Fact]
        public void Row92_VlaxLdata_ChecksReleasedVlaObjectAndNonDatabaseVlaObject()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq o (vlax-ename->vla-object e))");
            Value(session, "(vlax-release-object o)");

            string releasedPut = Eval(session, "(vlax-ldata-put o \"k\" 1)");
            string nonDbGet = Eval(session, "(vlax-ldata-get (vlax-get-acad-object) \"k\")");

            Assert.StartsWith("error:", releasedPut);
            Assert.StartsWith("error:", nonDbGet);
        }

        [Fact]
        public void Row93_VlaxLdataSelectionSetCache_RespectsUndo()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(vlax-ldata-put \"D93\" \"K93\" \"hello\")");
            Run(session, "LINE", "0,0", "1,0", Enter);
            Value(session, "(vlax-ldata-put \"D93\" \"K93\" (ssadd))");
            Run(session, "U");

            Assert.Equal("\"hello\"", Eval(session, "(vlax-ldata-get \"D93\" \"K93\")"));
        }

        [Fact]
        public void Row94_DclRadioButtonInheritingClusterAction_ReceivesClusterClientData()
        {
            string dclPath = Path.Combine(_folder, "r94.dcl");
            File.WriteAllText(
                dclPath,
                "r94 : dialog { label = \"T\"; : radio_row { key = \"rc\"; : radio_button { key = \"r1\"; label = \"1\"; } : radio_button { key = \"r2\"; label = \"2\"; } } ok_only; }\n",
                new UTF8Encoding(false)
            );
            CadCommandSession session = Session(Blank());
            session.DclHost = new DclScriptHost(new[] { "click r2", "click accept" });

            string result = Eval(
                session,
                "(setq got nil) "
                    + "(setq id (load_dialog \""
                    + dclPath.Replace('\\', '/')
                    + "\")) "
                    + "(new_dialog \"r94\" id) "
                    + "(client_data_tile \"rc\" \"payload\") "
                    + "(action_tile \"rc\" \"(setq got $data)\") "
                    + "(start_dialog) "
                    + "(unload_dialog id) "
                    + "got"
            );

            Assert.Equal("\"payload\"", result);
        }

        [Fact]
        public void Row95_NewDialogWithOverflowPosition_ThrowsBadArgumentValue()
        {
            string dclPath = Path.Combine(_folder, "r95.dcl");
            File.WriteAllText(dclPath, "r95 : dialog { label = \"T\"; ok_only; }\n", new UTF8Encoding(false));
            CadCommandSession session = Session(Blank());
            session.DclHost = new DclScriptHost(Array.Empty<string>());

            string result = Eval(
                session,
                "(setq id (load_dialog \"" + dclPath.Replace('\\', '/') + "\")) (new_dialog \"r95\" id \"\" '(1e20 0))"
            );

            Assert.StartsWith("error: bad argument value: dialog position:", result);
        }

        [Fact]
        public void Row96_VlCmdfWithBadArgument_RejectsBeforeStartingCommand()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(setq r (vl-catch-all-apply 'vl-cmdf (list \"LINE\" '(0 0) 'badsymbol))) "
                    + "(list (vl-catch-all-error-p r) (getvar \"CMDACTIVE\"))"
            );

            Assert.Equal("(T 0)", result);
        }

        [Fact]
        public void Row97_Osnap_AcceptsStandardPrefixesAndRejectsNonexistent()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");

            // AutoCAD 2021: "near" snaps to line; "nonexistent" returns nil; "non"/"none" returns point.
            string result = Eval(
                session,
                "(list (not (null (osnap '(5 0.1 0) \"near\"))) "
                    + "(not (null (osnap '(5 0.1 0) \"nea\"))) "
                    + "(osnap '(5 0.1 0) \"nonexistent\") "
                    + "(not (null (osnap '(5 0.1 0) \"non\"))) "
                    + "(not (null (osnap '(5 0.1 0) \"none\"))))"
            );

            Assert.Equal("(T T nil T T)", result);
        }

        [Fact]
        public void Row98_GrvecsNegativeColour_HighlightsWithAbsoluteColour()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(grvecs '(-1 (0 0) (10 0)))");

            Assert.Single(session.TemporaryVectors);
            Assert.Equal(1, session.TemporaryVectors[0].Colour);
            Assert.True(session.TemporaryVectors[0].Highlight);
        }

        [Fact]
        public void Row99_VlrPersReleaseOnNonPersistentReactor_ReturnsNil()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(session, "(setq r (vlr-command-reactor nil nil)) (vlr-pers-release r)");

            Assert.Equal("nil", result);
        }

        [Fact]
        public void Row100_VlrReactorWithDoubleColonReactionName_ThrowsInvalidReactionName()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(session, "(vlr-command-reactor nil '((::vlr-commandWillStart . cb1)))");

            Assert.Equal("error: invalid reaction name: ::VLR-COMMANDWILLSTART", result);
        }

        [Fact]
        public void Row102_GetCNameWithDotUnderscorePrefix_MatchesAutoCad()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021: ("_LINE" "LINE" "_LINE" "LINE" "_LINE")
            string result = Eval(
                session,
                "(list (getcname \"LINE\") (getcname \"_LINE\") (getcname \".LINE\") (getcname \"_.LINE\") (getcname \"._LINE\"))"
            );

            Assert.Equal("(\"_LINE\" \"LINE\" \"_LINE\" \"LINE\" \"_LINE\")", result);
        }

        [Fact]
        public void Row105_VlaxPropertyAvailableAndTypeinfo_DistinguishErasedAndReleased()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq o (vlax-ename->vla-object e))");
            Value(session, "(vla-Delete o)");

            // Erased but not released: vlax-property-available-p and vlax-method-applicable-p return T.
            Assert.Equal("T", Eval(session, "(vlax-property-available-p o 'Layer)"));
            Assert.Equal("T", Eval(session, "(vlax-method-applicable-p o 'Delete)"));

            // Released: vlax-typeinfo-available-p raises null interface pointer.
            Value(session, "(vlax-release-object o)");
            Assert.StartsWith("error:", Eval(session, "(vlax-typeinfo-available-p o)"));
        }

        [Fact]
        public void Row106_VlaxErasedAndEnabledPredicates_RejectNonDatabaseVlaObjects()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");

            Assert.StartsWith(
                "error: unable to get ObjectID:",
                Eval(session, "(vlax-erased-p (vlax-get-acad-object))")
            );
            Assert.StartsWith(
                "error: unable to get ObjectID:",
                Eval(session, "(vlax-read-enabled-p (vla-get-ActiveDocument (vlax-get-acad-object)))")
            );
            Assert.StartsWith(
                "error: unable to get ObjectID:",
                Eval(session, "(vlax-write-enabled-p (vla-get-ActiveDocument (vlax-get-acad-object)))")
            );
        }
    }

    /// <summary>Timing tests ensuring <c>entnext</c> walks and <c>entlast</c> stay linear on large drawings.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class LispEntnextSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        [Trait("Category", "Timing")]
        public void EntnextWalkAndEntlastOver8000Lines_EachFinishUnderHalfASecond()
        {
            CadDocument document = Blank();
            DxfBlockTableRecord paper = document.ActivePaperSpace().Block;
            int initialPaperCount = paper.Count();

            // Alternate 4000 Model and 4000 Layout1 lines so the cross-space O(log n) binary search path is directly timed.
            for (int i = 0; i < 8000; i++)
            {
                var line = new DxfLine(new GeoPoint3(i, 0, 0), new GeoPoint3(i, 10, 0));

                if ((i & 1) == 0)
                {
                    document.Database.ModelSpace.AppendEntity(line);
                }
                else
                {
                    paper.AppendEntity(line);
                }
            }

            CadCommandSession session = Session(document);

            // Warm up interpreter and block indexes once before timing.
            LispResult warm = session.Lisp.Run("(list (not (null (entnext))) (not (null (entlast))))");
            Assert.False(warm.Failed, warm.Output);

            var walkWatch = Stopwatch.StartNew();
            LispResult walked = session.Lisp.Run(
                "(progn (setq e (entnext) n 0) (while e (setq n (1+ n) e (entnext e))) n)"
            );
            walkWatch.Stop();

            Assert.False(walked.Failed, walked.Output);
            Assert.Equal((8000 + initialPaperCount).ToString(), LispInterpreter.Print(walked.Value, true));
            Assert.True(
                walkWatch.ElapsedMilliseconds < 500,
                "entnext walk over 8000 alternating Model+Paper lines took " + walkWatch.ElapsedMilliseconds + " ms"
            );

            var lastWatch = Stopwatch.StartNew();
            LispResult lasted = session.Lisp.Run("(progn (repeat 8000 (entlast)) T)");
            lastWatch.Stop();

            Assert.False(lasted.Failed, lasted.Output);
            Assert.Equal("T", LispInterpreter.Print(lasted.Value, true));
            Assert.True(
                lastWatch.ElapsedMilliseconds < 500,
                "8000 entlast calls took " + lastWatch.ElapsedMilliseconds + " ms"
            );
        }
    }
}
