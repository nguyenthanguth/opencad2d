using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.UnitTest;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.Sp04TableRecordFrameSpeedTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame drawn after the Block Editor saves a block (BSAVE) and after BLOCK redefines one, on the plan of
    /// <see cref="Sp04TableRecordFrameSpeedTests"/>: 300 000 lines and a block BOX of two objects placed once. The save and the
    /// redefinition wrote a plain change of a table, which drew every space again (0.2 s here, 3 s on a plan of 309 134
    /// objects). Now only the references to the block are drawn again. The plan is drawn, the block opened and given a line,
    /// and the save made, before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    [Trait("Category", "Timing")]
    public sealed class Sp06BlockSaveSpeedTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void TheFrameAfterBsave_OfABlockPlacedOnce_DoesNotDrawThe300000LinesAgain() =>
            SpeedGuard.AssertWithin(
                0.07,
                () =>
                {
                    CadDocument document = Drawn();
                    Assert.True(document.OpenBlockEditor("BOX").Succeeded);
                    document.GetDisplay(document.BlockEditor.Space);
                    Run(Session(document), "LINE", P(0, 0), P(10, 10), Enter);
                    Assert.True(document.SaveBlock().Succeeded);
                    return document;
                },
                Frame
            );

        [Fact]
        public void TheFrameAfterBcloseWithSave_OfABlockPlacedOnce_DoesNotDrawThe300000LinesAgain() =>
            SpeedGuard.AssertWithin(
                0.07,
                () =>
                {
                    CadDocument document = Drawn();
                    Assert.True(document.OpenBlockEditor("BOX").Succeeded);
                    document.GetDisplay(document.BlockEditor.Space);
                    Run(Session(document), "LINE", P(0, 0), P(10, 10), Enter);
                    Assert.True(document.CloseBlockEditor(true).Succeeded);
                    return document;
                },
                Frame
            );

        [Fact]
        public void TheFrameAfterABlockIsRedefined_OfABlockPlacedOnce_DoesNotDrawThe300000LinesAgain() =>
            SpeedGuard.AssertWithin(
                0.07,
                () =>
                {
                    CadDocument document = Drawn();
                    string line = document.ModelSpace.Block.First(e => e is DxfLine).Handle;
                    Run(Session(document), "-BLOCK", "BOX", "Y", P(0, 1000), new[] { line }, Enter);
                    return document;
                },
                Frame
            );
    }
}
