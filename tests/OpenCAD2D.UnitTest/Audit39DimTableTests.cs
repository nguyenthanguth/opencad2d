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
            // AutoCAD 2021 gives X=22.7083 for txt.shx; our built-in font measures "OnlyBelow" narrower (~21.0), so assert X > 15 (strictly outside the 10-wide span) and that both MTEXTs share the same X.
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
