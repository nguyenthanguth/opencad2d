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
        }

        [Fact]
        public void Row35_ArrayTypedPolar_NegativeStepWithNegativeFillOrAngdir1_RotatesInFillDirection()
        {
            CadDocument doc = Blank();
            doc.Database.Angdir = true;
            DxfLine seed = AddLine(doc, 10.0, 0.0, 20.0, 0.0);
            CadCommandSession session = Start(doc);

            // ANGDIR=1: fill=180 means -180 deg (CW). Second item must be at -30 deg (y < 0), not +30 deg.
            Run(session, "-ARRAY", new[] { seed.Handle }, Enter, "P", "0,0", Enter, "180", "30", "Y");
            var lines = All<DxfLine>(doc.ModelSpace);
            Assert.Equal(7, lines.Count);
            Assert.True(lines[1].StartPoint.Y < 0.0, "Expected CW rotation (Y < 0), got Y=" + lines[1].StartPoint.Y);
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
