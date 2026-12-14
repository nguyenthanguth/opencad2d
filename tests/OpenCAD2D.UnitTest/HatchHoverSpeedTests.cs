using System;
using System.Diagnostics;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The hatch preview that follows the cursor over open space: the boundary graph of the drawing is built once, not on every
    /// mouse move. A plan of 20 000 lines spread over 100 m made the preview wait 0.27 s on every move that left the area
    /// found last (4.4 s at 80 000; 1.0 ms and 32 ms a move after the first now), where only the point is looked up in a graph that is already there.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class HatchHoverSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public HatchHoverSpeedTests(ITestOutputHelper output) => _output = output;

        /// <summary>Random lines up to 2 m long over 100 m by 100 m, as a plan with a great many crossings.</summary>
        private static CadDocument Plan(int lines)
        {
            CadDocument document = Blank();
            var random = new Random(1);
            document.ApplyEdit("lines", null, s =>
            {
                for (int i = 0; i < lines; i++)
                {
                    double x = random.NextDouble() * 100000;
                    double y = random.NextDouble() * 100000;
                    s.Append(
                        document.ModelSpace,
                        new DxfLine(
                            new GeoPoint3(x, y, 0),
                            new GeoPoint3(x + random.NextDouble() * 2000, y + random.NextDouble() * 2000, 0)
                        )
                    );
                }
            });
            return document;
        }

        private static CadPreview Hatching(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            var view = new CadView(1000, 600);
            view.ZoomTo(new DisplayBox(-1000, -1000, 103000, 103000), 0.0);
            session.View = view;
            Run(session, "HATCH");
            Assert.StartsWith("Pick internal point", session.PromptText, StringComparison.Ordinal);
            return session.Prompt.Preview;
        }

        [Theory]
        [InlineData(20000, 60)]
        [InlineData(80000, 250)]
        [Trait("Category", "Timing")]
        public void TheHatchPreviewOverOpenSpace_BuildsTheGraphOnce_NotOnEveryMove(int lines, int millisecondsPerMove)
        {
            CadDocument document = Plan(lines);
            CadPreview preview = Hatching(document);

            // The first move builds the graph of the drawing; those after it only look the point up in it.
            var watch = Stopwatch.StartNew();
            Assert.Empty(preview.Items(P(-500, -500)));
            double first = watch.Elapsed.TotalMilliseconds;

            watch.Restart();

            for (int k = 1; k <= 5; k++)
            {
                Assert.Empty(preview.Items(P(-500 - 40 * k, -500 - 17 * k)));
            }

            double perMove = watch.Elapsed.TotalMilliseconds / 5;
            _output.WriteLine(
                lines
                    + " lines: first move "
                    + first.ToString("0")
                    + " ms, each later move "
                    + perMove.ToString("0.0")
                    + " ms"
            );
            Assert.True(
                perMove < millisecondsPerMove,
                lines + " lines: a move took " + perMove.ToString("0") + " ms, the limit being " + millisecondsPerMove
            );
        }
    }
}
