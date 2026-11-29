using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The items the review of layers, layouts, views and output left parked (P5).</summary>
    public sealed class ParkedP5CoreTests
    {
        // ----- Views saved in a layout, when the layout that holds *Paper_Space is deleted -----

        [Fact]
        public void DeletingTheLayoutThatHoldsPaperSpace_LeavesItsViewsInNoLayout_AndKeepsTheNextLayoutsViewsInIt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYOUT", "N", "Layout2");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout1");
            Run(session, "-VIEW", "S", "OfOne");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout2");
            Run(session, "-VIEW", "S", "OfTwo");
            Assert.Equal("Layout1", document.Database.ViewTable["OfOne"].Layout.LayoutName);
            Assert.Equal("Layout2", document.Database.ViewTable["OfTwo"].Layout.LayoutName);

            Run(session, "-LAYOUT", "D", "Layout1");

            // As AutoCAD 2021 leaves them (probed in accoreconsole): a view of the deleted layout stays, in no layout; the view of
            // the layout that remains is still in it.
            Assert.Equal("Layout2", Assert.Single(document.Spaces, s => !s.IsModel).Name);
            Assert.Null(document.Database.ViewTable["OfOne"].Layout);
            Assert.Equal("Layout2", document.Database.ViewTable["OfTwo"].Layout?.LayoutName);
        }

        [Fact]
        public void DeletingALayoutThatDoesNotHoldPaperSpace_LeavesItsViewsInNoLayout()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-LAYOUT", "N", "Layout2");
            document.CurrentSpace = document.Spaces.Single(s => s.Name == "Layout2");
            Run(session, "-VIEW", "S", "OfTwo");

            Run(session, "-LAYOUT", "D", "Layout2");

            Assert.Null(document.Database.ViewTable["OfTwo"].Layout);
            Assert.Equal("Layout1", document.CurrentSpace.Name);
            Assert.Null(document.ActiveViewport);
        }

        // ----- LAYWALK: a delete that took the command's group back -----

        [Fact]
        public void LaywalkPurge_WhereTheGroupWasTakenBack_PurgesNothing_AndSaysWhy()
        {
            CadDocument document = Blank();

            foreach (string name in new[] { "B", "C" })
            {
                Assert.True(CadLayerEditor.Add(document, name).Succeeded);
            }

            var request = new CadLayerWalkRequest(document);
            document.BeginGroup("LAYWALK");

            // An edit of the walk's group fails: the drawing is read back as it was before the group, and every edit after is refused.
            CadEditResult failed = document.ApplyEdit("LAYER", null, _ =>
                throw new InvalidOperationException("The edit failed.")
            );
            Assert.False(failed.Succeeded);
            Assert.True(document.IsGroupTakenBack);

            IReadOnlyList<string> purged = request.Purge(new[] { "B", "C" });
            document.EndGroup();

            Assert.Empty(purged);
            Assert.False(string.IsNullOrEmpty(request.Message));
            Assert.True(document.Database.LayerTable.Has("B"));
            Assert.True(document.Database.LayerTable.Has("C"));
        }
    }
}
