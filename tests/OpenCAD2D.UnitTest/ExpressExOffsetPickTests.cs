using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>EXOFFSET's Shift and Ctrl picks and the duplicates it deletes, as AutoCAD 2021.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void ExOffset_ShiftPickGoesOnFromTheCopy()
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 100, 0));
            CadCommandSession session = Session(document);
            Run(session, "EXOFFSET", "5", new[] { line.Handle }, Enter);

            Assert.Contains(
                "Hold Shift at the side to offset on from the copy, Ctrl to erase the object offset.",
                session.History
            );
            Assert.True(session.Feed(new GeoPoint2(50, 10), true, false));
            Assert.Equal("Side to offset or [Multiple/Options/Undo]:", session.PromptText);
            Assert.True(session.Feed(new GeoPoint2(50, 20), false, false));
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { 0.0, 5.0, 10.0 }, OffsetHeights(document));
        }

        [Fact]
        public void ExOffset_CtrlPickErasesTheSource_AndUndoBringsItBack()
        {
            CadDocument document = Blank();
            DxfLine line = Add(document, Line(0, 0, 100, 0));
            CadCommandSession session = Session(document);
            Run(session, "EXOFFSET", "5", new[] { line.Handle }, Enter);

            Assert.True(session.Feed(new GeoPoint2(50, 10), false, true));
            Run(session, Enter);

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { 5.0 }, OffsetHeights(document));
            Assert.True(document.Undo());
            Assert.Equal(new[] { 0.0 }, OffsetHeights(document));
            Assert.True(document.Redo());
            Assert.Equal(new[] { 5.0 }, OffsetHeights(document));
        }

        [Fact]
        public void ExOffset_DeletesACopyThatLiesOnOneItMade_ButNotOneOfAnotherLayer()
        {
            CadDocument document = Blank();
            DxfLine low = Add(document, Line(0, 0, 100, 0));
            DxfLine high = Add(document, Line(100, 10, 0, 10));
            CadCommandSession session = Session(document);

            Run(session, "EXOFFSET", "5", new[] { low.Handle, high.Handle }, Enter, "50,5", "50,5", Enter);

            Assert.Contains("1 duplicate(s) deleted.", session.History);
            Assert.Equal(new[] { 0.0, 5.0, 10.0 }, OffsetHeights(document));
            Assert.True(document.Undo());
            Assert.Equal(new[] { 0.0, 10.0 }, OffsetHeights(document));

            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "B" });
            document.Database.ModelSpace.OfType<DxfLine>().Last().Layer = "B";
            Run(session, "EXOFFSET", "5", new[] { low.Handle, high.Handle }, Enter, "50,5", "50,5", Enter);

            Assert.Equal(new[] { 0.0, 5.0, 5.0, 10.0 }, OffsetHeights(document));
            AssertReopens(document);
        }
    }
}
