using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Mcp.UnitTest
{
    /// <summary>add_spline with fit points and closed true: the closed cubic AutoCAD 2021's SPLINE makes with Close, not the periodic one.</summary>
    public class McpClosedFitSplineTests
    {
        public static IEnumerable<object[]> Modes => new[] { new object[] { "file" }, new object[] { "app" } };

        [Theory]
        [MemberData(nameof(Modes))]
        public async Task Add_spline_of_fit_points_closed_makes_the_clamped_cubic_through_the_first_point_again(
            string mode
        )
        {
            await using Bench bench = await Bench.Start(mode);
            string handle = await bench.Add(
                "add_spline",
                (
                    "fit_points",
                    new[] { new[] { 0.0, 0.0 }, new[] { 100.0, 0.0 }, new[] { 120.0, 30.0 }, new[] { 20.0, 60.0 } }
                ),
                ("closed", true)
            );

            var spline = (DxfSpline)
                bench
                    .Harness.Session.Backend.Entities("Model")
                    .Single(e => string.Equals(e.Handle, handle, StringComparison.OrdinalIgnoreCase))
                    .Entity;

            Assert.True(spline.Closed);
            Assert.False(spline.IsPeriodic);
            Assert.True(spline.FitData.TangentsExist);
            Assert.Equal(0.897017011441873, spline.FitData.StartTangent.X, 6);
            Assert.Equal(-0.44199601942086636, spline.FitData.StartTangent.Y, 6);
            Assert.Equal(0.897017011441873, spline.FitData.EndTangent.X, 6);
            Assert.Equal(-0.44199601942086636, spline.FitData.EndTangent.Y, 6);

            double[] knots =
            {
                0.0,
                0.0,
                0.0,
                0.0,
                100.0,
                136.05551275464,
                240.458577843746,
                303.704131047113,
                303.704131047113,
                303.704131047113,
                303.704131047113,
            };
            double[] xy =
            {
                0.0,
                0.0,
                29.900567048062,
                -14.733200647362,
                86.136444580615,
                -24.034507571009,
                144.412606291757,
                52.459068535119,
                21.046488626073,
                101.487363543998,
                -18.910779040491,
                9.318094253986,
                0.0,
                0.0,
            };
            Assert.Equal(knots.Length, spline.Knots.Count);

            for (int i = 0; i < knots.Length; i++)
            {
                Assert.Equal(knots[i], spline.Knots[i], 6);
            }

            IReadOnlyList<GeoPoint3> points = spline.ControlPoints;
            Assert.Equal(xy.Length / 2, points.Count);

            for (int i = 0; i < points.Count; i++)
            {
                Assert.Equal(xy[2 * i], points[i].X, 6);
                Assert.Equal(xy[2 * i + 1], points[i].Y, 6);
            }
        }
    }
}
