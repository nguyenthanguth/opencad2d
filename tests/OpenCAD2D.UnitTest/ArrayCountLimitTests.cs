using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// ARRAYEDIT and ARRAYPATH Measure count limits, measured against AutoCAD 2021's accoreconsole:
    /// ARRAYEDIT re-asks count prompts (columns, rows, levels, items) with no message when the total would exceed
    /// 100 000 items (reusing the same guard as ARRAYRECT/ARRAYPOLAR/ARRAYPATH); ARRAYPATH and ARRAYEDIT Measure print
    /// the path fit as "Maximum items = N", cap typed counts larger than fits along the path to N when N * rows * levels
    /// &lt;= 100 000, re-ask invalid (&lt;= 0, &gt; 32767) or &gt; 100 000 counts rather than silently capping by rows * levels,
    /// and keep the current count when Fill entire path would exceed 100 000 items.
    /// </summary>
    public class ArrayCountLimitTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument WithLines(params (double x1, double y1, double x2, double y2)[] coords)
        {
            var database = new DxfDatabase("AC1027");

            foreach ((double x1, double y1, double x2, double y2) in coords)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0)));
            }

            return CadDocument.From(database, "array-limits.dxf");
        }

        private static DxfBlockReference SingleInsert(CadDocument document) =>
            Assert.Single(All<DxfBlockReference>(document.ModelSpace));

        private static CadAssocArray ReadArray(CadDocument document, out List<CadArrayItem> items)
        {
            DxfBlockReference insert = SingleInsert(document);
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            return CadArrays.ReadArray(document, record, out items);
        }

        private static void AssertNoTooLarge(IEnumerable<string> lines) =>
            Assert.DoesNotContain(lines, line => line.IndexOf("too large", StringComparison.OrdinalIgnoreCase) >= 0);

        [Fact]
        public void ArrayEdit_Rectangular_RefusesColumnsRowsAndLevelsOver100000AtPrompt_WithoutMessage()
        {
            CadDocument document = WithLines((0, 0, 1, 0));
            string src = All<DxfLine>(document.ModelSpace).Single().Handle;
            CadCommandSession session = Start(
                document,
                "ARRAYRECT",
                new[] { src },
                Enter,
                "COL",
                "100",
                "10",
                "R",
                "10",
                "10",
                "0",
                "X"
            );
            string arrayHandle = SingleInsert(document).Handle;

            // Rows: 100 * 1001 = 100 100 > 100 000 -> re-asks without message (both integer and Expression).
            Run(session, "ARRAYEDIT", new[] { arrayHandle }, "R");
            int beforeRows = session.History.Count;
            Run(session, "1001");
            Assert.Equal("Enter the number of rows or [Expression] <10>:", session.PromptText);
            AssertNoTooLarge(session.History.Skip(beforeRows));

            Run(session, "E", "1000+1");
            Assert.Equal("Enter the number of rows or [Expression] <10>:", session.PromptText);

            Run(session, "20", "10", "0");
            Assert.Equal(
                "Enter an option [Source/REPlace/Base point/Rows/Columns/Levels/RESet/eXit] <eXit>:",
                session.PromptText
            );

            // Columns: 5001 * 20 = 100 020 > 100 000 -> re-asks without message.
            Run(session, "COL", "5001");
            Assert.Equal("Enter the number of columns or [Expression] <100>:", session.PromptText);
            Run(session, "E", "5000+1");
            Assert.Equal("Enter the number of columns or [Expression] <100>:", session.PromptText);
            Run(session, "100", "10");

            // Levels: 100 * 20 * 51 = 102 000 > 100 000 -> re-asks without message.
            Run(session, "L", "51");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "E", "50+1");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "1", "10", "X");

            Assert.False(session.IsRunning);
            AssertNoTooLarge(session.History);
            CadAssocArray read = ReadArray(document, out List<CadArrayItem> items);
            Assert.Equal(100, read.Columns);
            Assert.Equal(20, read.Rows);
            Assert.Equal(1, read.Levels);
            Assert.Equal(2000, items.Count);
        }

        [Fact]
        public void ArrayEdit_Polar_RefusesItemsRowsAndLevelsOver100000AtPrompt_WithoutMessage()
        {
            CadDocument document = WithLines((10, 0, 11, 0));
            string src = All<DxfLine>(document.ModelSpace).Single().Handle;
            CadCommandSession session = Start(
                document,
                "ARRAYPOLAR",
                new[] { src },
                Enter,
                P(0, 0),
                "I",
                "100",
                "ROW",
                "10",
                "10",
                "0",
                "X"
            );
            string arrayHandle = SingleInsert(document).Handle;

            // Items: 10001 * 10 = 100 010 > 100 000 -> re-asks without message.
            Run(session, "ARRAYEDIT", new[] { arrayHandle }, "I", "10001");
            Assert.Equal("Enter number of items in array or [Expression] <100>:", session.PromptText);
            Run(session, "E", "10000+1");
            Assert.Equal("Enter number of items in array or [Expression] <100>:", session.PromptText);
            Run(session, "100");

            // Rows: 100 * 1001 = 100 100 > 100 000 -> re-asks without message.
            Run(session, "R", "1001");
            Assert.Equal("Enter the number of rows or [Expression] <10>:", session.PromptText);
            Run(session, "E", "1000+1");
            Assert.Equal("Enter the number of rows or [Expression] <10>:", session.PromptText);
            Run(session, "10", "10", "0");

            // Levels: 100 * 10 * 101 = 101 000 > 100 000 -> re-asks without message.
            Run(session, "L", "101");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "E", "100+1");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "1", "10", "X");

            Assert.False(session.IsRunning);
            AssertNoTooLarge(session.History);
            CadAssocArray read = ReadArray(document, out List<CadArrayItem> items);
            Assert.Equal(100, read.Items);
            Assert.Equal(10, read.Rows);
            Assert.Equal(1, read.Levels);
            Assert.Equal(1000, items.Count);
        }

        [Fact]
        public void ArrayEdit_PathDivide_RefusesItemsRowsAndLevelsOver100000AtPrompt_WithoutMessage()
        {
            CadDocument document = WithLines((0, 0, 0, 1), (0, 0, 100, 0));
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            string src = lines[0].Handle;
            string path = lines[1].Handle;
            CadCommandSession session = Start(
                document,
                "ARRAYPATH",
                new[] { src },
                Enter,
                new[] { path },
                "M",
                "D",
                "I",
                "100",
                "R",
                "10",
                "10",
                "0",
                "X"
            );
            string arrayHandle = SingleInsert(document).Handle;

            // Items (Divide): 10001 * 10 = 100 010 > 100 000 -> re-asks without message.
            Run(session, "ARRAYEDIT", new[] { arrayHandle }, "I", "10001");
            Assert.Equal("Enter number of items along path or [Expression] <100>:", session.PromptText);
            Run(session, "E", "10000+1");
            Assert.Equal("Enter number of items along path or [Expression] <100>:", session.PromptText);
            Run(session, "100");

            // Rows: 100 * 1001 = 100 100 > 100 000 -> re-asks without message.
            Run(session, "R", "1001");
            Assert.Equal("Enter the number of rows or [Expression] <10>:", session.PromptText);
            Run(session, "E", "1000+1");
            Assert.Equal("Enter the number of rows or [Expression] <10>:", session.PromptText);
            Run(session, "10", "10", "0");

            // Levels: 100 * 10 * 101 = 101 000 > 100 000 -> re-asks without message.
            Run(session, "L", "101");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "E", "100+1");
            Assert.Equal("Enter the number of levels or [Expression] <1>:", session.PromptText);
            Run(session, "1", "10", "X");

            Assert.False(session.IsRunning);
            AssertNoTooLarge(session.History);
            CadAssocArray read = ReadArray(document, out List<CadArrayItem> items);
            Assert.Equal(100, read.Items);
            Assert.Equal(10, read.Rows);
            Assert.Equal(1, read.Levels);
            Assert.Equal(1000, items.Count);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(0)]
        public void ArrayPath_Measure_CountLargerThanPathFit_ClampsToPathFit_AndReAsksInvalidCounts(int assoc)
        {
            CadDocument document = WithLines((0, 0, 0, 1), (0, 0, 100, 0));
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            string src = lines[0].Handle;
            string path = lines[1].Handle;

            CadCommandSession session = Start(
                document,
                "ARRAYASSOCIATIVITY",
                assoc.ToString(),
                "ARRAYPATH",
                new[] { src },
                Enter,
                new[] { path },
                "I",
                "20"
            );
            Assert.Contains("Maximum items = 6", session.History);
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <6>:", session.PromptText);

            // 0, -1 and 40000 are refused with AutoCAD 2021's messages and re-asked.
            int beforeZero = session.History.Count;
            Run(session, "0");
            Assert.Contains("Value must be positive and nonzero.", session.History.Skip(beforeZero));
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <6>:", session.PromptText);

            int beforeNeg = session.History.Count;
            Run(session, "-1");
            Assert.Contains("Value must be positive and nonzero.", session.History.Skip(beforeNeg));
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <6>:", session.PromptText);

            int beforeBig = session.History.Count;
            Run(session, "40000");
            Assert.Contains(
                "Requires an integer between 1 and 32767, or option keyword.",
                session.History.Skip(beforeBig)
            );
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <6>:", session.PromptText);

            // Typing 10 (> path fit 6, <= 32767, 6 * 1 <= 100 000) is accepted silently and clamped to 6.
            Run(session, "10", "X");
            Assert.False(session.IsRunning);

            if (assoc == 1)
            {
                CadAssocArray read = ReadArray(document, out List<CadArrayItem> items);
                Assert.Equal(6, read.Items);
                Assert.Equal(6, items.Count);
            }
            else
            {
                // 1 path line + 6 arrayed lines.
                Assert.Equal(7, All<DxfLine>(document.ModelSpace).Count);
            }

            // Even with 200 rows, typing 600 on a path that fits 6 clamps to 6 (6 * 200 = 1 200 <= 100 000).
            CadDocument rowsDoc = WithLines((0, 0, 0, 1), (0, 0, 100, 0));
            List<DxfLine> rowsLines = All<DxfLine>(rowsDoc.ModelSpace);
            CadCommandSession rowsSession = Start(
                rowsDoc,
                "ARRAYASSOCIATIVITY",
                assoc.ToString(),
                "ARRAYPATH",
                new[] { rowsLines[0].Handle },
                Enter,
                new[] { rowsLines[1].Handle },
                "I",
                "20",
                "4",
                "R",
                "200",
                "10",
                "0",
                "I",
                "20",
                "600",
                "X"
            );
            Assert.False(rowsSession.IsRunning);

            if (assoc == 1)
            {
                CadAssocArray read = ReadArray(rowsDoc, out List<CadArrayItem> items);
                Assert.Equal(6, read.Items);
                Assert.Equal(200, read.Rows);
                Assert.Equal(1200, items.Count);
            }
            else
            {
                Assert.Equal(1201, All<DxfLine>(rowsDoc.ModelSpace).Count);
            }
        }

        [Theory]
        [InlineData(1)]
        [InlineData(0)]
        public void ArrayPath_Measure_PrintsPathFitMaximum_ReAsksOver100000_AndKeepsCountOnFillOver100000(int assoc)
        {
            // Path length 10 000, spacing 1 -> fits 10 001 items along path; with 200 rows, max valid count is 500.
            CadDocument document = WithLines((0, 0, 0, 1), (0, 0, 10000, 0));
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            string src = lines[0].Handle;
            string path = lines[1].Handle;

            CadCommandSession session = Start(
                document,
                "ARRAYASSOCIATIVITY",
                assoc.ToString(),
                "ARRAYPATH",
                new[] { src },
                Enter,
                new[] { path },
                "I",
                "1000",
                "4",
                "R",
                "200",
                "10",
                "0",
                "I",
                "1"
            );

            // AutoCAD 2021 prints the path fit (10001), not 100 000 / 200 = 500, and keeps the prior explicit count <4>.
            Assert.Contains("Maximum items = 10001", session.History);
            Assert.DoesNotContain("Maximum items = 500", session.History);
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <4>:", session.PromptText);

            // 15000, 600, 501 and Expression 600 all exceed 100 000 total items -> re-asked with no message, never silently capped to 500.
            foreach (
                object[] attempt in new[]
                {
                    new object[] { "15000" },
                    new object[] { "600" },
                    new object[] { "501" },
                    new object[] { "E", "600" },
                }
            )
            {
                int before = session.History.Count;
                Run(session, attempt);
                Assert.Equal("Specify number of items or [Fill entire path/Expression] <4>:", session.PromptText);
                AssertNoTooLarge(session.History.Skip(before));
            }

            // 10 items * 200 rows = 2 000 <= 100 000 is accepted.
            Run(session, "10", "X");
            Assert.False(session.IsRunning);

            if (assoc == 1)
            {
                CadAssocArray read = ReadArray(document, out List<CadArrayItem> items);
                Assert.Equal(10, read.Items);
                Assert.Equal(200, read.Rows);
                Assert.Equal(2000, items.Count);
            }
            else
            {
                Assert.Equal(2001, All<DxfLine>(document.ModelSpace).Count);
            }

            // Fill entire path when 10001 * 200 > 100 000 keeps the previous count (4 -> 800 total), matching AutoCAD 2021.
            CadDocument fillDoc = WithLines((0, 0, 0, 1), (0, 0, 10000, 0));
            List<DxfLine> fillLines = All<DxfLine>(fillDoc.ModelSpace);
            CadCommandSession fillSession = Start(
                fillDoc,
                "ARRAYASSOCIATIVITY",
                assoc.ToString(),
                "ARRAYPATH",
                new[] { fillLines[0].Handle },
                Enter,
                new[] { fillLines[1].Handle },
                "I",
                "1000",
                "4",
                "R",
                "200",
                "10",
                "0",
                "I",
                "1",
                "F",
                "X"
            );
            Assert.False(fillSession.IsRunning);

            if (assoc == 1)
            {
                CadAssocArray read = ReadArray(fillDoc, out List<CadArrayItem> items);
                Assert.Equal(4, read.Items);
                Assert.Equal(800, items.Count);
            }
            else
            {
                Assert.Equal(801, All<DxfLine>(fillDoc.ModelSpace).Count);
            }

            // While in fill-entire-path mode, shrinking spacing so that filling would exceed 100 000 keeps the prior spacing (AutoCAD 2021).
            CadDocument shrinkDoc = WithLines((0, 0, 0, 1), (0, 0, 10000, 0));
            List<DxfLine> shrinkLines = All<DxfLine>(shrinkDoc.ModelSpace);
            CadCommandSession shrinkSession = Start(
                shrinkDoc,
                "ARRAYASSOCIATIVITY",
                assoc.ToString(),
                "ARRAYPATH",
                new[] { shrinkLines[0].Handle },
                Enter,
                new[] { shrinkLines[1].Handle },
                "I",
                "1000",
                "F",
                "R",
                "200",
                "10",
                "0",
                "I",
                "1"
            );
            Assert.Contains("Maximum items = 11", shrinkSession.History);
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <11>:", shrinkSession.PromptText);
            Run(shrinkSession, Enter, "X");
            Assert.False(shrinkSession.IsRunning);

            if (assoc == 1)
            {
                CadAssocArray read = ReadArray(shrinkDoc, out List<CadArrayItem> items);
                Assert.Equal(11, read.Items);
                Assert.Equal(1000.0, read.Spacing, 6);
                Assert.Equal(2200, items.Count);
            }
            else
            {
                Assert.Equal(2201, All<DxfLine>(shrinkDoc.ModelSpace).Count);
            }
        }

        [Fact]
        public void ArrayEdit_PathMeasure_MatchesArrayPathMeasureLimitsClampingAndMethodSwitch()
        {
            CadDocument document = WithLines((0, 0, 0, 1), (0, 0, 10000, 0));
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            string src = lines[0].Handle;
            string path = lines[1].Handle;

            CadCommandSession session = Start(
                document,
                "ARRAYPATH",
                new[] { src },
                Enter,
                new[] { path },
                "I",
                "1000",
                "4",
                "R",
                "200",
                "10",
                "0",
                "X"
            );
            string arrayHandle = SingleInsert(document).Handle;

            // ARRAYEDIT Measure: spacing 1 -> Maximum items = 10001, default <4>, refuses 15000 / 600 / E 600 without message.
            Run(session, "ARRAYEDIT", new[] { arrayHandle }, "I", "1");
            Assert.Contains("Maximum items = 10001", session.History);
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <4>:", session.PromptText);

            Run(session, "15000");
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <4>:", session.PromptText);
            Run(session, "600");
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <4>:", session.PromptText);
            Run(session, "E", "600");
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <4>:", session.PromptText);

            // Fill entire path when 10001 * 200 > 100 000 keeps 4 items without hitting "too large".
            Run(session, "F");
            Assert.Equal(
                "Enter an option [Source/REPlace/Method/Base point/Items/Rows/Levels/Align items/Z direction/RESet/eXit] <eXit>:",
                session.PromptText
            );
            Assert.Equal(4, ReadArray(document, out _).Items);

            // Method switch Divide -> Measure also keeps 4 items rather than jumping to 10001 and failing Commit.
            Run(session, "M", "D", "M", "M", "I", "1", "5", "X");
            Assert.False(session.IsRunning);
            AssertNoTooLarge(session.History);
            CadAssocArray edited = ReadArray(document, out List<CadArrayItem> items);
            Assert.Equal(5, edited.Items);
            Assert.Equal(1000, items.Count);

            // Short path (len=100, sp=20 -> fits 6): typing 10 clamps to 6 and updates the next default to <6>.
            CadDocument shortDoc = WithLines((0, 0, 0, 1), (0, 0, 100, 0));
            List<DxfLine> shortLines = All<DxfLine>(shortDoc.ModelSpace);
            CadCommandSession shortSession = Start(
                shortDoc,
                "ARRAYPATH",
                new[] { shortLines[0].Handle },
                Enter,
                new[] { shortLines[1].Handle },
                "I",
                "20",
                "3",
                "X"
            );
            string shortHandle = SingleInsert(shortDoc).Handle;

            Run(shortSession, "ARRAYEDIT", new[] { shortHandle }, "I", "20");
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <3>:", shortSession.PromptText);
            Run(shortSession, "10", "I", "20");
            Assert.Equal("Specify number of items or [Fill entire path/Expression] <6>:", shortSession.PromptText);
            Run(shortSession, Enter, "X");
            Assert.Equal(6, ReadArray(shortDoc, out List<CadArrayItem> shortItems).Items);
            Assert.Equal(6, shortItems.Count);
        }
    }
}
