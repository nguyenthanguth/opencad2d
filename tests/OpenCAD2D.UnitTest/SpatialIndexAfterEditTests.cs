using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The spatial index of a display list made after an edit (Plan L + E, P10): the boxes of the entities are made at once and
    /// the leaves and the R-tree when a query asks for them, and what they hold is what a drawing regenerated whole holds.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public class SpatialIndexAfterEditTests
    {
        private readonly ITestOutputHelper _output;

        public SpatialIndexAfterEditTests(ITestOutputHelper output)
        {
            _output = output;
        }

        private static CadDocument Open(string text) =>
            CadDocument.Open(new MemoryStream(new UTF8Encoding(false).GetBytes(text)), "spatial.dxf");

        /// <summary>Everything the index holds, as text: the entities with their boxes, the leaves with theirs, and what the tree finds in some boxes.</summary>
        private static List<string> Describe(CadSpatialIndex index)
        {
            var lines = new List<string>();

            for (int i = 0; i < index.HandleCount; i++)
            {
                lines.Add(
                    "handle "
                        + index.Handles[i]
                        + " "
                        + string.Join(
                            " ",
                            Enumerable.Range(4 * i, 4).Select(k => BitConverter.DoubleToInt64Bits(index.HandleBox[k]))
                        )
                );
            }

            for (int i = 0; i < index.LeafCount; i++)
            {
                lines.Add(
                    "leaf "
                        + index.LeafHandle[i]
                        + " "
                        + index.LeafKind[i]
                        + " "
                        + index.LeafFrame[i]
                        + " "
                        + string.Join(
                            " ",
                            Enumerable.Range(4 * i, 4).Select(k => BitConverter.DoubleToInt64Bits(index.LeafBox[k]))
                        )
                );
            }

            foreach (
                double[] box in new[]
                {
                    new[] { -1e9, -1e9, 1e9, 1e9 },
                    new[] { 0.0, 0, 300, 300 },
                    new[] { 100.0, 100, 160, 140 },
                }
            )
            {
                var hits = new List<int>();
                index.Tree.Search(box[0], box[1], box[2], box[3], hits);
                lines.Add("search " + string.Join(",", hits));
            }

            return lines;
        }

        private static void AssertSameAsRegen(CadDocument patched, CadDocument whole, string step)
        {
            whole.Regen();
            List<string> expected = Describe(CadSpatialIndex.Of(whole.GetDisplay(whole.ModelSpace)));
            List<string> got = Describe(CadSpatialIndex.Of(patched.GetDisplay(patched.ModelSpace)));
            Assert.True(
                expected.Count == got.Count,
                step + ": " + got.Count + " lines where a REGEN gives " + expected.Count
            );

            for (int i = 0; i < expected.Count; i++)
            {
                if (!string.Equals(expected[i], got[i], StringComparison.Ordinal))
                {
                    Assert.Fail(step + ": line " + i + "\n  patched " + got[i] + "\n  regen   " + expected[i]);
                }
            }
        }

        [Fact]
        public void TheIndexOfAListAfterEdits_HoldsWhatTheIndexOfARegeneratedDrawingHolds()
        {
            string text = BigDrawing.Text(900);
            CadDocument patched = Open(text);
            CadDocument whole = Open(text);
            string moved = patched.ModelSpace.Block.First(e => e is DxfLine).Handle;
            string erased = patched.ModelSpace.Block.Where(e => e is DxfCircle).Skip(3).First().Handle;
            CadSpatialIndex.Of(patched.GetDisplay(patched.ModelSpace));

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(
                    d.ApplyEdit("MOVE", new[] { new CadEditRecord(CadEditRecordKind.Transformed, moved) }, s =>
                        s.Document.FindEntity(moved).TransformBy(GeoTransform3.Translation(new GeoVector3(7, 3, 0)))
                    ).Succeeded
                );
            }

            AssertSameAsRegen(patched, whole, "one line moved");

            foreach (CadDocument d in new[] { patched, whole })
            {
                Assert.True(
                    d.ApplyEdit("LINE", null, s =>
                        s.Append(
                            s.Document.ModelSpace,
                            new DxfLine(new GeoPoint3(-40, -40, 0), new GeoPoint3(60, -40, 0)) { Layer = "Steel" }
                        )
                    ).Succeeded
                );
                Assert.True(
                    d.ApplyEdit("ERASE", new[] { new CadEditRecord(CadEditRecordKind.Erased, erased) }, s =>
                        s.Document.FindEntity(erased).Erase()
                    ).Succeeded
                );
            }

            AssertSameAsRegen(patched, whole, "a line added, a circle erased");
        }

        /// <summary>
        /// The boxes of the entities of a drawing of 100 000 asked for, as MCP's bounds does after an edit, cost the walk of the
        /// items alone; the leaves and the tree, made when an overlap query asks, cost more than that. Before, the index was made
        /// whole (65 ms of which the tree 40, under .NET Framework 4.8) and the second call cost nothing.
        /// </summary>
        [Fact]
        [Trait("Category", "Timing")]
        public void TheBoxesOfTheEntities_AreMadeWithoutTheLeavesAndTheTree()
        {
            var boxes = new List<double>();
            var rest = new List<double>();

            for (int run = 0; run < 3; run++)
            {
                CadDocument document = CadDocument.From(DxfDatabase.Parse(BigDrawing.Text(100000)), "speed-100k.dxf");
                DisplayList2 list = document.GetDisplay(document.ModelSpace);
                GC.Collect();
                var watch = Stopwatch.StartNew();
                CadSpatialIndex index = CadSpatialIndex.Of(list);
                int handles = index.HandleCount;
                boxes.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart();
                int leaves = index.LeafCount;
                CadRTree tree = index.Tree;
                rest.Add(watch.Elapsed.TotalMilliseconds);
                Assert.True(handles > 0 && leaves > 0 && tree != null);
            }

            _output.WriteLine(
                "boxes " + SpeedGuard.Describe(boxes) + ", leaves and tree after them " + SpeedGuard.Describe(rest)
            );
            Assert.True(
                boxes.Min() < rest.Min(),
                "boxes " + SpeedGuard.Describe(boxes) + ", leaves and tree " + SpeedGuard.Describe(rest)
            );
        }
    }
}
