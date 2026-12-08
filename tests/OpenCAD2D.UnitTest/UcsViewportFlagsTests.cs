using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// UCSVP and UCSFOLLOW kept per viewport in the drawing, matching AutoCAD 2021:
    /// model space tiled viewports (<c>*Active</c> VPORT group 65 and group 71 bit 8),
    /// layout sheet viewports (id 1) and floating layout viewports (VIEWPORT group 71 and group 90 bit 8),
    /// saved and read across DXF round-trips, with SETVAR one undo step where UCSFOLLOW marks the drawing modified and UCSVP alone does not.
    /// </summary>
    public sealed class UcsViewportFlagsTests
    {
        [Fact]
        public void UcsVpAndUcsFollow_AreStoredInDrawing_AndOnlyUcsFollowMarksModified()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadSystemVariable ucsvp = session.Registry.FindVariable("UCSVP");
            CadSystemVariable ucsfollow = session.Registry.FindVariable("UCSFOLLOW");

            Assert.Equal(CadVariableStorage.Drawing, ucsvp.Storage);
            Assert.Equal(CadVariableStorage.Drawing, ucsfollow.Storage);
            Assert.True(ucsvp.IsInDrawing);
            Assert.True(ucsfollow.IsInDrawing);

            Assert.False(document.IsModified);
            Run(session, "SETVAR", "UCSVP", "0");
            Assert.False(document.Ucs.SaveWithViewport);
            Assert.False(document.IsModified);
            Assert.Equal("SETVAR", document.NextUndo.Name);

            Run(session, "SETVAR", "UCSFOLLOW", "1");
            Assert.True(document.Ucs.FollowToPlan);
            Assert.True(document.IsModified);
            Assert.Equal("SETVAR", document.NextUndo.Name);

            Run(session, "U");
            Assert.False(document.Ucs.FollowToPlan);
            Assert.False(document.Ucs.SaveWithViewport);

            Run(session, "U");
            Assert.True(document.Ucs.SaveWithViewport);
            Assert.False(document.CanUndo);
        }

        [Fact]
        public void UcsVpAndUcsFollow_AreIndependentPerModelTile_AndRoundTripThroughDxf()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "opencad2d-ucsvp-tiles-" + Guid.NewGuid().ToString("N") + ".dxf"
            );

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);

                // Split model space into two vertical tiles (tile 2 current, tile 3 other).
                Run(session, "-VPORTS", "2", "V");
                Assert.Equal(2, document.TiledViewports.Tiles.Count);
                int firstTileId = document.TiledViewports.Current.Id;
                int otherTileId = document.TiledViewports.Tiles[1].Id;

                Run(session, "SETVAR", "UCSVP", "0");
                Run(session, "SETVAR", "UCSFOLLOW", "1");
                Assert.False(document.Ucs.SaveWithViewport);
                Assert.True(document.Ucs.FollowToPlan);

                // Switch to the other tile: it keeps its own defaults (UCSVP=1, UCSFOLLOW=0).
                Assert.True(document.TiledViewports.MakeCurrent(otherTileId));
                Assert.True(document.Ucs.SaveWithViewport);
                Assert.False(document.Ucs.FollowToPlan);

                // Undo from the other tile reverts the first tile's UCSFOLLOW without touching the other tile.
                Run(session, "U");
                Assert.True(document.Ucs.SaveWithViewport);
                Assert.False(document.Ucs.FollowToPlan);
                Assert.True(document.TiledViewports.MakeCurrent(firstTileId));
                Assert.False(document.Ucs.SaveWithViewport);
                Assert.False(document.Ucs.FollowToPlan);

                // Redo puts UCSFOLLOW=1 back on the first tile, then save and reopen.
                Assert.True(document.Redo());
                Assert.False(document.Ucs.SaveWithViewport);
                Assert.True(document.Ucs.FollowToPlan);

                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                Assert.Equal(2, reopened.TiledViewports.Tiles.Count);
                Assert.False(reopened.Ucs.SaveWithViewport);
                Assert.True(reopened.Ucs.FollowToPlan);

                int reopenedOther = reopened.TiledViewports.Tiles[1].Id;
                Assert.True(reopened.TiledViewports.MakeCurrent(reopenedOther));
                Assert.True(reopened.Ucs.SaveWithViewport);
                Assert.False(reopened.Ucs.FollowToPlan);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void UcsVpAndUcsFollow_AreIndependentPerLayoutViewportAndPaperSpace_AndRoundTripThroughDxf()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "opencad2d-ucsvp-layout-" + Guid.NewGuid().ToString("N") + ".dxf"
            );

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                CadSpace layout = document.Spaces.Single(s => !s.IsModel);
                document.CurrentSpace = layout;

                // Create two floating viewports on Layout1.
                Run(session, "MVIEW", P(0, 0), P(50, 50));
                Run(session, "MVIEW", P(60, 0), P(110, 50));
                DxfViewport[] viewports = layout.Layout.GetViewports().Where(v => v.Number > 1).ToArray();
                Assert.Equal(2, viewports.Length);
                DxfViewport vp1 = viewports[0];
                DxfViewport vp2 = viewports[1];

                // Paper space (id 1) starts at UCSVP=1, UCSFOLLOW=0 and changes independently.
                Assert.True(document.Ucs.SaveWithViewport);
                Assert.False(document.Ucs.FollowToPlan);
                Run(session, "SETVAR", "UCSVP", "0");
                Run(session, "SETVAR", "UCSFOLLOW", "1");
                Assert.False(document.Ucs.SaveWithViewport);
                Assert.True(document.Ucs.FollowToPlan);

                // Enter viewport 1: starts at UCSVP=1, UCSFOLLOW=0 (independent of paper space).
                document.EnterViewport(vp1.Handle);
                Assert.True(document.Ucs.SaveWithViewport);
                Assert.False(document.Ucs.FollowToPlan);

                Run(session, "SETVAR", "UCSVP", "0");
                Run(session, "SETVAR", "UCSFOLLOW", "1");
                Assert.False(vp1.UcsPerViewport);
                Assert.True(vp1.UcsFollowModeOn);
                Assert.True(vp2.UcsPerViewport);
                Assert.False(vp2.UcsFollowModeOn);

                // Enter viewport 2: untouched.
                document.LeaveViewport();
                document.EnterViewport(vp2.Handle);
                Assert.True(document.Ucs.SaveWithViewport);
                Assert.False(document.Ucs.FollowToPlan);

                // Save and reopen: DXF groups 71 and 90 bit 8 preserve every viewport's flags.
                document.LeaveViewport();
                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                CadSpace reopenedLayout = reopened.Spaces.Single(s => !s.IsModel);
                reopened.CurrentSpace = reopenedLayout;

                // Paper space sheet viewport (id 1) preserved UCSVP=0, UCSFOLLOW=1.
                Assert.False(reopened.Ucs.SaveWithViewport);
                Assert.True(reopened.Ucs.FollowToPlan);

                DxfViewport[] reopenedVps = reopenedLayout
                    .Layout.GetViewports()
                    .Where(v => v.Number > 1)
                    .OrderBy(v => v.CenterPoint.X)
                    .ToArray();
                Assert.Equal(2, reopenedVps.Length);

                reopened.EnterViewport(reopenedVps[0].Handle);
                Assert.False(reopened.Ucs.SaveWithViewport);
                Assert.True(reopened.Ucs.FollowToPlan);

                reopened.LeaveViewport();
                reopened.EnterViewport(reopenedVps[1].Handle);
                Assert.True(reopened.Ucs.SaveWithViewport);
                Assert.False(reopened.Ucs.FollowToPlan);
            }
            finally
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }

        [Fact]
        public void Mview_CopiesUcsFollowFromActiveModelTile_AndKeepsUcsVpOn()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadSpace layout = document.Spaces.Single(s => !s.IsModel);

            // Case A: Paper space UCSFOLLOW=1, model space UCSFOLLOW=0 -> MVIEW viewport starts with UCSFOLLOW=0, UCSVP=1.
            document.CurrentSpace = layout;
            Run(session, "SETVAR", "UCSFOLLOW", "1");
            Run(session, "MVIEW", P(0, 0), P(40, 40));
            DxfViewport vpA = layout.Layout.GetViewports().Single(v => v.Number > 1);
            Assert.False(vpA.UcsFollowModeOn);
            Assert.True(vpA.UcsPerViewport);

            // Case B: Model space UCSFOLLOW=1, UCSVP=0 -> MVIEW viewport copies UCSFOLLOW=1 from model space, UCSVP stays 1.
            document.CurrentSpace = document.ModelSpace;
            Run(session, "SETVAR", "UCSFOLLOW", "1");
            Run(session, "SETVAR", "UCSVP", "0");
            document.CurrentSpace = layout;
            Run(session, "SETVAR", "UCSFOLLOW", "0");
            Run(session, "MVIEW", P(50, 0), P(90, 40));
            DxfViewport vpB = layout.Layout.GetViewports().Where(v => v.Number > 1).OrderBy(v => v.Number).Last();
            Assert.True(vpB.UcsFollowModeOn);
            Assert.True(vpB.UcsPerViewport);

            // Case C: Split model space (tile 2 active, tile 3 inactive): inactive tile has UCSFOLLOW=1, active tile has UCSFOLLOW=0 -> MVIEW copies active tile (0).
            document.CurrentSpace = document.ModelSpace;
            Run(session, "-VPORTS", "2", "V");
            Run(session, "SETVAR", "UCSFOLLOW", "0");
            Assert.True(document.TiledViewports.Tiles[1].UcsFollowModeOn);
            Assert.False(document.TiledViewports.Current.UcsFollowModeOn);

            document.CurrentSpace = layout;
            Run(session, "MVIEW", P(100, 0), P(140, 40));
            DxfViewport vpC = layout.Layout.GetViewports().Where(v => v.Number > 1).OrderBy(v => v.Number).Last();
            Assert.False(vpC.UcsFollowModeOn);
            Assert.True(vpC.UcsPerViewport);
        }

        [Fact]
        public void CancelGroup_AddingLayoutSheetViewport_LeavesNoViewport1_AndRestoresViewsAndSessionVariables()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadSpace layout = document.Spaces.Single(s => !s.IsModel);
            document.CurrentSpace = layout;
            Assert.Empty(layout.Layout.GetViewports());

            int ucsChanged = 0;
            document.Ucs.Changed += (_, __) => ucsChanged++;

            // A cancelled group that added paper-space viewport 1 via UCSICON (and also changed UCSFOLLOW and PICKADD)
            // must leave no viewport 1 behind, restore PICKADD, and not double-replay the UCSICON record.
            document.BeginGroup("cancel-sheet-viewport");
            document.Ucs.ChangeIconOn(false);
            Assert.Single(layout.Layout.GetViewports());
            document.Ucs.ChangeFollowToPlan(true);
            Run(session, "PICKADD", "0");
            Assert.Equal(0, document.PickAdd);
            ucsChanged = 0;

            document.CancelGroup();

            Assert.Empty(layout.Layout.GetViewports());
            Assert.True(document.Ucs.IconOn);
            Assert.False(document.Ucs.FollowToPlan);
            Assert.Equal(2, document.PickAdd);
            Assert.False(document.IsModified);
            Assert.Equal(1, ucsChanged);

            // A cancelled group that changed only a space view, ZOOM Previous list, and a session variable
            // puts all three back without reloading the drawing.
            document.CurrentSpace = document.ModelSpace;
            var view = new CadView(800, 600);
            session.View = view;
            Run(session, "ZOOM", "W", "-200,-200", "200,200");
            DisplayBox earlier = view.VisibleBox;
            Run(session, "ZOOM", "W", "-100,-100", "100,100");
            DisplayBox before = view.VisibleBox;
            DxfDatabase databaseBefore = document.Database;

            document.BeginGroup("cancel-view-and-pickadd");
            view.ZoomTo(new DisplayBox(0, 0, 20, 20), 0.0);
            document.RecordSpaceView(document.ModelSpace, view, before, "ZOOM", false);
            Run(session, "PICKADD", "0");
            Assert.Equal(0, document.PickAdd);
            Assert.NotEqual(before.Width, view.VisibleBox.Width);

            document.CancelGroup();

            Assert.Same(databaseBefore, document.Database);
            Assert.Equal(2, document.PickAdd);
            Assert.Equal(before.MinX, view.VisibleBox.MinX, 4);
            Assert.Equal(before.MaxX, view.VisibleBox.MaxX, 4);
            Assert.Equal(before.MinY, view.VisibleBox.MinY, 4);
            Assert.Equal(before.MaxY, view.VisibleBox.MaxY, 4);

            // ZOOM Previous still returns to 'earlier', not 'before' (the cancelled group's entry was removed).
            Run(session, "ZOOM", "P");
            Assert.Equal(earlier.MinX, view.VisibleBox.MinX, 4);
            Assert.Equal(earlier.MaxX, view.VisibleBox.MaxX, 4);
            Assert.Equal(earlier.MinY, view.VisibleBox.MinY, 4);
            Assert.Equal(earlier.MaxY, view.VisibleBox.MaxY, 4);
        }
    }
}
