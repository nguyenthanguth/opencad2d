using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>EXOFFSET, the Express Tools command: several curves offset, with Multiple, Options and Undo.</summary>
    public partial class ExpressToolsTests
    {
        private static double[] OffsetHeights(CadDocument document) =>
            All<DxfLine>(document.ModelSpace).Select(l => l.StartPoint.Y).OrderBy(y => y).ToArray();

        [Fact]
        public void ExOffset_AsksASideForEachCurveSelected_OneUndoStep()
        {
            CadDocument document = Blank();
            DxfLine low = Add(document, Line(0, 0, 100, 0));
            DxfLine high = Add(document, Line(0, 50, 100, 50));
            CadCommandSession session = Session(document);

            Run(session, "EXOFFSET");
            Assert.Contains("Settings: Distance = Through,  Layer = SOURCE, Gaptype = Normal", session.History);
            Assert.Equal("Specify offset distance or [Through] <Through>:", session.PromptText);
            Run(session, "5");
            Run(session, new[] { low.Handle, high.Handle }, Enter);
            Assert.Equal("Side to offset or [Multiple/Options/Undo]:", session.PromptText);
            Run(session, "50,10", "50,40", Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { 0.0, 5.0, 45.0, 50.0 }, OffsetHeights(document));
            Assert.Equal("EXOFFSET", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(new[] { 0.0, 50.0 }, OffsetHeights(document));
            AssertReopens(document);
        }

        [Fact]
        public void ExOffset_Multiple_Undo_AndOptionsTheLayer()
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 100, 0));
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "B" });
            CadCommandSession session = Session(document);
            Run(session, "CLAYER", "B");

            Run(
                session,
                "EXOFFSET",
                "5",
                new[] { line.Handle },
                Enter,
                "M",
                "50,10",
                "50,20",
                "U",
                Enter,
                "O",
                "L",
                "C",
                Enter
            );
            Assert.Equal(new[] { 0.0, 5.0 }, OffsetHeights(document));
            Run(session, new[] { line.Handle }, Enter, "50,-10", Enter);

            Assert.Equal(new[] { -5.0, 0.0, 5.0 }, OffsetHeights(document));
            Assert.Equal("B", All<DxfLine>(document.ModelSpace).Single(l => l.StartPoint.Y < 0).Layer);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void ExOffset_Through_FromLisp_AndEsc()
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 100, 0));
            CadCommandSession session = Session(document);

            Run(session, "(command \"EXOFFSET\" \"T\" (ssget \"X\") \"\" \"50,7\" \"\")");
            Assert.Equal(new[] { 0.0, 7.0 }, OffsetHeights(document));
            Run(session, "EXOFFSET", Enter, new[] { line.Handle }, Enter, Esc);
            Assert.False(session.IsRunning);
        }
    }
}
