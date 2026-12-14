using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A <see cref="CadBoundaryFinder.Scene"/> asked for point after point (the hatch preview following the cursor) finds the
    /// loops, to the bit, that the search for that one point finds, in whatever order the points come.
    /// </summary>
    public class BoundarySceneTests
    {
        private static void Rectangle(DxfBlockTableRecord space, double x1, double y1, double x2, double y2)
        {
            var poly = new DxfPolyline { Closed = true };
            poly.AddVertexAt(0, new GeoPoint2(x1, y1), 0.0, 0.0, 0.0);
            poly.AddVertexAt(1, new GeoPoint2(x2, y1), 0.0, 0.0, 0.0);
            poly.AddVertexAt(2, new GeoPoint2(x2, y2), 0.0, 0.0, 0.0);
            poly.AddVertexAt(3, new GeoPoint2(x1, y2), 0.0, 0.0, 0.0);
            space.AppendEntity(poly);
        }

        /// <summary>
        /// Rooms of lines in a grid of 3 by 3, each 100 apart with a wall 100 long, one left open by a gap of 1; a closed
        /// polyline island in one, a circle in another, a full ellipse and a closed spline standing free, a block of a 20 by
        /// 20 square inserted in a room and across a wall, and a text in one: lines, arcs, curves, inserts and text boxes.
        /// </summary>
        private static CadDocument Rooms()
        {
            var database = new DxfDatabase("AC1027");
            DxfBlockTableRecord model = database.ModelSpace;

            for (int i = 0; i <= 3; i++)
            {
                model.AppendEntity(new DxfLine(new GeoPoint3(i * 100, 0, 0), new GeoPoint3(i * 100, 300, 0)));
                model.AppendEntity(new DxfLine(new GeoPoint3(0, i * 100, 0), new GeoPoint3(300, i * 100, 0)));
            }

            // A room beside the grid whose last wall stops 1 short of the corner.
            model.AppendEntity(new DxfLine(new GeoPoint3(400, 0, 0), new GeoPoint3(500, 0, 0)));
            model.AppendEntity(new DxfLine(new GeoPoint3(500, 0, 0), new GeoPoint3(500, 100, 0)));
            model.AppendEntity(new DxfLine(new GeoPoint3(500, 100, 0), new GeoPoint3(400, 100, 0)));
            model.AppendEntity(new DxfLine(new GeoPoint3(400, 99, 0), new GeoPoint3(400, 0, 0)));
            Rectangle(model, 20, 20, 40, 40);
            model.AppendEntity(new DxfCircle(new GeoPoint3(150, 150, 0), GeoVector3.ZAxis, 30));
            model.AppendEntity(
                new DxfEllipse(
                    new GeoPoint3(450, 250, 0),
                    GeoVector3.ZAxis,
                    new GeoVector3(40, 0, 0),
                    0.5,
                    0.0,
                    2.0 * Math.PI
                )
            );
            model.AppendEntity(
                new DxfSpline(
                    3,
                    false,
                    true,
                    false,
                    new[]
                    {
                        new GeoPoint3(350, 150, 0),
                        new GeoPoint3(400, 140, 0),
                        new GeoPoint3(410, 200, 0),
                        new GeoPoint3(350, 210, 0),
                        new GeoPoint3(340, 170, 0),
                        new GeoPoint3(350, 150, 0),
                    },
                    new[] { 0.0, 0, 0, 0, 1, 2, 3, 3, 3, 3 },
                    null,
                    1E-10,
                    1E-10
                )
            );
            var block = new DxfBlockTableRecord { Name = "SQ" };
            database.BlockTable.Add(block);
            Rectangle(block, 0, 0, 20, 20);
            model.AppendEntity(new DxfBlockReference(new GeoPoint3(210, 210, 0), block));
            model.AppendEntity(new DxfBlockReference(new GeoPoint3(90, 40, 0), block));
            model.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(205, 40, 0),
                    TextHeight = 10,
                    Width = 40,
                    Contents = "ABC",
                }
            );
            return CadDocument.From(database, "rooms.dxf");
        }

        /// <summary>Random lines, 400 of them up to 120 long over 500 by 500: a great many small faces.</summary>
        private static CadDocument Scatter()
        {
            CadDocument document = Blank();
            var random = new Random(7);

            for (int i = 0; i < 400; i++)
            {
                double x = random.NextDouble() * 500;
                double y = random.NextDouble() * 500;
                document.Database.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeoPoint3(x, y, 0),
                        new GeoPoint3(x + random.NextDouble() * 120 - 20, y + random.NextDouble() * 120 - 20, 0)
                    )
                );
            }

            return document;
        }

        private static string Signature(IReadOnlyList<CadBoundaryLoop> loops) =>
            loops == null
                ? "none"
                : string.Join(
                    "|",
                    loops.Select(l =>
                        l.Depth.ToString(CultureInfo.InvariantCulture)
                        + ";"
                        + l.IsTextbox
                        + ";"
                        + l.Flags
                        + ";"
                        + l.Area.ToString("R", CultureInfo.InvariantCulture)
                        + ";"
                        + string.Join(
                            ",",
                            l.Vertices.Select(v =>
                                v.X.ToString("R", CultureInfo.InvariantCulture)
                                + " "
                                + v.Y.ToString("R", CultureInfo.InvariantCulture)
                            )
                        )
                        + ";"
                        + string.Join(",", l.Bulges.Select(b => b.ToString("R", CultureInfo.InvariantCulture)))
                        + ";"
                        + string.Join(",", l.Sources)
                    )
                );

        private static List<GeoPoint2> Points(double min, double max, int steps)
        {
            var points = new List<GeoPoint2>();

            for (int i = 0; i <= steps; i++)
            {
                for (int j = 0; j <= steps; j++)
                {
                    points.Add(P(min + (max - min) * i / steps + 0.37, min + (max - min) * j / steps + 0.61));
                }
            }

            return points;
        }

        [Theory]
        [InlineData(0.0, 0.0, false)]
        [InlineData(2.0, 0.0, false)]
        [InlineData(2.0, 0.26, true)]
        public void ASceneAskedPointAfterPoint_FindsWhatTheSearchForThatOnePointFinds_InAnyOrder(
            double gap,
            double pixel,
            bool scattered
        )
        {
            CadDocument document = scattered ? Scatter() : Rooms();
            List<GeoPoint2> points = scattered ? Points(-20, 540, 22) : Points(-20, 540, 40);
            Tolerance tolerance = Tolerance.Default;
            var box = new DisplayBox(-50, -50, 600, 600);
            var expected = points
                .Select(p =>
                    Signature(
                        CadBoundaryFinder.Find(document, document.ModelSpace, p, tolerance, box, null, gap, pixel)
                    )
                )
                .ToList();
            Assert.True(expected.Count(e => e != "none") > points.Count / 4, "the points must land in areas");

            CadBoundaryFinder.Scene forward = CadBoundaryFinder.Scene.ForPoints(
                document,
                document.ModelSpace,
                tolerance,
                box,
                null,
                gap,
                pixel,
                true
            );
            CadBoundaryFinder.Scene backward = CadBoundaryFinder.Scene.ForPoints(
                document,
                document.ModelSpace,
                tolerance,
                box,
                null,
                gap,
                pixel,
                true
            );

            for (int i = 0; i < points.Count; i++)
            {
                Assert.Equal(expected[i], Signature(forward.Find(points[i])));
            }

            for (int i = points.Count - 1; i >= 0; i--)
            {
                Assert.Equal(expected[i], Signature(backward.Find(points[i])));
            }

            // Asked again, once everything is built, the answers are the same.
            for (int i = 0; i < points.Count; i += 7)
            {
                Assert.Equal(expected[i], Signature(forward.Find(points[i])));
            }
        }
    }
}
