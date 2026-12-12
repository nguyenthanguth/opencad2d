using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the <c>fix3-misc69</c> package (audit3 Lisp findings in entity data, selection filters,
    /// variants, application blackboard, reactors, startup, environment, text encoding, registry store, unit table,
    /// ActiveX and textbox).
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispAudit3Misc69Tests : IDisposable
    {
        public void Dispose()
        {
            WaitingRoutines.EndAll();
            LispApplication.Reset();
        }

        private static CadCommandSession Loaded()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            return session;
        }

        private static string Error(CadCommandSession session, string form) =>
            Value(session, "(vl-catch-all-error-message (vl-catch-all-apply (function (lambda () " + form + ")) nil))");

        #region HIGH rows

        [Fact]
        public void Row03_EqualOnSelfReferentialSafeArray_DoesNotStackOverflow()
        {
            var lisp = new LispInterpreter();
            lisp.Run("(vl-load-com)");
            lisp.Run("(setq a (vlax-make-safearray vlax-vbVariant '(0 . 0)))");
            lisp.Run("(vlax-safearray-put-element a 0 a)");
            lisp.Run("(setq b (vlax-make-safearray vlax-vbVariant '(0 . 0)))");
            lisp.Run("(vlax-safearray-put-element b 0 b)");

            Assert.Equal("T", lisp.Run("(equal a b)").Output);

            lisp.Run("(setq c (vlax-make-safearray vlax-vbVariant '(0 . 1)))");
            lisp.Run("(vlax-safearray-put-element c 0 c)");
            lisp.Run("(vlax-safearray-put-element c 1 1)");
            lisp.Run("(setq d (vlax-make-safearray vlax-vbVariant '(0 . 1)))");
            lisp.Run("(vlax-safearray-put-element d 0 d)");
            lisp.Run("(vlax-safearray-put-element d 1 2)");

            Assert.Equal("nil", lisp.Run("(equal c d)").Output);
        }

        [Fact]
        public void Row06_NegativeDxfCodesWithInvalidValues_DoNotThrowInternalErrors()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APP\")");

            // AutoCAD 2021 (probe1-entity): (-3 ...) on UCS entmake does not crash with InvalidCastException;
            // (-2 . T) and (-2 . nil) are refused with "bad DXF group" instead of throwing InvalidCastException/NullReferenceException.
            string ucsResult = Value(
                session,
                "(entmake '((0 . \"UCS\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbUCSTableRecord\") (2 . \"U1\") (-3 (\"APP\" (1000 . \"x\")))))"
            );
            Assert.DoesNotContain("error:", ucsResult);
            Assert.Contains(
                "bad DXF group:",
                Error(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0) (-2 . T)))")
            );
            Assert.Contains(
                "bad DXF group:",
                Error(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0) (-2 . nil)))")
            );
        }

        [Fact]
        public void Row08_BlackboardAndPropagate_RejectMutableObjects_AndDoNotPinClosedDocument()
        {
            LispApplication.Reset();

            try
            {
                var one = new LispInterpreter();
                one.Run("(vl-load-com)");
                one.Run("(setq sa (vlax-make-safearray vlax-vbDouble '(0 . 1)))");

                // AutoCAD 2021 (probe6-bb): (vl-bb-set 'sa sa) -> ; error: Visual LISP: Illegal inter-doc import/export object #<safearray...>
                Assert.Equal(
                    "; error: Visual LISP: Illegal inter-doc import/export object #<safearray...>",
                    one.Run("(vl-bb-set 'sa sa)").Output
                );

                // Detaching a propagated defun must not retain the source CadDocument after it is closed.
                WeakReference documentRef = PropagateFromTemporarySession();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                Assert.False(documentRef.IsAlive);

                // Another interpreter still receives and runs the propagated function.
                var two = new LispInterpreter();
                Assert.Equal("43", two.Run("(gh_m69_fn 42)").Output);
            }
            finally
            {
                LispApplication.Reset();
            }
        }

        private static WeakReference PropagateFromTemporarySession()
        {
            CadCommandSession temp = Session(Blank());
            Value(temp, "(defun gh_m69_fn (x) (+ x 1))");
            Value(temp, "(vl-propagate 'gh_m69_fn)");
            Value(temp, "(vl-bb-set 'gh_m69_b car)");
            var weak = new WeakReference(temp.Document);
            WaitingRoutines.EndAll();
            return weak;
        }

        [Fact]
        public void Row10_SsgetXdataFilter_MatchesEntitiesWithRegisteredApplication()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APPA\")");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0) (-3 (\"APPA\" (1000 . \"v\")))))");

            // AutoCAD 2021 (probe1-entity): (-3 ("APPA")), (-3 ("APP*")), (-3 ("APPA,NOPE")) all select the 1 entity.
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((-3 (\"APPA\")))))"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((-3 (\"APP*\")))))"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((-3 (\"APPA,NOPE\")))))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((-3 (\"NOAPP\"))))"));
        }

        [Fact]
        public void Row15_DxfPaddedIntegerValue_IsReadAsIntNotDouble()
        {
            object parsed = LispEntityData.ValueOf("POLYLINE", 70, "     1", false);

            Assert.IsType<int>(parsed);
            Assert.Equal(1, (int)parsed);
        }

        [Fact]
        public void Row19_HasAngles_ConvertsDegreesAndRadiansForMeasuredPointVertexViewportAndMText()
        {
            CadCommandSession session = Session(Blank());

            // POINT: AutoCAD 2021 (probe1-entity, r19dump.dxf): DXF 50 = 90.0 deg, entget = pi/2 rad.
            Value(session, "(entmake '((0 . \"POINT\") (10 0 0 0) (50 . 1.5707963267948966)))");
            DxfEntity point = session.Document.ModelSpace.Block.Last();
            Assert.Equal(Math.PI / 2.0, ((DxfDBPoint)point).EcsRotation, 4);
            Assert.Equal("T", Value(session, "(< (abs (- (cdr (assoc 50 (entget (entlast)))) (/ pi 2))) 1E-4)"));

            // VERTEX: AutoCAD 2021 (probe1-entity, r19dump.dxf): DXF 50 = 90.0 deg, entget = pi/2 rad.
            CadCommandSession vertexSession = Session(
                CadDocument.From(
                    TestDrawings.Drawing(
                        null,
                        null,
                        "0\nPOLYLINE\n5\nA1\n100\nAcDbEntity\n8\n0\n100\nAcDb2dPolyline\n66\n1\n10\n0\n20\n0\n30\n0\n70\n2\n"
                            + "0\nVERTEX\n5\nA2\n100\nAcDbEntity\n8\n0\n100\nAcDbVertex\n100\nAcDb2dVertex\n10\n0\n20\n0\n30\n0\n70\n2\n50\n90\n"
                            + "0\nVERTEX\n5\nA3\n100\nAcDbEntity\n8\n0\n100\nAcDbVertex\n100\nAcDb2dVertex\n10\n10\n20\n0\n30\n0\n70\n2\n50\n0\n"
                            + "0\nSEQEND\n5\nA4\n100\nAcDbEntity\n8\n0\n"
                    ),
                    "vertex.dxf"
                )
            );
            Value(vertexSession, "(setq v1 (entnext (entlast)))");
            Assert.Equal("T", Value(vertexSession, "(< (abs (- (cdr (assoc 50 (entget v1))) (/ pi 2))) 1E-4)"));
            Value(vertexSession, "(entmod (entget v1))");
            Assert.Equal("T", Value(vertexSession, "(< (abs (- (cdr (assoc 50 (entget v1))) (/ pi 2))) 1E-4)"));

            // VIEWPORT: AutoCAD 2021 (probe8-r19-r112.out, r19dump.dxf): DXF 50 = 90.0 deg, entget = pi/2 rad.
            List<KeyValuePair<int, object>> vpPairs = LispEntityData.Read(
                new[] { new DxfTypedValue(50, "90"), new DxfTypedValue(51, "45") },
                "VIEWPORT"
            );
            Assert.Equal(Math.PI / 2.0, (double)vpPairs.Single(p => p.Key == 50).Value, 4);
            Assert.Equal(Math.PI / 4.0, (double)vpPairs.Single(p => p.Key == 51).Value, 4);
            List<KeyValuePair<int, string>> vpBack = LispEntityData.ToGroups("VIEWPORT", vpPairs);
            Assert.Equal(90.0, double.Parse(vpBack.Single(g => g.Key == 50).Value, CultureInfo.InvariantCulture), 3);
            Assert.Equal(45.0, double.Parse(vpBack.Single(g => g.Key == 51).Value, CultureInfo.InvariantCulture), 3);

            // MTEXT: DxfMText stores DXF group 50 in degrees; entget returns radians.
            Value(session, "(vl-load-com)");
            Value(
                session,
                "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0 0 0) (40 . 2.5) (1 . \"hi\")))"
            );
            Value(session, "(vla-put-Rotation (vlax-ename->vla-object (entlast)) (/ pi 2))");
            Assert.Equal("T", Value(session, "(< (abs (- (cdr (assoc 50 (entget (entlast)))) (/ pi 2))) 1E-4)"));

            // VIEW and VPORT were subsequently measured in AutoCAD 2021 (audit64 row 9): DXF stores degrees, AutoLISP uses radians.
            Assert.True(LispEntityData.HasAngles("VIEW"));
            Assert.True(LispEntityData.HasAngles("VPORT"));
            // Unmeasured type (SHAPE) stays at base behaviour (not converted).
            Assert.False(LispEntityData.HasAngles("SHAPE"));
        }

        [Fact]
        public void Row20_Apply_TrimsSurplusRepeatingGroupsAndPreservesRepeatingTypes()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe3-details): shortening an MTEXT with (3 ...) + (1 ...) removes the old (3 ...).
            Value(
                session,
                "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0 0 0) (40 . 2.5) (3 . \"AAA\") (1 . \"BBB\")))"
            );
            Value(session, "(setq em (entlast))");
            Value(session, "(setq el (vl-remove-if '(lambda (x) (= (car x) 3)) (entget em)))");
            Value(session, "(entmod (subst '(1 . \"short\") (assoc 1 el) el))");

            Assert.Equal("\"short\"", Value(session, "(cdr (assoc 1 (entget em)))"));
            Assert.Equal("nil", Value(session, "(assoc 3 (entget em))"));

            // ATTRIB: two 280 groups (version and lock) stay distinct even when record starts with one 280.
            var attRecord = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(280, 0),
                LispEntityData.Pair(2, "TAG"),
            };
            var attChanges = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(280, 0),
                LispEntityData.Pair(2, "TAG"),
                LispEntityData.Pair(280, 1),
            };
            LispEntityData.Apply("ATTRIB", attRecord, attChanges);
            int[] att280 = attRecord.Where(p => p.Key == 280).Select(p => (int)p.Value).ToArray();
            Assert.Equal(new[] { 0, 1 }, att280);
        }

        [Fact]
        public void Row20_PartialEntmod_OnSplineAndHatch_KeepsUntouchedControlPointsEdgesAndCounts()
        {
            // SPLINE with 4 control points and 8 knots: partial entmod with one 10 group must update only the first control point.
            CadCommandSession splineSession = Session(Blank());
            Value(
                splineSession,
                "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") "
                    + "(70 . 8) (71 . 3) (72 . 8) (73 . 4) (74 . 0) "
                    + "(40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) "
                    + "(10 0.0 0.0 0.0) (10 1.0 2.0 0.0) (10 3.0 2.0 0.0) (10 4.0 0.0 0.0)))"
            );
            Value(splineSession, "(setq sp (entlast))");
            Value(splineSession, "(entmod (list (cons -1 sp) '(10 0.0 0.0 5.0)))");
            Assert.Equal("4", Value(splineSession, "(cdr (assoc 73 (entget sp)))"));
            Assert.Equal("8", Value(splineSession, "(cdr (assoc 72 (entget sp)))"));
            Assert.Equal(
                "4",
                Value(splineSession, "(length (vl-remove-if-not '(lambda (g) (= (car g) 10)) (entget sp)))")
            );
            Assert.Equal(
                "8",
                Value(splineSession, "(length (vl-remove-if-not '(lambda (g) (= (car g) 40)) (entget sp)))")
            );
            Assert.Equal("(0.0 0.0 5.0)", Value(splineSession, "(cdr (assoc 10 (entget sp)))"));

            // AutoCAD 2021 (probe-r3.utf8.txt [H-partial-10]): a partial HATCH list with only group 10 is refused (nil),
            // leaving both the elevation 10 and the arc edge centre (5 5) unchanged.
            CadCommandSession hatchSession = Session(
                CadDocument.From(
                    TestDrawings.Drawing(
                        null,
                        null,
                        "0\nHATCH\n5\n3A\n100\nAcDbEntity\n8\n0\n100\nAcDbHatch\n10\n0\n20\n0\n30\n0\n210\n0\n220\n0\n230\n1\n"
                            + "2\nANSI31\n70\n0\n71\n0\n91\n1\n92\n1\n93\n1\n72\n2\n10\n5\n20\n5\n40\n3\n50\n270\n51\n450\n73\n1\n97\n0\n"
                            + "75\n1\n76\n1\n52\n0\n41\n1\n77\n0\n78\n1\n53\n45\n43\n0\n44\n0\n45\n-1.4142135623730951\n"
                            + "46\n1.4142135623730951\n79\n0\n98\n0\n"
                    ),
                    "hatch.dxf"
                )
            );
            Value(hatchSession, "(setq h (entlast))");
            Assert.Equal("nil", Value(hatchSession, "(entmod (list (cons -1 h) '(10 0.0 0.0 5.0)))"));
            Assert.Equal(
                "2",
                Value(hatchSession, "(length (vl-remove-if-not '(lambda (g) (= (car g) 10)) (entget h)))")
            );
            Assert.Equal(
                "((10 0.0 0.0 0.0) (10 5.0 5.0 0.0))",
                Value(hatchSession, "(vl-remove-if-not '(lambda (g) (= (car g) 10)) (entget h))")
            );
        }

        [Fact]
        public void Row33_ActiveXBoolProperty_AcceptsBooleanVariant()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq line (vlax-ename->vla-object (entlast)))");

            Assert.Equal("nil", Value(session, "(vla-put-Visible line (vlax-make-variant :vlax-false))"));
            Assert.Equal(":vlax-false", Value(session, "(vla-get-Visible line)"));
            Assert.Equal("nil", Value(session, "(vla-put-Visible line (vlax-make-variant :vlax-true))"));
            Assert.Equal(":vlax-true", Value(session, "(vla-get-Visible line)"));
        }

        [Fact]
        public void Row35_VlaxPutCoordinates_AcceptsLispList()
        {
            CadCommandSession session = Loaded();
            Value(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (10 0 0) (10 5 0)))"
            );
            Value(session, "(setq poly (vlax-ename->vla-object (entlast)))");

            Assert.Equal("nil", Value(session, "(vlax-put poly 'Coordinates '(0.0 0.0 10.0 0.0 10.0 10.0))"));
            Assert.Equal("(0.0 0.0 10.0 0.0 10.0 10.0)", Value(session, "(vlax-get poly 'Coordinates)"));
        }

        [Fact]
        public void Row36_VlaSelectAll_SelectsEntitiesAcrossModelAndPaperSpace()
        {
            CadDocument document = Blank();
            document.CurrentSpace = document.Spaces[1];
            CadCommandSession session = Session(document);
            Value(session, "(vl-load-com)");
            Value(session, "(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 5 0 0)))");
            document.CurrentSpace = document.Spaces[0];
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq ss (vla-Add (vla-get-SelectionSets doc) \"ALLTEST\"))");

            // acSelectionSetAll = 5: must include both Model Space and Paper Space entities.
            Assert.Equal("nil", Value(session, "(vla-Select ss 5)"));
            Assert.Equal("2", Value(session, "(vla-get-Count ss)"));
        }

        [Fact]
        public void Row37_WrapNonEntityObject_DoesNotExposeEntityPropertiesOrCrash()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq d (vlax-ename->vla-object (namedobjdict)))");

            Assert.Equal("nil", Value(session, "(vlax-property-available-p d 'Layer)"));
            Assert.Equal(
                "\"ActiveX Server returned the error: unknown name: Layer\"",
                Error(session, "(vla-get-Layer d)")
            );
            Assert.Equal(
                "\"ActiveX Server returned the error: unknown name: Visible\"",
                Error(session, "(vla-put-Visible d :vlax-false)")
            );
            Assert.Equal("\"AcDbDictionary\"", Value(session, "(vla-get-ObjectName d)"));
        }

        [Fact]
        public void Row38_FailedActiveXPut_DoesNotPartiallyMutateOrFireModifiedReactor()
        {
            CadCommandSession session = Loaded();
            Value(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (10 0 0) (10 10 0)))"
            );
            Value(session, "(setq poly (vlax-ename->vla-object (entlast)))");
            Value(session, "(setq hits 0)");
            Value(session, "(defun onmod (o r p) (setq hits (1+ hits)))");
            Value(session, "(vlr-object-reactor (list poly) nil '((:vlr-modified . onmod)))");
            Value(session, "(setq nan (- (exp 1000) (exp 1000)))");
            Value(session, "(setq sa (vlax-make-safearray vlax-vbDouble '(0 . 3)))");
            Value(session, "(vlax-safearray-fill sa (list 99.0 99.0 nan 0.0))");

            string err = Error(session, "(vla-put-Coordinates poly sa)");
            Assert.Contains("Automation Error.", err);
            Assert.Equal("(0.0 0.0 10.0 0.0)", Value(session, "(vlax-get poly 'Coordinates)"));
            Assert.Equal("0", Value(session, "!hits"));

            // Circle negative radius must not fire :vlr-modified or record an undo step.
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . 5.0)))");
            Value(session, "(setq circ (vlax-ename->vla-object (entlast)))");
            Value(session, "(vlr-object-reactor (list circ) nil '((:vlr-modified . onmod)))");
            CadUndoStep undoBefore = session.Document.NextUndo;

            string circErr = Error(session, "(vla-put-Radius circ -5.0)");
            Assert.Contains("Automation Error.", circErr);
            Assert.Equal("0", Value(session, "!hits"));
            Assert.Same(undoBefore, session.Document.NextUndo);
        }

        [Fact]
        public void Row38_CaughtFailedPutInProgn_DoesNotRollbackEarlierOrRefuseLaterPuts()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq l1 (vlax-ename->vla-object (entlast)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 5 0) (11 10 5 0)))");
            Value(session, "(setq l3 (vlax-ename->vla-object (entlast)))");
            Value(session, "(entmake '((0 . \"TEXT\") (10 0 0 0) (40 . 2.5) (1 . \"hi\")))");
            Value(session, "(setq t1 (vlax-ename->vla-object (entlast)))");
            Value(session, "(setq nan (- (exp 1000) (exp 1000)))");

            // Failing Height -1.0 caught by vl-catch-all-apply must preserve both surrounding puts.
            Assert.Equal(
                "(1 2 T)",
                Value(
                    session,
                    "(progn (vla-put-Color l1 1) "
                        + "(setq r (vl-catch-all-apply (function (lambda () (vla-put-Height t1 -1.0))))) "
                        + "(vla-put-Color l3 2) "
                        + "(list (vla-get-Color l1) (vla-get-Color l3) (vl-catch-all-error-p r)))"
                )
            );

            // Failing NaN Rotation caught by vl-catch-all-apply must preserve both surrounding puts.
            Assert.Equal(
                "(3 4 T)",
                Value(
                    session,
                    "(progn (vla-put-Color l1 3) "
                        + "(setq r (vl-catch-all-apply (function (lambda () (vla-put-Rotation t1 nan))))) "
                        + "(vla-put-Color l3 4) "
                        + "(list (vla-get-Color l1) (vla-get-Color l3) (vl-catch-all-error-p r)))"
                )
            );

            // Failing ScaleFactor 0.0 caught by vl-catch-all-apply must preserve both surrounding puts.
            Assert.Equal(
                "(5 6 T)",
                Value(
                    session,
                    "(progn (vla-put-Color l1 5) "
                        + "(setq r (vl-catch-all-apply (function (lambda () (vla-put-ScaleFactor t1 0.0))))) "
                        + "(vla-put-Color l3 6) "
                        + "(list (vla-get-Color l1) (vla-get-Color l3) (vl-catch-all-error-p r)))"
                )
            );
        }

        #endregion

        #region MEDIUM rows

        [Fact]
        public void Row43_GetenvAndSetenv_DoNotCollideWithSetcfgPrefix()
        {
            var lisp = new LispInterpreter();
            lisp.Run("(setcfg \"AppData/Tools/X\" \"secret\")");

            // AutoCAD 2021 (probe2-filter-misc): (getenv "cfg:AppData/Tools/X") -> nil, (getcfg ...) -> "secret"
            Assert.Equal("nil", lisp.Run("(getenv \"cfg:AppData/Tools/X\")").Output);
            lisp.Run("(setenv \"cfg:AppData/Tools/X\" \"\")");
            Assert.Equal("\"secret\"", lisp.Run("(getcfg \"AppData/Tools/X\")").Output);
        }

        [Fact]
        public void Row46_Utf8BomWithInvalidBytes_DecodesWithReplacementInsteadOfThrowing()
        {
            byte[] bytes = { 0xEF, 0xBB, 0xBF, 0x63, 0x61, 0x66, 0xE9 };
            Encoding encoding = LispTextEncoding.Detect(bytes, out int bom);

            Assert.Equal(3, bom);
            string decoded = encoding.GetString(bytes, bom, bytes.Length - bom);
            Assert.StartsWith("caf", decoded);
        }

        [Fact]
        public void Row55_Startup_HonorsLegacyCodeSearch_SkipsEmptySupportFolder_AndAppliesPropagatedStartup()
        {
            LispApplication.Reset();
            string root = Path.Combine(Path.GetTempPath(), "gh-m69-startup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                // Propagated S::STARTUP from doc A must run when doc B opens even without acaddoc.lsp.
                CadCommandSession docA = Session(Blank());
                Value(docA, "(defun S::STARTUP () (setq gh_m69_ran 1))");
                Value(docA, "(vl-propagate 'S::STARTUP)");

                string drawingDir = Path.Combine(root, "dwg");
                Directory.CreateDirectory(drawingDir);
                File.WriteAllText(
                    Path.Combine(drawingDir, "acaddoc.lsp"),
                    "(setq gh_m69_doclsp 1)\n",
                    new UTF8Encoding(false)
                );

                CadDocument docB = Blank();
                docB.SaveAs(Path.Combine(drawingDir, "b.dxf"));
                docB.SupportFolders = new[] { "" };
                CadCommandSession sessionB = Session(docB);
                sessionB.Lisp.CurrentFolder = () => Path.Combine(root, "other");
                Value(sessionB, "(setvar \"LEGACYCODESEARCH\" 1)");

                var startup = new LispStartup();
                startup.OnDocumentOpened(sessionB);

                Assert.Equal("1", Value(sessionB, "!gh_m69_ran"));
                Assert.Equal("1", Value(sessionB, "!gh_m69_doclsp"));
            }
            finally
            {
                LispApplication.Reset();

                try
                {
                    Directory.Delete(root, true);
                }
                catch (IOException) { }
            }
        }

        [Fact]
        public void Row57_VariantChangeTypeAndSingleNegZero_MatchAutoCad2021()
        {
            var lisp = new LispInterpreter();
            lisp.Run("(vl-load-com)");

            // AutoCAD 2021 (probe2-filter-misc):
            Assert.Equal(
                "#<variant 0 >",
                lisp.Run("(vlax-variant-change-type (vlax-make-variant 5) vlax-vbEmpty)").Output
            );
            Assert.Equal(
                "#<variant 1 ...>",
                lisp.Run("(vlax-variant-change-type (vlax-make-variant 5) vlax-vbNull)").Output
            );
            Assert.Equal("nil", lisp.Run("(vlax-variant-change-type (vlax-make-variant 0 1) vlax-vbDouble)").Output);
            Assert.Equal("nil", lisp.Run("(vlax-variant-change-type (vlax-make-variant 0 1) vlax-vbString)").Output);
            Assert.Equal(
                "#<variant 5 0>",
                lisp.Run("(vlax-variant-change-type (vlax-make-variant 0 0) vlax-vbDouble)").Output
            );
            Assert.Equal("#<variant 4 0>", lisp.Run("(vlax-make-variant -0.0 vlax-vbSingle)").Output);
        }

        [Fact]
        public void Row59_ReadExtended_DoesNotConsumeFollowingNonZGroupAsPointZ()
        {
            var groups = new List<DxfTypedValue>
            {
                new DxfTypedValue(1001, "APP"),
                new DxfTypedValue(1010, "1.0"),
                new DxfTypedValue(1020, "2.0"),
                new DxfTypedValue(1000, "foo"),
            };

            List<KeyValuePair<string, List<KeyValuePair<int, object>>>> apps = LispEntityData.ReadExtended(groups);

            Assert.Single(apps);
            Assert.Contains(apps[0].Value, p => p.Key == 1000 && Equals(p.Value, "foo"));
        }

        [Fact]
        public void Row60_DxfCode320_IsArbitraryHandleStringNotEntityPointer()
        {
            // AutoCAD 2021 (probe1-entity): (320 . "1A") reads back as string "1A", not <Entity name: ...>.
            object read = LispEntityData.ValueOf("XRECORD", 320, "1A", false);
            Assert.IsType<string>(read);
            Assert.Equal("1A", (string)read);

            Assert.True(
                LispEntityData.TryRead(
                    new LispCons(new LispCons(320, "1A"), null),
                    out List<KeyValuePair<int, object>> pairs
                )
            );
            Assert.Equal("1A", pairs[0].Value);
        }

        [Fact]
        public void Row61_AlignedDimensionEntget_DoesNotEmitAcDbRotatedDimensionMarker()
        {
            var body = new List<KeyValuePair<int, object>>
            {
                LispEntityData.Pair(100, "AcDbDimension"),
                LispEntityData.Pair(100, "AcDbAlignedDimension"),
                LispEntityData.Pair(13, new[] { 0.0, 0.0, 0.0 }),
                LispEntityData.Pair(14, new[] { 10.0, 0.0, 0.0 }),
            };

            // AutoCAD 2021 (probe1-entity): DIMALIGNED has only AcDbEntity, AcDbDimension, AcDbAlignedDimension.
            List<KeyValuePair<int, object>> completed = LispEntityData.Complete(
                "DIMENSION",
                body,
                "1F",
                "Model",
                false,
                "0"
            );

            Assert.DoesNotContain(completed, p => p.Key == 100 && Equals(p.Value, "AcDbRotatedDimension"));
        }

        [Fact]
        public void Row73_TurnMText_NormalizesNegativeAngleAndHandlesZeroDirection()
        {
            CadCommandSession session = Session(Blank());

            // AutoCAD 2021 (probe1-entity): (50 . -0.5) -> (50 . 5.78319)
            Value(
                session,
                "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0 0 0) (40 . 2.5) (1 . \"a\") (50 . -0.5)))"
            );
            Assert.Equal(
                "T",
                Value(session, "(< (abs (- (cdr (assoc 50 (entget (entlast)))) (- (* 2 pi) 0.5))) 1E-4)")
            );

            // AutoCAD 2021 (probe1-entity): (50 . 1.0) followed by (11 0 0 0) -> (50 . 0.0)
            Value(
                session,
                "(entmake '((0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0 0 0) (40 . 2.5) (1 . \"a\") (50 . 1.0) (11 0 0 0)))"
            );
            Assert.Equal("0.0", Value(session, "(cdr (assoc 50 (entget (entlast))))"));
        }

        [Fact]
        public void Row75_SelectionFilterStarAndNotEqual_DoNotMatchEntitiesLackingTheCode()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . 5.0)))");
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . 8.0)))");

            // AutoCAD 2021 (probe2-filter-misc): /= 5.0 selects 1 (only radius 8 circle), * selects 2 (only circles).
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((-4 . \"/=\") (40 . 5.0))))"));
            Assert.Equal("2", Value(session, "(sslength (ssget \"X\" '((-4 . \"*\") (40 . 1.0))))"));
            Assert.Equal("3", Value(session, "(sslength (ssget \"X\" '((-4 . \"/=\") (62 . 1))))"));
        }

        [Fact]
        public void Row76_SelectionFilterPoints_HandleShortRelationalListAnd2dZZero()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"LINE\") (10 5.0 10.0 99.0) (11 15.0 10.0 99.0)))");
            Value(session, "(entmake '((0 . \"LINE\") (10 5.0 20.0 0.0) (11 15.0 20.0 0.0)))");

            // AutoCAD 2021 (probe2-filter-misc): "*,=" with 3D point matches Y=10.0 only (count 1);
            // 2D point (10 5.0 10.0) does NOT match Z=99.0 (nil), matches Z=0.0 (1).
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((-4 . \"*,=\") (10 99.0 10.0 0.0))))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((10 5.0 10.0)))"));
            Assert.Equal("1", Value(session, "(sslength (ssget \"X\" '((10 5.0 20.0))))"));
        }

        [Fact]
        public void Row77_MalformedGroupMinus4Filters_ReturnNilInsteadOfSelectingAll()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");

            // AutoCAD 2021 (probe2-filter-misc): all malformed -4 filters return nil.
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((-4 . \"AND>\")))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((-4 . \"<AND\") (0 . \"LINE\")))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((-4 . \"<NOT\") (-4 . \"NOT>\")))"));
            Assert.Equal(
                "nil",
                Value(session, "(ssget \"X\" '((-4 . \"<NOT\") (0 . \"LINE\") (8 . \"0\") (-4 . \"NOT>\")))")
            );
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((-4 . \"<XOR\") (0 . \"LINE\") (-4 . \"XOR>\")))"));
            Assert.Equal("nil", Value(session, "(ssget \"X\" '((-4 . \"BOGUS\") (40 . 5.0)))"));
        }

        [Fact]
        public void Row79_PickfirstSelectionSet_PreservesSssetfirstOrder()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 1 0 0)))");
            Value(session, "(setq e1 (entlast))");
            Value(session, "(entmake '((0 . \"LINE\") (10 0 1 0) (11 1 1 0)))");
            Value(session, "(setq e2 (entlast))");
            Value(session, "(setq ss (ssadd))");
            Value(session, "(ssadd e2 ss)");
            Value(session, "(ssadd e1 ss)");
            Value(session, "(sssetfirst nil ss)");

            string expectedFirst = Value(session, "(cdr (assoc 5 (entget e2)))");
            string actualFirst = Value(session, "(vla-get-Handle (vla-Item (vla-get-PickfirstSelectionSet doc) 0))");
            Assert.Equal(expectedFirst, actualFirst);
        }

        [Fact]
        public void Row100_ReactorDoubleColonName_IsRejected()
        {
            CadCommandSession session = Loaded();

            // AutoCAD 2021 (probe3-details): "invalid reaction name: ::VLR-COMMANDWILLSTART"
            Assert.Equal(
                "\"invalid reaction name: ::VLR-COMMANDWILLSTART\"",
                Error(session, "(vlr-command-reactor nil '((::vlr-commandWillStart . cb1)))")
            );
        }

        [Fact]
        public void Row101_ReactorOwners_DistinguishObjectKindAsWellAsKey()
        {
            var reactor = new LispReactor(LispReactorKind.Object, null);
            var app = new LispVlaObject(LispVlaKind.Application, "IAcadApplication", "");
            var doc = new LispVlaObject(LispVlaKind.Document, "IAcadDocument", "");
            var set = new LispVlaObject(LispVlaKind.SelectionSet, "IAcadSelectionSet", "1A");

            Assert.True(reactor.AddOwner(app));
            Assert.True(reactor.AddOwner(doc));
            Assert.Equal(2, reactor.Owners.Count);
            Assert.True(reactor.AddOwner(set));
            Assert.False(reactor.Owns("1A"));
        }

        [Fact]
        public void Row103_PutActiveLayer_RejectsReleasedLayerObject()
        {
            CadCommandSession session = Loaded();
            Value(session, "(setq l (vla-Item (vla-get-Layers doc) \"0\"))");
            Value(session, "(vlax-release-object l)");

            Assert.Contains("null interface pointer", Error(session, "(vla-put-ActiveLayer doc l)"));
        }

        [Fact]
        public void Row104_ReleasedVlaObject_ThrowsNullInterfacePointerBeforeMemberOrArityChecks()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq l (vlax-ename->vla-object (entlast)))");
            Value(session, "(vlax-release-object l)");

            Assert.Contains("null interface pointer", Error(session, "(vla-get-Radius l)"));
            Assert.Contains("null interface pointer", Error(session, "(vlax-put-property l 'Length 5.0)"));
            Assert.Contains("null interface pointer", Error(session, "(vla-GetBoundingBox l)"));
        }

        [Fact]
        public void Row105_VlaxDumpObjectOnErasedEntity_DoesNotThrowObjectWasErased()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq l (vlax-ename->vla-object (entlast)))");
            Value(session, "(vla-Delete l)");

            string output = session.Lisp.Run("(vlax-dump-object l T)").Output;
            Assert.StartsWith("; IAcadLine:", output);
            Assert.Contains("; Methods supported:", output);
            Assert.EndsWith("T", output.TrimEnd());
        }

        [Fact]
        public void Row107_DeletedSelectionSet_IsRemovedFromCollectionAndClearsCachedReferences()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq sets (vla-get-SelectionSets doc))");
            Value(session, "(setq s1 (vla-Add sets \"TMP1\"))");
            Value(session, "(vla-Select s1 5)");
            Assert.Equal("1", Value(session, "(vla-get-Count s1)"));

            var vla = (LispVlaObject)session.Lisp.GetValue("S1");
            var state = (LispAxSet)vla.State;
            Assert.NotNull(state.LiveDatabase);

            Value(session, "(vla-Delete s1)");

            Assert.True(state.Deleted);
            Assert.Null(state.Live);
            Assert.Null(state.LiveDatabase);
            Assert.Equal("0", Value(session, "(vla-get-Count sets)"));
            Assert.Contains("Selection Set was deleted", Error(session, "(vla-get-Count s1)"));
        }

        [Fact]
        public void Row108_CircleAndArcZeroRadius_AreRefused()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . 5.0)))");
            Value(session, "(setq c (vlax-ename->vla-object (entlast)))");
            Value(session, "(entmake '((0 . \"ARC\") (10 0 0 0) (40 . 5.0) (50 . 0.0) (51 . 1.5)))");
            Value(session, "(setq a (vlax-ename->vla-object (entlast)))");

            Assert.Contains("Automation Error.", Error(session, "(vla-put-Radius c 0.0)"));
            Assert.Contains("Automation Error.", Error(session, "(vla-put-Diameter c 0.0)"));
            Assert.Contains("Automation Error.", Error(session, "(vla-put-Circumference c 0.0)"));
            Assert.Contains("Automation Error.", Error(session, "(vla-put-Radius a 0.0)"));
        }

        [Fact]
        public void Row109_VlaSelectFilter_AcceptsListsInVlaxInvoke_AndThrowsTypeMismatchOnScalarVariant()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(entmake '((0 . \"CIRCLE\") (10 0 0 0) (40 . 5.0)))");
            Value(session, "(setq ss (vla-Add (vla-get-SelectionSets doc) \"FLT\"))");

            Assert.Equal("nil", Value(session, "(vlax-invoke ss 'Select 5 nil nil '(0) '(\"LINE\"))"));
            Assert.Equal("1", Value(session, "(vla-get-Count ss)"));
            Assert.Contains(
                "Type mismatch",
                Error(session, "(vla-Select ss 5 nil nil (vlax-make-variant 0) (vlax-make-variant \"LINE\"))")
            );
        }

        [Fact]
        public void Row110_CommonPropertyPutOnAttrib_RoutesThroughParentInsert()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"AB\") (70 . 2) (10 0 0 0)))");
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0 0 0) (40 . 2.5) (1 . \"V\") (2 . \"T\") (3 . \"P\") (70 . 0)))"
            );
            Value(session, "(entmake '((0 . \"ENDBLK\")))");
            Value(session, "(entmake '((0 . \"INSERT\") (2 . \"AB\") (66 . 1) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 2.5) (1 . \"V\") (2 . \"T\") (70 . 0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(setq ins (entlast))");
            string insHandle = ((LispEntityName)session.Lisp.GetValue("INS")).Handle;
            Value(session, "(setq att (vlax-ename->vla-object (entnext ins)))");

            Value(session, "(vla-put-Color att 1)");

            Assert.Equal("1", Value(session, "(vla-get-Color att)"));
            Assert.Contains(session.Document.NextUndo.Records, r =>
                r.Kind == CadEditRecordKind.PropertyChanged
                && string.Equals(r.Handle, insHandle, StringComparison.OrdinalIgnoreCase)
            );
        }

        [Fact]
        public void Row111_GetBoundingBoxOnAttribAndInsert_MeasuresWithDocumentFonts()
        {
            using (var fonts = new FontFolder())
            {
                fonts.Write("test.shx", ShxFiles.Unifont());
                CadDocument document = Blank();
                document.Database.TextStyleTable["Standard"].FileName = "test.shx";
                document.Fonts = new CadFonts(new[] { fonts.FullPath }, null, null);
                document.Database.FontSearchPath = "";
                CadCommandSession session = Session(document);
                Value(session, "(vl-load-com)");
                Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BB\") (70 . 2) (10 0 0 0)))");
                Value(
                    session,
                    "(entmake '((0 . \"ATTDEF\") (10 0 0 0) (40 . 4.0) (1 . \"IOI\") (2 . \"T\") (3 . \"P\") (70 . 0)))"
                );
                Value(session, "(entmake '((0 . \"ENDBLK\")))");
                Value(session, "(entmake '((0 . \"INSERT\") (2 . \"BB\") (66 . 1) (10 0 0 0)))");
                Value(
                    session,
                    "(entmake '((0 . \"ATTRIB\") (10 0 0 0) (40 . 4.0) (1 . \"IOI\") (2 . \"T\") (70 . 0)))"
                );
                Value(session, "(entmake '((0 . \"SEQEND\")))");
                Value(session, "(setq att (vlax-ename->vla-object (entnext (entlast))))");
                Value(session, "(vla-GetBoundingBox att 'lo 'hi)");

                Assert.Equal(
                    "T",
                    Value(session, "(> (- (car (vlax-safearray->list hi)) (car (vlax-safearray->list lo))) 1.0)")
                );
            }
        }

        [Fact]
        public void Row112_TextBox_ReportsBadDxfGroup_MeasuresBlockEntities_AndRespectsSubstOverrides()
        {
            using (var fonts = new FontFolder())
            {
                fonts.Write("test.shx", ShxFiles.Unifont());
                CadDocument document = Blank();
                document.Database.TextStyleTable["Standard"].FileName = "test.shx";
                document.Fonts = new CadFonts(new[] { fonts.FullPath }, null, null);
                CadCommandSession session = Session(document);
                Value(session, "(vl-load-com)");

                // AutoCAD 2021 (probe3-details): (textbox '(1 2 3)) -> "bad DXF group: 1"
                Assert.Equal("\"bad DXF group: 1\"", Error(session, "(textbox '(1 2 3))"));

                // Block TEXT and ATTDEF
                Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"TB_BLK\") (70 . 0) (10 0 0 0)))");
                Value(session, "(entmake '((0 . \"TEXT\") (10 0 0 0) (40 . 4.0) (1 . \"IOI\")))");
                Value(
                    session,
                    "(entmake '((0 . \"ATTDEF\") (10 0 0 0) (40 . 4.0) (1 . \"IOIOIOIOIOI\") (2 . \"I\") (3 . \"P1\") (70 . 0)))"
                );
                Value(
                    session,
                    "(entmake '((0 . \"ATTDEF\") (10 0 0 0) (40 . 4.0) (1 . \"I\") (2 . \"IOIOIOIOIOI\") (3 . \"P2\") (70 . 0)))"
                );
                Value(session, "(entmake '((0 . \"ENDBLK\")))");
                Value(session, "(setq tb_first (cdr (assoc -2 (tblsearch \"BLOCK\" \"TB_BLK\"))))");
                Value(session, "(setq tb_att1 (entnext tb_first))");
                Value(session, "(setq tb_att2 (entnext tb_att1))");
                Assert.NotEqual("nil", Value(session, "(textbox (entget tb_first))"));

                // AutoCAD 2021 (probe8-r19-r112.out): textbox on ATTDEF measures its tag (group 2), not its default value (group 1).
                Value(session, "(setq aw_short (car (cadr (textbox (entget tb_att1)))))");
                Value(session, "(setq aw_long (car (cadr (textbox (entget tb_att2)))))");
                Assert.Equal("T", Value(session, "(> aw_long (* aw_short 4.0))"));

                // subst on group 2 changes ATTDEF measured width; subst on group 1 does not.
                Value(session, "(setq ae1 (entget tb_att1))");
                Value(session, "(setq aw_s2 (car (cadr (textbox (subst '(2 . \"IOIOIOIOIOI\") (assoc 2 ae1) ae1)))))");
                Value(session, "(setq aw_s1 (car (cadr (textbox (subst '(1 . \"I\") (assoc 1 ae1) ae1)))))");
                Assert.Equal("T", Value(session, "(< (abs (- aw_s2 aw_long)) 1E-6)"));
                Assert.Equal("T", Value(session, "(< (abs (- aw_s1 aw_short)) 1E-6)"));

                // subst override on group 1 changes TEXT measured width
                Value(session, "(entmake '((0 . \"TEXT\") (10 0 0 0) (40 . 4.0) (1 . \"I\")))");
                Value(session, "(setq el (entget (entlast)))");
                Value(session, "(setq w1 (car (cadr (textbox el))))");
                Value(session, "(setq w2 (car (cadr (textbox (subst '(1 . \"IOIOIOIOIOI\") (assoc 1 el) el)))))");
                Assert.Equal("T", Value(session, "(> w2 (* w1 4.0))"));
            }
        }

        #endregion

        #region LOW rows

        [Fact]
        public void Row122_CvunitIdentityAtLargeMagnitude_DoesNotOverflow()
        {
            Assert.True(LispUnitTable.TryConvert(1e305, "km", "km", out double result));
            Assert.False(double.IsInfinity(result));
            Assert.Equal(1e305, result);
        }

        [Fact]
        public void Row124_RegistryStore_PreservesCarriageReturnAndHandlesCrlfFiles()
        {
            string file = Path.Combine(Path.GetTempPath(), "gh-m69-reg-" + Guid.NewGuid().ToString("N") + ".tsv");

            try
            {
                var store = new LispRegistryStore();
                store.Write("HKEY_CURRENT_USER\\Software\\M69", "Val", "a\r\nb");
                store.Write("HKEY_CURRENT_USER\\Software\\M69", "Plain", "hello");
                store.Save(file);

                // Also test loading a CRLF-converted file.
                string crlf = File.ReadAllText(file, new UTF8Encoding(false)).Replace("\n", "\r\n");
                File.WriteAllText(file, crlf, new UTF8Encoding(false));

                LispRegistryStore loaded = LispRegistryStore.Load(file);
                Assert.Equal("a\r\nb", loaded.Read("HKEY_CURRENT_USER\\Software\\M69", "Val"));
                Assert.Equal("hello", loaded.Read("HKEY_CURRENT_USER\\Software\\M69", "Plain"));
            }
            finally
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
        }

        [Fact]
        public void Row126_LwPolyline3dVertex_IsStrippedTo2dInEntget()
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(entmake '((0 . \"LWPOLYLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbPolyline\") (90 . 2) (10 0.0 0.0 5.0) (10 10.0 0.0 5.0)))"
            );

            // AutoCAD 2021 (probe1-entity): (assoc 10 (entget (entlast))) -> (10 0.0 0.0)
            Assert.Equal("(10 0.0 0.0)", Value(session, "(assoc 10 (entget (entlast)))"));
        }

        [Fact]
        public void Row146_EntityColorWithInvalidHighAciBits_IsRejected()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq tc (vla-get-TrueColor (vlax-ename->vla-object (entlast))))");

            Assert.Contains("Automation Error.", Error(session, "(vla-put-EntityColor tc (+ -1023410176 256))"));
        }

        [Fact]
        public void Row147_InterfaceOfPolyfaceAndPolygonMesh_MatchesAutoCadInterfaces()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"POLYLINE\") (70 . 64)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (70 . 192) (10 0 0 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (70 . 192) (10 1 0 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (70 . 192) (10 1 1 0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (70 . 128) (10 0 0 0) (71 . 1) (72 . 2) (73 . 3)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");

            string pf = Value(session, "(vlax-ename->vla-object (entlast))");
            Assert.StartsWith("#<VLA-OBJECT IAcadPolyfaceMesh ", pf);
        }

        [Fact]
        public void Row148_DumpObject_DoesNotPrintAutoCadApplicationForEmptyArrayProperty()
        {
            CadCommandSession session = Loaded();
            var emptyPoly = new DxfPolyline();
            session.Document.ModelSpace.Block.AppendEntity(emptyPoly);
            string handle = emptyPoly.Handle;
            Value(session, "(setq p (vlax-ename->vla-object (handent \"" + handle + "\")))");

            string dumped = session.Lisp.Run("(vlax-dump-object p)").Output;
            Assert.Contains("Coordinates = nil", dumped);
            Assert.DoesNotContain("Coordinates = AutoCAD.Application", dumped);
        }

        [Fact]
        public void Row149_ActiveXIntOf_AcceptsIntMinValueAsDoubleAndString()
        {
            Assert.Equal(int.MinValue, LispActiveX.IntOf(-2147483648.0));
            Assert.Equal(int.MinValue, LispActiveX.IntOf("-2147483648"));
        }

        [Fact]
        public void Row150_SelectionSetAddItems_Rejects2dSafeArrayAndDottedListWithTypeMismatch()
        {
            CadCommandSession session = Loaded();
            Value(session, "(entmake '((0 . \"LINE\") (10 0 0 0) (11 10 0 0)))");
            Value(session, "(setq l (vlax-ename->vla-object (entlast)))");
            Value(session, "(setq ss (vla-Add (vla-get-SelectionSets doc) \"S150\"))");
            Value(session, "(setq sa2d (vlax-make-safearray vlax-vbObject '(0 . 0) '(0 . 0)))");
            Value(session, "(vlax-safearray-put-element sa2d 0 0 l)");

            Assert.Contains("Type mismatch", Error(session, "(vla-AddItems ss sa2d)"));
            Assert.Contains("Type mismatch", Error(session, "(vlax-invoke ss 'AddItems (cons l l))"));
        }

        #endregion
    }
}
