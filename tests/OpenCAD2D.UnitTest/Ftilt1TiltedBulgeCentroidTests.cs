using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Geometric Center of a closed polyline with bulge arcs inside an INSERT whose plane is tilted out of the plan: the
    /// point is the centroid of the tilted shape seen from above, found here by sampling the placed boundary in 3D.
    /// </summary>
    public sealed class Ftilt1TiltedBulgeCentroidTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        // A square of 10 with a bulged side (bulge 0.6, on the right) and a bulged side (bulge -0.8, on the top).
        private static DxfPolyline TwoBulges(double elevation)
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(10, 0), 0.6, 0.0, 0.0);
            polyline.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(3, new GeoPoint2(0, 10), -0.8, 0.0, 0.0);
            polyline.Closed = true;
            polyline.Elevation = elevation;
            return polyline;
        }

        // The boundary of the polyline in its own plane, each arc cut into many chords.
        private static List<GeoPoint3> Boundary(DxfPolyline polyline)
        {
            var points = new List<GeoPoint3>();
            int n = polyline.NumberOfVertices;

            for (int i = 0; i < n; i++)
            {
                GeoPoint2 a = polyline.GetPoint2dAt(i);
                GeoPoint2 b = polyline.GetPoint2dAt((i + 1) % n);
                double bulge = polyline.GetBulgeAt(i);
                double theta = 4.0 * Math.Atan(bulge);
                double chord = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

                if (bulge == 0.0)
                {
                    points.Add(new GeoPoint3(a.X, a.Y, polyline.Elevation));
                    continue;
                }

                // The centre lies on the left of the chord for a positive bulge and on its right for a negative one.
                double radius = chord / (2.0 * Math.Abs(Math.Sin(theta / 2.0)));
                double offset = 0.5 * chord / Math.Tan(theta / 2.0);
                double cx = 0.5 * (a.X + b.X) - (b.Y - a.Y) / chord * offset;
                double cy = 0.5 * (a.Y + b.Y) + (b.X - a.X) / chord * offset;
                double start = Math.Atan2(a.Y - cy, a.X - cx);
                const int steps = 4000;

                for (int s = 0; s < steps; s++)
                {
                    double angle = start + theta * s / steps;
                    points.Add(
                        new GeoPoint3(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle), polyline.Elevation)
                    );
                }
            }

            return points;
        }

        // The area centroid of a closed 3D loop in one plane, as a fan of triangles about the first point, seen from above.
        private static GeoPoint2 FanCentroid(IReadOnlyList<GeoPoint3> loop)
        {
            GeoPoint3 o = loop[0];
            double ax = 0.0;
            double ay = 0.0;
            double az = 0.0;
            double wx = 0.0;
            double wy = 0.0;
            double wsum = 0.0;

            for (int i = 1; i + 1 < loop.Count; i++)
            {
                GeoVector3 u = loop[i] - o;
                GeoVector3 v = loop[i + 1] - o;
                GeoVector3 cross = u.CrossProduct(v);
                ax += cross.X;
                ay += cross.Y;
                az += cross.Z;
            }

            double len = Math.Sqrt(ax * ax + ay * ay + az * az);
            double sx = ax / len;
            double sy = ay / len;
            double sz = az / len;

            for (int i = 1; i + 1 < loop.Count; i++)
            {
                GeoVector3 u = loop[i] - o;
                GeoVector3 v = loop[i + 1] - o;
                GeoVector3 cross = u.CrossProduct(v);
                double area = 0.5 * (cross.X * sx + cross.Y * sy + cross.Z * sz);
                wx += area * (o.X + loop[i].X + loop[i + 1].X) / 3.0;
                wy += area * (o.Y + loop[i].Y + loop[i + 1].Y) / 3.0;
                wsum += area;
            }

            return new GeoPoint2(wx / wsum, wy / wsum);
        }

        private static GeoPoint2 Expected(DxfPolyline polyline, GeoTransform3 placing)
        {
            var placed = new List<GeoPoint3>();

            foreach (GeoPoint3 point in Boundary(polyline))
            {
                placed.Add(placing.Transform(point));
            }

            return FanCentroid(placed);
        }

        private static GeoPoint2 FoundThroughTheBlock(
            DxfBlockReference reference,
            GeoTransform3 placing,
            DxfPolyline pocket
        )
        {
            GeoPoint3 on = placing.Transform(new GeoPoint3(0, 0, pocket.Elevation));
            var cursor = new GeoPoint2(on.X, on.Y);
            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 0.5, out GeoPoint2 found));
            return found;
        }

        private static DxfBlockReference Insert(GeoVector3 normal, double rotation, out DxfPolyline pocket)
        {
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "TILTED" };
            db.BlockTable.Add(block);
            pocket = TwoBulges(0.0);
            block.AppendEntity(pocket);
            var reference = new DxfBlockReference(new GeoPoint3(100, 200, 30), block)
            {
                Normal = normal,
                Rotation = rotation,
            };
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "ftilt1.dxf");
            return reference;
        }

        [Fact]
        public void AnUntiltedReferenceGivesTheCentroidOfTheSampledShape()
        {
            DxfBlockReference reference = Insert(new GeoVector3(0, 0, 1), 0.3, out DxfPolyline pocket);
            GeoTransform3 placing = reference.BlockTransform;

            GeoPoint2 found = FoundThroughTheBlock(reference, placing, pocket);

            Assert.True(found.IsEqualTo(Expected(pocket, placing), new Tolerance(1e-4, 1e-4)));
        }

        [Fact]
        public void AReferenceWhoseNormalIsTiltedGivesTheCentroidOfTheTiltedShapeSeenFromAbove()
        {
            var normal = new GeoVector3(0, 1, 1);
            normal = normal / normal.Length;
            DxfBlockReference reference = Insert(normal, 0.3, out DxfPolyline pocket);
            GeoTransform3 placing = reference.BlockTransform;

            GeoPoint2 found = FoundThroughTheBlock(reference, placing, pocket);

            Assert.True(found.IsEqualTo(Expected(pocket, placing), new Tolerance(1e-4, 1e-4)));
        }

        [Fact]
        public void AReferenceTurnedThirtyDegreesAboutXGivesTheCentroidOfTheTiltedShapeSeenFromAbove()
        {
            var normal = new GeoVector3(0, -Math.Sin(Math.PI / 6.0), Math.Cos(Math.PI / 6.0));
            DxfBlockReference reference = Insert(normal, 0.0, out DxfPolyline pocket);
            GeoTransform3 placing = reference.BlockTransform;

            GeoPoint2 found = FoundThroughTheBlock(reference, placing, pocket);

            Assert.True(found.IsEqualTo(Expected(pocket, placing), new Tolerance(1e-4, 1e-4)));
        }

        [Fact]
        public void AHeavyPolylineInATiltedReferenceGivesTheCentroidOfTheTiltedShapeSeenFromAbove()
        {
            var normal = new GeoVector3(0, 1, 1);
            normal = normal / normal.Length;
            var db = new DxfDatabase("AC1027");
            var block = new DxfBlockTableRecord { Name = "TILTED" };
            db.BlockTable.Add(block);
            DxfPolyline twin = TwoBulges(0.0);
            var heavy = new DxfPolyline2d { Closed = true };

            for (int i = 0; i < twin.NumberOfVertices; i++)
            {
                GeoPoint2 at = twin.GetPoint2dAt(i);
                heavy.AppendVertex(new DxfVertex2d(new GeoPoint3(at.X, at.Y, 0.0), twin.GetBulgeAt(i), 0.0, 0.0, 0.0));
            }

            block.AppendEntity(heavy);
            var reference = new DxfBlockReference(new GeoPoint3(100, 200, 30), block)
            {
                Normal = normal,
                Rotation = 0.3,
            };
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "ftilt1.dxf");
            GeoTransform3 placing = reference.BlockTransform;

            GeoPoint2 found = FoundThroughTheBlock(reference, placing, twin);

            Assert.True(found.IsEqualTo(Expected(twin, placing), new Tolerance(1e-4, 1e-4)));
        }

        [Fact]
        public void ALonePolylineWithATiltedNormalGivesTheCentroidOfItsShapeSeenFromAbove()
        {
            var normal = new GeoVector3(0.3, -0.5, 0.8);
            normal = normal / normal.Length;
            DxfPolyline pocket = TwoBulges(4.0);
            pocket.Normal = normal;

            // The arbitrary axis algorithm: the x axis of the plane is the world z crossed with the normal.
            GeoVector3 xAxis = new GeoVector3(0, 0, 1).CrossProduct(normal);
            xAxis = xAxis / xAxis.Length;
            GeoVector3 yAxis = normal.CrossProduct(xAxis);
            var placed = new List<GeoPoint3>();

            foreach (GeoPoint3 own in Boundary(pocket))
            {
                placed.Add(
                    new GeoPoint3(
                        own.X * xAxis.X + own.Y * yAxis.X + own.Z * normal.X,
                        own.X * xAxis.Y + own.Y * yAxis.Y + own.Z * normal.Y,
                        own.X * xAxis.Z + own.Y * yAxis.Z + own.Z * normal.Z
                    )
                );
            }

            Assert.True(DisplaySnapMeta.TryEntityBulgeCentroid(pocket, out GeoPoint2 found));
            Assert.True(found.IsEqualTo(FanCentroid(placed), new Tolerance(1e-4, 1e-4)));
        }
    }
}
