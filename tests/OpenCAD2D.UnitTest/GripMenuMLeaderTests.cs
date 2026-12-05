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
    /// The hover menus of a multileader's grips (AutoCAD 2021's <c>acdb24res.dll</c> wording and <c>MLEADEREDIT</c> prompts):
    /// Stretch, Lengthen Landing, Add Leader and Remove Leader on the landing grips, Stretch, Add Leader and Remove Leader on
    /// a leader arrowhead grip, each running as one undo step and supporting Ctrl cycling.
    /// </summary>
    public sealed class GripMenuMLeaderTests
    {
        private static CadDocument WithMLeader(out CadCommandSession session, out string handle)
        {
            CadDocument document = Blank();
            session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "MLEADER", P(0, 100), P(20, 120), "NOTE");
            handle = Assert.Single(All<DxfMLeader>(document.ModelSpace)).Handle;
            return document;
        }

        private static string[] Texts(CadDocument document, string handle, int grip) =>
            CadGripMenus.Of(document, handle, grip).Select(i => i.Text).ToArray();

        [Fact]
        public void MultileaderLandingAndArrowheadGripsOfferAutoCadMenuItems_RemoveGreyedWithOneLeader()
        {
            CadDocument document = WithMLeader(out _, out string handle);
            // Grips: 0 = arrowhead (0,100), 1 = landing (20,120), 2 = landing end (28,120), 3 = content (words).
            Assert.Equal(new[] { "Stretch", "Add Leader", "Remove Leader" }, Texts(document, handle, 0));
            Assert.Equal(
                new[] { "Stretch", "Lengthen Landing", "Add Leader", "Remove Leader" },
                Texts(document, handle, 1)
            );
            Assert.Equal(
                new[] { "Stretch", "Lengthen Landing", "Add Leader", "Remove Leader" },
                Texts(document, handle, 2)
            );
            Assert.Empty(CadGripMenus.Of(document, handle, 3));

            // With only one leader line, Remove Leader is disabled (grey).
            Assert.False(CadGripMenus.Of(document, handle, 0).Single(i => i.Text == "Remove Leader").Enabled);
            Assert.False(CadGripMenus.Of(document, handle, 1).Single(i => i.Text == "Remove Leader").Enabled);
        }

        [Fact]
        public void LengthenLandingFromLandingGripChangesDoglegLengthAndKeepsWordsInPlace_OneUndoStep()
        {
            CadDocument document = WithMLeader(out CadCommandSession session, out string handle);
            DxfMLeader before = Entity<DxfMLeader>(document, handle);
            GeoPoint3 wordsBefore = before.TextLocation;
            GeoPoint3 arrowBefore = before.GetVertex(0, 0);
            double oldDogleg = before.GetDoglegLength(0);
            GeoPoint2 landingBefore = CadGrips.Of(before)[1].Point;
            GeoPoint2 endBefore = CadGrips.Of(before)[2].Point;

            Assert.True(session.StartGripAction(handle, 1, CadGripAction.LengthenLanding));
            Assert.Contains("** LENGTHEN LEADER LANDING **", session.History);
            Assert.Contains("Specify leader landing endpoint", session.PromptText);

            // Drag landing 10 units further left from its current position (lengthening dogleg by 10).
            Run(session, P(landingBefore.X - 10.0, landingBefore.Y));
            Assert.False(session.IsRunning);

            DxfMLeader after = Entity<DxfMLeader>(document, handle);
            Assert.Equal(oldDogleg + 10.0, after.GetDoglegLength(0), 6);
            Near(wordsBefore, after.TextLocation);
            Near(arrowBefore, after.GetVertex(0, 0));
            Assert.Equal(endBefore.X - (oldDogleg + 10.0), after.GetVertex(0, 1).X, 6);

            // One Undo restores dogleg length and landing point.
            Assert.True(document.Undo());
            DxfMLeader undone = Entity<DxfMLeader>(document, handle);
            Assert.Equal(oldDogleg, undone.GetDoglegLength(0), 6);
            Near(wordsBefore, undone.TextLocation);
        }

        [Fact]
        public void LengthenLandingFromLandingEndGripMovesWordsAndKeepsLandingStart_OneUndoStep()
        {
            CadDocument document = WithMLeader(out CadCommandSession session, out string handle);
            DxfMLeader before = Entity<DxfMLeader>(document, handle);
            GeoPoint3 landingBefore = before.GetVertex(0, 1);
            double oldDogleg = before.GetDoglegLength(0);
            GeoPoint2 endBefore = CadGrips.Of(before)[2].Point;

            Assert.True(session.StartGripAction(handle, 2, CadGripAction.LengthenLanding));
            Run(session, P(endBefore.X + 6.0, endBefore.Y));
            Assert.False(session.IsRunning);

            DxfMLeader after = Entity<DxfMLeader>(document, handle);
            Assert.Equal(oldDogleg + 6.0, after.GetDoglegLength(0), 6);
            Near(landingBefore, after.GetVertex(0, 1));

            Assert.True(document.Undo());
            Assert.Equal(oldDogleg, Entity<DxfMLeader>(document, handle).GetDoglegLength(0), 6);
        }

        [Fact]
        public void AddLeaderAndRemoveLeaderWorkAsAutoCad_AndEachIsOneUndoStep()
        {
            CadDocument document = WithMLeader(out CadCommandSession session, out string handle);

            // Add Leader from landing grip -> prompts as AutoCAD, adds leader lines until Enter.
            Assert.True(session.StartGripAction(handle, 1, CadGripAction.AddLeader));
            Assert.Contains("** ADD LEADER **", session.History);
            Assert.Contains("Specify leader arrowhead location", session.PromptText);
            Run(session, P(0, 80));
            Assert.Equal(2, Entity<DxfMLeader>(document, handle).LeaderLineCount);
            Run(session, Enter);
            Assert.False(session.IsRunning);

            // Now Remove Leader is enabled on both arrowhead and landing grips.
            Assert.True(CadGripMenus.Of(document, handle, 0).Single(i => i.Text == "Remove Leader").Enabled);
            Assert.True(CadGripMenus.Of(document, handle, 1).Single(i => i.Text == "Remove Leader").Enabled);

            // Remove Leader from the second arrowhead grip (grip index 1 is second line's arrowhead).
            Assert.True(session.StartGripAction(handle, 1, CadGripAction.RemoveLeader));
            Assert.Contains("** REMOVE LEADER **", session.History);
            Assert.Contains("Pick to remove leader", session.PromptText);
            Run(session, P(0, 80));
            Assert.False(session.IsRunning);
            Assert.Equal(1, Entity<DxfMLeader>(document, handle).LeaderLineCount);

            // One Undo restores the removed leader; a second Undo removes the added leader.
            Assert.True(document.Undo());
            Assert.Equal(2, Entity<DxfMLeader>(document, handle).LeaderLineCount);
            Assert.True(document.Undo());
            Assert.Equal(1, Entity<DxfMLeader>(document, handle).LeaderLineCount);
        }

        [Fact]
        public void CtrlCyclesThroughMultileaderLandingMenuAndEscLeavesDrawingUnchanged()
        {
            CadDocument document = WithMLeader(out CadCommandSession session, out string handle);
            double oldDogleg = Entity<DxfMLeader>(document, handle).GetDoglegLength(0);

            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(handle, 1) }));
            Assert.True(session.CycleGripOption());
            Assert.Contains("** LENGTHEN LEADER LANDING **", session.History);
            Assert.True(session.CycleGripOption());
            Assert.Contains("** ADD LEADER **", session.History);
            Run(session, Esc);
            Assert.False(session.IsRunning);
            Assert.Equal(oldDogleg, Entity<DxfMLeader>(document, handle).GetDoglegLength(0), 6);
            Assert.Equal(1, Entity<DxfMLeader>(document, handle).LeaderLineCount);
        }

        [Fact]
        public void RemoveLeaderMissWritesMessageAndAsksAgain_AndEscLeavesLeadersUnchanged()
        {
            CadDocument document = WithMLeader(out CadCommandSession session, out string handle);

            // Add a second leader line so Remove Leader is enabled on both arrowhead and landing grips.
            Assert.True(session.StartGripAction(handle, 1, CadGripAction.AddLeader));
            Run(session, P(0, 80), Enter);
            Assert.Equal(2, Entity<DxfMLeader>(document, handle).LeaderLineCount);

            // From an arrowhead grip, clicking empty space far from both lines writes "No leader line there." and asks again.
            Assert.True(session.StartGripAction(handle, 0, CadGripAction.RemoveLeader));
            Run(session, P(200, 200));
            Assert.True(session.IsRunning);
            Assert.Contains("No leader line there.", session.History);
            Assert.Contains("Pick to remove leader", session.PromptText);
            Assert.Equal(2, Entity<DxfMLeader>(document, handle).LeaderLineCount);

            // Esc leaves both leader lines as they were, with no extra undo step.
            Run(session, Esc);
            Assert.False(session.IsRunning);
            Assert.Equal(2, Entity<DxfMLeader>(document, handle).LeaderLineCount);

            // From a landing grip, a miss also writes "No leader line there." and asks again; picking a line then removes it.
            Assert.True(session.StartGripAction(handle, 2, CadGripAction.RemoveLeader));
            Run(session, P(200, 200));
            Assert.True(session.IsRunning);
            Assert.Equal(2, Entity<DxfMLeader>(document, handle).LeaderLineCount);
            Run(session, P(0, 80));
            Assert.False(session.IsRunning);
            Assert.Equal(1, Entity<DxfMLeader>(document, handle).LeaderLineCount);
        }
    }
}
