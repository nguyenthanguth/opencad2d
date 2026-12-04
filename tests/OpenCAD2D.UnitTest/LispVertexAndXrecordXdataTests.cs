using System;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoLISP <c>entmake</c> of a VERTEX with <c>-3</c> XDATA and <c>entmakex</c>/<c>entmake</c> of an XRECORD or
    /// DICTIONARY with <c>-3</c> XDATA, matching AutoCAD 2021 (measured in accoreconsole).
    /// </summary>
    public sealed class LispVertexAndXrecordXdataTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        [Fact]
        public void EntmakeVertexWithXdata_KeepsXdataOnEachVertex()
        {
            CadCommandSession session = Session(Blank());
            Assert.Equal("\"TESTAPP\"", Value(session, "(regapp \"TESTAPP\")"));

            Assert.NotEqual("nil", Value(session, "(entmake '((0 . \"POLYLINE\") (66 . 1) (10 0.0 0.0 0.0)))"));
            Assert.NotEqual(
                "nil",
                Value(session, "(entmake '((0 . \"VERTEX\") (10 0.0 0.0 0.0) (-3 (\"TESTAPP\" (1000 . \"v1\")))))")
            );
            Assert.NotEqual(
                "nil",
                Value(session, "(entmake '((0 . \"VERTEX\") (10 10.0 0.0 0.0) (-3 (\"TESTAPP\" (1000 . \"v2\")))))")
            );
            Assert.NotEqual("nil", Value(session, "(entmake '((0 . \"SEQEND\")))"));

            Value(session, "(setq pl (entlast) v1 (entnext pl) v2 (entnext v1))");

            Assert.Equal("((\"TESTAPP\" (1000 . \"v1\")))", Value(session, "(cdr (assoc -3 (entget v1 '(\"*\"))))"));
            Assert.Equal("((\"TESTAPP\" (1000 . \"v2\")))", Value(session, "(cdr (assoc -3 (entget v2 '(\"*\"))))"));
        }

        [Fact]
        public void EntmakePolylineHeadWithXdata_KeepsHeadAndVertexXdata()
        {
            CadCommandSession session = Session(Blank());
            Assert.Equal("\"TESTAPP\"", Value(session, "(regapp \"TESTAPP\")"));

            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"POLYLINE\") (66 . 1) (10 0.0 0.0 0.0) (-3 (\"TESTAPP\" (1000 . \"phead\")))))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(session, "(entmake '((0 . \"VERTEX\") (10 0.0 0.0 0.0) (-3 (\"TESTAPP\" (1000 . \"pv1\")))))")
            );
            Assert.NotEqual("nil", Value(session, "(entmake '((0 . \"SEQEND\")))"));

            Value(session, "(setq pl (entlast) v1 (entnext pl))");
            Assert.Equal("((\"TESTAPP\" (1000 . \"phead\")))", Value(session, "(cdr (assoc -3 (entget pl '(\"*\"))))"));
            Assert.Equal("((\"TESTAPP\" (1000 . \"pv1\")))", Value(session, "(cdr (assoc -3 (entget v1 '(\"*\"))))"));
        }

        [Fact]
        public void EntmakeAttributedInsertAndAttribWithXdata_KeepsBothHeadAndAttribXdata()
        {
            CadCommandSession session = Session(Blank());
            Assert.Equal("\"TESTAPP\"", Value(session, "(regapp \"TESTAPP\")"));

            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BLKX\") (70 . 2) (10 0.0 0.0 0.0)))");
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"DEF\") (2 . \"TAG1\") (3 . \"Prompt1\") (70 . 0)))"
            );
            Assert.Equal("\"BLKX\"", Value(session, "(entmake '((0 . \"ENDBLK\")))"));

            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"INSERT\") (2 . \"BLKX\") (10 0.0 0.0 0.0) (66 . 1) (-3 (\"TESTAPP\" (1000 . \"ihead\")))))"
                )
            );
            Assert.NotEqual(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"ATTRIB\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"VAL1\") (2 . \"TAG1\") (70 . 0) (-3 (\"TESTAPP\" (1000 . \"aval\")))))"
                )
            );
            Assert.NotEqual("nil", Value(session, "(entmake '((0 . \"SEQEND\")))"));

            Value(session, "(setq ins (entlast) att (entnext ins))");
            Assert.Equal(
                "((\"TESTAPP\" (1000 . \"ihead\")))",
                Value(session, "(cdr (assoc -3 (entget ins '(\"*\"))))")
            );
            Assert.Equal("((\"TESTAPP\" (1000 . \"aval\")))", Value(session, "(cdr (assoc -3 (entget att '(\"*\"))))"));
        }

        [Fact]
        public void EntmakeAttributedInsertOrAttribWithUnregisteredXdata_ReturnsNil_AndDropsPendingInsert()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(entmake '((0 . \"BLOCK\") (2 . \"BLKX\") (70 . 2) (10 0.0 0.0 0.0)))");
            Value(
                session,
                "(entmake '((0 . \"ATTDEF\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"DEF\") (2 . \"TAG1\") (3 . \"Prompt1\") (70 . 0)))"
            );
            Assert.Equal("\"BLKX\"", Value(session, "(entmake '((0 . \"ENDBLK\")))"));

            Assert.Equal(
                "Invalid application name in 1001 groupnil",
                Value(
                    session,
                    "(entmake '((0 . \"INSERT\") (2 . \"BLKX\") (10 5.0 0.0 0.0) (66 . 1) (-3 (\"UNREG\" (1000 . \"x\")))))"
                )
            );

            Assert.NotEqual(
                "nil",
                Value(session, "(entmake '((0 . \"INSERT\") (2 . \"BLKX\") (10 5.0 0.0 0.0) (66 . 1)))")
            );
            Assert.Equal(
                "Invalid application name in 1001 groupnil",
                Value(
                    session,
                    "(entmake '((0 . \"ATTRIB\") (10 5.0 0.0 0.0) (40 . 2.5) (1 . \"V\") (2 . \"TAG1\") (70 . 0) (-3 (\"UNREG\" (1000 . \"x\")))))"
                )
            );
            Assert.Equal("nil", Value(session, "(entmake '((0 . \"SEQEND\")))"));
            Assert.Equal("nil", Value(session, "(entlast)"));
        }

        [Fact]
        public void EntmakeVertexWithUnregisteredXdata_ReturnsNil_AndDropsPendingPolyline()
        {
            CadCommandSession session = Session(Blank());

            Assert.NotEqual("nil", Value(session, "(entmake '((0 . \"POLYLINE\") (66 . 1) (10 0.0 0.0 0.0)))"));
            Assert.Equal(
                "Invalid application name in 1001 groupnil",
                Value(session, "(entmake '((0 . \"VERTEX\") (10 0.0 0.0 0.0) (-3 (\"NOAPP\" (1000 . \"x\")))))")
            );
            Assert.Equal("nil", Value(session, "(entmake '((0 . \"SEQEND\")))"));
            Assert.Equal("nil", Value(session, "(entlast)"));
        }

        [Fact]
        public void EntmakexXrecordWithXdata_SucceedsAndKeepsXdata()
        {
            CadCommandSession session = Session(Blank());
            Assert.Equal("\"TESTAPP\"", Value(session, "(regapp \"TESTAPP\")"));

            string xr = Value(
                session,
                "(setq xr (entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"hello\") (-3 (\"TESTAPP\" (1000 . \"xrdata1\"))))))"
            );
            Assert.StartsWith("<Entity name:", xr);
            Assert.Equal("\"hello\"", Value(session, "(cdr (assoc 1 (entget xr '(\"*\"))))"));
            Assert.Equal(
                "((\"TESTAPP\" (1000 . \"xrdata1\")))",
                Value(session, "(cdr (assoc -3 (entget xr '(\"*\"))))")
            );
        }

        [Fact]
        public void EntmakexXrecordWithXdataBeforeSubclassMarker_SucceedsAndKeepsXdata()
        {
            CadCommandSession session = Session(Blank());
            Assert.Equal("\"APP1\"", Value(session, "(regapp \"APP1\")"));

            string xr = Value(
                session,
                "(setq xr (entmakex '((0 . \"XRECORD\") (-3 (\"APP1\" (1000 . \"b\"))) (100 . \"AcDbXrecord\") (1 . \"ok\"))))"
            );
            Assert.StartsWith("<Entity name:", xr);
            Assert.Equal("\"ok\"", Value(session, "(cdr (assoc 1 (entget xr '(\"*\"))))"));
            Assert.Equal("((\"APP1\" (1000 . \"b\")))", Value(session, "(cdr (assoc -3 (entget xr '(\"*\"))))"));
        }

        [Fact]
        public void EntmakexXrecordWithUnregisteredApp_ReturnsNil_AndBadXdataThrowsBadDxfGroup()
        {
            CadCommandSession session = Session(Blank());

            Assert.Equal(
                "Invalid application name in 1001 groupnil",
                Value(
                    session,
                    "(entmakex '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (1 . \"unreg\") (-3 (\"UNREGAPP\" (1000 . \"nope\")))))"
                )
            );
            Assert.Equal(
                "\"bad DXF group: (-3 . 42)\"",
                Value(
                    session,
                    "(vl-catch-all-error-message (vl-catch-all-apply 'entmakex (list '((0 . \"XRECORD\") (100 . \"AcDbXrecord\") (-3 . 42)))))"
                )
            );
        }

        [Fact]
        public void EntmakexDictionaryWithXdata_SucceedsAndKeepsXdata()
        {
            CadCommandSession session = Session(Blank());
            Assert.Equal("\"TESTAPP\"", Value(session, "(regapp \"TESTAPP\")"));

            string dict = Value(
                session,
                "(setq dc (entmakex '((0 . \"DICTIONARY\") (100 . \"AcDbDictionary\") (-3 (\"TESTAPP\" (1000 . \"dictdata\"))))))"
            );
            Assert.StartsWith("<Entity name:", dict);
            Assert.Equal(
                "((\"TESTAPP\" (1000 . \"dictdata\")))",
                Value(session, "(cdr (assoc -3 (entget dc '(\"*\"))))")
            );
        }
    }
}
