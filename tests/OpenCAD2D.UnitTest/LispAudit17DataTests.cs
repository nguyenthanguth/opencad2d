using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for verified audit17 findings in <c>LispDrawing.Dictionaries.cs</c>, <c>LispDrawing.Ldata.cs</c>,
    /// <c>LispDrawing.Curves.cs</c>, <c>LispDrawing.Reactors.cs</c>, <c>LispDrawing.Xdata.cs</c>,
    /// <c>LispDrawing.ActiveX.cs</c> and <c>LispDrawing.Graphics.cs</c>.
    /// </summary>
    public sealed class LispAudit17DataTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        private static string Eval(CadCommandSession session, string code)
        {
            LispResult result = session.Lisp.Run(code);
            return result.Failed ? "error: " + result.Error : LispInterpreter.Print(result.Value, true);
        }

        [Fact]
        public void Row06_DictaddOnEmptyDictionaryWithout280Or281_InsertsAfterSubclassMarker()
        {
            string dxf = new DxfDatabase("AC1027").ToText().Replace("\r\n", "\n");
            int eof = dxf.LastIndexOf("EOF", StringComparison.Ordinal);
            int endsec = dxf.LastIndexOf("ENDSEC", eof, StringComparison.Ordinal);
            int lineStart = dxf.LastIndexOf('\n', endsec - 1);
            int insertAt = dxf.LastIndexOf('\n', lineStart - 1) + 1;
            Assert.True(insertAt > 0);

            string extra =
                "0\nDICTIONARY\n5\nFF01\n330\nC\n100\nAcDbDictionary\n"
                + "0\nACDBDICTIONARYWDFLT\n5\nFF02\n330\nC\n100\nAcDbDictionary\n100\nAcDbDictionaryWithDefault\n340\nC\n";
            CadDocument document = CadDocument.From(DxfDatabase.Parse(dxf.Insert(insertAt, extra)), "empty-dicts.dxf");

            CadCommandSession session = Session(document);
            Value(session, "(setq xr1 (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"a\"))))");
            Value(session, "(setq xr2 (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"b\"))))");

            Assert.NotEqual("nil", Value(session, "(dictadd (handent \"FF01\") \"k\" xr1)"));
            Assert.NotEqual("nil", Value(session, "(dictadd (handent \"FF02\") \"k\" xr2)"));

            // In both dictionaries, (3 . "k") must come AFTER (100 . "AcDbDictionary") and before AcDbDictionaryWithDefault.
            Assert.Equal(
                "(3 . \"k\")",
                Eval(session, "(assoc 3 (member '(100 . \"AcDbDictionary\") (entget (handent \"FF01\"))))")
            );
            Assert.Equal(
                "(3 . \"k\")",
                Eval(session, "(assoc 3 (member '(100 . \"AcDbDictionary\") (entget (handent \"FF02\"))))")
            );
            Assert.Equal(
                "nil",
                Eval(session, "(assoc 3 (member '(100 . \"AcDbDictionaryWithDefault\") (entget (handent \"FF02\"))))")
            );
        }

        [Fact]
        public void Row07_VlaxLdataReadAndDeleteOnInvalidOrNonDictName_ReturnDefaultOrNil()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"hi\"))))");
            Value(session, "(dictadd (namedobjdict) \"MYXR\" xr)");

            // AutoCAD 2021 (probe1): get/list/delete return default or nil without throwing can't create dictionary.
            Assert.Equal("\"dflt\"", Eval(session, "(vlax-ldata-get \"\" \"k\" \"dflt\")"));
            Assert.Equal("\"dflt\"", Eval(session, "(vlax-ldata-get \"bad<name\" \"k\" \"dflt\")"));
            Assert.Equal("nil", Eval(session, "(vlax-ldata-get \"bad<name\" \"k\")"));
            Assert.Equal("nil", Eval(session, "(vlax-ldata-list \"bad<name\")"));
            Assert.Equal("nil", Eval(session, "(vlax-ldata-delete \"bad<name\" \"k\")"));
            Assert.Equal("\"dflt\"", Eval(session, "(vlax-ldata-get \"MYXR\" \"k\" \"dflt\")"));
            Assert.Equal("nil", Eval(session, "(vlax-ldata-list \"MYXR\")"));
            Assert.Equal("nil", Eval(session, "(vlax-ldata-delete \"MYXR\" \"k\")"));

            // R12 drawing (no OBJECTS section): get/list/delete also return default/nil without throwing.
            const string r12Dxf =
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n";
            CadCommandSession r12 = Session(CadDocument.From(DxfDatabase.Parse(r12Dxf), "r12.dxf"));
            Value(r12, "(vl-load-com)");
            Assert.Equal("\"dflt\"", Eval(r12, "(vlax-ldata-get \"D\" \"k\" \"dflt\")"));
            Assert.Equal("nil", Eval(r12, "(vlax-ldata-list \"D\")"));
            Assert.Equal("nil", Eval(r12, "(vlax-ldata-delete \"D\" \"k\")"));
        }

        [Fact]
        public void Row32_VlaxCurveOnDegenerateLeaderAndSpline_ReturnsNilWithoutInternalError()
        {
            string entities =
                "0\nLEADER\n5\nF2\n8\n0\n100\nAcDbEntity\n100\nAcDbLeader\n76\n0\n"
                + "0\nSPLINE\n5\nF3\n8\n0\n100\nAcDbEntity\n100\nAcDbSpline\n70\n8\n71\n3\n72\n0\n73\n0\n74\n0\n";
            CadDocument document = CadDocument.From(
                TestDrawings.Drawing(null, null, entities),
                "degenerate-curves.dxf"
            );

            CadCommandSession session = Session(document);
            Value(session, "(vl-load-com)");
            Value(session, "(setq eLd (handent \"F2\") eSp (handent \"F3\"))");

            Assert.Equal("nil", Eval(session, "(vlax-curve-getPointAtParam eLd 0)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getDistAtParam eLd 0)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getClosestPointToProjection eLd '(0 0 0) '(0 0 1))"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getPointAtParam eSp 0)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getDistAtParam eSp 0)"));
            Assert.Equal("nil", Eval(session, "(vlax-curve-getClosestPointToProjection eSp '(0 0 0) '(0 0 1))"));
        }

        [Fact]
        public void Row34_VlaxCurveGetArea_3dPolylineAtLargeCoordinates_PreservesPrecision()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(entmake '((0 . \"POLYLINE\") (70 . 9)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (70 . 32) (10 1e8 1e8 0.0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (70 . 32) (10 100000001.0 1e8 0.0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (70 . 32) (10 100000001.0 100000001.0 0.0)))");
            Value(session, "(entmake '((0 . \"VERTEX\") (70 . 32) (10 1e8 100000001.0 0.0)))");
            Value(session, "(entmake '((0 . \"SEQEND\")))");
            Value(session, "(setq p3d (entlast))");

            string text = Eval(session, "(vlax-curve-getArea p3d)");
            double area = double.Parse(text, CultureInfo.InvariantCulture);

            Assert.Equal(1.0, area, 6);
        }

        [Fact]
        public void Row36_VlaxLdataPutOnErasedEntityOrVlaObject_ThrowsErrorWithoutUndoStep()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq o (vlax-ename->vla-object e))");
            Value(session, "(entdel e)");

            int undoBefore = session.Document.UndoPosition;

            // AutoCAD 2021 (probe1): put on erased entity throws error; get/delete/list return default/nil.
            string putE = Eval(session, "(vlax-ldata-put e \"k\" 42)");
            string putO = Eval(session, "(vlax-ldata-put o \"k\" 42)");

            Assert.StartsWith("error: can't create dictionary:", putE);
            Assert.StartsWith("error: can't create dictionary:", putO);
            Assert.Equal(undoBefore, session.Document.UndoPosition);
            Assert.Equal("\"dflt\"", Eval(session, "(vlax-ldata-get e \"k\" \"dflt\")"));
            Assert.Equal("nil", Eval(session, "(vlax-ldata-delete e \"k\")"));
            Assert.Equal("nil", Eval(session, "(vlax-ldata-list e)"));
        }

        [Fact]
        public void Row38_VlaxLdataSelectionSetCache_KeyedByDatumHandleAcrossUndo()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq e1 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq e2 (entmakex '((0 . \"LINE\") (10 0 1 0) (11 1 1 0))))");
            Value(session, "(setq ss1 (ssadd e1) ss2 (ssadd e2))");

            // Case 1: nil -> draw -> ss1 -> U must return nil, not ss1 (AutoCAD 2021 probe3).
            Value(session, "(vlax-ldata-put \"D38\" \"K\" nil)");
            Run(session, "LINE", "0,2", "1,2", Enter);
            Value(session, "(vlax-ldata-put \"D38\" \"K\" ss1)");
            Run(session, "U");
            Assert.Equal("nil", Eval(session, "(vlax-ldata-get \"D38\" \"K\")"));

            // Case 2: ss1 -> draw -> ss2 -> U must restore ss1, not keep ss2.
            Value(session, "(vlax-ldata-put \"D38\" \"K2\" ss1)");
            Run(session, "LINE", "0,3", "1,3", Enter);
            Value(session, "(vlax-ldata-put \"D38\" \"K2\" ss2)");
            Run(session, "U");
            Assert.Equal("T", Eval(session, "(eq ss1 (vlax-ldata-get \"D38\" \"K2\"))"));
        }

        [Fact]
        public void Row39_VlaxLdataPutOnDeeplyNestedList_ThrowsStackLimitErrorInsteadOfCrashing()
        {
            Exception failure = null;
            LispResult testResult = null;
            LispResult putResult = null;

            // LdataPut runs Serialize/AppendDatum on the owner thread (1 MB stack in WPF); use a 256 KB owner thread so
            // LispPrinter.CheckStack() trips deterministically before CLR StackOverflowException.
            var thread = new System.Threading.Thread(
                () =>
                {
                    try
                    {
                        CadCommandSession session = Session(Blank());
                        Value(session, "(vl-load-com)");
                        LispResult setup = session.Lisp.Run("(progn (setq x 1) (repeat 10000 (setq x (list x))) nil)");
                        Assert.False(setup.Failed, setup.Output);

                        testResult = session.Lisp.Run("(vlax-ldata-test x)");
                        putResult = session.Lisp.Run("(vlax-ldata-put \"D39\" \"K\" x)");
                    }
                    catch (Exception ex)
                    {
                        failure = ex;
                    }
                },
                256 * 1024
            );
            thread.Start();
            thread.Join();

            Assert.Null(failure);
            Assert.NotNull(testResult);
            Assert.False(testResult.Failed, testResult.Output);
            Assert.NotNull(putResult);
            Assert.True(putResult.Failed, "putResult out=" + putResult.Output);
            Assert.Equal("internal stack limit reached (simulated)", putResult.Error);
        }

        [Fact]
        public void Row46_VlrOwnerAddRemoveAndObjectReactor_RejectReleasedVlaObject()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq o (vlax-ename->vla-object e))");
            Value(session, "(setq r (vlr-object-reactor nil nil nil))");
            Value(session, "(vlax-release-object o)");

            Assert.Equal(
                "error: null interface pointer: #<VLA-OBJECT 0000000000000000>",
                Eval(session, "(vlr-owner-add r o)")
            );
            Assert.Equal(
                "error: null interface pointer: #<VLA-OBJECT 0000000000000000>",
                Eval(session, "(vlr-owner-remove r o)")
            );
            Assert.Equal(
                "error: null interface pointer: #<VLA-OBJECT 0000000000000000>",
                Eval(session, "(vlr-object-reactor (list o) nil nil)")
            );
        }

        [Fact]
        public void Row64_Xdata1070NarrowingCaretRoomAndNested1001Xdsize_MatchAutoCad()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(regapp \"APPA\")");
            Value(session, "(regapp \"APPB\")");
            Value(session, "(regapp \"APPC\")");

            // (1) 1070 wraps to signed 16-bit short (AutoCAD 2021 probe1 & probe2).
            Value(session, "(setq e1 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(entmod (append (entget e1) '((-3 (\"APPA\" (1070 . 100000))))))");
            Assert.Equal("(-3 (\"APPA\" (1070 . -31072)))", Eval(session, "(assoc -3 (entget e1 '(\"APPA\")))"));
            Value(session, "(entmod (append (entget e1) '((-3 (\"APPA\" (1070 . -40000))))))");
            Assert.Equal("(-3 (\"APPA\" (1070 . 25536)))", Eval(session, "(assoc -3 (entget e1 '(\"APPA\")))"));

            // (2) xdroom / XdataSize counts decoded text length, not caret-encoded DXF length (AutoCAD 2021 probe1).
            Value(session, "(setq e2 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(entmod (append (entget e2) '((-3 (\"APPA\" (1000 . \"a\\nb\"))))))");
            Assert.Equal("12", Eval(session, "(xdsize '((\"APPA\" (1000 . \"a\\nb\"))))"));
            Assert.Equal("12", Eval(session, "(- 16383 (xdroom e2))"));

            Value(session, "(setq e3 (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(entmod (append (entget e3) '((-3 (\"APPA\" (1000 . \"a^b\"))))))");
            Assert.Equal("12", Eval(session, "(xdsize '((\"APPA\" (1000 . \"a^b\"))))"));
            Assert.Equal("12", Eval(session, "(- 16383 (xdroom e3))"));

            // (3) xdsize checks nested 1001 registration and counts nested segments (AutoCAD 2021 probe1, probe2 & probe3).
            Assert.Equal(
                "nil",
                Eval(session, "(xdsize '((\"APPA\" (1000 . \"a\") (1001 . \"NOPE\") (1000 . \"b\"))))")
            );
            Assert.Equal("nil", Eval(session, "(xdsize '((\"APPA\" (1000 . \"a\") (1001 . \"NOPE\"))))"));
            Assert.Equal("nil", Eval(session, "(xdsize '((\"APPA\" (1001 . \"NOPE\"))))"));
            Assert.Equal("16", Eval(session, "(xdsize '((\"APPA\" (1000 . \"a\") (1001 . \"APPB\") (1000 . \"b\"))))"));
            Assert.Equal("8", Eval(session, "(xdsize '((\"APPA\" (1000 . \"a\") (1001 . \"APPB\"))))"));
            Assert.Equal("3", Eval(session, "(xdsize '((\"APPA\" (1001 . \"APPB\"))))"));
            Assert.Equal("11", Eval(session, "(xdsize '((\"APPA\" (1001 . \"APPB\") (1000 . \"b\"))))"));
            Assert.Equal("0", Eval(session, "(xdsize '((\"APPA\" (1001 . \"APPA\"))))"));
            Assert.Equal(
                "14",
                Eval(session, "(xdsize '((\"APPA\" (1000 . \"a\") (1001 . \"APPA\") (1000 . \"bcde\"))))")
            );
            Assert.Equal(
                "8",
                Eval(session, "(xdsize '((\"APPA\" (1000 . \"bcde\") (1001 . \"APPA\") (1000 . \"a\"))))")
            );
            Assert.Equal("0", Eval(session, "(xdsize '((\"APPA\" (1000 . \"a\") (1001 . \"APPA\"))))"));
            Assert.Equal(
                "19",
                Eval(
                    session,
                    "(xdsize '((\"APPA\" (1000 . \"a\") (1001 . \"APPB\") (1001 . \"APPC\") (1000 . \"c\"))))"
                )
            );
        }

        [Fact]
        public void Row65_DictnextCursor_SurvivesInsertDeleteAndRename()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setq d (entmakex '((0 . \"DICTIONARY\") (100 . \"AcDbDictionary\"))))");
            Value(session, "(dictadd (namedobjdict) \"DICT65\" d)");
            foreach (string k in new[] { "aa", "bb", "cc", "dd" })
            {
                Value(
                    session,
                    "(dictadd d \""
                        + k
                        + "\" (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"v-"
                        + k
                        + "\"))))"
                );
            }

            // AutoCAD 2021 (probe2): removing entry before current does not skip next entry.
            Assert.Equal("\"v-aa\"", Eval(session, "(cdr (assoc 1 (dictnext d T)))"));
            Assert.Equal("\"v-bb\"", Eval(session, "(cdr (assoc 1 (dictnext d)))"));
            Value(session, "(dictremove d \"aa\")");
            Assert.Equal("\"v-cc\"", Eval(session, "(cdr (assoc 1 (dictnext d)))"));

            // Removing entry after current advances cleanly past it.
            Assert.Equal("\"v-bb\"", Eval(session, "(cdr (assoc 1 (dictnext d T)))"));
            Value(session, "(dictremove d \"cc\")");
            Assert.Equal("\"v-dd\"", Eval(session, "(cdr (assoc 1 (dictnext d)))"));

            // Removing current entry invalidates cursor to nil.
            Assert.Equal("\"v-bb\"", Eval(session, "(cdr (assoc 1 (dictnext d T)))"));
            Value(session, "(dictremove d \"bb\")");
            Assert.Equal("nil", Eval(session, "(dictnext d)"));

            // Adding entry before current does not repeat current entry.
            Value(session, "(dictadd d \"bb\" (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"v-bb\"))))");
            Assert.Equal("\"v-bb\"", Eval(session, "(cdr (assoc 1 (dictnext d T)))"));
            Value(session, "(dictadd d \"aa\" (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"v-aa\"))))");
            Assert.Equal("\"v-dd\"", Eval(session, "(cdr (assoc 1 (dictnext d)))"));

            // Renaming current entry follows its new sorted position.
            Assert.Equal("\"v-aa\"", Eval(session, "(cdr (assoc 1 (dictnext d T)))"));
            Value(session, "(dictrename d \"aa\" \"cc\")");
            Assert.Equal("\"v-dd\"", Eval(session, "(cdr (assoc 1 (dictnext d)))"));

            // Adding after reaching end allows dictnext to continue (AutoCAD 2021 probe3).
            Assert.Equal("nil", Eval(session, "(dictnext d)"));
            Value(session, "(dictadd d \"zz\" (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"v-zz\"))))");
            Assert.Equal("\"v-zz\"", Eval(session, "(cdr (assoc 1 (dictnext d)))"));

            // dictsearch with setnext survives removing an earlier entry (AutoCAD 2021 probe1).
            Value(session, "(dictsearch d \"cc\" T)");
            Value(session, "(dictremove d \"bb\")");
            Assert.Equal("\"v-dd\"", Eval(session, "(cdr (assoc 1 (dictnext d)))"));
        }

        [Fact]
        public void Row68_VlaxForDottedBodyAndMapCollectionReleasedObject_ThrowAutoCadErrors()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(vl-load-com)");
            Value(session, "(setq doc (vla-get-ActiveDocument (vlax-get-acad-object)))");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0 0 0) (11 1 0 0))))");
            Value(session, "(setq o (vlax-ename->vla-object e))");
            Value(session, "(vlax-release-object o)");

            // AutoCAD 2021 (probe1 & probe2): dotted body throws bad argument type: consp 2.
            Assert.Equal("error: bad argument type: consp 2", Eval(session, "(vlax-for l (vla-get-Layers doc) 1 . 2)"));
            Assert.Equal("error: bad argument type: consp 2", Eval(session, "(vlax-for l nil 1 . 2)"));
            Assert.Equal("error: bad argument type: consp 2", Eval(session, "(vlax-for l nil . 2)"));

            // Released non-collection VLA-object throws null interface pointer before not a collection.
            Assert.Equal(
                "error: null interface pointer: #<VLA-OBJECT 0000000000000000>",
                Eval(session, "(vlax-map-collection o 'print)")
            );
        }

        [Fact]
        public void Row71_GrvecsMatrix_RejectsNonFiniteEntries()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setq pinf (exp 1000) mynan (- pinf pinf))");

            string nanResult = Eval(
                session,
                "(grvecs '((0 0) (10 0)) (list (list mynan 0 0 0) '(0 1 0 0) '(0 0 1 0) '(0 0 0 1)))"
            );
            string infResult = Eval(
                session,
                "(grvecs '((0 0) (10 0)) (list (list pinf 0 0 0) '(0 1 0 0) '(0 0 1 0) '(0 0 0 1)))"
            );

            Assert.StartsWith("error: bad argument type: matrix:", nanResult);
            Assert.StartsWith("error: bad argument type: matrix:", infResult);
            Assert.Empty(session.TemporaryVectors);
        }
    }
}
