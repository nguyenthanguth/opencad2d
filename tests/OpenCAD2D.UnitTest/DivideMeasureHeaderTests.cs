using System;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// DIVIDE and MEASURE make every object and give it the drawing's defaults before the first is appended: the header is
    /// then brought up to date once, not once for each object (1 000 points in a drawing of 50 000 lines allocated 64 kB each
    /// before, 11 kB now), and the objects are the same, in the same order, with the handles they had.
    /// </summary>
    public class DivideMeasureHeaderTests
    {
        /// <summary>A drawing of a line from (0, 0) to (100 000, 0) and 50 000 short lines, the layer DOTS current, read from its file.</summary>
        private static CadDocument Drawing(out string handle)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "DOTS", ColorIndex = 3 });
            database.Clayer = "DOTS";
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100000, 0, 0));
            database.ModelSpace.AppendEntity(line);
            handle = line.Handle;

            for (int i = 0; i < 50000; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(i, 5, 0), new GeoPoint3(i + 1, 9, 0)));
            }

            string path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "gk-divide-" + Guid.NewGuid().ToString("N") + ".dxf"
            );

            try
            {
                database.Save(path);
                return CadDocument.Open(path);
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void ADivideInAThousand_MakesThePointsAlongTheLineInOrder_OnTheCurrentLayer_AsOneUndoStep()
        {
            CadDocument document = Drawing(out string handle);
            CadCommandSession session = Session(document);
            int lines = document.ModelSpace.Block.Count;

            Run(session, "DIVIDE", new[] { handle }, "1000");

            DxfDBPoint[] points = All<DxfDBPoint>(document.ModelSpace).ToArray();
            Assert.Equal(999, points.Length);

            for (int k = 0; k < points.Length; k++)
            {
                Near(new GeoPoint3(100.0 * (k + 1), 0, 0), points[k].Position, 1E-9);
                Assert.Equal("DOTS", points[k].Layer);
            }

            // The handles were given at the append, one after another.
            long[] handles = points
                .Select(p => long.Parse(p.Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
                .ToArray();

            for (int k = 1; k < handles.Length; k++)
            {
                Assert.Equal(handles[k - 1] + 1, handles[k]);
            }

            // The points are what the next command's Previous selects, in the order they were made.
            Assert.Equal(points.Select(p => p.Handle), session.PreviousSelection);
            Assert.Equal(lines + 999, document.ModelSpace.Block.Count);

            Assert.True(document.Undo());
            Assert.Equal(lines, document.ModelSpace.Block.Count);
        }

        [Fact]
        public void ADivideOfACircleByABlock_PlacesTheReferencesTurnedAlongTheCircle_WithTheirHandlesInOrder()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            var block = new DxfBlockTableRecord { Name = "TICK" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(0, 2, 0)));
            var circle = new DxfCircle(new GeoPoint3(50, 0, 0), new GeoVector3(0, 0, 1), 50.0);
            document.ModelSpace.Block.AppendEntity(circle);

            Run(session, "DIVIDE", new[] { circle.Handle }, "Block", "TICK", Enter, "8");

            // Eight references on a circle divided in eight, from angle nought, each turned as the circle runs where it stands.
            DxfBlockReference[] ticks = All<DxfBlockReference>(document.ModelSpace).ToArray();
            Assert.Equal(8, ticks.Length);

            for (int k = 0; k < ticks.Length; k++)
            {
                double angle = 2.0 * Math.PI * k / 8.0;
                Near(new GeoPoint3(50.0 + 50.0 * Math.Cos(angle), 50.0 * Math.Sin(angle), 0), ticks[k].Position, 1E-9);
                Assert.Equal(0.0, Math.IEEERemainder(ticks[k].Rotation - angle - Math.PI / 2.0, 2.0 * Math.PI), 9);
                Assert.Equal("TICK", ticks[k].Name);

                if (k > 0)
                {
                    Assert.Equal(
                        long.Parse(ticks[k - 1].Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture) + 1,
                        long.Parse(ticks[k].Handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                    );
                }
            }
        }

        [Fact]
        public void ADivideInAThousand_AllocatesLessThanThirtyKilobytesAPoint_WhereTheHeaderWasBroughtUpToDateForEach()
        {
            CadDocument document = Drawing(out string handle);
            CadCommandSession session = Session(document);
            Run(session, "DIVIDE", new[] { handle }, "10");

            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            Run(session, "DIVIDE", new[] { handle }, "1000");
            long each = (GC.GetAllocatedBytesForCurrentThread() - before) / 999;

            Assert.True(each < 30_000, "allocated " + each + " bytes a point");
        }
    }
}
