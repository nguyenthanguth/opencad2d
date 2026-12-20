using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.Sp04TableRecordFrameSpeedTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The frame drawn after a hatch is made on a layer the drawing lacks (MCP's <c>add_hatch</c> from the handle of a circle),
    /// on a plan of 300 000 lines: the layer was a plain change of a table, which dropped the index of handles and drew every
    /// space again at the next frame. Now the list of model space is kept with the hatch added. The plan is built and drawn, and
    /// the hatch made, before the clock starts.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Sp14HatchNewLayerSpeedTests : IDisposable
    {
        private readonly ITestOutputHelper _output;

        public Sp14HatchNewLayerSpeedTests(ITestOutputHelper output) => _output = output;

        public void Dispose() => WaitingRoutines.EndAll();

        private void Within<T>(double seconds, Func<T> prepare, Action<T> work) =>
            _output.WriteLine(
                "best of the runs: "
                    + SpeedGuard.AssertWithin(seconds, prepare, work).TotalMilliseconds.ToString("0.0")
                    + " ms"
            );

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFrameAfterAHatchOnANewLayer_DoesNotDrawThe300000LinesAgain() =>
            Within(
                0.07,
                () =>
                {
                    CadDocument document = Drawn();
                    document.Database.ModelSpace.AppendEntity(
                        new DxfCircle(new GeoPoint3(300, 300, 0), new GeoVector3(0, 0, 1), 20.0)
                    );
                    document.Regen();
                    Frame(document);
                    string circle = document.Database.ModelSpace.OfType<DxfCircle>().Single().Handle;
                    CadMake.Run(
                        document,
                        "hatchFromHandles",
                        new CadMakeArgs()
                            .Set("handles", new[] { circle })
                            .Set("pattern", "ANSI31")
                            .Set("layer", "Fresh")
                    );
                    Assert.True(document.Database.LayerTable.Has("Fresh"));
                    return document;
                },
                Frame
            );
    }
}
