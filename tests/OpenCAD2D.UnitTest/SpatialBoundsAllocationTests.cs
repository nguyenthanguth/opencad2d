using System;
using System.Collections.Generic;
using Xunit;
using static OpenCAD2D.UnitTest.SpatialDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The boxes of a space (<see cref="CadSpatial.Bounds(CadDocument, CadSpace)"/>) are made at their size: the call leaves
    /// no garbage but the table it returns, which a drawing of 500 000 entities asked again and again would otherwise pile
    /// up as 38 MB a call.
    /// </summary>
    public sealed class SpatialBoundsAllocationTests : IDisposable
    {
        private readonly SpatialDrawings _drawings = new SpatialDrawings();

        public void Dispose() => _drawings.Dispose();

        /// <summary>20 000 LINEs 5 long on a grid, and one hidden line that draws nothing, so that it has no row.</summary>
        private CadDocument Grid(List<string> drawn, out string hidden)
        {
            CadDocument document = _drawings.Blank();

            for (int i = 0; i < 20000; i++)
            {
                double x = i % 200 * 10.0;
                double y = i / 200 * 10.0;
                drawn.Add(Put(document, Line(x, y, x + 5.0, y)).Handle);
            }

            var line = Put(document, Line(0, 0, 1, 1));
            line.Visible = false;
            hidden = line.Handle;
            return document;
        }

        [Fact]
        public void TheBoundsOfASpace_AllocateLittleMoreThanTheTableTheyReturn()
        {
            CadDocument document = Grid(new List<string>(), out _);
            CadSpatial.Bounds(document, document.ModelSpace);
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            CadBoundsTable table = CadSpatial.Bounds(document, document.ModelSpace);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            // The handles (8 bytes a row) and the boxes (32 a row), with a little for the table itself and the checks.
            long result = (long)table.Count * (8 + 32);
            Assert.Equal(20000, table.Count);
            Assert.True(allocated < result * 1.1 + 4096, allocated + " bytes allocated for a table of " + result);
        }

        [Fact]
        public void TheBoundsOfASpace_AreTheSameRowsAsTheBoundsOfItsHandles_AndLeaveOutTheEntityThatDrawsNothing()
        {
            var drawn = new List<string>();
            CadDocument document = Grid(drawn, out string hidden);
            CadBoundsTable all = CadSpatial.Bounds(document, document.ModelSpace);
            var asked = new List<string>(drawn) { hidden };
            CadBoundsTable byHandle = CadSpatial.Bounds(document, asked);

            Assert.Equal(drawn.Count, all.Count);
            Assert.DoesNotContain(hidden, all.Handles);
            Assert.Equal(byHandle.Handles, all.Handles);
            Assert.Equal(byHandle.Boxes, all.Boxes);
            Assert.Equal(
                new[] { 0.0, 0.0, 5.0, 0.0 },
                new[] { all.Boxes[0], all.Boxes[1], all.Boxes[2], all.Boxes[3] }
            );
        }
    }
}
