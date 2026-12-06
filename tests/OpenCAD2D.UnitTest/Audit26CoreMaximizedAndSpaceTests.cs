using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>Regression tests for audit26 findings #1, #2, #14, and #15 (VPMAX cache/rebind and active paper space).</summary>
    public sealed class Audit26CoreMaximizedAndSpaceTests
    {
        private static (CadDocument doc, CadCommandSession session, string vp) LayoutWithViewport()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            doc.CurrentSpace = doc.Spaces[1];
            Run(session, "MV", P(10, 10), P(210, 110));
            string vp = All<DxfViewport>(doc.CurrentSpace).Last().Handle;
            return (doc, session, vp);
        }

        // Audit26 #1: FlushPendingGroupMaximized skipped when next query runs inside a new BeginGroup.
        [Fact]
        public void MaximizedViewport_CommittedInGroup_IsStillResolvedInsideSubsequentGroup()
        {
            (CadDocument doc, CadCommandSession _, string vp) = LayoutWithViewport();
            var box = new DisplayBox(0, 0, 400, 240);

            // S0: VPMAX in group, queried at depth 0 so S0 is indexed.
            doc.BeginGroup("VPMAX");
            Assert.True(doc.MaximizeViewport(vp, box).Succeeded);
            doc.EndGroup();
            Assert.True(doc.IsViewportMaximized);

            // S1: VPMIN in group, queried at depth 0 so S1 is indexed.
            doc.BeginGroup("VPMIN");
            Assert.True(doc.MinimizeViewport().Succeeded);
            doc.EndGroup();
            Assert.False(doc.IsViewportMaximized);

            // S2: VPMAX in group, NOT queried at depth 0 before the next group begins.
            doc.BeginGroup("VPMAX");
            Assert.True(doc.MaximizeViewport(vp, box).Succeeded);
            doc.EndGroup();

            // Next command opens a group and queries / minimizes while _groupDepth == 1.
            doc.BeginGroup("CMD");
            Assert.True(doc.IsViewportMaximized);
            Assert.Equal(vp, doc.MaximizedViewportHandle);
            Assert.True(doc.MinimizeViewport().Succeeded);
            doc.EndGroup();
            Assert.False(doc.IsViewportMaximized);
        }

        // Audit26 #2: Maximized viewport state survives -LAYOUT Rename and -LAYOUT Delete + UNDO.
        [Fact]
        public void MaximizedViewport_SurvivesLayoutRenameAndDeleteUndo()
        {
            (CadDocument doc, CadCommandSession session, string vp) = LayoutWithViewport();
            var box = new DisplayBox(0, 0, 400, 240);
            Assert.True(doc.MaximizeViewport(vp, box).Succeeded);
            Assert.True(doc.IsViewportMaximized);

            // Rename Layout1 -> Sheet1 replaces the CadSpace instance.
            Run(session, "-LAYOUT", "Rename", "Layout1", "Sheet1");
            Assert.Equal("Sheet1", doc.CurrentSpace.Name);
            Assert.True(doc.IsViewportMaximized);
            Assert.Equal(vp, doc.MaximizedViewportHandle);

            // Add a second layout so Sheet1 can be deleted, then delete Sheet1 and UNDO.
            Run(session, "-LAYOUT", "New", "Layout2");
            Run(session, "-LAYOUT", "Delete", "Sheet1");
            Assert.True(doc.Undo());
            CadSpace restored = doc.Spaces.Single(s => !s.IsModel && s.Name == "Sheet1");
            doc.CurrentSpace = restored;
            Assert.True(doc.IsViewportMaximized);
            Assert.Equal(vp, doc.MaximizedViewportHandle);
            Assert.True(doc.MinimizeViewport().Succeeded);
            Assert.False(doc.IsViewportMaximized);
        }

        // Audit26 #14: Cancelled or undone+forgotten VPMAX must not resurrect stale space.Maximized.
        [Fact]
        public void MaximizedViewport_CancelledOrForgottenOnSameFrame_DoesNotResurrect()
        {
            (CadDocument doc, CadCommandSession session, string vp) = LayoutWithViewport();
            DxfViewport viewport = Entity<DxfViewport>(doc, vp);
            var sameFrame = new DisplayBox(
                viewport.CenterPoint.X - viewport.Width / 2.0,
                viewport.CenterPoint.Y - viewport.Height / 2.0,
                viewport.CenterPoint.X + viewport.Width / 2.0,
                viewport.CenterPoint.Y + viewport.Height / 2.0
            );

            // CancelGroup after VPMAX on the same frame dimensions.
            doc.BeginGroup("VPMAX");
            Assert.True(doc.MaximizeViewport(vp, sameFrame).Succeeded);
            doc.CancelGroup();
            Assert.False(doc.IsViewportMaximized);

            // VPMAX -> Undo -> unrelated edit (ForgetRedo) on the same frame dimensions.
            Assert.True(doc.MaximizeViewport(vp, sameFrame).Succeeded);
            Assert.True(doc.IsViewportMaximized);
            Assert.True(doc.Undo());
            Assert.False(doc.IsViewportMaximized);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Assert.False(doc.IsViewportMaximized);
        }

        // Audit26 #15: ActivePaperSpace stays on renamed layout when renamed while in Model space.
        [Fact]
        public void ActivePaperSpace_TracksRenamedLayoutWhileInModelSpace()
        {
            CadDocument doc = Blank();
            CadCommandSession session = Session(doc);
            Run(session, "-LAYOUT", "New", "Layout2");
            CadSpace layout1 = doc.Spaces.Single(s => !s.IsModel && s.Name == "Layout1");
            doc.CurrentSpace = layout1;
            doc.CurrentSpace = doc.ModelSpace;

            Run(session, "-LAYOUT", "Rename", "Layout1", "Sheet1");

            CadSpace activePaper = doc.ActivePaperSpace();
            Assert.NotNull(activePaper);
            Assert.Equal("Sheet1", activePaper.Name);
        }
    }
}
