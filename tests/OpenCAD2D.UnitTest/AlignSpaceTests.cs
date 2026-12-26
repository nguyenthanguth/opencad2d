using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>ALIGNSPACE, the Express Tools command: a viewport's view set from points of its model and of the paper.</summary>
    public class AlignSpaceTests
    {
        private static CadDocument Sheet(out CadSpace layout, out DxfViewport viewport)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "align.dxf");
            layout = document.Spaces.First(s => !s.IsModel);
            Assert.True(document.ShowSpace(layout).Succeeded);
            Run(Session(document), "MVIEW", P(20, 20), P(150, 120));
            viewport = layout.Layout.GetViewports().First(v => v.Number != 1 && !v.IsErased);
            return document;
        }

        private static void Shows(DxfViewport viewport, GeoPoint2 model, GeoPoint2 paper)
        {
            GeoPoint2 at = CadViewports.ToPaper(viewport, model);
            Assert.Equal(paper.X, at.X, 6);
            Assert.Equal(paper.Y, at.Y, 6);
        }

        [Fact]
        public void AlignSpace_TwoPoints_PansScalesAndTwists_OneUndoStep()
        {
            CadDocument document = Sheet(out CadSpace layout, out DxfViewport viewport);
            double height = viewport.ViewHeight;
            CadCommandSession session = Session(document);

            Run(session, "ALIGNSPACE");
            Assert.Equal("FIRST alignment point in MODEL space:", session.PromptText);
            Assert.NotNull(document.ActiveViewport);
            Run(session, "1000,500");
            Assert.Equal("SECOND point in MODEL space or <Return> for none:", session.PromptText);
            Run(session, "1100,500");
            Assert.Equal("FIRST alignment point in PAPER space:", session.PromptText);
            Assert.Null(document.ActiveViewport);
            Run(session, "50,50");
            Assert.Equal("SECOND alignment point in PAPER space:", session.PromptText);
            Run(session, "50,70");

            Assert.False(session.IsRunning);
            Assert.NotNull(document.ActiveViewport);
            Assert.Equal(viewport.Height / 0.2, viewport.ViewHeight, 6);
            Assert.Equal(Math.PI / 2, viewport.TwistAngle, 9);
            Shows(viewport, new GeoPoint2(1000, 500), new GeoPoint2(50, 50));
            Shows(viewport, new GeoPoint2(1100, 500), new GeoPoint2(50, 70));
            Assert.Contains("Current zoom factor = 0.2000xp", session.History);
            Assert.Equal("ALIGNSPACE", document.NextUndo.Name);
            Assert.True(document.Undo());
            var back = (DxfViewport)document.FindEntity(viewport.Handle);
            Assert.Equal(height, back.ViewHeight, 6);
            Assert.Equal(0.0, back.TwistAngle, 9);
            AssertReopens(document);
        }

        [Fact]
        public void AlignSpace_OnePoint_PansOnly_AndALockedViewportStaysLocked()
        {
            CadDocument document = Sheet(out CadSpace layout, out DxfViewport viewport);
            document.ApplyEdit(
                "lock",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, viewport.Handle, "Locked") },
                s => viewport.Locked = true
            );
            double height = viewport.ViewHeight;
            CadCommandSession session = Session(document);

            Run(session, "ALIGNSPACE", "1000,500", Enter);
            Assert.Equal("Alignment point in PAPER space:", session.PromptText);
            Run(session, "80,60");

            Assert.Equal(height, viewport.ViewHeight, 9);
            Shows(viewport, new GeoPoint2(1000, 500), new GeoPoint2(80, 60));
            Assert.True(viewport.Locked);
        }

        [Fact]
        public void AlignSpace_SamePoints_InModelTab_AndEsc()
        {
            CadDocument blank = Blank();
            CadCommandSession session = Session(blank);
            Run(session, "ALIGNSPACE");
            Assert.False(session.IsRunning);
            Assert.Contains("Command not allowed unless TILEMODE is set to 0", session.History);

            CadDocument document = Sheet(out CadSpace layout, out DxfViewport viewport);
            session = Session(document);
            Run(session, "ALIGNSPACE", "5,5", "5,5");
            Assert.Contains("*Invalid* Points cannot be the same.", session.History);
            Run(session, "5,5", "15,5", "1,1", Esc);
            Assert.False(session.IsRunning);
            Assert.Equal(0.0, viewport.TwistAngle, 9);
        }

        [Fact]
        public void AlignSpace_WithTwoViewports_AsksForTheOneToAlign()
        {
            CadDocument document = Sheet(out CadSpace layout, out DxfViewport viewport);
            Run(Session(document), "MVIEW", P(160, 20), P(260, 120));
            CadCommandSession session = Session(document);

            Run(session, "ALIGNSPACE", "0,0", Enter, "80,60");
            Assert.Equal("Activate the desired viewport to align and press ENTER to continue:", session.PromptText);
            Run(session, Enter);
            Assert.False(session.IsRunning);
        }
    }
}
