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
    /// The turn of the items of ARRAYPATH on a 3D polyline that climbs, as AutoCAD 2021 gives it (accoreconsole, 2026-12-27):
    /// the items turn about Z alone, by the leg's heading and what its climb and the one before turn it.
    /// </summary>
    public class ArrayPathClimbingTests
    {
        private static List<double> Turns(params double[] path)
        {
            CadDocument document = Blank();
            var item = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0));
            var points = new List<GeoPoint3>();

            for (int i = 0; i < path.Length; i += 3)
            {
                points.Add(new GeoPoint3(path[i], path[i + 1], path[i + 2]));
            }

            var line = new DxfPolyline3d(DxfPoly3dType.SimplePoly, points, false);
            document.Database.ModelSpace.AppendEntity(item);
            document.Database.ModelSpace.AppendEntity(line);
            CadCommandSession s = Session(document);
            Run(s, "ARRAYPATH", new[] { item.Handle }, Enter, new[] { line.Handle }, "I", "17", Enter, Enter);
            DxfBlockReference array = All<DxfBlockReference>(document.ModelSpace).Single();
            var turns = new List<double>();

            foreach (DxfBlockReference each in array.BlockTableRecord.OfType<DxfBlockReference>())
            {
                double degrees = Math.Round(each.Rotation * 180.0 / Math.PI, 2);
                degrees = (degrees % 360.0 + 360.0) % 360.0;

                if (turns.Count == 0 || Math.Abs(turns[turns.Count - 1] - degrees) > 0.005)
                {
                    turns.Add(degrees);
                }
            }

            return turns;
        }

        [Theory]
        // The first leg level: the second turned by its own climb.
        [InlineData(0, 70.53, 0, 0, 0, 100, 0, 0, 100, 100, 100)]
        [InlineData(0, 42.05, 0, 0, 0, 100, 0, 0, 200, 100, 100)]
        // The first leg climbing: items stand level on it, and the next turn by both climbs.
        [InlineData(0, 46.02, 0, 0, 0, 100, 0, 100, 200, 100, 0)]
        [InlineData(45, 7.12, 0, 0, 0, 100, 100, 0, 200, 100, 100)]
        // A leg upright at the start: 180 upward, 0 downward.
        [InlineData(180, 90, 0, 0, 0, 0, 0, 100, 0, 100, 100)]
        [InlineData(180, 222.88, 0, 0, 0, 0, 0, 100, 100, 100, 150)]
        [InlineData(0, 90, 0, 0, 100, 0, 0, 0, 0, 100, 0)]
        public void Items_turn_with_a_climbing_path_as_autocad_turns_them(
            double first,
            double second,
            double x0,
            double y0,
            double z0,
            double x1,
            double y1,
            double z1,
            double x2,
            double y2,
            double z2
        )
        {
            List<double> turns = Turns(x0, y0, z0, x1, y1, z1, x2, y2, z2);

            Assert.Equal(2, turns.Count);
            Assert.Equal(first, turns[0], 0.011);
            Assert.Equal(second, turns[1], 0.011);
        }
    }
}
