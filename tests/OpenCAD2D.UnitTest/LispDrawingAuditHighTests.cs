using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using OpenCAD2D.Dcl;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit3 HIGH findings in <c>LispDrawing*.cs</c>, each verified against AutoCAD 2021
    /// (<c>accoreconsole.exe</c>).
    /// </summary>
    public sealed class LispDrawingAuditHighTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gh-lisp-audit-high-" + Guid.NewGuid().ToString("N")
        );

        public LispDrawingAuditHighTests()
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
        public void Row04_VlaxLdataGet_RestoresLongListWithoutStackOverflow()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            string result = Eval(
                session,
                "(setq i 0 lst nil) (repeat 12000 (setq lst (cons i lst) i (1+ i))) "
                    + "(vlax-ldata-put \"D67\" \"K67\" lst) "
                    + "(setq got (vlax-ldata-get \"D67\" \"K67\")) "
                    + "(list (length got) (car got) (last got))"
            );

            Assert.Equal("(12000 11999 0)", result);
        }

        [Fact]
        public void Row05_EntmakeTableRecord_WithUnwritableControlCharReturnsNilWithoutInternalError()
        {
            CadCommandSession session = Session(Blank());
            string result = Eval(
                session,
                "(entmake '((0 . \"DIMSTYLE\") (100 . \"AcDbSymbolTableRecord\") "
                    + "(100 . \"AcDbDimStyleTableRecord\") (2 . \"D1_CTRL\") (3 . \"a\\nb\")))"
            );

            Assert.Equal("nil", result);
        }

        [Fact]
        public void Row06_EntmakeWithNegativeDxfGroups_DoesNotThrowInternalCastOrNullError()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APP67\")");

            // AutoCAD 2021: UCS with -3 returns nil (not InvalidCastException); LINE with (-2 . T) or (-2 . nil) throws bad DXF group (not InvalidCastException / NullReferenceException).
            string ucs = Eval(
                session,
                "(entmake '((0 . \"UCS\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbUCSTableRecord\") "
                    + "(2 . \"U67\") (10 0.0 0.0 0.0) (11 1.0 0.0 0.0) (12 0.0 1.0 0.0) "
                    + "(-3 (\"APP67\" (1000 . \"x\")))))"
            );
            string lineNeg2T = Eval(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0) (-2 . T)))");
            string lineNeg2Nil = Eval(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0) (-2 . nil)))");

            Assert.DoesNotContain("internal error", ucs);
            Assert.Equal("nil", ucs);
            Assert.StartsWith("error: bad DXF group:", lineNeg2T);
            Assert.StartsWith("error: bad DXF group:", lineNeg2Nil);
        }

        [Fact]
        public void Row07_LayerWithMinIntColour_ReturnsNilWithoutOverflowException()
        {
            CadCommandSession session = Session(Blank());
            string made = Eval(
                session,
                "(entmake (list '(0 . \"LAYER\") '(100 . \"AcDbSymbolTableRecord\") "
                    + "'(100 . \"AcDbLayerTableRecord\") '(2 . \"L_MININT\") '(70 . 0) (cons 62 (- -2147483647 1))))"
            );
            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") "
                    + "(100 . \"AcDbLayerTableRecord\") (2 . \"L_MINMOD\") (70 . 0) (62 . 7)))"
            );
            string modded = Eval(
                session,
                "(setq lay (entget (tblobjname \"LAYER\" \"L_MINMOD\"))) "
                    + "(entmod (subst (cons 62 (- -2147483647 1)) (assoc 62 lay) lay))"
            );

            Assert.Equal("nil", made);
            Assert.Equal("nil", modded);
        }

        [Fact]
        public void Row11_SsgetAllModeAndInvalidModeStrings_MatchAutoCad()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") "
                    + "(100 . \"AcDbLayerTableRecord\") (2 . \"L_FRZ\") (70 . 1) (62 . 7)))"
            );
            Value(session, "(entmake '((0 . \"LINE\") (8 . \"0\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (8 . \"L_FRZ\") (10 0 5 0) (11 10 5 0)))");
            Value(session, "(entmake '((0 . \"CIRCLE\") (8 . \"0\") (10 5 10 0) (40 . 2.0)))");

            // AutoCAD 2021: (ssget "A") skips frozen layers (2 of 3), (ssget "_A" '((0 . "LINE"))) gives 1.
            Assert.Equal("2", Value(session, "(sslength (ssget \"A\"))"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"_A\" '((0 . \"LINE\"))))"));
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \"BOGUS\")"));
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \"XY\")"));
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \":FOOL\")"));
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \":PASS\")"));
            Assert.Equal("error: too few arguments", Eval(session, "(ssget \"Q\")"));
            Assert.Equal("error: too few arguments", Eval(session, "(ssget \"Z\")"));
            Assert.Equal("error: too few arguments", Eval(session, "(ssget \":Q\")"));
            Assert.Equal("error: too few arguments", Eval(session, "(ssget \":\")"));

            // Real AutoCAD modes this presenter does not implement yet still give nil (no regression).
            Assert.Equal("nil", Eval(session, "(ssget \"_+.:E:S\")"));
            Assert.Equal("nil", Eval(session, "(ssget \"+.\")"));
            Assert.Equal("nil", Eval(session, "(ssget \"M\")"));
            Assert.Equal("nil", Eval(session, "(ssget \"B\")"));
            Assert.Equal("nil", Eval(session, "(ssget \"G\")"));
            Assert.Equal("nil", Eval(session, "(ssget \":?\")"));

            // AutoCAD 2021 (audit34 / a34lisp): empty, underscore-only and unknown single-letter modes raise "too few arguments"; unknown 2-char colon modes raise "bad ssget mode string".
            Assert.Equal("error: too few arguments", Eval(session, "(ssget \"\")"));
            Assert.Equal("error: too few arguments", Eval(session, "(ssget \"_\")"));
            Assert.Equal("error: bad ssget mode string", Eval(session, "(ssget \":X\")"));
            Assert.Equal("error: too few arguments", Eval(session, "(ssget \"Y\")"));
            Assert.Equal("error: too few arguments", Eval(session, "(ssget \"K\")"));
        }

        [Fact]
        public void Row15_TablesIntegerParsing_AllowsLeadingWhitespaceInDxfValues()
        {
            string dxf =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1027\n0\nENDSEC\n"
                + "0\nSECTION\n2\nTABLES\n"
                + "0\nTABLE\n2\nLAYER\n70\n1\n"
                + "0\nLAYER\n5\n10\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n2\n0\n70\n     0\n62\n7\n6\nContinuous\n"
                + "0\nLAYER\n5\n11\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n2\nL_PAD\n70\n     1\n62\n7\n6\nContinuous\n"
                + "0\nENDTAB\n"
                + "0\nTABLE\n2\nDIMSTYLE\n70\n1\n"
                + "0\nDIMSTYLE\n105\n20\n100\nAcDbSymbolTableRecord\n100\nAcDbDimStyleTableRecord\n2\nStandard\n70\n     2\n73\n     1\n"
                + "0\nENDTAB\n"
                + "0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";
            CadDocument doc = CadDocument.From(DxfDatabase.Parse(dxf), "pad.dxf");
            CadCommandSession session = Session(doc);

            Assert.Equal("2", Value(session, "(cdr (assoc 70 (tblsearch \"DIMSTYLE\" \"Standard\")))"));
            Assert.Equal("1", Value(session, "(cdr (assoc 73 (tblsearch \"DIMSTYLE\" \"Standard\")))"));
        }

        [Fact]
        public void Row16_Entmod_ModifiesEntityInsideBlockDefinition()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") "
                    + "(100 . \"AcDbLayerTableRecord\") (2 . \"L2_BLK\") (70 . 0) (62 . 3)))"
            );
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BLK16\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (8 . \"0\") (10 0 0 0) (11 5 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            // AutoCAD 2021: entmod on entity inside block succeeds and changes layer to L2_BLK.
            string result = Eval(
                session,
                "(setq e (cdr (assoc -2 (tblsearch \"BLOCK\" \"BLK16\")))) "
                    + "(setq el (entget e)) "
                    + "(setq res (entmod (subst '(8 . \"L2_BLK\") (assoc 8 el) el))) "
                    + "(list (not (null res)) (cdr (assoc 8 (entget e))))"
            );

            Assert.Equal("(T \"L2_BLK\")", result);
        }

        [Fact]
        public void Row17_EntmakeWithNoArgsOrNil_KeepsPendingBlockDefinition()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe_r2.out): (entmake) and (entmake nil) return nil and keep a pending BLOCK so
            // subsequent LINE goes into the block, (entlast) stays nil, and ENDBLK finishes it.
            string noArg = Eval(
                session,
                "(setq r1 (not (null (entmake '((0 . \"BLOCK\") (2 . \"BLK17A\") (70 . 0) (10 0 0 0)))))) "
                    + "(setq r2 (entmake)) "
                    + "(setq r3 (not (null (entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))))) "
                    + "(setq r4 (null (entlast))) "
                    + "(setq r5 (null (tblsearch \"BLOCK\" \"BLK17A\"))) "
                    + "(setq r6 (entmake '((0 . \"ENDBLK\")))) "
                    + "(setq r7 (cdr (assoc 0 (entget (entnext (tblobjname \"BLOCK\" \"BLK17A\")))))) "
                    + "(list r1 r2 r3 r4 r5 r6 r7 (null (entlast)))"
            );
            string nilArg = Eval(
                session,
                "(setq r1 (not (null (entmake '((0 . \"BLOCK\") (2 . \"BLK17B\") (70 . 0) (10 0 0 0)))))) "
                    + "(setq r2 (entmake nil)) "
                    + "(setq r3 (not (null (entmake '((0 . \"LINE\") (10 0 0 0) (11 2 0 0)))))) "
                    + "(setq r4 (null (entlast))) "
                    + "(setq r5 (null (tblsearch \"BLOCK\" \"BLK17B\"))) "
                    + "(setq r6 (entmake '((0 . \"ENDBLK\")))) "
                    + "(setq r7 (cdr (assoc 0 (entget (entnext (tblobjname \"BLOCK\" \"BLK17B\")))))) "
                    + "(list r1 r2 r3 r4 r5 r6 r7 (null (entlast)))"
            );

            Assert.Equal("(T nil T T T \"BLK17A\" \"LINE\" T)", noArg);
            Assert.Equal("(T nil T T T \"BLK17B\" \"LINE\" T)", nilArg);
        }

        [Fact]
        public void Row18_EntmodWith2DPointOn3DEntity_PadsZToZero()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021: substituting '(10 5.0 6.0) on a LINE sets (10 5.0 6.0 0.0) even when old Z was 7.0.
            string result = Eval(
                session,
                "(setq e1 (entmakex '((0 . \"LINE\") (10 1.0 2.0 7.0) (11 10.0 0.0 0.0)))) "
                    + "(entmod (subst '(10 5.0 6.0) (assoc 10 (entget e1)) (entget e1))) "
                    + "(cdr (assoc 10 (entget e1)))"
            );

            Assert.Equal("(5.0 6.0 0.0)", result);
        }

        [Fact]
        public void Row21_EntmodLayerWithByLayerOrByBlockLineweight_IgnoresInvalidWeightAndKeepsOtherChanges()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(entmake '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") "
                    + "(100 . \"AcDbLayerTableRecord\") (2 . \"L_LW\") (70 . 0) (62 . 7) (370 . 25)))"
            );

            string result = Eval(
                session,
                "(setq e (tblobjname \"LAYER\" \"L_LW\")) "
                    + "(setq lay (entget e)) "
                    + "(setq r1 (not (null (entmod (subst '(62 . 1) (assoc 62 lay) (subst '(370 . -1) (assoc 370 lay) lay)))))) "
                    + "(setq lay (entget e)) "
                    + "(setq r2 (not (null (entmod (subst '(62 . 2) (assoc 62 lay) (subst '(370 . -2) (assoc 370 lay) lay)))))) "
                    + "(list r1 r2 (cdr (assoc 62 (entget e))) (cdr (assoc 370 (entget e))))"
            );

            Assert.Equal("(T T 2 25)", result);
        }

        [Fact]
        public void Row22_EntmakeInsertWithZeroScale_DefaultsScaleToOneWithoutRollback()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"B22\") (70 . 0) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(entmake '((0 . \"ENDBLK\")))");

            // AutoCAD 2021: Invalid block reference scale (0.0000) defaulted to 1.0000; succeeds with 41/42/43 = 1.0.
            LispResult res = session.Lisp.Run(
                "(setq e (entmakex '((0 . \"INSERT\") (2 . \"B22\") (10 0 0 0) (41 . 0.0) (42 . 0.0) (43 . 0.0)))) "
                    + "(list (not (null e)) (cdr (assoc 41 (entget e))) (cdr (assoc 42 (entget e))) (cdr (assoc 43 (entget e))))"
            );

            Assert.False(res.Failed);
            Assert.Equal("(T 1.0 1.0 1.0)", LispInterpreter.Print(res.Value, true));
            Assert.Contains("Invalid block reference scale (0.0000) defaulted to 1.0000.", res.Output);
        }

        [Fact]
        public void Row23_EntmakePolyfaceMesh_WritesCorrectSubclassMarkersForVerticesAndFaces()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"POLYLINE\") (70 . 64) (71 . 3) (72 . 1)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 0 0 0) (70 . 192)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 10 0 0) (70 . 192)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 0 10 0) (70 . 192)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (10 0 0 0) (70 . 128) (71 . 1) (72 . 2) (73 . 3)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");

            string saved = session.Document.Database.ToText();

            // A polyface vertex (70=192) has AcDbVertex + AcDbPolyFaceMeshVertex; a face record (70=128) has AcDbFaceRecord without AcDbVertex.
            Assert.Contains("AcDbPolyFaceMeshVertex", saved);
            Assert.Contains("AcDbFaceRecord", saved);
            int facePos = saved.IndexOf("AcDbFaceRecord", StringComparison.Ordinal);
            string beforeFace = saved.Substring(Math.Max(0, facePos - 80), Math.Min(80, facePos));
            Assert.DoesNotContain("AcDbVertex", beforeFace);
        }

        [Fact]
        public void Row24_EntmodXdataOnTableRecordAndXrecord_WritesRegisteredAndRejectsUnregisteredAndBadGroup()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APP67\")");

            // AutoCAD 2021: entmod XDATA on LAYER writes registered app and returns nil on unregistered app.
            string layerRes = Eval(
                session,
                "(setq lay (tblobjname \"LAYER\" \"0\")) "
                    + "(setq r1 (not (null (entmod (append (entget lay) '((-3 (\"APP67\" (1000 . \"v\"))))))))) "
                    + "(setq r2 (entmod (append (entget lay) '((-3 (\"NOAPP67\" (1000 . \"v\"))))))) "
                    + "(list r1 (assoc -3 (entget lay '(\"APP67\"))) r2)"
            );
            string xrecRes = Eval(
                session,
                "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"hello\")))) "
                    + "(setq r1 (not (null (entmod (append (entget xr) '((-3 (\"APP67\" (1000 . \"xv\"))))))))) "
                    + "(setq r2 (entmod (append (entget xr) '((-3 (\"NOAPP67\" (1000 . \"xv\"))))))) "
                    + "(list r1 (assoc -3 (entget xr '(\"APP67\"))) r2)"
            );
            string xrecBad = Eval(
                session,
                "(setq xr2 (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"hello\")))) "
                    + "(entmod (append (entget xr2) '((1 . 123))))"
            );

            Assert.Equal("(T (-3 (\"APP67\" (1000 . \"v\"))) nil)", layerRes);
            Assert.Equal("(T (-3 (\"APP67\" (1000 . \"xv\"))) nil)", xrecRes);
            Assert.Equal("error: bad DXF group: (1 . 123)", xrecBad);
        }

        [Fact]
        public void Row24_EntmodXrecordWithWrongTypeGroupOrBadNegativeGroup_RejectsWithoutModifying()
        {
            CadCommandSession session = Session(Blank());
            string wrongType = Eval(
                session,
                "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"a\")))) "
                    + "(setq res (entmod (list (cons -1 xr) '(0 . \"LINE\") '(100 . \"AcDbXrecord\") '(1 . \"b\")))) "
                    + "(list res (vl-remove-if-not '(lambda (p) (= (car p) 1)) (entget xr)))"
            );
            string badNeg = Eval(
                session,
                "(setq xr2 (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"a\")))) "
                    + "(entmod (append (entget xr2) '((-2 . T))))"
            );

            Assert.Equal("(nil ((1 . \"a\")))", wrongType);
            Assert.StartsWith("error: bad DXF group:", badNeg);
        }

        [Fact]
        public void Row25_EntmodXdataOver16383Bytes_ReturnsNilAndPreservesOldXdata()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APP67\")");
            string result = Eval(
                session,
                "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))) "
                    + "(setq s \"0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789\") "
                    + "(setq parts nil) (repeat 170 (setq parts (cons (cons 1000 s) parts))) "
                    + "(setq r (entmod (append (entget e) (list (list -3 (cons \"APP67\" parts)))))) "
                    + "(list r (xdroom e))"
            );

            Assert.Equal("(nil 16383)", result);
        }

        [Fact]
        public void Row26_VlaxCurveWithInfiniteParameter_ReturnsNilInsteadOfNaN()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq c (entmakex '((0 . \"CIRCLE\") (10 0 0 0) (40 . 10.0))))");
            Value(
                session,
                "(setq ray (entmakex '((0 . \"RAY\") (100 . \"AcDbEntity\") (100 . \"AcDbRay\") (10 0 0 0) (11 1 0 0))))"
            );
            Value(session, "(setq inf (exp 1000))");

            Assert.Equal("nil", Eval(session, "(vlax-curve-getPointAtParam c inf)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getDistAtParam c inf)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getParamAtDist c inf)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getPointAtDist c inf)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getPointAtParam ray inf)"));
        }

        [Fact]
        public void Row27_InitgetWithNoArguments_SucceedsAndReturnsNil()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021: (initget) returns nil; (initget nil "Yes No") still raises fixnump error.
            Assert.Equal("nil", Eval(session, "(initget)"));
            Assert.Equal("error: bad argument type: fixnump: nil", Eval(session, "(initget nil \"Yes No\")"));
        }

        [Fact]
        public void Row28_InitgetLocalizedGlobalKeywords_MapsLocalInputToGlobalKeyword()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021: (initget "Oui Non _ Yes No") with input "Oui" returns "Yes"; "_Yes" returns "Yes".
            Run(session, "(initget \"Oui Non _ Yes No\")");
            Run(session, "(getkword \"Choice: \")", "Oui");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(initget \"Oui Non _ Yes No\")");
            Run(session, "(getkword \"Choice: \")", "_Yes");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());

            Run(session, "(initget \"Oui Non _Yes No\")");
            Run(session, "(getkword \"Choice: \")", "Oui");
            Assert.Equal("\"Yes\"", session.History.Last().Trim());
        }

        [Fact]
        public void Row29_NentselpOnDimension_ReturnsFourByFourMatrix()
        {
            CadCommandSession session = Session(Blank());
            Run(session, "DIMLINEAR", "0,50", "10,50", "5,55");

            // AutoCAD 2021: (nentselp pt) on a dimension returns a 4x4 transformation matrix.
            string result = Eval(
                session,
                "(setq r (nentselp '(5 55))) " + "(list (length r) (length (caddr r)) (length (car (caddr r))))"
            );

            Assert.Equal("(4 4 4)", result);
        }

        [Fact]
        public void Row31_VlrOwnerAddAndRemove_ReturnOwnerVlaObject()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 5 0 0))))");
            Value(session, "(setq o (vlax-ename->vla-object e))");
            Value(session, "(setq r (vlr-object-reactor nil nil nil))");

            Assert.Equal("T", Eval(session, "(equal (vlr-owner-add r o) o)"));
            Assert.Equal("T", Eval(session, "(equal (vlr-owner-remove r o) o)"));
        }

        [Fact]
        public void Row32_ActionTileEmptyString_ClearsStaticDclAction()
        {
            string dclPath = Path.Combine(_folder, "r32.dcl");
            File.WriteAllText(
                dclPath,
                "r32 : dialog { label = \"T\"; : button { key = \"b1\"; label = \"B\"; action = \"(setq ran 1)\"; } ok_only; }\n",
                new UTF8Encoding(false)
            );
            CadCommandSession session = Session(Blank());
            session.DclHost = new DclScriptHost(new[] { "click b1", "click accept" });

            string result = Eval(
                session,
                "(setq ran nil) "
                    + "(setq id (load_dialog \""
                    + dclPath.Replace('\\', '/')
                    + "\")) "
                    + "(new_dialog \"r32\" id) "
                    + "(action_tile \"b1\" \"\") "
                    + "(start_dialog) "
                    + "(unload_dialog id) "
                    + "ran"
            );

            Assert.Equal("nil", result);
        }
    }
}
