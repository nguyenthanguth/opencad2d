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
    /// ARRAYASSOCIATIVITY driving ARRAYRECT, ARRAYPOLAR and ARRAYPATH (and ARRAY's Rectangular, Polar and Path types), while
    /// classic -ARRAY stays unaffected, measured against AutoCAD 2021's accoreconsole: default 1 (associative), range 0 or 1,
    /// no undo step, header line and ASsociative default reflect the current state, answering ASsociative Yes/No updates
    /// ARRAYASSOCIATIVITY immediately, and drawings older than R2010 keep the R2010 refusal rule.
    /// </summary>
    public class ArrayAssociativityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument WithLines(
            out string[] handles,
            params (double x1, double y1, double x2, double y2)[] coords
        ) => WithLines("AC1027", out handles, coords);

        private static CadDocument WithLines(
            string version,
            out string[] handles,
            params (double x1, double y1, double x2, double y2)[] coords
        )
        {
            var database = new DxfDatabase(version);
            handles = new string[coords.Length];

            for (int i = 0; i < coords.Length; i++)
            {
                var line = new DxfLine(
                    new GeoPoint3(coords[i].x1, coords[i].y1, 0),
                    new GeoPoint3(coords[i].x2, coords[i].y2, 0)
                );
                database.ModelSpace.AppendEntity(line);
                handles[i] = line.Handle;
            }

            return CadDocument.From(database, "array.dxf");
        }

        private static CadAssocArray SingleAssociativeArray(CadDocument document)
        {
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            CadArrays.Record record = CadArrays.Find(document.Database, insert);
            Assert.NotNull(record);
            return CadArrays.ReadArray(document, record, out _);
        }

        [Fact]
        public void ArrayAssociativity_DefaultsToOne_AcceptsZeroAndOneOnly_AndLeavesAStepOfNoEdits()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "ARRAYASSOCIATIVITY");

            Assert.Equal("Enter new value for ARRAYASSOCIATIVITY <1>:", session.PromptText);

            int beforeInvalid = session.History.Count;
            Run(session, "2");
            Assert.Contains("Requires 0 or 1 only.", session.History.Skip(beforeInvalid));
            Assert.Equal("Enter new value for ARRAYASSOCIATIVITY <1>:", session.PromptText);

            int beforeNegative = session.History.Count;
            Run(session, "-1");
            Assert.Contains("Requires 0 or 1 only.", session.History.Skip(beforeNegative));
            Assert.Equal("Enter new value for ARRAYASSOCIATIVITY <1>:", session.PromptText);

            Run(session, "0");
            Assert.False(session.IsRunning);
            Assert.True(document.CanUndo);
            Assert.Equal("ARRAYASSOCIATIVITY", document.NextUndo.Name);

            Run(session, "ARRAYASSOCIATIVITY");
            Assert.Equal("Enter new value for ARRAYASSOCIATIVITY <0>:", session.PromptText);
            Run(session, Esc);

            // The ARRAYASSOCIATIVITY that Esc ended is a step of no edits (AutoCAD 2021 makes one of every command): the first U takes it back.
            Assert.True(document.Undo());
            Assert.Equal("0", session.Registry.FindVariable("ARRAYASSOCIATIVITY").GetValue(session));
            Assert.True(document.Undo());
            Assert.Equal("1", session.Registry.FindVariable("ARRAYASSOCIATIVITY").GetValue(session));
        }

        [Fact]
        public void ArrayRect_FollowsArrayAssociativity_AtOneAndZero()
        {
            // ARRAYASSOCIATIVITY = 1 (default): associative header, <Yes> default, creates associative array.
            CadDocument doc1 = WithLines(out string[] h1, (0, 0, 10, 0));
            CadCommandSession s1 = Start(doc1, "ARRAYRECT", new[] { h1[0] }, Enter);
            Assert.Contains("Type = Rectangular  Associative = Yes", s1.History);

            Run(s1, "AS");
            Assert.Equal("Create associative array [Yes/No] <Yes>:", s1.PromptText);
            Run(s1, Enter, Enter);
            Assert.False(s1.IsRunning);
            Assert.Empty(All<DxfLine>(doc1.ModelSpace));
            SingleAssociativeArray(doc1);

            // ARRAYASSOCIATIVITY = 0: non-associative header, <No> default, creates separate objects.
            CadDocument doc0 = WithLines(out string[] h0, (0, 0, 10, 0));
            CadCommandSession s0 = Start(doc0, "ARRAYASSOCIATIVITY", "0", "ARRAYRECT", new[] { h0[0] }, Enter);
            Assert.Contains("Type = Rectangular  Associative = No", s0.History);

            Run(s0, "AS");
            Assert.Equal("Create associative array [Yes/No] <No>:", s0.PromptText);
            Run(s0, Enter, Enter);
            Assert.False(s0.IsRunning);
            Assert.Empty(All<DxfBlockReference>(doc0.ModelSpace));
            Assert.Equal(12, All<DxfLine>(doc0.ModelSpace).Count);
        }

        [Fact]
        public void ArrayPolar_FollowsArrayAssociativity_AtOneAndZero()
        {
            // ARRAYASSOCIATIVITY = 1 (default).
            CadDocument doc1 = WithLines(out string[] h1, (0, 0, 10, 0));
            CadCommandSession s1 = Start(doc1, "ARRAYPOLAR", new[] { h1[0] }, Enter);
            Assert.Contains("Type = Polar  Associative = Yes", s1.History);

            Run(s1, P(20, 0), "AS");
            Assert.Equal("Create associative array [Yes/No] <Yes>:", s1.PromptText);
            Run(s1, Enter, Enter);
            Assert.False(s1.IsRunning);
            Assert.Empty(All<DxfLine>(doc1.ModelSpace));
            SingleAssociativeArray(doc1);

            // ARRAYASSOCIATIVITY = 0.
            CadDocument doc0 = WithLines(out string[] h0, (0, 0, 10, 0));
            CadCommandSession s0 = Start(doc0, "ARRAYASSOCIATIVITY", "0", "ARRAYPOLAR", new[] { h0[0] }, Enter);
            Assert.Contains("Type = Polar  Associative = No", s0.History);

            Run(s0, P(20, 0), "AS");
            Assert.Equal("Create associative array [Yes/No] <No>:", s0.PromptText);
            Run(s0, Enter, Enter);
            Assert.False(s0.IsRunning);
            Assert.Empty(All<DxfBlockReference>(doc0.ModelSpace));
            Assert.Equal(6, All<DxfLine>(doc0.ModelSpace).Count);
        }

        [Fact]
        public void ArrayPath_FollowsArrayAssociativity_AtOneAndZero()
        {
            // ARRAYASSOCIATIVITY = 1 (default).
            CadDocument doc1 = WithLines(out string[] h1, (0, 0, 0, 5), (0, 0, 100, 0));
            CadCommandSession s1 = Start(doc1, "ARRAYPATH", new[] { h1[0] }, Enter);
            Assert.Contains("Type = Path  Associative = Yes", s1.History);

            Run(s1, new[] { h1[1] }, "AS");
            Assert.Equal("Create associative array [Yes/No] <Yes>:", s1.PromptText);
            Run(s1, Enter, "I", "25", Enter, Enter);
            Assert.False(s1.IsRunning);
            Assert.Single(All<DxfLine>(doc1.ModelSpace));
            SingleAssociativeArray(doc1);

            // ARRAYASSOCIATIVITY = 0.
            CadDocument doc0 = WithLines(out string[] h0, (0, 0, 0, 5), (0, 0, 100, 0));
            CadCommandSession s0 = Start(doc0, "ARRAYASSOCIATIVITY", "0", "ARRAYPATH", new[] { h0[0] }, Enter);
            Assert.Contains("Type = Path  Associative = No", s0.History);

            Run(s0, new[] { h0[1] }, "AS");
            Assert.Equal("Create associative array [Yes/No] <No>:", s0.PromptText);
            Run(s0, Enter, "I", "25", Enter, Enter);
            Assert.False(s0.IsRunning);
            Assert.Empty(All<DxfBlockReference>(doc0.ModelSpace));
            // 1 path line + 5 arrayed lines (at 0, 25, 50, 75, 100).
            Assert.Equal(6, All<DxfLine>(doc0.ModelSpace).Count);
        }

        [Fact]
        public void AssociativeOption_UpdatesArrayAssociativityImmediately_AcrossAllArrayCommands()
        {
            CadDocument document = WithLines(
                out string[] h,
                (0, 0, 10, 0),
                (0, 100, 10, 100),
                (0, 200, 0, 205),
                (0, 200, 100, 200)
            );
            CadCommandSession session = Start(document);

            // ARRAYRECT: AS -> N updates ARRAYASSOCIATIVITY to 0 immediately (verified transparently before exit).
            Run(session, "ARRAYRECT", new[] { h[0] }, Enter, "AS", "N", "'ARRAYASSOCIATIVITY");
            Assert.Equal(">>Enter new value for ARRAYASSOCIATIVITY <0>:", session.PromptText);
            Run(session, Enter, Enter);
            // 12 lines from ARRAYRECT + 3 untouched lines.
            Assert.Equal(15, All<DxfLine>(document.ModelSpace).Count);

            // Next ARRAYPOLAR starts with Associative = No; AS -> Y updates ARRAYASSOCIATIVITY back to 1.
            int beforePolar = session.History.Count;
            Run(session, "ARRAYPOLAR", new[] { h[1] }, Enter);
            Assert.Contains("Type = Polar  Associative = No", session.History.Skip(beforePolar));
            Run(session, P(20, 100), "AS", "Y", Enter);
            SingleAssociativeArray(document);

            Run(session, "ARRAYASSOCIATIVITY");
            Assert.Equal("Enter new value for ARRAYASSOCIATIVITY <1>:", session.PromptText);
            Run(session, Esc);

            // Next ARRAYPATH starts with Associative = Yes; AS -> N updates ARRAYASSOCIATIVITY back to 0.
            int beforePath = session.History.Count;
            Run(session, "ARRAYPATH", new[] { h[2] }, Enter);
            Assert.Contains("Type = Path  Associative = Yes", session.History.Skip(beforePath));
            Run(session, new[] { h[3] }, "AS", "N", "I", "50", Enter, Enter);

            Run(session, "ARRAYASSOCIATIVITY");
            Assert.Equal("Enter new value for ARRAYASSOCIATIVITY <0>:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void ClassicDashArray_IsUnaffectedByArrayAssociativity()
        {
            CadDocument document = WithLines(out string[] h, (0, 0, 10, 0));
            CadCommandSession session = Start(document, "-ARRAY", new[] { h[0] }, Enter, "R", "2", "3", "20", "30");

            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(6, All<DxfLine>(document.ModelSpace).Count);

            document.Undo();
            Run(session, "ARRAYASSOCIATIVITY");
            Assert.Equal("Enter new value for ARRAYASSOCIATIVITY <1>:", session.PromptText);
            Run(session, "0");

            Run(session, "-ARRAY", new[] { h[0] }, Enter, "P", P(20, 0), "4", "360", "Y");
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(4, All<DxfLine>(document.ModelSpace).Count);
        }

        [Fact]
        public void AutoLispGetvarAndSetvar_ReadAndWriteArrayAssociativity_AndDriveArrayCommands()
        {
            CadDocument document = WithLines(out string[] h, (0, 0, 10, 0), (0, 100, 10, 100));
            CadCommandSession session = Start(document);

            int beforeGet1 = session.History.Count;
            Run(session, "(getvar \"ARRAYASSOCIATIVITY\")");
            Assert.Contains("1", session.History.Skip(beforeGet1));

            int beforeSet0 = session.History.Count;
            Run(session, "(setvar \"ARRAYASSOCIATIVITY\" 0)");
            Assert.Contains("0", session.History.Skip(beforeSet0));

            int beforeGet0 = session.History.Count;
            Run(session, "(getvar \"ARRAYASSOCIATIVITY\")");
            Assert.Contains("0", session.History.Skip(beforeGet0));

            Run(session, "ARRAYRECT", new[] { h[0] }, Enter, "COU", "2", "2", "S", "20", "15", "X");
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            // 4 lines from ARRAYRECT + 1 untouched line.
            Assert.Equal(5, All<DxfLine>(document.ModelSpace).Count);

            // Setting back to 1 via LISP makes the next ARRAYRECT associative.
            Run(session, "(setvar \"ARRAYASSOCIATIVITY\" 1)");
            Run(session, "ARRAYRECT", new[] { h[1] }, Enter, "COU", "2", "2", "S", "20", "15", "X");
            SingleAssociativeArray(document);

            // Out-of-range value is rejected by LISP setvar with AutoCAD 2021's exact error line.
            int beforeBad = session.History.Count;
            Run(session, "(setvar \"ARRAYASSOCIATIVITY\" 2)");
            Assert.Contains(
                "; error: AutoCAD variable setting rejected: \"ARRAYASSOCIATIVITY\" 2",
                session.History.Skip(beforeBad)
            );
        }

        [Fact]
        public void ArrayCommand_RectangularPolarAndPathTypes_HonorDefaultArrayAssociativity()
        {
            CadDocument rectDoc = WithLines(out string[] rh, (0, 0, 10, 0));
            CadCommandSession rectSession = Start(rectDoc, "ARRAY", new[] { rh[0] }, Enter, "R", "X");
            Assert.Contains("Type = Rectangular  Associative = Yes", rectSession.History);
            SingleAssociativeArray(rectDoc);

            CadDocument polarDoc = WithLines(out string[] ph, (0, 0, 10, 0));
            CadCommandSession polarSession = Start(polarDoc, "ARRAY", new[] { ph[0] }, Enter, "PO", P(20, 0), "X");
            Assert.Contains("Type = Polar  Associative = Yes", polarSession.History);
            SingleAssociativeArray(polarDoc);

            CadDocument pathDoc = WithLines(out string[] ah, (0, 0, 0, 5), (0, 0, 100, 0));
            CadCommandSession pathSession = Start(
                pathDoc,
                "ARRAY",
                new[] { ah[0] },
                Enter,
                "PA",
                new[] { ah[1] },
                "I",
                "25",
                Enter,
                "X"
            );
            Assert.Contains("Type = Path  Associative = Yes", pathSession.History);
            SingleAssociativeArray(pathDoc);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(0)]
        public void ArrayRect_RefusesCountsOver100000AtPrompt_WithoutMessage_AtBothAssociativityStates(int assoc)
        {
            CadDocument document = WithLines(out string[] h, (0, 0, 1, 0));
            CadCommandSession session = Start(
                document,
                "ARRAYASSOCIATIVITY",
                assoc.ToString(),
                "ARRAYRECT",
                new[] { h[0] },
                Enter,
                "COU",
                "320"
            );
            Assert.Equal("Enter the number of rows or [Expression] <3>:", session.PromptText);

            // 320 x 320 = 102 400 > 100 000: AutoCAD 2021 re-asks the rows prompt with no error message.
            int beforeRefused = session.History.Count;
            Run(session, "320");
            Assert.Equal("Enter the number of rows or [Expression] <3>:", session.PromptText);
            Assert.DoesNotContain(session.History.Skip(beforeRefused), line =>
                line.IndexOf("too large", StringComparison.OrdinalIgnoreCase) >= 0
            );

            // Typing X at the rows prompt is still refused as non-integer, then Enter accepts default 3 and eXit creates 320 x 3 = 960 items.
            int beforeBad = session.History.Count;
            Run(session, "X");
            Assert.Contains("Requires a positive nonzero integer or option keyword.", session.History.Skip(beforeBad));
            Assert.Equal("Enter the number of rows or [Expression] <3>:", session.PromptText);

            Run(session, Enter, "X");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, line =>
                line.IndexOf("too large", StringComparison.OrdinalIgnoreCase) >= 0
            );

            if (assoc == 1)
            {
                CadAssocArray read = SingleAssociativeArray(document);
                Assert.Equal(320, read.Columns);
                Assert.Equal(3, read.Rows);
            }
            else
            {
                Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
                Assert.Equal(960, All<DxfLine>(document.ModelSpace).Count);
            }
        }

        [Fact]
        public void ArrayPolarAndPath_RefuseCountsOver100000AtPrompt_IncludingExpressions()
        {
            // Polar: 1000 items x 101 rows = 101 000 refused at rows prompt; 100 rows (= 100 000) or 2 rows accepted.
            CadDocument polarDoc = WithLines(out string[] ph, (0, 0, 1, 0));
            CadCommandSession polar = Start(
                polarDoc,
                "ARRAYPOLAR",
                new[] { ph[0] },
                Enter,
                P(20, 0),
                "I",
                "1000",
                "ROW",
                "101"
            );
            Assert.Equal("Enter the number of rows or [Expression] <1>:", polar.PromptText);

            // Expression evaluating to 101 is also refused (1000 x 101 > 100 000).
            Run(polar, "E", "100+1");
            Assert.Equal("Enter the number of rows or [Expression] <1>:", polar.PromptText);

            Run(polar, "2", Enter, Enter, "X");
            Assert.False(polar.IsRunning);
            CadAssocArray polarArray = SingleAssociativeArray(polarDoc);
            Assert.Equal(1000, polarArray.Items);
            Assert.Equal(2, polarArray.Rows);

            // Path (Divide): 1000 items x 101 rows = 101 000 refused at rows prompt; 2 rows accepted.
            CadDocument pathDoc = WithLines(out string[] ah, (0, 0, 0, 5), (0, 0, 100, 0));
            CadCommandSession path = Start(
                pathDoc,
                "ARRAYPATH",
                new[] { ah[0] },
                Enter,
                new[] { ah[1] },
                "M",
                "D",
                "I",
                "1000",
                "R",
                "101"
            );
            Assert.Equal("Enter the number of rows or [Expression] <1>:", path.PromptText);

            Run(path, "2", Enter, Enter, "X");
            Assert.False(path.IsRunning);
            CadAssocArray pathArray = SingleAssociativeArray(pathDoc);
            Assert.Equal(1000, pathArray.Items);
            Assert.Equal(2, pathArray.Rows);
        }

        [Fact]
        public void PreR2010Drawing_CreatesSeparateObjectsAndKeepsRefusalRule_EvenWhenArrayAssociativityIsOne()
        {
            var database = new DxfDatabase("AC1015");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            database.ModelSpace.AppendEntity(line);
            CadDocument document = CadDocument.From(database, "old.dxf");

            // Default ARRAYASSOCIATIVITY = 1 still falls back safely on R2000 drawings.
            CadCommandSession session = Start(document, "ARRAYRECT", new[] { line.Handle }, Enter);
            Assert.Contains("Type = Rectangular  Associative = No", session.History);

            Run(session, "AS", "Y");
            Assert.Contains(
                "Associative arrays need a drawing of R2010 or later: the items are made as separate objects.",
                session.History
            );

            Run(session, "COU", "2", "2", "S", "20", "15", "X");
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(4, All<DxfLine>(document.ModelSpace).Count);
        }
    }
}
