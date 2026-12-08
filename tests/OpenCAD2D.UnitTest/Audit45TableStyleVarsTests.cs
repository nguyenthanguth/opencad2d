using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit45 findings (rows 6, 7, 11, 15, 18) covering -TABLE row heights, style/CTABLESTYLE
    /// handling, from Style exit, Auto defaults, MLEADERSCALE/CMLEADERSTYLE/CTABLESTYLE invalid messages, and TABLEDIT on
    /// empty space, measured against AutoCAD 2021 (accoreconsole.exe).
    /// </summary>
    public sealed class Audit45TableStyleVarsTests
    {
        private static CadDocument Imperial() => CadDocument.From(CadTemplate.CreateImperial(), "audit45_imp.dxf");

        private static CadDocument MetricWithCustomStyles()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "audit45_metric.dxf");
            Assert.True(CadTableStyleEditor.AddStandard(document).Succeeded);
            Assert.True(CadTableStyleEditor.Add(document, "MYTS", "Standard").Succeeded);
            Assert.True(CadMLeaderStyleEditor.Add(document, "MYMLS", "Standard").Succeeded);
            return document;
        }

        [Fact]
        public void Row06_DashTable_HeightLinesMultiplyTitleHeaderAndDataRows_IncludingAutoRows()
        {
            CadDocument document = Imperial();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (04:277, 326-329): Standard Imperial (Title 0.25, Header 0.18, Data 0.18, MarginV 0.06),
            // H = 2 gives Title 0.786667 (2*0.25*4/3 + 0.12), Header 0.6, Data 0.6.
            Run(session, "-TABLE", "3", "2", "W", "15", "H", "2", P(0, 0));
            Assert.False(session.IsRunning);
            DxfTable twoLines = Assert.Single(All<DxfTable>(document.ModelSpace));
            Assert.Equal(4, twoLines.NumRows);
            Assert.Equal(0.786667, twoLines.RowHeight(0), 5);
            Assert.Equal(0.6, twoLines.RowHeight(1), 5);
            Assert.Equal(0.6, twoLines.RowHeight(2), 5);
            Assert.Equal(0.6, twoLines.RowHeight(3), 5);

            // AutoCAD 2021 (probe-m45c:57-62): H = 3 gives Title 1.12 (3*0.25*4/3 + 0.12), Header 0.84, Data 0.84.
            Run(session, "-TABLE", "3", "2", "H", "3", P(60, 0));
            DxfTable threeLines = All<DxfTable>(document.ModelSpace).Last();
            Assert.Equal(1.12, threeLines.RowHeight(0), 5);
            Assert.Equal(0.84, threeLines.RowHeight(1), 5);
            Assert.Equal(0.84, threeLines.RowHeight(2), 5);

            // AutoCAD 2021 (probe-m45c:121-125): Auto rows with H = 2 and window height 19.6 fits
            // floor((19.6 - 0.786667 - 0.6) / 0.6) = 30 data rows -> 32 total rows (not 33).
            Run(session, "-TABLE", "2", "A", "H", "2", P(0, 19.6), P(50, 0));
            DxfTable autoRows = All<DxfTable>(document.ModelSpace).Last();
            Assert.Equal(32, autoRows.NumRows);
            Assert.Equal(2, autoRows.NumColumns);
            Assert.Equal(0.786667, autoRows.RowHeight(0), 5);
            Assert.Equal(0.6, autoRows.RowHeight(1), 5);
            Assert.Equal(0.6, autoRows.RowHeight(2), 5);
        }

        [Fact]
        public void Row07_DashTable_StyleLeavesCtablestyleUnchanged_AndFromStyleExitsImmediately()
        {
            CadDocument document = MetricWithCustomStyles();
            CadCommandSession session = Session(document);
            Assert.Equal("Standard", CadTableStyleEditor.Current(document.Database));

            // AutoCAD 2021 (07:89-105; probe-m45c:312-358): -TABLE -> Style MYTS creates the table in MYTS
            // while CTABLESTYLE remains Standard, and the next -TABLE banner still shows Standard.
            Run(session, "-TABLE", "2", "2", "S", "MYTS", P(0, 0));
            Assert.False(session.IsRunning);
            DxfTable table = Assert.Single(All<DxfTable>(document.ModelSpace));
            Assert.Equal("MYTS", table.TableStyleName);
            Assert.Equal("Standard", CadTableStyleEditor.Current(document.Database));

            // AutoCAD 2021 (04:3798-3803; probe-m45c-2:76-80): -TABLE -> S (from Style) prints the notice and ends.
            int before = session.History.Count;
            Run(session, "-TABLE", "S");
            Assert.False(session.IsRunning);
            Assert.Contains(session.History.Skip(before), l => l.Contains("Current table style: Standard"));
            Assert.Contains(session.History.Skip(before), l =>
                l
                == "There are no table styles containing tables.  Add a table to a table style by using the TABLESTYLE command."
            );
        }

        [Fact]
        public void Row07_TableDialog_WithNonCurrentStyle_MakesStyleCurrentInSameUndoStep()
        {
            CadDocument document = MetricWithCustomStyles();
            CadCommandSession session = Session(document);
            Assert.Equal("Standard", CadTableStyleEditor.Current(document.Database));

            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "TABLE" && e.Payload is CadInsertTableRequest request)
                {
                    request.TableStyle = "MYTS";
                    request.Columns = 2;
                    request.DataRows = 1;
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "TABLE", P(0, 0), Esc);
            Assert.False(session.IsRunning);
            DxfTable table = Assert.Single(All<DxfTable>(document.ModelSpace));
            Assert.Equal("MYTS", table.TableStyleName);
            Assert.Equal("MYTS", CadTableStyleEditor.Current(document.Database));
            Assert.NotNull(document.NextUndo);
            Assert.Contains(document.NextUndo.Records, r =>
                r.Kind == CadEditRecordKind.SettingChanged
                && r.Property == "CTABLESTYLE"
                && r.OldValue == "Standard"
                && r.NewValue == "MYTS"
            );

            Assert.True(document.Undo());
            Assert.Empty(All<DxfTable>(document.ModelSpace));
            Assert.Equal("Standard", CadTableStyleEditor.Current(document.Database));
        }

        [Fact]
        public void Row11_DashTable_StylePromptRejectsUnknownAndQuestionMark_AndAutoPreservesDefaults()
        {
            CadDocument document = MetricWithCustomStyles();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (04:241-244, 06:451-454; probe-m45c:321-333):
            // prompt is "Enter table style name <Standard>:", both NOSUCH and ? print "Invalid table style name."
            // and return to the insertion point prompt; choosing MYTS updates the prompt default to <MYTS>:.
            Run(session, "-TABLE", "3", "2", "S");
            Assert.Equal("Enter table style name <Standard>:", session.PromptText);

            int beforeNosuch = session.History.Count;
            Run(session, "NOSUCH");
            Assert.Contains("Invalid table style name.", session.History.Skip(beforeNosuch));
            Assert.Equal("Specify insertion point or [Style/Width/Height]:", session.PromptText);

            int beforeQ = session.History.Count;
            Run(session, "S", "?");
            Assert.Contains("Invalid table style name.", session.History.Skip(beforeQ));
            Assert.Equal("Specify insertion point or [Style/Width/Height]:", session.PromptText);

            Run(session, "S", "MYTS", "S");
            Assert.Equal("Enter table style name <MYTS>:", session.PromptText);
            Run(session, Enter, P(0, 0));
            Assert.False(session.IsRunning);
            Assert.Equal("MYTS", Assert.Single(All<DxfTable>(document.ModelSpace)).TableStyleName);

            // AutoCAD 2021 (probe-m45c-2:25-78): Auto columns/rows must not overwrite remembered defaults <3> and <2>.
            Run(session, "-TABLE", "A", "A", P(0, 50), P(500, -500));
            Assert.False(session.IsRunning);
            Run(session, "-TABLE");
            Assert.Equal("Enter number of columns or [Auto/from Style/data Link] <3>:", session.PromptText);
            Run(session, "4");
            Assert.Equal("Enter number of rows or [Auto] <2>:", session.PromptText);
            Run(session, "A", P(0, 50), P(500, -500));
            Assert.False(session.IsRunning);

            // Fixed 4 columns + Auto rows updates columns default to <4> while keeping rows default <2>.
            Run(session, "-TABLE");
            Assert.Equal("Enter number of columns or [Auto/from Style/data Link] <4>:", session.PromptText);
            Run(session, "A");
            Assert.Equal("Enter number of rows or [Auto] <2>:", session.PromptText);
            Run(session, "5", P(0, 50), P(500, -500));
            Assert.False(session.IsRunning);

            // Auto columns + fixed 5 rows keeps columns default <4> and updates rows default to <5>.
            Run(session, "-TABLE");
            Assert.Equal("Enter number of columns or [Auto/from Style/data Link] <4>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Enter number of rows or [Auto] <5>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Row15_MLeaderScaleCmleaderstyleCtablestyle_InvalidInputWritesCannotSetThenInvalid()
        {
            CadDocument document = MetricWithCustomStyles();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 (02c:1113-1126, 04:176-181; probe-m45c:423-466): both direct and SETVAR print two lines.
            foreach (
                (string varName, string badValue) in new[]
                {
                    ("MLEADERSCALE", "-1"),
                    ("CMLEADERSTYLE", "NOSUCH"),
                    ("CTABLESTYLE", "NOSUCH"),
                }
            )
            {
                int beforeDirect = session.History.Count;
                Run(session, varName, badValue);
                Assert.False(session.IsRunning);
                string[] directLines = session.History.Skip(beforeDirect).ToArray();
                Assert.Equal(2, directLines.Length - 2);
                Assert.Equal("Cannot set " + varName + " to that value.", directLines[directLines.Length - 2]);
                Assert.Equal("*Invalid*", directLines[directLines.Length - 1]);

                int beforeSetvar = session.History.Count;
                Run(session, "SETVAR", varName, badValue);
                Assert.False(session.IsRunning);
                string[] setvarLines = session.History.Skip(beforeSetvar).ToArray();
                Assert.Equal("Cannot set " + varName + " to that value.", setvarLines[setvarLines.Length - 2]);
                Assert.Equal("*Invalid*", setvarLines[setvarLines.Length - 1]);
            }

            // AutoCAD 2021 (probe-m45c:473-488 and lib32 accoreconsole probe): AutoLISP setvar rejects without printing "Cannot set ...".
            int beforeLisp = session.History.Count;
            Assert.False(session.Registry.FindVariable("MLEADERSCALE").SetFromLisp(session, -1.0));
            Assert.False(session.Registry.FindVariable("CMLEADERSTYLE").SetFromLisp(session, "NOSUCH"));
            Assert.False(session.Registry.FindVariable("CTABLESTYLE").SetFromLisp(session, "NOSUCH"));
            Assert.False(session.Registry.FindVariable("CANNOSCALE").SetFromLisp(session, "NOSUCH"));
            Assert.Equal(beforeLisp, session.History.Count);
        }

        [Fact]
        public void Row15_SetFromText_ReturnsRefusalSentenceBeforeTrailingInvalid()
        {
            CadDocument document = MetricWithCustomStyles();
            CadCommandSession session = Session(document);

            Assert.Equal(
                "Cannot set MLEADERSCALE to that value.",
                session.Registry.FindVariable("MLEADERSCALE").SetFromText(session, "-1")
            );
            Assert.Equal(
                "Cannot set CMLEADERSTYLE to that value.",
                session.Registry.FindVariable("CMLEADERSTYLE").SetFromText(session, "NOSUCH")
            );
            Assert.Equal(
                "Cannot set CTABLESTYLE to that value.",
                session.Registry.FindVariable("CTABLESTYLE").SetFromText(session, "NOSUCH")
            );
            Assert.Equal(
                "Cannot set CANNOSCALE to that value.",
                session.Registry.FindVariable("CANNOSCALE").SetFromText(session, "NOSUCH")
            );
        }

        [Fact]
        public void Row18_Tabledit_OnEmptySpaceEndsSilently()
        {
            CadDocument document = Imperial();
            CadCommandSession session = Session(document);
            Run(session, "-TABLE", "2", "2", P(0, 0));

            // AutoCAD 2021 (04:3825-3829; probe-m45c:499-503): TABLEDIT picking empty space returns silently to Command:.
            int before = session.History.Count;
            Run(session, "TABLEDIT", P(500, 500));
            Assert.False(session.IsRunning);
            string[] lines = session.History.Skip(before).ToArray();
            Assert.DoesNotContain(lines, l => l.Contains("No table cell was picked."));
            Assert.Equal(new[] { "Command: TABLEDIT", "Pick a table cell:" }, lines);
        }
    }
}
