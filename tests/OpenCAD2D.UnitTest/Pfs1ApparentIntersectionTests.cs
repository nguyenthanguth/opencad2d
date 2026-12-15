using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The apparent intersection snap takes, of the crossings of lines run on and arcs taken as whole circles, the one nearest
    /// the cursor within the aperture. The tests hold that to a plain search over every pair, so that a search that leaves
    /// pairs out cannot change which crossing is taken.
    /// </summary>
    public sealed class Pfs1ApparentIntersectionTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private readonly struct Carrier
        {
            public Carrier(GeoPoint2 a, GeoPoint2 b)
            {
                IsLine = true;
                A = a;
                B = b;
                Center = default;
                Radius = 0.0;
            }

            public Carrier(GeoPoint2 center, double radius)
            {
                IsLine = false;
                A = default;
                B = default;
                Center = center;
                Radius = radius;
            }

            public bool IsLine { get; }

            public GeoPoint2 A { get; }

            public GeoPoint2 B { get; }

            public GeoPoint2 Center { get; }

            public double Radius { get; }
        }

        /// <summary>Where two carriers meet: every point, none for lines that run side by side or circles that do not touch.</summary>
        private static List<GeoPoint2> Cross(Carrier p, Carrier q)
        {
            var points = new List<GeoPoint2>();

            if (p.IsLine && q.IsLine)
            {
                double rx = p.B.X - p.A.X,
                    ry = p.B.Y - p.A.Y,
                    sx = q.B.X - q.A.X,
                    sy = q.B.Y - q.A.Y;
                double denominator = rx * sy - ry * sx;

                if (Math.Abs(denominator) > 1e-9 * Math.Sqrt(rx * rx + ry * ry) * Math.Sqrt(sx * sx + sy * sy))
                {
                    double t = ((q.A.X - p.A.X) * sy - (q.A.Y - p.A.Y) * sx) / denominator;
                    points.Add(new GeoPoint2(p.A.X + rx * t, p.A.Y + ry * t));
                }

                return points;
            }

            if (!p.IsLine && !q.IsLine)
            {
                double dx = q.Center.X - p.Center.X,
                    dy = q.Center.Y - p.Center.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);

                if (d < 1e-9 || d > p.Radius + q.Radius || d < Math.Abs(p.Radius - q.Radius))
                {
                    return points;
                }

                double along = (p.Radius * p.Radius - q.Radius * q.Radius + d * d) / (2.0 * d);
                double h = Math.Sqrt(Math.Max(0.0, p.Radius * p.Radius - along * along));
                double mx = p.Center.X + dx / d * along,
                    my = p.Center.Y + dy / d * along;
                points.Add(new GeoPoint2(mx - dy / d * h, my + dx / d * h));
                points.Add(new GeoPoint2(mx + dy / d * h, my - dx / d * h));
                return points;
            }

            Carrier line = p.IsLine ? p : q;
            Carrier circle = p.IsLine ? q : p;
            double ux = line.B.X - line.A.X,
                uy = line.B.Y - line.A.Y;
            double length = Math.Sqrt(ux * ux + uy * uy);
            ux /= length;
            uy /= length;
            double fx = line.A.X - circle.Center.X,
                fy = line.A.Y - circle.Center.Y;
            double bHalf = fx * ux + fy * uy;
            double c = fx * fx + fy * fy - circle.Radius * circle.Radius;
            double discriminant = bHalf * bHalf - c;

            if (discriminant < 0.0)
            {
                return points;
            }

            double root = Math.Sqrt(discriminant);

            foreach (double t in new[] { -bHalf - root, -bHalf + root })
            {
                points.Add(new GeoPoint2(line.A.X + ux * t, line.A.Y + uy * t));
            }

            return points;
        }

        /// <summary>
        /// A crowd of lines through the aperture, and circles and arcs whose circles pass through it, the way a dense drawing
        /// puts them under a cursor; returns what the search over every pair sees.
        /// </summary>
        private static CadDocument CrowdAround(
            Random random,
            GeoPoint2 cursor,
            double aperture,
            int lines,
            int rounds,
            List<Carrier> carriers
        )
        {
            var db = new DxfDatabase("AC1027");

            for (int i = 0; i < lines; i++)
            {
                double angle = random.NextDouble() * Math.PI;
                double radius = random.NextDouble() * aperture * 0.7;
                double around = random.NextDouble() * 2.0 * Math.PI;
                var through = new GeoPoint2(cursor.X + Math.Cos(around) * radius, cursor.Y + Math.Sin(around) * radius);
                double back = 100.0 + random.NextDouble() * 300.0;
                double ahead = 100.0 + random.NextDouble() * 300.0;
                var a = new GeoPoint2(through.X - Math.Cos(angle) * back, through.Y - Math.Sin(angle) * back);
                var b = new GeoPoint2(through.X + Math.Cos(angle) * ahead, through.Y + Math.Sin(angle) * ahead);
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(a.X, a.Y, 0), new GeoPoint3(b.X, b.Y, 0)));
                carriers.Add(new Carrier(a, b));
            }

            for (int i = 0; i < rounds; i++)
            {
                double away = 60.0 + random.NextDouble() * 240.0;
                double around = random.NextDouble() * 2.0 * Math.PI;
                var center = new GeoPoint2(cursor.X + Math.Cos(around) * away, cursor.Y + Math.Sin(around) * away);
                double radius = away + (random.NextDouble() - 0.5) * aperture * 0.6;
                carriers.Add(new Carrier(center, radius));

                if ((i & 1) == 0)
                {
                    db.ModelSpace.AppendEntity(
                        new DxfCircle(new GeoPoint3(center.X, center.Y, 0), GeoVector3.ZAxis, radius)
                    );
                }
                else
                {
                    double toCursor = Math.Atan2(cursor.Y - center.Y, cursor.X - center.X);
                    db.ModelSpace.AppendEntity(
                        new DxfArc(
                            new GeoPoint3(center.X, center.Y, 0),
                            GeoVector3.ZAxis,
                            radius,
                            toCursor - 0.4,
                            toCursor + 0.4
                        )
                    );
                }
            }

            return CadDocument.From(db, "pfs1-apparent.dxf");
        }

        private static GeoPoint2? Nearest(List<Carrier> carriers, GeoPoint2 cursor, double aperture)
        {
            GeoPoint2? best = null;
            double bestReach = double.MaxValue;

            for (int i = 0; i < carriers.Count; i++)
            {
                for (int j = i + 1; j < carriers.Count; j++)
                {
                    foreach (GeoPoint2 point in Cross(carriers[i], carriers[j]))
                    {
                        double reach = Math.Sqrt(
                            (point.X - cursor.X) * (point.X - cursor.X) + (point.Y - cursor.Y) * (point.Y - cursor.Y)
                        );

                        if (reach <= aperture && reach < bestReach)
                        {
                            bestReach = reach;
                            best = point;
                        }
                    }
                }
            }

            return best;
        }

        [Theory]
        [InlineData(1, 12, 0)]
        [InlineData(2, 40, 0)]
        [InlineData(3, 25, 6)]
        [InlineData(4, 60, 10)]
        [InlineData(5, 3, 3)]
        [InlineData(6, 120, 20)]
        public void TheNearestCrossingWithinTheApertureIsTheOneTakenWhateverIsLeftOut(int seed, int lines, int rounds)
        {
            var random = new Random(seed);
            int found = 0;

            for (int scene = 0; scene < 12; scene++)
            {
                var cursor = new GeoPoint2((random.NextDouble() - 0.5) * 40.0, (random.NextDouble() - 0.5) * 40.0);
                const double aperture = 40.0;
                var carriers = new List<Carrier>();
                CadDocument doc = CrowdAround(random, cursor, aperture, lines, rounds, carriers);
                var snap = new ObjectSnap(Tol) { IsOn = true, Modes = CadSnapModes.ApparentIntersection };

                CadSnapResult result = snap.Snap(doc.GetPickIndex(doc.ModelSpace), cursor, aperture);
                GeoPoint2? expected = Nearest(carriers, cursor, aperture);

                if (expected == null)
                {
                    Assert.NotEqual(CadSnapKind.ApparentIntersection, result.Kind);
                    continue;
                }

                found++;
                Assert.Equal(CadSnapKind.ApparentIntersection, result.Kind);
                Assert.True(
                    result.Point.IsEqualTo(expected.Value, new Tolerance(1e-5, 1e-5)),
                    $"scene {scene}: snapped ({result.Point.X:F6}, {result.Point.Y:F6}), nearest ({expected.Value.X:F6}, {expected.Value.Y:F6})"
                );
            }

            Assert.True(found >= 6, "scenes with a crossing in the aperture: " + found);
        }

        [Fact]
        public void ManyLinesRunThroughOnePointGiveThatPoint()
        {
            // Twelve lines of one point, as the lines of a hub; the pairs all cross at (10, 5) and nowhere else near.
            var db = new DxfDatabase("AC1027");
            var hub = new GeoPoint2(10, 5);

            for (int i = 0; i < 12; i++)
            {
                double angle = Math.PI * i / 12.0;
                double dx = Math.Cos(angle) * 200.0,
                    dy = Math.Sin(angle) * 200.0;
                db.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(hub.X - dx, hub.Y - dy, 0), new GeoPoint3(hub.X + dx, hub.Y + dy, 0))
                );
            }

            CadDocument doc = CadDocument.From(db, "pfs1-hub.dxf");
            var snap = new ObjectSnap(Tol) { IsOn = true, Modes = CadSnapModes.ApparentIntersection };

            CadSnapResult result = snap.Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(11, 4), 8.0);

            Assert.Equal(CadSnapKind.ApparentIntersection, result.Kind);
            Assert.True(result.Point.IsEqualTo(hub, new Tolerance(1e-6, 1e-6)));
        }

        [Fact]
        public void CrossingsThatTieOnEverythingGiveTheFirstPairInTheOrderTheCurvesWereFound()
        {
            // The X axis at height 0, the Y axis at 5 and the diagonal at 10 all run through (0, 0): three pairs cross there at
            // the same reach, and the two that hold the first line have the same handle too. The first pair stands: the X axis
            // and the Y axis, so the second handle is the Y axis's and the height is the later drawn of the two, 5.
            var db = new DxfDatabase("AC1027");
            var xAxis = new DxfLine(new GeoPoint3(-10, 0, 0), new GeoPoint3(10, 0, 0));
            var yAxis = new DxfLine(new GeoPoint3(0, -10, 5), new GeoPoint3(0, 10, 5));
            var diagonal = new DxfLine(new GeoPoint3(-10, -10, 10), new GeoPoint3(10, 10, 10));
            db.ModelSpace.AppendEntity(xAxis);
            db.ModelSpace.AppendEntity(yAxis);
            db.ModelSpace.AppendEntity(diagonal);
            CadDocument doc = CadDocument.From(db, "pfs1-tie.dxf");
            var snap = new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = CadSnapModes.ApparentIntersection,
                EntityOf = doc.FindEntity,
                Document = doc,
            };

            CadSnapResult result = snap.Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(0.4, 0.3), 3.0);

            Assert.Equal(CadSnapKind.ApparentIntersection, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(0, 0), Tol));
            Assert.Equal(xAxis.Handle, result.Handle);
            Assert.Equal(yAxis.Handle, result.SecondHandle);
            Assert.Equal(5.0, result.ExplicitZ.Value, 6);
        }
    }
}
