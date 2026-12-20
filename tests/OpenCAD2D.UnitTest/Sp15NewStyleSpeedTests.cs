using System;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.Sp04TableRecordFrameSpeedTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame drawn after the multileader style Standard is made where the drawing has none (the Manager's New, MLEADER's
    /// first multileader, MCP's <c>add_mleader</c>), on a plan of 300 000 lines with a text, a block, a table and a multileader:
    /// the style was a plain change of a table, which dropped the index of handles and drew every space again at the next frame.
    /// Now the list of model space is kept (or patched, where the multileader made is added to it). The plan is built and drawn,
    /// and the edit made, before the clock starts; the edit itself is timed in the last test, which looks for the multileaders
    /// that already name the style in the whole drawing.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp15NewStyleSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        public Sp15NewStyleSpeedTests(ITestOutputHelper output) => _output = output;

        public void Dispose() => WaitingRoutines.EndAll();

        private void Within<T>(double seconds, Func<T> prepare, Action<T> work) =>
            _output.WriteLine(
                "best of the runs: "
                    + SpeedGuard.AssertWithin(seconds, prepare, work).TotalMilliseconds.ToString("0.0")
                    + " ms"
            );

        private void FrameAfter(double seconds, Func<CadDocument, bool> edit, bool keepsList) =>
            Within(
                seconds,
                () =>
                {
                    CadDocument document = Drawn();
                    DisplayList2 list = document.GetDisplay(document.ModelSpace);
                    Assert.True(edit(document));
                    return new { Document = document, List = list };
                },
                state =>
                {
                    Frame(state.Document);

                    if (keepsList)
                    {
                        Assert.Same(state.List, state.Document.GetDisplay(state.Document.ModelSpace));
                    }
                }
            );

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFrameAfterTheStandardStyleIsMadeByNew_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(0.07, d => CadMLeaderStyleEditor.AddStandard(d).Succeeded, true);

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFrameAfterAMultileaderIsMadeThroughMcpWithNoStyle_DoesNotDrawThe300000LinesAgain() =>
            FrameAfter(
                0.15,
                d =>
                {
                    CadMake.Run(
                        d,
                        "add_mleader",
                        new CadMakeArgs()
                            .Set("arrow", new[] { 300.0, 300.0 })
                            .Set("landing", new[] { 350.0, 330.0 })
                            .Set("text", "NOTE")
                    );
                    return CadMLeaderStyleEditor.Find(d.Database, "Standard") != null;
                },
                false
            );

        [Fact]
        [Trait("Category", "Timing")]
        public void TheEditThatMakesTheStandardStyleOnAPlanOf300000Lines_TakesNoLongerThanItsRecordsNeed() =>
            Within(0.5, Drawn, d => Assert.True(CadMLeaderStyleEditor.AddStandard(d).Succeeded));
    }
}
