using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the display costs after an undo of an edit that touched many OLE frames: the frames are read again from the drawing
    /// and are found by their binary, not decoded again.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class OleUndoKeepsPictureSpeedTests
    {
        private readonly ITestOutputHelper _output;

        public OleUndoKeepsPictureSpeedTests(ITestOutputHelper output)
        {
            _output = output;
        }

        /// <summary>A drawing of 80 pictures of 400 by 300 pixels, each its own (360 KB of binary, some 720 KB of text), side by side.</summary>
        private static CadDocument Pictures(out string[] handles)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int i = 0; i < 80; i++)
            {
                var frame = new DxfOle2Frame(OleUndoKeepsPictureTests.Bitmap((byte)(i + 1), 400, 300));
                database.ModelSpace.AppendEntity(frame);
                frame.TransformBy(GeoTransform3.Translation(new GeoVector3(50 * i, 0, 0)));
            }

            CadDocument document = CadDocument.From(database, "pictures.dxf");
            handles = All<DxfOle2Frame>(document.ModelSpace).Select(f => f.Handle).ToArray();
            return document;
        }

        /// <summary>
        /// 80 frames of different pictures drawn, all moved, the move undone: the display of the drawing read again takes a
        /// quarter of what the first display took, which decoded them (under .NET Framework 4.8 0.10 s against 0.36 s), where
        /// it took as long as the first with each decoded again (0.42 s against 0.37 s). The limit is half the first display, best of three
        /// runs, so that the test judges the machine against itself.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void TheDisplayAfterAnUndoOfAMoveOfEightyFrames_TakesHalfTheFirstDisplayAtMost()
        {
            var ratios = new List<double>();
            var undone = new List<double>();
            var firsts = new List<double>();

            for (int run = 0; run < 3 && !ratios.Any(r => r < 0.5); run++)
            {
                CadDocument document = Pictures(out string[] handles);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                var watch = Stopwatch.StartNew();
                document.GetDisplay(document.ModelSpace);
                double first = watch.Elapsed.TotalMilliseconds;
                Run(Session(document), "MOVE", handles, Enter, P(0, 0), P(0, 1000));
                document.GetDisplay(document.ModelSpace);
                Assert.True(document.Undo());
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                watch.Restart();
                DisplayList2 list = document.GetDisplay(document.ModelSpace);
                double again = watch.Elapsed.TotalMilliseconds;

                Assert.Equal(80, list.Items.OfType<DisplayImage2>().Count());
                firsts.Add(first);
                undone.Add(again);
                ratios.Add(again / first);
            }

            _output.WriteLine(
                "first display " + SpeedGuard.Describe(firsts) + ", after the undo " + SpeedGuard.Describe(undone)
            );
            Assert.True(
                ratios.Any(r => r < 0.5),
                "the display after the undo took "
                    + SpeedGuard.Describe(undone)
                    + " against the first display's "
                    + SpeedGuard.Describe(firsts)
                    + ", and must be under half of it in one run of three"
            );
        }
    }
}
