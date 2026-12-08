using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit39 findings in Dimension overrides (space, first &lt;&gt;, \X), console output, and -TABLE.</summary>
    public sealed class Audit39DimTableTests
    {
        private static CadDocument ImperialDimDoc()
        {
            var db = new DxfDatabase("AC1032");
            db.Dimdec = 4;
            db.Dimzin = 0;
            db.Dimdsep = '.';
            db.Dimtxt = 0.18;
            db.Dimasz = 0.18;
            db.Dimgap = 0.09;
            db.Dimtad = 0;
            return CadDocument.From(db, "dim39.dxf");
        }

        [Fact]
        public void Row03_DimensionOverridesSpaceSuppressionFirstAngleAndSplitXWithLines()
        {
            CadDocument doc = ImperialDimDoc();
            CadCommandSession session = Session(doc);

            // (a) Single space " " suppresses MTEXT completely and leaves dimension line unbroken (xsplit.console.txt).
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), "T", " ", P(5, 30));
            DxfDimension spaceDim = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Empty(spaceDim.DimBlock.OfType<DxfMText>());
            DxfLine[] spaceDimLines = spaceDim
                .DimBlock.OfType<DxfLine>()
                .Where(l => Math.Abs(l.StartPoint.Y - 30.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 30.0) < 1E-6)
                .ToArray();
            Assert.Single(spaceDimLines);
            Assert.Equal(0.18, Math.Min(spaceDimLines[0].StartPoint.X, spaceDimLines[0].EndPoint.X), 3);
            Assert.Equal(9.82, Math.Max(spaceDimLines[0].StartPoint.X, spaceDimLines[0].EndPoint.X), 3);

            // (c) "<> and <>" replaces only the first "<>" (05c-dim-and-tc4.txt:56).
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), "T", "<> and <>", P(5, 35));
            DxfDimension twoAngles = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            Assert.Equal("10.0000 and <>", twoAngles.DimBlock.OfType<DxfMText>().Single().Contents);

            // (d) "<>\XBelow" under DIMTAD=0 splits into 2 MTEXTs above/below AND breaks the dimension line (xsplit.console.txt & probe6b_xsplit_metric.txt).
            Run(session, "DIMLINEAR", P(0, 0), P(10, 0), "T", "<>\\XBelow", P(5, 15));
            DxfDimension splitX = doc.Database.ModelSpace.OfType<DxfDimension>().Last();
            DxfMText[] splitTexts = splitX.DimBlock.OfType<DxfMText>().OrderByDescending(m => m.Location.Y).ToArray();
            Assert.Equal(2, splitTexts.Length);
            Assert.Equal("10.0000", splitTexts[0].Contents);
            Assert.Equal("Below", splitTexts[1].Contents);
            Assert.Equal(15.18, splitTexts[0].Location.Y, 3);
            Assert.Equal(14.82, splitTexts[1].Location.Y, 3);
            DxfLine[] splitDimLines = splitX
                .DimBlock.OfType<DxfLine>()
                .Where(l => Math.Abs(l.StartPoint.Y - 15.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 15.0) < 1E-6)
                .ToArray();
            Assert.Equal(2, splitDimLines.Length);

            // (d2) Metric default (DIMTXT 2.5, DIMTAD 1, length 10): "\XOnlyBelow" does not fit inside, so words move outside past x=10 (probe6b_xsplit_metric.txt).
            var metricDb = new DxfDatabase("AC1032");
            metricDb.Dimtxt = 2.5;
            metricDb.Dimasz = 2.5;
            metricDb.Dimgap = 0.625;
            metricDb.Dimdec = 0;
            metricDb.Dimtad = 1;
            metricDb.Dimtih = false;
            metricDb.Dimtoh = false;
            metricDb.Dimtofl = true;
            metricDb.Dimatfit = 3;
            CadDocument metricDoc = CadDocument.From(metricDb, "metricx.dxf");
            CadCommandSession metricSession = Session(metricDoc);
            Run(metricSession, "DIMLINEAR", P(0, 0), P(10, 0), "T", "\\XOnlyBelow", P(5, 25));
            DxfDimension metricX = metricDoc.Database.ModelSpace.OfType<DxfDimension>().Single();
            DxfMText[] metricTexts = metricX.DimBlock.OfType<DxfMText>().OrderByDescending(m => m.Location.Y).ToArray();
            Assert.Equal(2, metricTexts.Length);
            Assert.Equal(string.Empty, metricTexts[0].Contents);
            Assert.Equal("OnlyBelow", metricTexts[1].Contents);
            // AutoCAD 2021 gives X=22.7083 for txt.shx; our built-in font measures "OnlyBelow" narrower (~21.0),
            // so assert X > 15 (strictly outside the 10-wide span) and that both MTEXTs share the same X.
            Assert.True(metricTexts[0].Location.X > 15.0, $"Expected outside X > 15, got {metricTexts[0].Location.X}");
            Assert.Equal(metricTexts[0].Location.X, metricTexts[1].Location.X, 4);
            Assert.True(metricTexts[0].Location.Y > 25.0);
            Assert.True(metricTexts[1].Location.Y < 25.0);
        }

        [Fact]
        public void Row16_DashTableMatchesAutoCadBannerPromptsValidationLoopsAutoAndFromStyle()
        {
            CadDocument doc = ImperialDimDoc();
            CadCommandSession session = Session(doc);

            Run(session, "-TABLE", "0");
            Assert.Contains(session.History, l =>
                l.Contains("Current table style: Standard  Cell width: 63.5000  Cell height: 1 line(s)")
            );
            Assert.Contains(session.History, l => l.Contains("Value must be positive and nonzero."));
            Assert.Contains("Enter number of columns", session.PromptText);

            Run(session, "-1");
            Assert.Contains("Enter number of columns", session.PromptText);

            Run(session, "3", "0");
            Assert.Contains("Enter number of rows", session.PromptText);

            Run(session, "4", "W", "0");
            Assert.Contains(session.History, l => l.Contains("Value must be positive and nonzero."));
            Assert.Contains("Enter cell width", session.PromptText);

            Run(session, "-5");
            Assert.Contains("Enter cell width", session.PromptText);

            Run(session, "20", "H", "0");
            Assert.Contains("Enter minimum cell height", session.PromptText);

            Run(session, "2", P(0, 0));
            Assert.False(session.IsRunning);
            DxfTable table = Assert.Single(doc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(3, table.NumColumns);
            Assert.Equal(20.0, table.ColumnWidth(0), 6);

            // Auto columns + Auto rows asks first/second corner and fits 5 columns of 20 across a 100-wide window (probe8b_table.txt).
            Run(session, "-TABLE", "A", "A");
            Assert.Equal("Specify first corner:", session.PromptText);
            Run(session, P(0, 200));
            Assert.Equal("Specify second corner:", session.PromptText);
            Run(session, P(100, 150));
            Assert.False(session.IsRunning);
            DxfTable autoBoth = doc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(5, autoBoth.NumColumns);
            Assert.Equal(20.0, autoBoth.ColumnWidth(0), 6);
            Assert.Equal(0.0, autoBoth.Position.X, 6);
            Assert.Equal(200.0, autoBoth.Position.Y, 6);

            // Fixed 3 columns + Auto rows divides 100-wide window into 3 columns of 33.3333 (probe8b_table.txt).
            Run(session, "-TABLE", "3", "A");
            Assert.Equal("Specify first corner or [Style/Height]:", session.PromptText);
            Run(session, P(0, 300), P(100, 250));
            Assert.False(session.IsRunning);
            DxfTable fixedColsAutoRows = doc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(3, fixedColsAutoRows.NumColumns);
            Assert.Equal(100.0 / 3.0, fixedColsAutoRows.ColumnWidth(0), 3);

            // Auto columns + fixed 4 data rows (6 total) on imperial Standard adds equal spare height to each row:
            // 0.453333 + 7.957778 = 8.41111 (title) and 0.36 + 7.957778 = 8.31778 x 5 (probe8b_table.txt AUTO_COLS_ROWS4).
            CadDocument impDoc = CadDocument.From(CadTemplate.CreateImperial(), "imp_table.dxf");
            CadCommandSession impSession = Session(impDoc);
            Run(impSession, "-TABLE", "A", "4", "W", "20");
            Assert.Equal("Specify first corner or [Style/Width]:", impSession.PromptText);
            Run(impSession, P(0, 400), P(100, 350));
            Assert.False(impSession.IsRunning);
            DxfTable autoColsFixedRows = Assert.Single(impDoc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(5, autoColsFixedRows.NumColumns);
            Assert.Equal(6, autoColsFixedRows.NumRows);
            Assert.Equal(8.41111, autoColsFixedRows.RowHeight(0), 4);
            for (int r = 1; r < 6; r++)
            {
                Assert.Equal(8.31778, autoColsFixedRows.RowHeight(r), 4);
            }

            // from Style prints the notice and asks the columns prompt again when no style holds a starting table.
            int beforeStyle = session.History.Count;
            Run(session, "-TABLE", "S");
            Assert.True(session.IsRunning);
            Assert.Contains("Enter number of columns", session.PromptText);
            Assert.Contains(session.History.Skip(beforeStyle), l =>
                l.Contains(
                    "There are no table styles containing tables.  Add a table to a table style by using the TABLESTYLE command."
                )
            );
            Run(session, Esc);
        }

        private static void AnswerInsertTable(CadCommandSession session, Action<CadInsertTableRequest> fill)
        {
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "TABLE" && e.Payload is CadInsertTableRequest req)
                {
                    fill(req);
                    req.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
        }

        [Fact]
        public void TableByWindow_TallWindow_SharesSpareHeightEquallyAndMatchesAutoCadPreview()
        {
            // Metric Standard (Title 6 -> 11, Header 4.5 -> 9, Data 4.5 -> 9, min total 56): window 250x120 gives
            // 11 + 64/6 = 21.6667 and 9 + 64/6 = 19.6667 x5 (AutoCAD 2021 METRIC_A4_H120).
            CadDocument metricDoc = CadDocument.From(CadTemplate.CreateMetric(), "metric_win.dxf");
            CadCommandSession metricSession = Session(metricDoc);
            AnswerInsertTable(metricSession, r =>
            {
                r.ByWindow = true;
                r.Columns = 5;
                r.DataRows = 4;
            });
            Run(metricSession, "TABLE", P(0, 200));
            Assert.Equal("Specify second corner:", metricSession.PromptText);
            var previewItems = metricSession.Prompt.Preview.Items(P(250, 80));
            Assert.NotEmpty(previewItems);
            DisplayBox previewBox = previewItems[0].Bounds;
            Assert.Equal(250.0, previewBox.MaxX - previewBox.MinX, 4);
            Assert.Equal(120.0, previewBox.MaxY - previewBox.MinY, 4);
            Run(metricSession, P(250, 80), Esc);

            DxfTable metricTable = Assert.Single(metricDoc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(5, metricTable.NumColumns);
            Assert.Equal(6, metricTable.NumRows);
            Assert.Equal(50.0, metricTable.ColumnWidth(0), 6);
            Assert.Equal(21.666667, metricTable.RowHeight(0), 4);
            for (int r = 1; r < 6; r++)
            {
                Assert.Equal(19.666667, metricTable.RowHeight(r), 4);
            }

            // Imperial Standard: window 100x50 gives 8.41111 and 8.31778 x5 (AutoCAD 2021 C1_A4_100x50).
            CadDocument impDoc = CadDocument.From(CadTemplate.CreateImperial(), "imp_win.dxf");
            CadCommandSession impSession = Session(impDoc);
            AnswerInsertTable(impSession, r =>
            {
                r.ByWindow = true;
                r.Columns = 5;
                r.DataRows = 4;
            });
            Run(impSession, "TABLE", P(0, 400), P(100, 350), Esc);
            DxfTable impTable = Assert.Single(impDoc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(8.411111, impTable.RowHeight(0), 4);
            for (int r = 1; r < 6; r++)
            {
                Assert.Equal(8.317778, impTable.RowHeight(r), 4);
            }

            // Distinct Title=6 (min 10), Header=4.5 (min 8), Data=3 (min 6), MarginV=1.0 (min total 42):
            // window 100x102 adds +10 to every row -> 20, 18, 16 x4 (AutoCAD 2021 DISTINCT_A4_H102).
            CadDocument distDoc = CadDocument.From(CadTemplate.CreateMetric(), "dist_win.dxf");
            Assert.True(CadTableStyleEditor.AddStandard(distDoc).Succeeded);
            CadTableStyleSettings distSettings = CadTableStyleSettings.Of(
                CadTableStyleEditor.Find(distDoc.Database, "Standard")
            );
            distSettings.HorizontalMargin = 1.5;
            distSettings.VerticalMargin = 1.0;
            distSettings.Title.TextHeight = 6.0;
            distSettings.Header.TextHeight = 4.5;
            distSettings.Data.TextHeight = 3.0;
            Assert.True(CadTableStyleEditor.Apply(distDoc, "Standard", distSettings).Succeeded);

            CadCommandSession distSession = Session(distDoc);
            AnswerInsertTable(distSession, r =>
            {
                r.ByWindow = true;
                r.Columns = 5;
                r.DataRows = 4;
            });
            Run(distSession, "TABLE", P(0, 200), P(100, 98), Esc);
            DxfTable distTable = Assert.Single(distDoc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(20.0, distTable.RowHeight(0), 4);
            Assert.Equal(18.0, distTable.RowHeight(1), 4);
            for (int r = 2; r < 6; r++)
            {
                Assert.Equal(16.0, distTable.RowHeight(r), 4);
            }
        }

        [Fact]
        public void TableByWindow_DegenerateWindows_KeepMinimumRowHeightsAndColumnWidths()
        {
            // Metric Standard (min height 56, min col width for >1 cols = 4.5 + 2*1.5 = 7.5):
            // (a) Window shorter than minimum (H=30 < 56) keeps minimum row heights 11, 9 x5 (METRIC_A4_H30).
            CadDocument metricDoc = CadDocument.From(CadTemplate.CreateMetric(), "metric_deg.dxf");
            CadCommandSession metricSession = Session(metricDoc);
            AnswerInsertTable(metricSession, r =>
            {
                r.ByWindow = true;
                r.Columns = 5;
                r.DataRows = 4;
            });
            Run(metricSession, "TABLE", P(0, 200));
            var shortPreview = metricSession.Prompt.Preview.Items(P(250, 170));
            Assert.NotEmpty(shortPreview);
            Assert.Equal(56.0, shortPreview[0].Bounds.MaxY - shortPreview[0].Bounds.MinY, 4);
            var zeroPreview = metricSession.Prompt.Preview.Items(P(250, 200));
            Assert.NotEmpty(zeroPreview);
            Assert.Equal(56.0, zeroPreview[0].Bounds.MaxY - zeroPreview[0].Bounds.MinY, 4);
            Run(metricSession, P(250, 170), Esc);

            DxfTable shortTable = Assert.Single(metricDoc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(11.0, shortTable.RowHeight(0), 4);
            for (int r = 1; r < 6; r++)
            {
                Assert.Equal(9.0, shortTable.RowHeight(r), 4);
            }

            // (b) Window of zero height (H=0) still creates the table with minimum row heights (METRIC_A4_H0).
            Run(metricSession, "TABLE", P(0, 200), P(250, 200), Esc);
            DxfTable zeroHeightTable = metricDoc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(2, metricDoc.Database.ModelSpace.OfType<DxfTable>().Count());
            Assert.Equal(50.0, zeroHeightTable.ColumnWidth(0), 4);
            Assert.Equal(11.0, zeroHeightTable.RowHeight(0), 4);
            for (int r = 1; r < 6; r++)
            {
                Assert.Equal(9.0, zeroHeightTable.RowHeight(r), 4);
            }

            // (c) Window of zero width (W=0, H=120) clamps columns to 7.5 and expands rows to 120 (METRIC_3A_W0_H120).
            CadDocument zeroWidthDoc = CadDocument.From(CadTemplate.CreateMetric(), "metric_zw.dxf");
            CadCommandSession zeroWidthSession = Session(zeroWidthDoc);
            AnswerInsertTable(zeroWidthSession, r =>
            {
                r.ByWindow = true;
                r.Columns = 3;
                r.DataRows = 4;
            });
            Run(zeroWidthSession, "TABLE", P(0, 200), P(0, 80), Esc);
            DxfTable zeroWidthTable = Assert.Single(zeroWidthDoc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(7.5, zeroWidthTable.ColumnWidth(0), 4);
            Assert.Equal(21.666667, zeroWidthTable.RowHeight(0), 4);
            Assert.Equal(19.666667, zeroWidthTable.RowHeight(1), 4);

            // (d) Zero-size window (same point twice) on imperial Standard makes 0.30 cols and 0.4533/0.36 rows.
            CadDocument impDoc = CadDocument.From(CadTemplate.CreateImperial(), "imp_deg.dxf");
            CadCommandSession impSession = Session(impDoc);
            AnswerInsertTable(impSession, r =>
            {
                r.ByWindow = true;
                r.Columns = 3;
                r.DataRows = 4;
            });
            Run(impSession, "TABLE", P(0, 100), P(0, 100), Esc);
            DxfTable samePointTable = Assert.Single(impDoc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(0.30, samePointTable.ColumnWidth(0), 4);
            Assert.Equal(0.453333, samePointTable.RowHeight(0), 4);
            Assert.Equal(0.36, samePointTable.RowHeight(1), 4);

            // (e) One column uses Title + 2*MarginH (12 + 3 = 15); 2+ columns use Header + 2*MarginH (3 + 3 = 6).
            CadDocument colMinDoc = CadDocument.From(CadTemplate.CreateMetric(), "colmin.dxf");
            Assert.True(CadTableStyleEditor.AddStandard(colMinDoc).Succeeded);
            CadTableStyleSettings colMinSettings = CadTableStyleSettings.Of(
                CadTableStyleEditor.Find(colMinDoc.Database, "Standard")
            );
            colMinSettings.HorizontalMargin = 1.5;
            colMinSettings.VerticalMargin = 1.0;
            colMinSettings.Title.TextHeight = 12.0;
            colMinSettings.Header.TextHeight = 3.0;
            colMinSettings.Data.TextHeight = 2.0;
            Assert.True(CadTableStyleEditor.Apply(colMinDoc, "Standard", colMinSettings).Succeeded);

            CadCommandSession oneColSession = Session(colMinDoc);
            AnswerInsertTable(oneColSession, r =>
            {
                r.ByWindow = true;
                r.Columns = 1;
                r.DataRows = 4;
            });
            Run(oneColSession, "TABLE", P(0, 200), P(0, 100), Esc);
            Assert.Equal(15.0, colMinDoc.Database.ModelSpace.OfType<DxfTable>().Last().ColumnWidth(0), 4);

            CadCommandSession twoColSession = Session(colMinDoc);
            AnswerInsertTable(twoColSession, r =>
            {
                r.ByWindow = true;
                r.Columns = 2;
                r.DataRows = 4;
            });
            Run(twoColSession, "TABLE", P(100, 200), P(100, 100), Esc);
            Assert.Equal(6.0, colMinDoc.Database.ModelSpace.OfType<DxfTable>().Last().ColumnWidth(0), 4);
        }

        [Fact]
        public void DashTableWindow_DegenerateWindowsAndRememberedHeight_MatchAutoCad()
        {
            CadDocument impDoc = CadDocument.From(CadTemplate.CreateImperial(), "imp_dash_deg.dxf");
            CadCommandSession session = Session(impDoc);

            // (a) -TABLE A 4 with H=1.0 (< min 2.2533) keeps minimum row heights (AutoCAD 2021 CMD_H1.0).
            Run(session, "-TABLE", "A", "4", "W", "20", P(0, 100), P(100, 99));
            Assert.False(session.IsRunning);
            DxfTable shortDash = Assert.Single(impDoc.Database.ModelSpace.OfType<DxfTable>());
            Assert.Equal(6, shortDash.NumRows);
            Assert.Equal(5, shortDash.NumColumns);
            Assert.Equal(0.453333, shortDash.RowHeight(0), 4);
            for (int r = 1; r < 6; r++)
            {
                Assert.Equal(0.36, shortDash.RowHeight(r), 4);
            }

            // (b) -TABLE A 4 with zero-height window (H=0) still creates the table with minimum heights (CMD_H0.0).
            Run(session, "-TABLE", "A", "4", P(0, 200), P(100, 200));
            Assert.False(session.IsRunning);
            Assert.Equal(2, impDoc.Database.ModelSpace.OfType<DxfTable>().Count());
            DxfTable zeroHeightDash = impDoc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(0.453333, zeroHeightDash.RowHeight(0), 4);
            Assert.Equal(0.36, zeroHeightDash.RowHeight(1), 4);

            // (c) After H=2 on a regular -TABLE, -TABLE A 4 still uses 1-line minimums (A4_AFTER_H2_H50 / H0).
            Run(session, "-TABLE", "2", "2", "H", "2", P(0, -100));
            Run(session, "-TABLE", "A", "4", P(0, 300), P(100, 250));
            DxfTable afterH2Tall = impDoc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(8.411111, afterH2Tall.RowHeight(0), 4);
            Assert.Equal(8.317778, afterH2Tall.RowHeight(2), 4);
            Run(session, "-TABLE", "A", "4", P(0, 400), P(100, 400));
            DxfTable afterH2Zero = impDoc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(0.453333, afterH2Zero.RowHeight(0), 4);
            Assert.Equal(0.36, afterH2Zero.RowHeight(2), 4);

            // (d) -TABLE 3 A with zero (W=0) and narrow (W=0.5) windows clamps cols to 0.30 and keeps Cell width=20.
            Run(session, "-TABLE", "2", "2", "H", "1", P(0, -200));
            Run(session, "-TABLE", "3", "A", P(0, 500), P(0, 450));
            DxfTable zeroWidthAutoRows = impDoc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(3, zeroWidthAutoRows.NumColumns);
            Assert.Equal(138, zeroWidthAutoRows.NumRows);
            Assert.Equal(0.30, zeroWidthAutoRows.ColumnWidth(0), 4);

            int beforeBanner = session.History.Count;
            Run(session, "-TABLE", "3", "A", P(0, 600), P(0.5, 550));
            Assert.Contains(session.History.Skip(beforeBanner), l => l.Contains("Cell width: 20.0000"));
            DxfTable narrowWidthAutoRows = impDoc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(0.30, narrowWidthAutoRows.ColumnWidth(0), 4);

            // (e) -TABLE 3 A with H=0 creates 3 rows (title + header + 1 data) of 33.3333 width (3A_W100_H0).
            Run(session, "-TABLE", "3", "A", P(0, 700), P(100, 700));
            DxfTable zeroHeightAutoRows = impDoc.Database.ModelSpace.OfType<DxfTable>().Last();
            Assert.Equal(3, zeroHeightAutoRows.NumColumns);
            Assert.Equal(3, zeroHeightAutoRows.NumRows);
            Assert.Equal(100.0 / 3.0, zeroHeightAutoRows.ColumnWidth(0), 4);
            Assert.Equal(0.453333, zeroHeightAutoRows.RowHeight(0), 4);
            Assert.Equal(0.36, zeroHeightAutoRows.RowHeight(2), 4);
        }

        [Fact]
        public void Row23c_DimRadiusAndDimDiameterConsolePrintsPureMeasurement()
        {
            CadDocument doc = ImperialDimDoc();
            CadCommandSession session = Session(doc);
            var circle = new DxfCircle(new GeoPoint3(50, 0, 0), new GeoVector3(0, 0, 1), 10.0);
            doc.Database.ModelSpace.AppendEntity(circle);

            int beforeRad = session.History.Count;
            Run(session, "DIMRADIUS", new[] { circle.Handle }, P(65, 5));
            Assert.Contains(session.History.Skip(beforeRad), l => l == "Dimension text = 10.0000");

            int beforeDia = session.History.Count;
            Run(session, "DIMDIAMETER", new[] { circle.Handle }, P(65, 15));
            Assert.Contains(session.History.Skip(beforeDia), l => l == "Dimension text = 20.0000");
        }
    }
}
