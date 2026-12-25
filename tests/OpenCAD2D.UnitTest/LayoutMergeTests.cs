using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>LAYOUTMERGE, the Express Tools command: the objects of layouts moved onto one.</summary>
    public partial class ExpressToolsTests
    {
        private static CadSpace Sheet(CadDocument document, string name) => document.Spaces.First(s => s.Name == name);

        [Fact]
        public void LayoutMerge_MovesThePaperObjectsSideBySide_DeletesTheEmptied_OneUndoStep()
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            Run(session, "LAYOUT", "New", "Two");
            DxfLine first = null;
            DxfLine second = null;
            CadSpace one = Sheet(document, "Layout1");
            CadSpace two = Sheet(document, "Two");
            document.ApplyEdit("draw", null, s => s.Append(one, first = Line(0, 0, 100, 0)));
            document.ApplyEdit("draw", null, s => s.Append(two, second = Line(0, 0, 40, 30)));

            Run(session, "LAYOUTMERGE", "Two", "Layout1", Enter);

            Assert.Contains("1 layouts merged.", session.History);
            Assert.DoesNotContain(document.Spaces, s => s.Name == "Two");
            var moved = (DxfLine)document.FindEntity(second.Handle);
            // Past the 100 long line by a quarter of its diagonal, at its height.
            Near(new GeoPoint3(125, 0, 0), moved.StartPoint);
            Near(new GeoPoint3(165, 30, 0), moved.EndPoint);
            Assert.Equal(2, All<DxfLine>(Sheet(document, "Layout1")).Count);
            Assert.Equal("LAYOUTMERGE", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Single(All<DxfLine>(Sheet(document, "Two")));
            Assert.Single(All<DxfLine>(Sheet(document, "Layout1")));
            Assert.True(document.Redo());
            Assert.Equal(2, All<DxfLine>(Sheet(document, "Layout1")).Count);
            AssertReopens(document);
        }

        [Fact]
        public void LayoutMerge_ToANewLayout_KeepingTheOthers_AndRefusingModel()
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            CadSpace one = Sheet(document, "Layout1");
            document.ApplyEdit("draw", null, s => s.Append(one, Line(0, 0, 100, 0)));

            Run(session, "-LAYOUTMERGE", "Layout1", "All", "No");

            Assert.Single(All<DxfLine>(Sheet(document, "All")));
            Assert.Contains(document.Spaces, s => s.Name == "Layout1");
            Run(session, "LAYOUTMERGE", "All", "Model");
            Assert.Contains("Invalid destination layout.", session.History);
            Run(session, "LAYOUTMERGE", Esc);
            Assert.False(session.IsRunning);
        }
    }
}
