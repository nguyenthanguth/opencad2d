using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What stands at a height inside a block inserted tilted out of the plan is drawn where it is in the world, not where the
    /// block's plan puts it: a line 10 up in a block turned 45 degrees about X is 7.07 south of where it would be drawn at
    /// height 0. The same holds for the lines and arcs of a block seen through a viewport with a 3D view.
    /// </summary>
    public class TiltedBlockHeightsTests
    {
        private static DxfEntity[] Parts() =>
            new DxfEntity[]
            {
                new DxfLine(new GeoPoint3(0, 0, 10), new GeoPoint3(10, 0, 10)),
                new DxfLine(new GeoPoint3(0, 20, 0), new GeoPoint3(10, 30, 25)),
                new DxfCircle { Center = new GeoPoint3(20, 0, 10), Radius = 5 },
                new DxfArc
                {
                    Center = new GeoPoint3(40, 0, -8),
                    Radius = 5,
                    StartAngle = 0.0,
                    EndAngle = Math.PI,
                },
            };

        private static DxfBlockReference Insert(CadDocument document, double sx, double sy, double sz)
        {
            var block = new DxfBlockTableRecord { Name = "TILTED" };
            document.Database.BlockTable.Add(block);

            foreach (DxfEntity part in Parts())
            {
                block.AppendEntity(part);
            }

            var insert = new DxfBlockReference(new GeoPoint3(100, 100, 0), block)
            {
                Normal = new GeoVector3(0, -1, 1),
                ScaleFactors = new GeoVector3(sx, sy, sz),
            };
            document.Database.ModelSpace.AppendEntity(insert);
            return insert;
        }

        // The corners of the boxes of the items drawn, in the order of the items.
        private static List<double> Boxes(IEnumerable<DisplayItem2> items) =>
            items.SelectMany(i => new[] { i.Bounds.MinX, i.Bounds.MinY, i.Bounds.MaxX, i.Bounds.MaxY }).ToList();

        private static void AssertSame(List<double> expected, List<double> actual)
        {
            Assert.Equal(expected.Count, actual.Count);

            for (int i = 0; i < expected.Count; i++)
            {
                // A circle of a block is cut into chords by another path than a circle of the space: within a thousandth.
                Assert.True(Math.Abs(expected[i] - actual[i]) < 1E-3, i + ": " + expected[i] + " " + actual[i]);
            }
        }

        [Theory]
        [InlineData(1.0, 1.0, 1.0)]
        [InlineData(2.0, 2.0, 2.0)]
        public void InPlanTheBlockIsDrawnAsItsExplodedEntitiesAre(double sx, double sy, double sz)
        {
            CadDocument blocked = Blank();
            DxfBlockReference insert = Insert(blocked, sx, sy, sz);
            CadDocument exploded = Blank();

            foreach (DxfEntity part in insert.Explode())
            {
                exploded.Database.ModelSpace.AppendEntity(part);
            }

            AssertSame(
                Boxes(exploded.GetDisplay(exploded.ModelSpace).Items),
                Boxes(blocked.GetDisplay(blocked.ModelSpace).Items)
            );
        }

        [Fact]
        public void ThroughA3DViewTheBlockIsDrawnAsItsExplodedEntitiesAre()
        {
            CadDocument blocked = Blank();
            DxfBlockReference insert = Insert(blocked, 1.0, 1.0, 1.0);
            CadDocument exploded = Blank();

            foreach (DxfEntity part in insert.Explode())
            {
                exploded.Database.ModelSpace.AppendEntity(part);
            }

            AssertSame(Boxes(Seen(exploded)), Boxes(Seen(blocked)));
        }

        [Fact]
        public void ThroughA3DViewAClippedBlockIsCutByTheBoundaryAtTheHeightOfEachLine()
        {
            CadDocument blocked = Blank();
            var block = new DxfBlockTableRecord { Name = "CLIPPED" };
            blocked.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(-50, 0, 30), new GeoPoint3(50, 0, 30)));
            var insert = new DxfBlockReference(GeoPoint3.Origin, block);
            blocked.Database.ModelSpace.AppendEntity(insert);
            Run(Session(blocked), "XCLIP", new[] { insert.Handle }, Enter, "N", "R", P(-20, -10), P(20, 10));

            CadDocument flat = Blank();
            var within = new DxfLine(new GeoPoint3(-19, 0, 30), new GeoPoint3(19, 0, 30));
            var beyond = new DxfLine(new GeoPoint3(-21, 0, 30), new GeoPoint3(21, 0, 30));
            flat.Database.ModelSpace.AppendEntity(within);
            flat.Database.ModelSpace.AppendEntity(beyond);

            DisplayPolyline2[] expected = Seen(flat).OfType<DisplayPolyline2>().ToArray();
            DisplayPolyline2 cut = Assert.Single(Seen(blocked).OfType<DisplayPolyline2>(), i =>
                i.BlockClip != null && !i.IsClipFrame
            );

            for (int end = 0; end < 2; end++)
            {
                Assert.True(cut.BlockClip.Contains(expected[0].VertexX(end), expected[0].VertexY(end)));
                Assert.False(cut.BlockClip.Contains(expected[1].VertexX(end), expected[1].VertexY(end)));
            }
        }

        private static IEnumerable<DisplayItem2> Seen(CadDocument document)
        {
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport();

            document.ApplyEdit("setup", null, s =>
            {
                if (!layout.Block.OfType<DxfViewport>().Any())
                {
                    s.Append(layout, new DxfViewport { Width = 297, Height = 210 });
                }

                viewport.SetDatabaseDefaults(s.Database);
                s.Append(layout, viewport);
                viewport.CenterPoint = new GeoPoint3(150, 100, 0);
                viewport.Width = 200;
                viewport.Height = 100;
                viewport.ViewCenter = new GeoPoint2(0, 0);
                viewport.ViewHeight = 200;
                viewport.ViewDirection = new GeoVector3(1, -1, 1);
                viewport.On = true;
            });
            return document
                .GetDisplay(layout)
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Handle == viewport.Handle)
                .Model.Items;
        }
    }
}
