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
    /// Parity tests for associative and classic array findings (audit56 rows H1, H2, H3, H5, H6, H7, M1, M4, M5, M6, M9, L1, L3),
    /// verified against headless AutoCAD 2021 (<c>accoreconsole.exe</c>).
    /// </summary>
    public class ArrayAudit56ParityTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument WithLine(
            double x1,
            double y1,
            double x2,
            double y2,
            out string handle,
            string version = "AC1027"
        )
        {
            var database = new DxfDatabase(version);
            var line = new DxfLine(new GeoPoint3(x1, y1, 0.0), new GeoPoint3(x2, y2, 0.0));
            database.ModelSpace.AppendEntity(line);
            handle = line.Handle;
            return CadDocument.From(database, "array-audit56.dxf");
        }

        private static DxfBlockReference TheArray(CadDocument document) =>
            All<DxfBlockReference>(document.ModelSpace).Single();

        private static void Near(double expected, double actual, double tol = 1E-5) =>
            Assert.InRange(actual, expected - tol, expected + tol);

        private static List<KeyValuePair<string, string>> DxfPairs(string dxf)
        {
            string[] lines = dxf.Replace("\r\n", "\n").Split('\n');
            var pairs = new List<KeyValuePair<string, string>>(lines.Length / 2);

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                pairs.Add(new KeyValuePair<string, string>(lines[i].Trim(), lines[i + 1].Trim()));
            }

            return pairs;
        }

        // --- H1: R2010 (AC1024) associative array read & write ---

        [Fact]
        public void H1_R2010Array_WritesVersion1ParamBasedLayoutAndReadsBack()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line, "AC1024");
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "2", "2", "S", "20", "15", "X");

            string dxf = document.Database.ToText();
            Assert.Contains("AcDbAssocParamBasedActionBody", dxf, StringComparison.Ordinal);

            // ACDBASSOCACTION must carry version 1 (90 = 1) in R2010.
            List<KeyValuePair<string, string>> pairs = DxfPairs(dxf);
            int actionIdx = pairs.FindIndex(p => p.Key == "0" && p.Value == "ACDBASSOCACTION");
            Assert.True(actionIdx >= 0);
            int subIdx = pairs.FindIndex(actionIdx, p => p.Key == "100" && p.Value == "AcDbAssocAction");
            Assert.True(subIdx >= 0 && subIdx + 1 < pairs.Count);
            Assert.Equal("1", pairs[subIdx + 1].Value);

            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(dxf), "r2010.dxf");
            DxfBlockReference insert = TheArray(reopened);
            CadArrays.Record record = CadArrays.Find(reopened.Database, insert);
            Assert.NotNull(record);

            CadAssocArray array = CadArrays.ReadArray(reopened, record, out List<CadArrayItem> items);
            Assert.NotNull(array);
            Assert.Equal(CadArrayKind.Rectangular, array.Kind);
            Assert.Equal(2, array.Columns);
            Assert.Equal(2, array.Rows);
            Near(20.0, array.ColumnSpacing);
            Near(15.0, array.RowSpacing);
            Assert.Equal(4, items.Count);

            // Editing the reopened R2010 array keeps its parameters instead of falling back to 1x1.
            Start(reopened, "ARRAYEDIT", new[] { insert.Handle }, "COL", "4", Enter, "X");
            CadAssocArray edited = CadArrays.TryRead(reopened, insert.Handle);
            Assert.NotNull(edited);
            Assert.Equal(4, edited.Columns);
            Assert.Equal(2, edited.Rows);
            Near(20.0, edited.ColumnSpacing);
            Near(15.0, edited.RowSpacing);
        }

        // --- H2: Polar array Origin parameter ---

        [Fact]
        public void H2_PolarArrayWithNonZeroOriginParam_PreservesCenterOnReadAndEdit()
        {
            // AutoCAD 2021 puts a Polar array's INSERT at (0,0,0) and stores center (0,100,0) in VertexParam "Origin".
            CadDocument document = WithLine(10, 100, 15, 100, out string line);
            Start(document, "ARRAYPOLAR", new[] { line }, Enter, P(0, 100), "AS", "Y", "I", "4", "F", "180", "X");

            // Rewrite DXF so INSERT is at (0,0,0) and VertexParam "Origin" holds (0,100,0), matching AutoCAD 2021's DXF.
            string dxf = document.Database.ToText();
            string[] raw = dxf.Replace("\r\n", "\n").Split('\n');
            bool inOriginParam = false;
            bool inModelInsert = false;

            for (int i = 0; i + 1 < raw.Length; i += 2)
            {
                string code = raw[i].Trim();
                string val = raw[i + 1].Trim();

                if (code == "0")
                {
                    inOriginParam = false;
                    inModelInsert = val == "INSERT";
                }

                if (inModelInsert && code == "20" && val == "100.0")
                {
                    raw[i + 1] = "0.0";
                }

                if (code == "1" && val == "Origin")
                {
                    inOriginParam = true;
                }
                else if (inOriginParam && code == "20")
                {
                    raw[i + 1] = "100.0";
                    inOriginParam = false;
                }
            }

            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(string.Join("\n", raw)), "polar-origin.dxf");
            DxfBlockReference insert = TheArray(reopened);

            CadAssocArray read = CadArrays.TryRead(reopened, insert.Handle);
            Assert.NotNull(read);
            Near(0.0, read.Origin.X);
            Near(100.0, read.Origin.Y);
            Near(12.5, read.BasePoint.X);
            Near(100.0, read.BasePoint.Y);

            // Edit Items -> 5; all 5 items must remain centered around (0, 100), not jump to (0, 0).
            Start(reopened, "ARRAYEDIT", new[] { insert.Handle }, "I", "5", "X");
            Start(reopened, "EXPLODE", new[] { insert.Handle }, Enter);
            List<DxfLine> lines = All<DxfLine>(reopened.ModelSpace);
            Assert.Equal(5, lines.Count);
            Assert.All(lines, l => Assert.InRange(l.StartPoint.Y, 99.0, 120.0));
        }

        // --- H3: ARRAYEDIT Source, ARRAYCLOSE, single-item REPlace, RESet, and flags=24/28 reading ---

        [Fact]
        public void H3_ArrayCloseOutsideSourceEdit_PrintsAutoCadRefusal()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out _);
            CadCommandSession session = Start(document, "ARRAYCLOSE");
            Assert.Contains(
                "** Command not allowed unless an associative array is checked out in source editing state **",
                session.History
            );
        }

        [Fact]
        public void H3_ArrayEditSourceAndArrayClose_SavesAndDiscardsSourceEdits()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "2", "2", "S", "20", "15", "X");
            string arrHandle = TheArray(document).Handle;

            // Enter source edit, add a line, discard with -ARRAYCLOSE No.
            CadCommandSession s1 = Start(document, "ARRAYEDIT", new[] { arrHandle }, "S", P(5, 0));
            Assert.Contains("Enter ARRAYCLOSE to exit array editing state.", s1.History);
            Run(s1, "LINE", P(0, 0), P(0, 5), Enter);
            Run(s1, "-ARRAYCLOSE");
            Assert.Equal("Save changes to array [Yes/No] <Yes>:", s1.PromptText);
            Run(s1, "N");
            Assert.Contains("Regenerating model.", s1.History);
            Assert.Single(CadArrays.SourcesOf(TheArray(document)));

            // Enter source edit again, add a line, save with ARRAYCLOSE.
            CadCommandSession s2 = Start(document, "ARRAYEDIT", new[] { arrHandle }, "S", P(5, 0));
            Assert.Contains("Enter ARRAYCLOSE to exit array editing state.", s2.History);
            Run(s2, "LINE", P(0, 0), P(0, 5), Enter);
            Run(s2, "ARRAYCLOSE");
            Assert.Contains("Regenerating model.", s2.History);
            Assert.Equal(2, CadArrays.SourcesOf(TheArray(document)).Count);

            // Exploding now produces 4 items * 2 lines = 8 lines.
            Start(document, "EXPLODE", new[] { arrHandle }, Enter);
            Assert.Equal(8, All<DxfLine>(document.ModelSpace).Count);
        }

        [Fact]
        public void H3_ArrayEditReplaceSingleItem_ReadsFlags24_ExplodesReplacement_AndResets()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "2", "2", "S", "20", "15", "X");
            string arrHandle = TheArray(document).Handle;

            Start(document, "CIRCLE", P(-30, 0), "2");
            DxfCircle repCircle = All<DxfCircle>(document.ModelSpace).Single();

            // Replace single item at column 1, row 0 (world center (25, 0)).
            CadCommandSession session = Start(
                document,
                "ARRAYEDIT",
                new[] { arrHandle },
                "REP",
                new[] { repCircle.Handle },
                Enter,
                P(-30, 0),
                P(25, 0),
                Enter,
                "X"
            );
            Assert.DoesNotContain(session.History, h => h.Contains("not built"));

            // Array remains readable with item flag 24 (8 | 16) and ACDBASSOCARRAYMODIFYACTIONBODY.
            string dxf = document.Database.ToText();
            Assert.Contains("ACDBASSOCARRAYMODIFYACTIONBODY", dxf, StringComparison.Ordinal);
            CadAssocArray read = CadArrays.TryRead(document, arrHandle);
            Assert.NotNull(read);

            // Copy & explode produces 3 lines and 1 circle at (25, 0).
            CadDocument copyDoc = CadDocument.From(DxfDatabase.Parse(dxf), "copy.dxf");
            string copyArr = TheArray(copyDoc).Handle;
            Start(copyDoc, "EXPLODE", new[] { copyArr }, Enter);
            Assert.Equal(3, All<DxfLine>(copyDoc.ModelSpace).Count);
            DxfCircle explodedCircle = Assert.Single(All<DxfCircle>(copyDoc.ModelSpace));
            Near(25.0, explodedCircle.Center.X);
            Near(0.0, explodedCircle.Center.Y);

            // RESet restores all 4 items to the original line.
            Start(document, "ARRAYEDIT", new[] { arrHandle }, "RES", "X");
            Start(document, "EXPLODE", new[] { arrHandle }, Enter);
            Assert.Equal(4, All<DxfLine>(document.ModelSpace).Count);
            Assert.Empty(All<DxfCircle>(document.ModelSpace));
        }

        // --- H5: Polar CW + Angle between preserves CW ---

        [Fact]
        public void H5_ArrayPolarAndArrayEdit_AngleBetweenOnClockwiseArray_PreservesClockwiseDirection()
        {
            CadDocument document = WithLine(10, 0, 15, 0, out string line);
            Start(
                document,
                "ARRAYPOLAR",
                new[] { line },
                Enter,
                P(0, 0),
                "AS",
                "Y",
                "I",
                "4",
                "F",
                "-180",
                "A",
                "45",
                "X"
            );

            DxfBlockReference insert = TheArray(document);
            CadAssocArray afterCreate = CadArrays.TryRead(document, insert.Handle);
            Assert.NotNull(afterCreate);
            Assert.True(afterCreate.Clockwise);
            Near(45.0 * Math.PI / 180.0, afterCreate.Between);

            // ARRAYEDIT -> Angle between 30 must also keep Clockwise == true.
            Start(document, "ARRAYEDIT", new[] { insert.Handle }, "A", "30", "X");
            CadAssocArray afterEdit = CadArrays.TryRead(document, insert.Handle);
            Assert.NotNull(afterEdit);
            Assert.True(afterEdit.Clockwise);
            Near(30.0 * Math.PI / 180.0, afterEdit.Between);
        }

        // --- H6: LIST on associative arrays ---

        [Fact]
        public void H6_ListOnAssociativeArrays_OutputsArrayFormatForRectPolarAndPath()
        {
            // Rectangular
            CadDocument rectDoc = WithLine(0, 0, 10, 0, out string rLine);
            Start(rectDoc, "ARRAYRECT", new[] { rLine }, Enter, "AS", "Y", "COU", "4", "3", "S", "25", "12", "X");
            CadCommandSession rectList = Start(rectDoc, "LIST", new[] { TheArray(rectDoc).Handle }, Enter);
            Assert.Contains(rectList.History, l => l.Contains("ARRAY") && l.Contains("Layer: \"0\""));
            Assert.Contains("      Array type:  Rectangular", rectList.History);
            Assert.Contains("        Number of columns:          4", rectList.History);
            Assert.Contains("           Column spacing:    25.0000", rectList.History);
            Assert.Contains("      Included axis angle:         90", rectList.History);

            // Polar CW
            CadDocument polarDoc = WithLine(10, 50, 15, 50, out string pLine);
            Start(polarDoc, "ARRAYPOLAR", new[] { pLine }, Enter, P(0, 50), "AS", "Y", "I", "4", "F", "-180", "X");
            CadCommandSession polarList = Start(polarDoc, "LIST", new[] { TheArray(polarDoc).Handle }, Enter);
            Assert.Contains("      Array type:      Polar", polarList.History);
            Assert.Contains("    Center point:  X=   0.0000  Y=  50.0000  Z=   0.0000", polarList.History);
            Assert.Contains("                   Radius:    12.5000", polarList.History);
            Assert.Contains("                Direction:         CW", polarList.History);
            Assert.Contains("           Rotate objects:        Yes", polarList.History);

            // Path Divide
            var pathDb = new DxfDatabase("AC1027");
            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 5, 0));
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0));
            pathDb.ModelSpace.AppendEntity(src);
            pathDb.ModelSpace.AppendEntity(path);
            CadDocument pathDoc = CadDocument.From(pathDb, "path-list.dxf");
            Start(pathDoc, "ARRAYPATH", new[] { src.Handle }, Enter, P(15, 0), "AS", "Y", "M", "D", "I", "3", "X");
            CadCommandSession pathList = Start(pathDoc, "LIST", new[] { TheArray(pathDoc).Handle }, Enter);
            Assert.Contains("      Array type:       Path", pathList.History);
            Assert.Contains("          Method:     Divide", pathList.History);
            Assert.Contains("      Base point:  X=   0.0000  Y=   0.0000  Z=   0.0000", pathList.History);
            Assert.Contains("          Number of items:          3", pathList.History);
            Assert.Contains("             Item spacing:    15.0000", pathList.History);
            Assert.Contains("              Align items:        Yes", pathList.History);
        }

        // --- H7: COPY associative Path array ---

        [Fact]
        public void H7_CopyAssociativePathArrayAlone_RemainsAssociativeAndEditable()
        {
            var db = new DxfDatabase("AC1027");
            var src = new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(200, 5, 0));
            var path = new DxfLine(new GeoPoint3(200, 0, 0), new GeoPoint3(230, 0, 0));
            db.ModelSpace.AppendEntity(src);
            db.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(db, "path-copy.dxf");

            Start(document, "ARRAYPATH", new[] { src.Handle }, Enter, P(215, 0), "AS", "Y", "M", "D", "I", "3", "X");
            string origHandle = TheArray(document).Handle;

            Start(document, "COPY", new[] { origHandle }, Enter, P(0, 0), P(0, 50), Enter);
            List<DxfBlockReference> both = All<DxfBlockReference>(document.ModelSpace);
            Assert.Equal(2, both.Count);
            DxfBlockReference copy = both.Single(b => b.Handle != origHandle);

            CadAssocArray copyArray = CadArrays.TryRead(document, copy.Handle);
            Assert.NotNull(copyArray);
            Assert.Equal(CadArrayKind.Path, copyArray.Kind);
            Assert.Equal(3, copyArray.Items);
            Near(15.0, copyArray.Spacing);

            // ARRAYEDIT on the copied path array works independently of the original path.
            Start(document, "ARRAYEDIT", new[] { copy.Handle }, "I", "5", "X");
            CadAssocArray edited = CadArrays.TryRead(document, copy.Handle);
            Assert.NotNull(edited);
            Assert.Equal(5, edited.Items);
            Near(7.5, edited.Spacing);
        }

        // --- M1: Path Divide updates Spacing (ItemSpacing) ---

        [Fact]
        public void M1_ArrayPathDivide_UpdatesItemSpacing_ForOpenClosedAndSingleItem()
        {
            var db = new DxfDatabase("AC1027");
            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 5, 0));
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0));
            db.ModelSpace.AppendEntity(src);
            db.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(db, "path-div.dxf");

            Start(document, "ARRAYPATH", new[] { src.Handle }, Enter, P(15, 0), "AS", "Y", "M", "D", "I", "4", "X");
            string arrHandle = TheArray(document).Handle;

            CadAssocArray array = CadArrays.TryRead(document, arrHandle);
            Assert.NotNull(array);
            Near(10.0, array.Spacing);

            // Switching to Measure in ARRAYEDIT offers <10.0000>.
            CadCommandSession edit = Start(document, "ARRAYEDIT", new[] { arrHandle }, "M", "M", "I");
            Assert.Equal("Specify the distance between items along path or [Expression] <10.0000>:", edit.PromptText);
            Run(edit, Esc);

            // Divide with 1 item uses full path length (30.0) per AutoCAD 2021.
            Start(document, "ARRAYEDIT", new[] { arrHandle }, "M", "D", "I", "1", "X");
            Near(30.0, CadArrays.TryRead(document, arrHandle).Spacing);
        }

        // --- M4: ARRAYTYPE system variable and ARRAY default ---

        [Fact]
        public void M4_ArrayTypeVariable_ValidatesRangeAndDrivesArrayDefault()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string l1);
            var l2 = new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 20, 0));
            document.Database.ModelSpace.AppendEntity(l2);

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "SETVAR", "ARRAYTYPE", "3");
            Assert.Contains("Requires an integer between 0 and 2.", session.History);
            Run(session, "2");

            // ARRAY offers <Polar> when ARRAYTYPE == 2.
            Run(session, "ARRAY", new[] { l1 }, Enter);
            Assert.Equal("Enter array type [Rectangular/PAth/POlar] <Polar>:", session.PromptText);
            Run(session, "R", "X");

            // ARRAY Rectangular updates ARRAYTYPE back to 0.
            Run(session, "SETVAR", "ARRAYTYPE");
            Assert.Equal("Enter new value for ARRAYTYPE <0>:", session.PromptText);
            Run(session, Enter);

            Run(session, "ARRAY", new[] { l2.Handle }, Enter);
            Assert.Equal("Enter array type [Rectangular/PAth/POlar] <Rectangular>:", session.PromptText);
            Run(session, Esc);
        }

        // --- M5: Classic -ARRAY Polar Base Enter re-prompt (default base point and <P> live in Audit48ModifyParityTests) ---

        [Fact]
        public void M5_ClassicArrayPolar_BaseEnterRepromptsWithInvalidPoint()
        {
            CadDocument document = WithLine(10, 0, 15, 0, out string line);
            CadCommandSession session = Start(document, "-ARRAY", new[] { line }, Enter, "P", "B", Enter);
            Assert.Contains("Invalid point.", session.History);
            Assert.Equal("Specify the base point of objects:", session.PromptText);
            Run(session, Esc);
        }

        // --- M6: CadAssocArray.Fill preserves FillAngle when Items == 1 ---

        [Fact]
        public void M6_PolarArrayWithOneItem_PreservesFillAngleInDxfAndList()
        {
            CadDocument document = WithLine(10, 0, 15, 0, out string line);
            Start(document, "ARRAYPOLAR", new[] { line }, Enter, P(0, 0), "AS", "Y", "F", "180", "I", "1", "X");

            DxfBlockReference insert = TheArray(document);
            CadAssocArray array = CadArrays.TryRead(document, insert.Handle);
            Assert.NotNull(array);
            Assert.Equal(1, array.Items);
            Near(Math.PI, array.Fill);

            CadCommandSession list = Start(document, "LIST", new[] { insert.Handle }, Enter);
            Assert.Contains("               Fill angle:        180", list.History);
        }

        // --- M9: ARRAYPATH Enter at Select path curve & Z direction default ---

        [Fact]
        public void M9_ArrayPath_RepromptsOnEnterAtPathCurve_AndRemembersZDirectionDefault()
        {
            var db = new DxfDatabase("AC1027");
            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 5, 0));
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0));
            db.ModelSpace.AppendEntity(src);
            db.ModelSpace.AppendEntity(path);
            CadDocument document = CadDocument.From(db, "path-m9.dxf");

            CadCommandSession session = Start(document, "ARRAYPATH", new[] { src.Handle }, Enter, Enter);
            Assert.True(session.IsRunning);
            Assert.Equal("Select path curve:", session.PromptText);

            Run(session, P(15, 0), "Z", "N", "Z");
            Assert.Equal("Maintain Z direction for all items in the array? [Yes/No] <No>:", session.PromptText);
            Run(session, Esc);
        }

        // --- L1: Prompt wording in ARRAYRECT Unit cell and -ARRAY ---

        [Fact]
        public void L1_ArrayRectUnitCellAndClassicArray_MatchAutoCad2021PromptWording()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);

            // (a) ARRAYRECT -> Spacing -> Unit cell
            CadCommandSession s1 = Start(document, "ARRAYRECT", new[] { line }, Enter, "S", "U");
            Assert.Equal("Specify first corner point of unit cell:", s1.PromptText);
            Run(s1, P(0, 0));
            Assert.Equal("Specify opposite corner:", s1.PromptText);
            Run(s1, Esc);

            // (b) -ARRAY -> Polar -> Base
            CadCommandSession s2 = Start(document, "-ARRAY", new[] { line }, Enter, "P", "B");
            Assert.Equal("Specify the base point of objects:", s2.PromptText);
            Run(s2, P(10, 0));
            Assert.Equal("Specify center point of array:", s2.PromptText);
            Run(s2, Esc);

            // (c) -ARRAY -> Rectangular columns prompt has no trailing colon
            CadCommandSession s3 = Start(document, "-ARRAY", new[] { line }, Enter, "R", "2");
            Assert.Equal("Enter the number of columns (|||) <1>", s3.PromptText);
            Run(s3, Esc);
        }

        // --- L3: Polar CCW writes explicit Direction = 1 in DXF ---

        [Fact]
        public void L3_PolarCcwAssociativeArray_WritesExplicitDirectionOneInDxf()
        {
            CadDocument document = WithLine(10, 0, 15, 0, out string line);
            Start(document, "ARRAYPOLAR", new[] { line }, Enter, P(0, 0), "AS", "Y", "I", "4", "F", "180", "X");

            string dxf = document.Database.ToText();
            List<KeyValuePair<string, string>> pairs = DxfPairs(dxf);
            bool hasDirectionOne = false;

            for (int i = 0; i + 3 < pairs.Count; i++)
            {
                if (
                    pairs[i].Key == "1"
                    && pairs[i].Value == "Direction"
                    && pairs[i + 1].Key == "90"
                    && pairs[i + 2].Key == "90"
                    && pairs[i + 3].Value == "1"
                )
                {
                    hasDirectionOne = true;
                    break;
                }
            }

            Assert.True(hasDirectionOne);
        }

        // --- Additional edge-case coverage across H1, H2, H3, H7, M1, M4, M5 ---

        [Fact]
        public void H1_R2010PolarAndPathArrays_RoundTripAndEditCleanly()
        {
            // R2010 Polar with non-zero center
            CadDocument polarDoc = WithLine(10, 100, 15, 100, out string pLine, "AC1024");
            Start(polarDoc, "ARRAYPOLAR", new[] { pLine }, Enter, P(0, 100), "AS", "Y", "I", "4", "F", "180", "X");
            CadDocument polarReopened = CadDocument.From(DxfDatabase.Parse(polarDoc.Database.ToText()), "r2010p.dxf");
            CadAssocArray polarRead = CadArrays.TryRead(polarReopened, TheArray(polarReopened).Handle);
            Assert.NotNull(polarRead);
            Assert.Equal(CadArrayKind.Polar, polarRead.Kind);
            Near(100.0, polarRead.Origin.Y);
            Assert.Equal(4, polarRead.Items);

            // R2010 Path Divide
            var pathDb = new DxfDatabase("AC1024");
            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 5, 0));
            var path = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(30, 0, 0));
            pathDb.ModelSpace.AppendEntity(src);
            pathDb.ModelSpace.AppendEntity(path);
            CadDocument pathDoc = CadDocument.From(pathDb, "r2010path.dxf");
            Start(pathDoc, "ARRAYPATH", new[] { src.Handle }, Enter, P(15, 0), "AS", "Y", "M", "D", "I", "3", "X");
            CadDocument pathReopened = CadDocument.From(DxfDatabase.Parse(pathDoc.Database.ToText()), "r2010path2.dxf");
            CadAssocArray pathRead = CadArrays.TryRead(pathReopened, TheArray(pathReopened).Handle);
            Assert.NotNull(pathRead);
            Assert.Equal(CadArrayKind.Path, pathRead.Kind);
            Assert.True(pathRead.Divide);
            Assert.Equal(3, pathRead.Items);
            Near(15.0, pathRead.Spacing);
        }

        [Fact]
        public void H2_PolarArrayMovedAndRebased_ReportsUpdatedWorldCenterBasePointAndRadius()
        {
            CadDocument document = WithLine(10, 100, 15, 100, out string line);
            Start(document, "ARRAYPOLAR", new[] { line }, Enter, P(0, 100), "AS", "Y", "I", "4", "F", "180", "X");
            string arrHandle = TheArray(document).Handle;

            Start(document, "MOVE", new[] { arrHandle }, Enter, P(0, 0), P(50, 20));
            Start(document, "ARRAYEDIT", new[] { arrHandle }, "B", P(65, 120), "X");

            CadCommandSession list = Start(document, "LIST", new[] { arrHandle }, Enter);
            Assert.Contains("      Base point:  X=  65.0000  Y= 120.0000  Z=   0.0000", list.History);
            Assert.Contains("    Center point:  X=  50.0000  Y= 120.0000  Z=   0.0000", list.History);
            Assert.Contains("                   Radius:    15.0000", list.History);
        }

        [Fact]
        public void H3_PolarReplaceSingleItem_UsesFlags28_PreservesAcrossEdit_AndCleansUpOnErase()
        {
            CadDocument document = WithLine(10, 0, 15, 0, out string line);
            Start(document, "ARRAYPOLAR", new[] { line }, Enter, P(0, 0), "AS", "Y", "I", "4", "F", "180", "X");
            string arrHandle = TheArray(document).Handle;

            Start(document, "CIRCLE", P(-30, 0), "2");
            DxfCircle repCircle = All<DxfCircle>(document.ModelSpace).Single();

            // Replace item 3 (at 180 deg, centered at (-12.5, 0), which has rotation matrix flag 12 -> 28).
            Start(
                document,
                "ARRAYEDIT",
                new[] { arrHandle },
                "REP",
                new[] { repCircle.Handle },
                Enter,
                P(-30, 0),
                P(-12.5, 0),
                Enter,
                "X"
            );

            // Verify flag 28 (12 | 16) in DXF.
            List<KeyValuePair<string, string>> pairs = DxfPairs(document.Database.ToText());
            Assert.Contains(pairs, p => p.Key == "90" && p.Value == "28");

            // Editing rows preserves the single-item replacement on (3, 0, 0).
            Start(document, "ARRAYEDIT", new[] { arrHandle }, "R", "2", "10", Enter, "X");
            CadDocument copy = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "polar-rep.dxf");
            Start(copy, "EXPLODE", new[] { TheArray(copy).Handle }, Enter);
            Assert.Equal(7, All<DxfLine>(copy.ModelSpace).Count);
            Assert.Single(All<DxfCircle>(copy.ModelSpace));

            // Erasing the array removes both the main action and the modify action cleanly.
            Start(document, "ERASE", new[] { arrHandle }, Enter);
            List<KeyValuePair<string, string>> afterPairs = DxfPairs(document.Database.ToText());
            Assert.DoesNotContain(afterPairs, p => p.Key == "0" && p.Value == "ACDBASSOCACTION");
            Assert.DoesNotContain(afterPairs, p => p.Key == "0" && p.Value == "ACDBASSOCARRAYMODIFYACTIONBODY");
        }

        [Fact]
        public void H3_ArrayEditSourceOnNonFirstItem_TransformsAddedGeometryIntoAllItemsAndBlocksRefClose()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "2", "2", "S", "20", "15", "X");
            string arrHandle = TheArray(document).Handle;

            // Pick item (1, 0) at (25, 0) instead of item (0, 0).
            CadCommandSession session = Start(document, "ARRAYEDIT", new[] { arrHandle }, "S", P(25, 0));
            Assert.Contains("Enter ARRAYCLOSE to exit array editing state.", session.History);

            // REFCLOSE must refuse while in array source editing state.
            Run(session, "REFCLOSE");
            Assert.Contains(CadRefEdit.NotEditing, session.History);

            // Add a vertical line at item (1, 0)'s left end (20, 0)-(20, 5) and save with ARRAYCLOSE.
            Run(session, "LINE", P(20, 0), P(20, 5), Enter, "ARRAYCLOSE");

            Start(document, "EXPLODE", new[] { arrHandle }, Enter);
            List<DxfLine> lines = All<DxfLine>(document.ModelSpace);
            Assert.Equal(8, lines.Count);
            // Item (0, 0) must have the added vertical line at (0, 0)-(0, 5).
            Assert.Contains(lines, l =>
                Math.Abs(l.StartPoint.X - 0.0) < 1E-5
                && Math.Abs(l.StartPoint.Y - 0.0) < 1E-5
                && Math.Abs(l.EndPoint.X - 0.0) < 1E-5
                && Math.Abs(l.EndPoint.Y - 5.0) < 1E-5
            );
        }

        [Fact]
        public void H7_CopyAssociativePathArray_SupportsCirclePolylineWithBulgeAndMoveIndependence()
        {
            var db = new DxfDatabase("AC1027");
            var src = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 5, 0));
            var poly = new DxfPolyline();
            poly.AddVertexAt(0, new GeoPoint2(0, 0), 0.5, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(20, 0), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(40, 0), 0.0, 0.0, 0.0);
            db.ModelSpace.AppendEntity(src);
            db.ModelSpace.AppendEntity(poly);
            CadDocument document = CadDocument.From(db, "path-poly-copy.dxf");

            Start(document, "ARRAYPATH", new[] { src.Handle }, Enter, P(10, -5), "AS", "Y", "M", "D", "I", "4", "X");
            string origHandle = TheArray(document).Handle;

            Start(document, "COPY", new[] { origHandle }, Enter, P(0, 0), P(0, 50), Enter);
            DxfBlockReference copy = All<DxfBlockReference>(document.ModelSpace).Single(b => b.Handle != origHandle);

            // Moving the original path curve leaves the copied path array independent and associative.
            Start(document, "MOVE", new[] { poly.Handle }, Enter, P(0, 0), P(100, 0));
            CadCommandSession listCopy = Start(document, "LIST", new[] { copy.Handle }, Enter);
            Assert.Contains("      Base point:  X=   0.0000  Y=  50.0000  Z=   0.0000", listCopy.History);

            // Moving the copied path array itself keeps it associative.
            Start(document, "MOVE", new[] { copy.Handle }, Enter, P(0, 0), P(10, 0));
            Assert.NotNull(CadArrays.TryRead(document, copy.Handle));

            // Circle path copied alone also stays associative and editable independently of the original circle.
            var circleDb = new DxfDatabase("AC1027");
            var cSrc = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(15, 0, 0));
            var circle = new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10.0);
            circleDb.ModelSpace.AppendEntity(cSrc);
            circleDb.ModelSpace.AppendEntity(circle);
            CadDocument circleDoc = CadDocument.From(circleDb, "path-circle-copy.dxf");
            Start(circleDoc, "ARRAYPATH", new[] { cSrc.Handle }, Enter, P(10, 0), "AS", "Y", "M", "D", "I", "4", "X");
            string origCircleArr = TheArray(circleDoc).Handle;

            Start(circleDoc, "COPY", new[] { origCircleArr }, Enter, P(0, 0), P(0, 40), Enter);
            DxfBlockReference circleCopy = All<DxfBlockReference>(circleDoc.ModelSpace)
                .Single(b => b.Handle != origCircleArr);
            Start(circleDoc, "MOVE", new[] { circle.Handle }, Enter, P(0, 0), P(100, 0));
            Start(circleDoc, "ARRAYEDIT", new[] { circleCopy.Handle }, "I", "6", "X");

            CadAssocArray circleCopyRead = CadArrays.TryRead(circleDoc, circleCopy.Handle);
            Assert.NotNull(circleCopyRead);
            Assert.Equal(CadArrayKind.Path, circleCopyRead.Kind);
            Assert.Equal(6, circleCopyRead.Items);
            Near(2.0 * Math.PI * 10.0 / 6.0, circleCopyRead.Spacing);
        }

        [Fact]
        public void M1_ArrayPathDivideOnClosedCircle_SetsSpacingToCircumferenceDividedByItems()
        {
            var db = new DxfDatabase("AC1027");
            var src = new DxfLine(new GeoPoint3(10, 0, 0), new GeoPoint3(15, 0, 0));
            var circle = new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10.0);
            db.ModelSpace.AppendEntity(src);
            db.ModelSpace.AppendEntity(circle);
            CadDocument document = CadDocument.From(db, "path-circle-div.dxf");

            Start(document, "ARRAYPATH", new[] { src.Handle }, Enter, P(10, 0), "AS", "Y", "M", "D", "I", "4", "X");
            CadAssocArray array = CadArrays.TryRead(document, TheArray(document).Handle);
            Assert.NotNull(array);
            Near(2.0 * Math.PI * 10.0 / 4.0, array.Spacing);
        }

        [Fact]
        public void M4_ClassicDashArrayDoesNotOverwriteArrayType()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string l1);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;

            Run(session, "ARRAYRECT", new[] { l1 }, Enter, "AS", "N", "COU", "2", "1", "S", "20", "10", "X");
            Run(session, "SETVAR", "ARRAYTYPE");
            Assert.Equal("Enter new value for ARRAYTYPE <0>:", session.PromptText);
            Run(session, Enter);

            // Classic -ARRAY Polar must NOT change ARRAYTYPE (still 0).
            Run(session, "-ARRAY", new[] { l1 }, Enter, "P", P(0, 10), "2", "90", "Y");
            Run(session, "SETVAR", "ARRAYTYPE");
            Assert.Equal("Enter new value for ARRAYTYPE <0>:", session.PromptText);
            Run(session, Enter);
        }

        // --- Round 2 parity and regression tests ---

        [Fact]
        public void R2_PolarArrayFarFromOrigin_HasGripAndInsertionSnapAtCenter()
        {
            CadDocument document = WithLine(1010, 1000, 1015, 1000, out string line);
            Start(document, "ARRAYPOLAR", new[] { line }, Enter, P(1000, 1000), "AS", "Y", "I", "4", "F", "180", "X");
            DxfBlockReference insert = TheArray(document);

            IReadOnlyList<CadGrip> grips = CadGrips.Of(insert);
            CadGrip grip = Assert.Single(grips, g => g.Kind == CadGripKind.Insertion);
            Near(1000.0, grip.Point.X);
            Near(1000.0, grip.Point.Y);

            // INSertion snap lands on the polar centre (1000, 1000), not the drawing origin (0, 0).
            PickIndex index = document.GetPickIndex(document.ModelSpace);
            var snap = new ObjectSnap(Tolerance.Default) { Modes = CadSnapModes.Insertion };
            CadSnapResult atItem = snap.Snap(index, P(1012, 1000), 5.0);
            Assert.Equal(CadSnapKind.Insertion, atItem.Kind);
            Near(1000.0, atItem.Point.X);
            Near(1000.0, atItem.Point.Y);
            Assert.Equal(CadSnapKind.None, snap.Snap(index, P(0, 0), 5.0).Kind);

            // Dragging the centre grip shifts the polar array cleanly to the new centre.
            CadEditResult dragged = CadGrips.Drag(document, insert.Handle, grip.Index, new GeoPoint2(1050, 1020));
            Assert.True(dragged.Succeeded);
            CadGrip afterDrag = Assert.Single(CadGrips.Of(insert), g => g.Kind == CadGripKind.Insertion);
            Near(1050.0, afterDrag.Point.X);
            Near(1020.0, afterDrag.Point.Y);
        }

        [Fact]
        public void R2_UnknownItemFlagBit2_IsRefusedByReadArray()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "2", "2", "S", "20", "15", "X");

            // Rewrite the first AcDbAssocArrayItem's flags from 8 to 10 (8 | 2: item moved/transformed on its own).
            string[] raw = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            bool patched = false;

            for (int i = 0; i + 11 < raw.Length; i += 2)
            {
                if (raw[i].Trim() == "100" && raw[i + 1].Trim() == "AcDbAssocArrayItem")
                {
                    // +2: version (90), +4: index (90), +6: row (90), +8: level (90), +10: flags (90)
                    Assert.Equal("90", raw[i + 10].Trim());
                    Assert.Equal("8", raw[i + 11].Trim());
                    raw[i + 11] = "10";
                    patched = true;
                    break;
                }
            }

            Assert.True(patched);
            CadDocument reopened = CadDocument.From(DxfDatabase.Parse(string.Join("\n", raw)), "flag-bit2.dxf");
            DxfBlockReference insert = TheArray(reopened);
            Assert.Null(CadArrays.TryRead(reopened, insert.Handle));
        }

        [Fact]
        public void R2_ArrayEditReset_PurgesUnreferencedReplacementAnonymousBlock()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "2", "2", "S", "20", "15", "X");
            string arrHandle = TheArray(document).Handle;

            Start(document, "CIRCLE", P(-30, 0), "2");
            DxfCircle repCircle = All<DxfCircle>(document.ModelSpace).Single();

            Start(
                document,
                "ARRAYEDIT",
                new[] { arrHandle },
                "REP",
                new[] { repCircle.Handle },
                Enter,
                P(-30, 0),
                P(25, 0),
                Enter,
                "X"
            );

            CadArrays.Record record = CadArrays.Find(document.Database, TheArray(document));
            CadArrays.ReadArray(document, record, out List<CadArrayItem> items);
            DxfBlockTableRecord repBlock = items.Select(it => it.ReplacementBlock).First(b => b != null);
            string repBlockName = repBlock.Name;
            Assert.True(document.Database.BlockTable.Has(repBlockName));

            // RESet must clear the replacement and purge the now-unreferenced replacement *U block.
            Start(document, "ARRAYEDIT", new[] { arrHandle }, "RES", "X");
            Assert.False(document.Database.BlockTable.Has(repBlockName));
        }

        [Fact]
        public void Nit35_ArrayEditKeyPoint_IgnoresErasedItemAndAcceptsUnreplacedItem()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "3", "1", "S", "20", "10", "X");

            // Mark item (1, 0, 0) erased (flags = 9, handle = 0) and erase its child INSERT from the outer *U block.
            string[] raw = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            int seenItems = 0;
            string erasedChildHandle = null;

            for (int i = 0; i + 15 < raw.Length; i += 2)
            {
                if (raw[i].Trim() == "100" && raw[i + 1].Trim() == "AcDbAssocArrayItem")
                {
                    seenItems++;

                    if (seenItems == 2)
                    {
                        Assert.Equal("90", raw[i + 10].Trim());
                        Assert.Equal("8", raw[i + 11].Trim());
                        raw[i + 11] = "9";

                        for (int j = i + 12; j + 1 < raw.Length; j += 2)
                        {
                            if (raw[j].Trim() == "330")
                            {
                                erasedChildHandle = raw[j + 1].Trim();
                                raw[j + 1] = "0";
                                break;
                            }
                        }

                        break;
                    }
                }
            }

            Assert.False(string.IsNullOrEmpty(erasedChildHandle));
            DxfDatabase patchedDb = DxfDatabase.Parse(string.Join("\n", raw));

            foreach (DxfBlockTableRecord block in patchedDb.BlockTable)
            {
                foreach (DxfEntity entity in block.ToList())
                {
                    if (string.Equals(entity.Handle, erasedChildHandle, StringComparison.OrdinalIgnoreCase))
                    {
                        entity.Erase();
                    }
                }
            }

            CadDocument reopened = CadDocument.From(patchedDb, "erased-item.dxf");
            DxfBlockReference insert = TheArray(reopened);
            CadArrays.Record record = CadArrays.Find(reopened.Database, insert);
            Assert.NotNull(CadArrays.ReadArray(reopened, record, out List<CadArrayItem> items));
            Assert.True(items[1].Erased);

            // Picking where erased item 1 used to be ((20, 0) and (25, 0)) gives no key point.
            CadCommandSession session = Start(reopened, "ARRAYEDIT", new[] { insert.Handle }, "B", "K");
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            int before = session.History.Count;
            Run(session, P(20, 0));
            Assert.Contains("No valid constraint point found.", session.History.Skip(before));
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            before = session.History.Count;
            Run(session, P(25, 0));
            Assert.Contains("No valid constraint point found.", session.History.Skip(before));
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);
            Near(5.0, insert.Position.X);

            // Picking unreplaced item 2's right endpoint (50, 0) still resolves to item 0's right endpoint (10, 0).
            Run(session, P(50, 0), "X");
            Assert.False(session.IsRunning);
            Near(10.0, insert.Position.X);
            Near(0.0, insert.Position.Y);
        }

        [Fact]
        public void Nit35_ArrayEditKeyPoint_RefusesReplacedItemVisibleGeometryAndOldLocation()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "3", "1", "S", "20", "10", "X");
            DxfBlockReference insert = TheArray(document);
            string arrHandle = insert.Handle;

            // Replace item 1 ((20, 0)-(30, 0), base (25, 0)) with vertical line (25, 0)-(25, 6).
            Start(document, "LINE", P(-30, 0), P(-30, 6), Enter);
            DxfLine repLine = All<DxfLine>(document.ModelSpace).Single();
            Start(
                document,
                "ARRAYEDIT",
                new[] { arrHandle },
                "REP",
                new[] { repLine.Handle },
                Enter,
                P(-30, 0),
                P(25, 0),
                Enter,
                "X"
            );

            CadCommandSession session = Start(document, "ARRAYEDIT", new[] { arrHandle }, "B", "K");
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            // Picking where item 1's old source line used to be ((20, 0)) finds no constraint point and stays in Key point.
            int before = session.History.Count;
            Run(session, P(20, 0));
            Assert.Contains("No valid constraint point found.", session.History.Skip(before));
            Assert.Equal("Specify a key point on a source object as the base point:", session.PromptText);

            // Picking replaced item 1's visible top endpoint ((25, 6)) is refused as non-source and returns to Base point prompt.
            before = session.History.Count;
            Run(session, P(25, 6));
            Assert.Contains(
                "A key point on the source object of the array must be specified.",
                session.History.Skip(before)
            );
            Assert.Equal("Specify base point or [Key point] :", session.PromptText);

            // Picking replaced item 1's visible bottom endpoint ((25, 0), overlapping old midpoint) is also refused as non-source.
            Run(session, "K");
            before = session.History.Count;
            Run(session, P(25, 0));
            Assert.Contains(
                "A key point on the source object of the array must be specified.",
                session.History.Skip(before)
            );
            Assert.Equal("Specify base point or [Key point] :", session.PromptText);

            // Retrying Key point on unreplaced item 2's right endpoint (50, 0) succeeds and rebases to (10, 0).
            Run(session, "K", P(50, 0), "X");
            Assert.False(session.IsRunning);
            Near(10.0, insert.Position.X);
            Near(0.0, insert.Position.Y);

            // Even if item 0 itself is replaced, picking replaced item 0 is refused while unreplaced item 2 still rebases to item 0's frame.
            Start(document, "LINE", P(-40, 0), P(-40, 6), Enter);
            DxfLine repLine0 = All<DxfLine>(document.ModelSpace).Single();
            Start(
                document,
                "ARRAYEDIT",
                new[] { arrHandle },
                "REP",
                new[] { repLine0.Handle },
                Enter,
                P(-40, 0),
                P(5, 0),
                Enter,
                "X"
            );

            CadCommandSession session2 = Start(document, "ARRAYEDIT", new[] { arrHandle }, "B", "K");
            before = session2.History.Count;
            Run(session2, P(10, 6));
            Assert.Contains(
                "A key point on the source object of the array must be specified.",
                session2.History.Skip(before)
            );
            Assert.Equal("Specify base point or [Key point] :", session2.PromptText);

            Run(session2, "K", P(40, 0), "X");
            Assert.False(session2.IsRunning);
            Near(0.0, insert.Position.X);
            Near(0.0, insert.Position.Y);
        }

        [Fact]
        public void Nit35_ArrayEditKeyPoint_RefusesAPickOnAReplacementWithNoKeyPoint()
        {
            CadDocument document = WithLine(0, 0, 10, 0, out string line);
            Start(document, "ARRAYRECT", new[] { line }, Enter, "AS", "Y", "COU", "3", "1", "S", "20", "10", "X");
            DxfBlockReference insert = TheArray(document);
            string arrHandle = insert.Handle;

            // Replace item 1 with an ellipse centred (25, 0), half axes 4 and 3: an ellipse has no key point.
            Start(document, "ELLIPSE", "C", P(-30, 0), P(-26, 0), P(-30, 3));
            DxfEllipse ellipse = All<DxfEllipse>(document.ModelSpace).Single();
            Start(
                document,
                "ARRAYEDIT",
                new[] { arrHandle },
                "REP",
                new[] { ellipse.Handle },
                Enter,
                P(-30, 0),
                P(25, 0),
                Enter,
                "X"
            );

            CadCommandSession session = Start(document, "ARRAYEDIT", new[] { arrHandle }, "B", "K");
            int before = session.History.Count;
            Run(session, P(25, 3));
            Assert.Contains(
                "A key point on the source object of the array must be specified.",
                session.History.Skip(before)
            );
            Assert.Equal("Specify base point or [Key point] :", session.PromptText);
        }
    }
}
