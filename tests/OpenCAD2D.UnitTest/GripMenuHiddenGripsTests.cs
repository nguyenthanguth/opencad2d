using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The hover menu of a grip that is not shown (fix3-fb3a, CMD-22): with GRIPS 0 or on a locked layer no grip is shown, so no
    /// menu is listed and no item starts; with GRIPS 1 a revision cloud's corners keep their menu whatever place they stand
    /// in the list of grips shown (the grips of its sides, left out, keep their numbers, so the corners are 0, 2, 4 and 6 of
    /// the cloud of a rectangle 60 by 40, and the menus of 4 and 6 were empty).
    /// </summary>
    public sealed class GripMenuHiddenGripsTests
    {
        private static string Texts(IReadOnlyList<CadGripMenuItem> items) =>
            string.Join(",", items.Select(i => i.Text));

        [Fact]
        public void ARevisionCloudWithGripsOne_ListsTheVertexMenuAtEachOfItsFourCorners()
        {
            CadDocument document = Blank();
            CadCommandSession setup = Session(document);
            Run(setup, "REVCLOUDARCVARIANCE", "0", "REVCLOUDAPPROXARCLEN", "10");
            Run(setup, "REVCLOUD", P(0, 0), P(60, 40));
            DxfPolyline cloud = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            document.Grips = 1;

            IReadOnlyList<CadGrip> shown = CadGrips.Shown(document, cloud);
            Assert.Equal(new[] { 0, 2, 4, 6 }, shown.Select(g => g.Index).ToArray());

            foreach (CadGrip grip in shown)
            {
                Assert.Equal(
                    "Stretch Vertex,Add Vertex,Remove Vertex",
                    Texts(CadGripMenus.Of(document, cloud.Handle, grip.Index))
                );
            }

            // The sides' grips are not shown with GRIPS 1: they have no menu.
            Assert.Empty(CadGripMenus.Of(document, cloud.Handle, 1));
        }

        [Fact]
        public void AGripOfALineOnALockedLayer_HasNoMenu_AndStartsNothing()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);

            Assert.Empty(CadGrips.Shown(document, Entity<DxfLine>(document, "A8")));
            Assert.Empty(CadGripMenus.Of(document, "A8", 0));
            Assert.False(session.StartGripAction("A8", 0, CadGripAction.Lengthen));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void WithGripsZero_NoGripHasAMenu_AndNoItemStarts()
        {
            CadDocument document = Plan();
            document.Grips = 0;
            CadCommandSession session = Session(document);

            Assert.Empty(CadGripMenus.Of(document, "A1", 0));
            Assert.Empty(CadGripMenus.Of(document, "A5", 0));
            Assert.False(session.StartGripAction("A1", 0, CadGripAction.Lengthen));
            Assert.False(session.StartGripAction("A5", 0, CadGripAction.StretchVertex));
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void WithGripsTwo_TheMenusOfALineAndAPolylineAreListedAsBefore()
        {
            CadDocument document = Plan();

            Assert.Equal("Stretch,Lengthen", Texts(CadGripMenus.Of(document, "A1", 0)));
            Assert.Equal("Stretch Vertex,Add Vertex,Remove Vertex", Texts(CadGripMenus.Of(document, "A5", 0)));
        }
    }
}
