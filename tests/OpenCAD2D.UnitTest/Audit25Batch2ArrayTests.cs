using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for audit 25 findings in Array and ArrayEdit commands.
    /// </summary>
    public sealed class Audit25Batch2ArrayTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static DxfLine AddLine(CadDocument doc, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0.0), new GeoPoint3(x2, y2, 0.0));
            doc.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        [Fact]
        public void Row2_PolarArray_359Point5FillAngle_DividesByItemsMinusOne()
        {
            CadDocument doc = Blank();
            DxfLine seed = AddLine(doc, 10.0, 0.0, 20.0, 0.0);
            CadCommandSession session = Start(doc);

            // AutoCAD 2021: -ARRAY P 0,0 6 359.5 Y -> last line at 359.5 deg (step 71.9 deg, not 59.9167 deg).
            Run(session, "-ARRAY", new[] { seed.Handle }, Enter, "P", "0,0", "6", "359.5", "Y");
            var lines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(6, lines.Count);
            DxfLine last = lines.Last();
            double expected = 359.5 * Math.PI / 180.0;
            Near(new GeoPoint3(10.0 * Math.Cos(expected), 10.0 * Math.Sin(expected), 0.0), last.StartPoint, 1E-4);
        }

        [Fact]
        public void Row34_ArrayEdit_PreSelectedNonArray_DoesNotLeakIntoReplaceSelection()
        {
            CadDocument doc = Blank();
            DxfLine seed = AddLine(doc, 0.0, 0.0, 5.0, 0.0);
            DxfLine other = AddLine(doc, 100.0, 0.0, 105.0, 0.0);
            CadCommandSession session = Start(doc);

            Run(session, "ARRAYRECT", new[] { seed.Handle }, Enter, "X");
            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));

            // Pre-select the unrelated line before ARRAYEDIT; REPlace must still prompt for replacement objects.
            doc.Selection.Add(new[] { other.Handle });
            Run(session, "ARRAYEDIT", new[] { arrayInsert.Handle }, "REP");
            Assert.Contains("Select replacement objects", session.PromptText);
            Assert.NotNull(doc.FindEntity(other.Handle));
            session.Escape();

            // Pre-selecting the array itself skips "Select array" and opens ARRAYEDIT options directly.
            doc.Selection.Clear();
            doc.Selection.Add(new[] { arrayInsert.Handle });
            Run(session, "ARRAYEDIT");
            Assert.DoesNotContain("Select array", session.PromptText);
            Assert.Contains("Enter an option", session.PromptText);
            session.Escape();
        }

        [Fact]
        public void Row35_ArrayTypedPolar_RefusesNonPositiveStepAfterAngdirAndAcceptsPositiveStep()
        {
            // (1) ANGDIR=1, fill=180 (-180 deg CW): step 30 (-30 deg after ANGDIR) is refused and asked again;
            // Enter asks again with AutoCAD's refusal; preview Moves checks refused (0 deg / 315 deg) vs accepted (45 deg); -30 succeeds CW.
            CadDocument doc1 = Blank();
            doc1.Database.Angdir = true;
            DxfLine seed1 = AddLine(doc1, 10.0, 0.0, 20.0, 0.0);
            CadCommandSession s1 = Start(doc1);
            Run(s1, "-ARRAY", new[] { seed1.Handle }, Enter, "P", "0,0", Enter, "180", "30");
            Assert.Contains("Value must be positive and nonzero.", s1.History);
            Assert.StartsWith("Angle between items", s1.PromptText);
            Assert.Empty(s1.Prompt.Preview.Moves(P(10.0, 0.0)));
            Assert.Empty(s1.Prompt.Preview.Moves(P(10.0, -10.0)));
            Assert.Equal(4, s1.Prompt.Preview.Moves(P(10.0, 10.0)).Count);
            Run(s1, Enter);
            Assert.Contains("Requires valid numeric angle or second point.", s1.History);
            Assert.StartsWith("Angle between items", s1.PromptText);
            Run(s1, "-30", "Y");
            var lines1 = All<DxfLine>(doc1.ModelSpace);
            Assert.Equal(7, lines1.Count);
            Assert.True(lines1[1].StartPoint.Y < 0.0, "Expected CW rotation (Y < 0), got Y=" + lines1[1].StartPoint.Y);

            // (2) ANGDIR=0, fill=180 (+180 deg CCW): step -30 is refused and asked again; 30 succeeds CCW.
            CadDocument doc2 = Blank();
            DxfLine seed2 = AddLine(doc2, 10.0, 0.0, 20.0, 0.0);
            CadCommandSession s2 = Start(doc2);
            Run(s2, "-ARRAY", new[] { seed2.Handle }, Enter, "P", "0,0", Enter, "180", "-30");
            Assert.Contains("Value must be positive and nonzero.", s2.History);
            Assert.StartsWith("Angle between items", s2.PromptText);
            Run(s2, "30", "Y");
            var lines2 = All<DxfLine>(doc2.ModelSpace);
            Assert.Equal(7, lines2.Count);
            Assert.True(lines2[1].StartPoint.Y > 0.0, "Expected CCW rotation (Y > 0), got Y=" + lines2[1].StartPoint.Y);

            // (3) ANGDIR=0, fill=-180 (-180 deg CW), step 30: accepted and rotates CW.
            CadDocument doc3 = Blank();
            DxfLine seed3 = AddLine(doc3, 10.0, 0.0, 20.0, 0.0);
            CadCommandSession s3 = Start(doc3);
            Run(s3, "-ARRAY", new[] { seed3.Handle }, Enter, "P", "0,0", Enter, "-180", "30", "Y");
            var lines3 = All<DxfLine>(doc3.ModelSpace);
            Assert.Equal(7, lines3.Count);
            Assert.True(lines3[1].StartPoint.Y < 0.0, "Expected CW rotation (Y < 0), got Y=" + lines3[1].StartPoint.Y);

            // (4) Picked point below X axis (10,-10) reads 315 deg CCW regardless of ANGDIR -> One-element array.
            foreach (bool angdir in new[] { false, true })
            {
                CadDocument doc4 = Blank();
                doc4.Database.Angdir = angdir;
                DxfLine seed4 = AddLine(doc4, 10.0, 0.0, 20.0, 0.0);
                CadCommandSession s4 = Start(doc4);
                Run(s4, "-ARRAY", new[] { seed4.Handle }, Enter, "P", "0,0", Enter, "180", P(10.0, -10.0));
                Assert.False(s4.IsRunning);
                Assert.Contains("One-element array, nothing to do.", s4.History);
                Assert.Single(All<DxfLine>(doc4.ModelSpace));
            }
        }

        [Fact]
        public void Row85_ArrayEditReplace_ExcludesPathCurveOfPathArray()
        {
            CadDocument doc = Blank();
            DxfLine item = AddLine(doc, 0.0, 0.0, 2.0, 0.0);
            DxfLine path = AddLine(doc, 0.0, 0.0, 30.0, 0.0);
            var replacement = new DxfCircle(new GeoPoint3(50.0, 50.0, 0.0), new GeoVector3(0.0, 0.0, 1.0), 3.0);
            doc.Database.ModelSpace.AppendEntity(replacement);
            CadCommandSession session = Start(doc);

            Run(session, "ARRAYPATH", new[] { item.Handle }, Enter, P(15.0, 0.0), "AS", "Y", "X");
            DxfBlockReference arrayInsert = Assert.Single(All<DxfBlockReference>(doc.ModelSpace));

            // Select both the replacement circle and the path line: path must be excluded and preserved.
            Run(
                session,
                "ARRAYEDIT",
                new[] { arrayInsert.Handle },
                "REP",
                new[] { replacement.Handle, path.Handle },
                Enter,
                P(50.0, 50.0),
                "S",
                "X"
            );
            DxfEntity pathAfter = doc.FindEntity(path.Handle);
            Assert.NotNull(pathAfter);
            Assert.False(pathAfter.IsErased);
            CadArrays.Record rec = CadArrays.Find(doc.Database, arrayInsert);
            Assert.NotNull(rec);
            Assert.NotNull(CadArrays.ReadArray(doc, rec, out _));
            Assert.IsType<DxfCircle>(Assert.Single(CadArrays.SourcesOf(arrayInsert)));
        }

        [Fact]
        public void Row88_ArrayTypedPolar_FillPromptOverMaxArray_DoesNotAttachPreview()
        {
            CadDocument doc = Blank();
            var handles = new string[10];

            for (int i = 0; i < handles.Length; i++)
            {
                handles[i] = AddLine(doc, 10.0, i, 20.0, i).Handle;
            }

            CadCommandSession session = Start(doc);
            // 10 objects * (20000 - 1) = 199,990 copies > MaxArray (100,000): fill prompt must not attach preview.
            Run(session, "-ARRAY", handles, Enter, "P", "0,0", "20000");
            Assert.Null(session.Prompt.Preview);
            session.Escape();
        }
    }
}
