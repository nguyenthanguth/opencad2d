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
