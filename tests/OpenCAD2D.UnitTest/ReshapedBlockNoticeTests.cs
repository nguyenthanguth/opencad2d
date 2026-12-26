using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.TestSupport;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A dynamic block reshaped without the entities of its definition that are not read says so on the command line.</summary>
    public class ReshapedBlockNoticeTests
    {
        private const string Said = UnreadMeshPanel.Said;

        // A routine typed at the prompt reshapes 100 times, the block reset in between so that a new copy is made each
        // time: the line is written once a form, and again by the next one.
        [Fact]
        public void ARoutineThatReshapesInALoop_SaysSoOnceAForm()
        {
            CadDocument document = Panel(out DxfBlockReference insert);
            CadCommandSession session = Session(document);
            session.Feed("(vl-load-com)");
            session.Feed("(setq ins (vlax-ename->vla-object (handent \"" + insert.Handle + "\")))");
            const string Put =
                "(vla-put-value (car (vlax-safearray->list (vlax-variant-value (vla-getdynamicblockproperties ins)))) "
                + "(vlax-make-variant 200.0 vlax-vbDouble))";
            const string Again = "(vla-resetblock ins) " + Put;

            session.Feed("(repeat 100 " + Again + ")");

            Assert.Single(session.History, line => line == Said);

            session.Feed("(progn " + Again + ")");

            Assert.Equal(2, session.History.Count(line => line == Said));
        }

        [Fact]
        public void ReshapingABlockWithAMeshNotRead_SaysSoOnTheCommandLine()
        {
            CadDocument document = Panel(out DxfBlockReference insert);
            CadCommandSession session = Session(document);

            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert.Handle }, "Width", "200").Succeeded);

            Assert.Single(session.History, line => line == Said);
        }

        private static CadDocument Panel(out DxfBlockReference insert) =>
            CadDocument.From(UnreadMeshPanel.Make(out insert), "panel.dxf");
    }
}
