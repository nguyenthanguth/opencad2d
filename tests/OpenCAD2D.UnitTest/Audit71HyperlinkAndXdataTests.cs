using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Parity tests for audit71 OpenCAD2D rows (1, 8, 9, 10, 11, 14, 15) pinned against AutoCAD 2021
    /// <c>accoreconsole.exe</c> measurements and <c>acappres.dll</c> strings.
    /// </summary>
    public sealed class Audit71HyperlinkAndXdataTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form) => LispEntityTests.Value(session, form);

        private static CadCommandSession XdataSession()
        {
            CadCommandSession session = Session(Blank());
            Value(session, "(setvar \"CMDECHO\" 0)");
            Value(session, "(regapp \"X1\")");
            Value(session, "(regapp \"X2\")");
            Value(session, "(setq e (entmakex '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 0.0 0.0))))");
            return session;
        }

        #region Row 1: HYPERLINKBASE

        [Fact]
        public void Row01_HyperlinkBase_GetvarSetvarDotClearCommandPromptsAndUndoMatchAutoCad()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (01-hyperlink-and-peurl.utf8.txt): default "", setvar sets $HYPERLINKBASE, "." clears to "".
            Assert.Equal("\"\"", Value(session, "(getvar \"HYPERLINKBASE\")"));
            Assert.Equal(
                "\"https://example.com/base/\"",
                Value(session, "(setvar \"HYPERLINKBASE\" \"https://example.com/base/\")")
            );
            Assert.Equal("\"https://example.com/base/\"", Value(session, "(getvar \"HYPERLINKBASE\")"));
            Assert.Equal("https://example.com/base/", document.Database.HyperlinkBase);

            DxfDatabase roundTrip = DxfDatabase.Parse(document.Database.ToText());
            Assert.Equal("https://example.com/base/", roundTrip.HyperlinkBase);

            Assert.Equal("\".\"", Value(session, "(setvar \"HYPERLINKBASE\" \".\")"));
            Assert.Equal("\"\"", Value(session, "(getvar \"HYPERLINKBASE\")"));
            Assert.Equal(string.Empty, document.Database.HyperlinkBase);

            // Non-string rejected cleanly (audit71 Not fault #6).
            Assert.Contains("rejected", Value(session, "(setvar \"HYPERLINKBASE\" 123)"));

            // AutoCAD 2021 (probe.utf8.txt): command prompt when empty, accepts spaces, "." clears, UNDO restores.
            Run(session, "HYPERLINKBASE");
            Assert.Equal("Enter new value for HYPERLINKBASE, or . for none <\"\">:", session.PromptText);
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "C:\\My Docs\\Base Path");
            Assert.False(session.IsRunning);
            Assert.Equal("C:\\My Docs\\Base Path", document.Database.HyperlinkBase);

            Run(session, "SETVAR", "HYPERLINKBASE");
            Assert.Equal(
                "Enter new value for HYPERLINKBASE, or . for none <\"C:\\My Docs\\Base Path\">:",
                session.PromptText
            );
            Run(session, ".");
            Assert.Equal(string.Empty, document.Database.HyperlinkBase);

            Assert.True(document.Undo());
            Assert.Equal("C:\\My Docs\\Base Path", document.Database.HyperlinkBase);

            Assert.False(string.IsNullOrWhiteSpace(CadVariableDescriptions.Of("HYPERLINKBASE")));
        }

        [Fact]
        public void Row01_HyperlinkBase_OnR12Drawing_RefusesCleanlyWithoutThrowing()
        {
            CadDocument r12 = CadDocument.From(
                DxfDatabase.Parse(
                    "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"
                ),
                "r12.dxf"
            );
            CadCommandSession session = Session(r12);

            Run(session, "HYPERLINKBASE", "https://example.com/");

            Assert.False(session.IsRunning);
            Assert.Contains(
                "HYPERLINKBASE is kept in a drawing of R2000 and later; this one is older.",
                session.History
            );
        }

        #endregion

        #region Row 8: XDATA size limits in entmod and entmake

        [Fact]
        public void Row08a_XdataOver16383Bytes_WritesTooMuchExtendedObjectDataMessageAndReturnsNil()
        {
            CadCommandSession session = XdataSession();

            // Build 16383-byte and 16384-byte XDATA payloads (AutoCAD 2021 03b-limit-rt.utf8.txt).
            Value(
                session,
                "(progn "
                    + "(setq s200 \"\") (repeat 200 (setq s200 (strcat s200 \"A\"))) "
                    + "(setq items nil) (repeat 40 (setq items (cons (cons 1000 s200) items))) "
                    + "(setq pad \"\") (repeat 126 (setq pad (strcat pad \"B\"))) "
                    + "(setq xd16383 (list -3 (cons \"X1\" (append items (list (cons 1000 pad) '(1004 . \"010203\")))))) "
                    + "(setq xd16384 (list -3 (cons \"X1\" (append items (list (cons 1000 pad) '(1004 . \"01020304\")))))) "
                    + "nil)"
            );

            Assert.Equal("16383", Value(session, "(xdsize xd16383)"));
            Assert.Equal("16384", Value(session, "(xdsize xd16384)"));
            Assert.Equal("T", Value(session, "(not (null (entmod (append (entget e) (list xd16383)))))"));
            Assert.Equal("0", Value(session, "(xdroom e)"));

            // AutoCAD 2021 (03b-limit-rt.utf8.txt): prints "Too much extended object data - ignored" and returns nil.
            Assert.Equal(
                "Too much extended object data - ignorednil",
                Value(session, "(entmod (append (entget e) (list xd16384)))")
            );
            Assert.Equal(
                "Too much extended object data - ignorednil",
                Value(session, "(entmakex (list '(0 . \"POINT\") '(10 2.0 2.0 0.0) xd16384))")
            );
            Assert.Equal(
                "Too much extended object data - ignorednil",
                Value(session, "(entmake (list '(0 . \"POINT\") '(10 3.0 3.0 0.0) xd16384))")
            );
            Assert.Equal("0", Value(session, "(xdroom e)"));
        }

        [Fact]
        public void Row08b_XdataGroup1000Over255Chars_ReturnsNilSilentlyInEntmodAndEntmake()
        {
            CadCommandSession session = XdataSession();
            Value(
                session,
                "(progn "
                    + "(setq s255 \"\") (repeat 255 (setq s255 (strcat s255 \"a\"))) "
                    + "(setq s256 (strcat s255 \"b\")) "
                    + "(setq s255nl (strcat (substr s255 1 254) \"\\n\")) "
                    + "nil)"
            );

            // AutoCAD 2021 (04-xdata-errors-and-list.utf8.txt, probe2.utf8.txt): <=255 succeeds, 256 returns nil silently; xdsize still counts 518.
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(not (null (entmod (append (entget e) (list (list -3 (list \"X1\" (cons 1000 s255))))))))"
                )
            );
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(not (null (entmod (append (entget e) (list (list -3 (list \"X1\" (cons 1000 s255nl))))))))"
                )
            );
            Assert.Equal("518", Value(session, "(xdsize (list (list \"X1\" (cons 1000 s256))))"));
            Assert.Equal(
                "nil",
                Value(session, "(entmod (append (entget e) (list (list -3 (list \"X1\" (cons 1000 s256))))))")
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake (list '(0 . \"POINT\") '(10 1.0 1.0 0.0) (list -3 (list \"X1\" (cons 1000 s256)))))"
                )
            );
        }

        [Fact]
        public void Row08c_XdataGroup1004Over127Bytes_WarnsAndStoresUpTo255Bytes_RefusesOver255()
        {
            CadCommandSession session = XdataSession();
            Value(
                session,
                "(progn "
                    + "(setq h126 \"\") (repeat 126 (setq h126 (strcat h126 \"AB\"))) "
                    + "(setq h127 (strcat h126 \"CD\")) "
                    + "(setq h128 (strcat h127 \"EF\")) "
                    + "(setq h255 \"\") (repeat 255 (setq h255 (strcat h255 \"AB\"))) "
                    + "(setq h256 (strcat h255 \"CD\")) "
                    + "nil)"
            );

            // 127 bytes: silent, stored intact (AutoCAD 2021 probe.utf8.txt [1004-127-*]).
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(not (null (entmod (append (entget e) (list (list -3 (list \"X1\" (cons 1004 h127))))))))"
                )
            );
            Assert.Equal("16251", Value(session, "(xdroom e)"));

            // 128 bytes: warns "Binary data chunk length > 127 was ignored." and stores all 128 bytes (AutoCAD 2021 probe.utf8.txt [1004-128-*]).
            Assert.Equal(
                "Binary data chunk length > 127 was ignored.T",
                Value(
                    session,
                    "(not (null (entmod (append (entget e) (list (list -3 (list \"X1\" (cons 1004 h128) '(1070 . 7))))))))"
                )
            );
            Assert.Equal(
                "(256 \"CDEF\" (1070 . 7))",
                Value(
                    session,
                    "(progn (setq a (cdr (car (cdr (assoc -3 (entget e '(\"X1\"))))))) (setq v (cdr (assoc 1004 a))) (list (strlen v) (substr v (- (strlen v) 3)) (assoc 1070 a)))"
                )
            );
            Assert.Equal("16247", Value(session, "(xdroom e)"));

            // entmakex with 128 bytes also warns and stores all 128 bytes (AutoCAD 2021 probe2.utf8.txt [1004-128-entmake]).
            Assert.Equal(
                "Binary data chunk length > 127 was ignored.(256 (1070 . 5))",
                Value(
                    session,
                    "(progn (setq m (entmakex (list '(0 . \"POINT\") '(10 0.0 0.0 0.0) (list -3 (list \"X1\" (cons 1004 h128) '(1070 . 5)))))) (setq a (cdr (car (cdr (assoc -3 (entget m '(\"X1\"))))))) (list (strlen (cdr (assoc 1004 a))) (assoc 1070 a)))"
                )
            );

            // 255 bytes succeeds with warning; 256 bytes (where AutoCAD 2021 crashes xd.cpp@397) returns nil cleanly.
            Assert.Equal(
                "Binary data chunk length > 127 was ignored.T",
                Value(
                    session,
                    "(not (null (entmod (append (entget e) (list (list -3 (list \"X1\" (cons 1004 h255))))))))"
                )
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmod (append (entget e) (list (list -3 (list \"X1\" (cons 1004 h256))))))")
            );
        }

        #endregion

        #region Row 9: -HYPERLINK spaces and Area removal

        [Fact]
        public void Row09a_TypedHyperlinkInsertAndRemove_AllowSpacesInAddressAndNamedLocation()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);

            Run(session, "-HYPERLINK", Enter, Enter, new[] { "A1" }, Enter);
            Assert.Equal("Enter hyperlink <current drawing>:", session.PromptText);
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "C:\\My Docs\\plan.pdf");

            Assert.Equal("Enter named location <none>:", session.PromptText);
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "Plan View");

            Assert.Equal("Enter description <none>:", session.PromptText);
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "Floor Plan A");

            DxfHyperLink link = Assert.Single(document.FindEntity("A1").Hyperlinks);
            Assert.Equal("C:\\My Docs\\plan.pdf", link.Name);
            Assert.Equal("Plan View", link.SubLocation);
            Assert.Equal("Floor Plan A", link.Description);

            // Removing by description containing spaces when the object has multiple links also accepts spaces.
            document.FindEntity("A1").Hyperlinks.Add(new DxfHyperLink { Name = "other.pdf", Description = "Other" });
            Run(session, "-HYPERLINK", "Remove", new[] { "A1" }, Enter);
            Assert.True(session.Prompt.TakesSpaces);
            Run(session, "Floor Plan A");
            Assert.Equal(new[] { "other.pdf" }, document.FindEntity("A1").Hyperlinks.Select(l => l.Name));
        }

        [Fact]
        public void Row09b_TypedHyperlinkRemove_OnArea_DeletesAreaEntityAndRestoresOnUndo()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);

            Run(session, "-HYPERLINK", Enter, "Area", P(0, 0), P(10, 10), "https://example.com", Enter, "AreaLink");
            DxfPolyline area = All<DxfPolyline>(document.ModelSpace).Single(p => p.Layer == "URLLAYER");
            string areaHandle = area.Handle;

            Run(session, "-HYPERLINK", "Remove", new[] { areaHandle }, Enter);

            Assert.False(session.IsRunning);
            Assert.Null(document.FindEntity(areaHandle));
            Assert.Contains("Remove, deleting the Area.", session.History);
            Assert.Contains("1 hyperlink deleted.", session.History);

            // Undo restores both the Area entity and its hyperlink in one step.
            Assert.True(document.Undo());
            DxfEntity restored = document.FindEntity(areaHandle);
            Assert.NotNull(restored);
            Assert.Equal("https://example.com", Assert.Single(restored.Hyperlinks).Name);

            // An entity carrying AutoCAD's PE_URL area flag (1071 bit 1) is also deleted on Remove.
            DxfEntity flagged = document.FindEntity("A1");
            flagged.XData = new[]
            {
                new DxfTypedValue(1001, "PE_URL"),
                new DxfTypedValue(1000, "https://example.com/flagged"),
                new DxfTypedValue(1002, "{"),
                new DxfTypedValue(1000, "Flagged"),
                new DxfTypedValue(1000, string.Empty),
                new DxfTypedValue(1071, "1"),
                new DxfTypedValue(1002, "}"),
            };
            Run(session, "-HYPERLINK", "Remove", new[] { "A1" }, Enter);
            Assert.Null(document.FindEntity("A1"));
        }

        [Fact]
        public void Row09b_TypedHyperlinkRemove_OnAreaWithTwoLinks_KeepsAreaUntilLastLinkRemoved()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);

            Run(session, "-HYPERLINK", Enter, "Area", P(0, 0), P(10, 10), "https://example.com/1", Enter, Enter);
            DxfPolyline area = All<DxfPolyline>(document.ModelSpace).Single(p => p.Layer == "URLLAYER");
            area.Hyperlinks.Add(new DxfHyperLink { Name = "https://example.com/2" });
            string areaHandle = area.Handle;

            Run(session, "-HYPERLINK", "Remove", new[] { areaHandle }, Enter, "1");
            Assert.NotNull(document.FindEntity(areaHandle));
            Assert.Single(document.FindEntity(areaHandle).Hyperlinks);

            Run(session, "-HYPERLINK", "Remove", new[] { areaHandle }, Enter);
            Assert.Null(document.FindEntity(areaHandle));
            Assert.Contains("Remove, deleting the Area.", session.History);
        }

        #endregion

        #region Row 10: CadDrawingPropertiesRequest multiline comments

        [Fact]
        public void Row10_DrawingPropertiesRequest_HoldsMultilineCommentsAndStillRefusesMultilineTitle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadDrawingPropertiesRequest seen = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "DWGPROPS")
                {
                    seen = (CadDrawingPropertiesRequest)e.Payload;
                    seen.Comments = "Line1\r\nLine2";
                    seen.Action = CadDialogAction.Cancel;
                    e.Handled = true;
                }
            };

            Run(session, "DWGPROPS");

            Assert.NotNull(seen);
            Assert.Equal("Line1\r\nLine2", seen.Comments);
            seen.Comments = "Single line";
            seen.Title = "Two\nlines";
            Assert.False(seen.TryBuild(out _, out string problem));
            Assert.Contains("line break", problem);
        }

        #endregion

        #region Row 11: Bad XDATA checks (1002 control string, duplicate app names, nested 1001)

        [Fact]
        public void Row11a_XdataGroup1002UnrecognizedControlString_WritesUnrecognizedControlType()
        {
            CadCommandSession session = XdataSession();

            // AutoCAD 2021 (04-xdata-errors-and-list.utf8.txt [1002-badstr], probe2.utf8.txt [1002-x-entmake], [1002-spaced-brace]).
            Assert.Equal(
                "Unrecognized control typenil",
                Value(session, "(entmod (append (entget e) '((-3 (\"X1\" (1002 . \"x\"))))))")
            );
            Assert.Equal(
                "Unrecognized control typenil",
                Value(session, "(entmake '((0 . \"POINT\") (10 2.0 2.0 0.0) (-3 (\"X1\" (1002 . \"x\")))))")
            );
            Assert.Equal(
                "Unrecognized control typenil",
                Value(session, "(entmod (append (entget e) '((-3 (\"X1\" (1002 . \" { \") (1002 . \"}\"))))))")
            );
        }

        [Fact]
        public void Row11b_XdataDuplicateApplicationNames_ReturnsNilSilentlyInEntmodAndEntmake()
        {
            CadCommandSession session = XdataSession();

            // AutoCAD 2021 (04-xdata-errors-and-list.utf8.txt [dup-appname], probe2.utf8.txt [dup-*], [two-neg3-em]).
            Assert.Equal(
                "nil",
                Value(session, "(entmod (append (entget e) '((-3 (\"X1\" (1000 . \"a\")) (\"X1\" (1000 . \"b\"))))))")
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmod (append (entget e) '((-3 (\"X1\" (1000 . \"a\")) (\"x1\" (1000 . \"b\"))))))")
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmod (append (entget e) '((-3 (\"X1\") (\"X1\" (1000 . \"b\"))))))")
            );
            Assert.Equal(
                "nil",
                Value(session, "(entmod (append (entget e) '((-3 (\"X1\" (1000 . \"a\")) (\"X1\")))))")
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmake '((0 . \"POINT\") (10 3.0 3.0 0.0) (-3 (\"X1\" (1000 . \"a\")) (\"X1\" (1000 . \"b\")))))"
                )
            );
            Assert.Equal(
                "nil",
                Value(
                    session,
                    "(entmod (append (entget e) '((-3 (\"X1\" (1000 . \"first\"))) (-3 (\"X1\" (1000 . \"second\"))))))"
                )
            );
            Assert.Equal("nil", Value(session, "(assoc -3 (entget e '(\"X1\")))"));
        }

        [Fact]
        public void Row11c_XdataNested1001_RefusesDuplicateAppAndAcceptsDistinctRegisteredApp()
        {
            CadCommandSession session = XdataSession();

            // AutoCAD 2021 (04-xdata-errors-and-list.utf8.txt [nested-1001], probe2.utf8.txt [nested-1001-*]).
            Assert.Equal(
                "nil",
                Value(session, "(entmod (append (entget e) '((-3 (\"X1\" (1001 . \"X1\") (1000 . \"a\"))))))")
            );
            Assert.Equal(
                "Invalid application name in 1001 groupnil",
                Value(session, "(entmod (append (entget e) '((-3 (\"X1\" (1001 . \"NOAPP\") (1000 . \"a\"))))))")
            );
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(not (null (entmod (append (entget e) '((-3 (\"X1\" (1001 . \"X2\") (1000 . \"a\"))))))))"
                )
            );
            Assert.Equal("(-3 (\"X2\" (1000 . \"a\")))", Value(session, "(assoc -3 (entget e '(\"*\")))"));
            Assert.Equal(
                "T",
                Value(
                    session,
                    "(not (null (entmake '((0 . \"POINT\") (10 4.0 4.0 0.0) (-3 (\"X1\" (1001 . \"X2\") (1000 . \"b\")))))))"
                )
            );
        }

        #endregion

        #region Row 14: View-only hyperlink display fallback

        [Fact]
        public void Row14_ViewHyperlinkWithNoDescription_ShowsSubLocationInTooltipAndRemoveList()
        {
            CadDocument document = Plan();
            DxfEntity line = document.FindEntity("A1");
            line.Hyperlinks.Add(new DxfHyperLink { SubLocation = "PlanView" });

            Assert.Equal("PlanView\nCTRL + click to follow link", CadHyperlinks.Tooltip(line));

            line.Hyperlinks.Add(new DxfHyperLink { Name = "sheet.pdf" });
            CadCommandSession session = Session(document);
            Run(session, "-HYPERLINK", "Remove", new[] { "A1" }, Enter);

            Assert.Contains("  1. PlanView", session.History);
            Assert.Contains("  2. sheet.pdf", session.History);

            Run(session, "PlanView");
            Assert.Equal(new[] { "sheet.pdf" }, document.FindEntity("A1").Hyperlinks.Select(l => l.Name));
        }

        #endregion

        #region Row 15: "No object selected." message

        [Fact]
        public void Row15_HyperlinkAndTypedHyperlink_EmptySelection_WritesNoObjectSelected()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);

            Run(session, "HYPERLINK", Enter);
            Assert.Equal("No object selected.", session.History.Last());

            Run(session, "-HYPERLINK", "Remove", Enter);
            Assert.Equal("No object selected.", session.History.Last());

            Run(session, "-HYPERLINK", "Insert", "Object", Enter);
            Assert.Equal("No object selected.", session.History.Last());
        }

        #endregion
    }
}
