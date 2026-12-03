using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// How fast the ghost of a few objects is found in a big drawing: 5 lines in a list of 500 000 lines, MOVE's ghost made
    /// through the pick index the canvas has already made when it drew the selection. Walking the list for them took 11 ms on
    /// the machine that wrote this (55 ms for the 2 450 000 items of a drawing of 10 clipped XREFs); the index finds them in
    /// under 1 ms.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class DragGhostLookupSpeedTests
    {
        private readonly ITestOutputHelper _output;

        /// <summary>Makes the test class with the output the runner gives it.</summary>
        /// <param name="output">Where a test writes the times it measured.</param>
        public DragGhostLookupSpeedTests(ITestOutputHelper output) => _output = output;

        [Fact]
        [Trait("Category", "Timing")]
        public void TheGhostOfFiveLines_InAListOfHalfAMillionItems_IsMadeInUnderThreeMilliseconds()
        {
            var db = new DxfDatabase("AC1027");
            var handles = new List<string>();

            for (int i = 0; i < 500000; i++)
            {
                var line = new DxfLine(
                    new GeoPoint3(i % 1000, i / 1000, 0),
                    new GeoPoint3(i % 1000 + 0.5, i / 1000, 0)
                );
                db.ModelSpace.AppendEntity(line);

                if (i % 100000 == 7)
                {
                    handles.Add(line.Handle);
                }
            }

            CadDocument document = CadDocument.From(db, "halfmillion.dxf");
            document.GetDisplay(document.ModelSpace);

            // The canvas has drawn the selection's highlight: the pick index and its places of each handle are made.
            Assert.NotEmpty(document.GetPickIndex(document.ModelSpace).IndicesOf(handles[0]));
            document.Selection.Set(handles.ToArray());
            var session = new CadCommandSession(document) { PickAperture = 1.0 };
            session.Feed("MOVE");
            session.Feed(new GeoPoint2(0, 0));

            // The best of 5 fresh ghosts, so that a stall of a busy machine does not fail the test.
            double best = double.MaxValue;
            IReadOnlyList<double[]> paths = null;

            for (int round = 0; round < 5; round++)
            {
                var ghost = new CadGhost();
                ghost.Follow(session);
                var watch = Stopwatch.StartNew();
                paths = ghost.Paths(document, document.ModelSpace, 0.1);
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
            }

            _output.WriteLine(
                string.Format(
                    CultureInfo.InvariantCulture,
                    "ghost of {0} lines in 500 000: {1:F2} ms",
                    paths.Count,
                    best
                )
            );
            Assert.Equal(handles.Count, paths.Count);
            Assert.True(
                best < 3.0,
                "The ghost took " + best.ToString("F2", CultureInfo.InvariantCulture) + " ms to outline 5 lines."
            );
        }
    }
}
