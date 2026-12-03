using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Geometry;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Scenes for the intersection snap, built from a seed: lines, circles, arcs, light-weight polylines with bulges and a ray or
    /// an xline laid at random on a 100 by 100 patch, with crossings that sit on the tolerance (a line ending 0.0004 short of
    /// another or 0.0016 past it, circles 0.0004 or 0.002 off touching, a line 0.0004 off a circle, lines 2E-5 apart in angle, an arc
    /// ending where a line touches its circle) and, in some scenes, the whole patch moved 27 000 000 from the origin.
    /// </summary>
    internal static class ObjectSnapIntersectionScenes
    {
        /// <summary>The number of scenes the snap is pinned on.</summary>
        public const int Count = 80;

        /// <summary>The cursors tried in a scene: random ones, then one beside each hot spot of the scene.</summary>
        public sealed class Scene
        {
            /// <summary>The DXF entities of the scene, each with a handle.</summary>
            public List<string> Entities { get; } = new List<string>();

            /// <summary>The cursor points.</summary>
            public List<GeoPoint2> Cursors { get; } = new List<GeoPoint2>();

            /// <summary>The aperture, in drawing units.</summary>
            public double Aperture { get; set; }
        }

        /// <summary>Builds scene <paramref name="seed"/>; the same seed always gives the same scene.</summary>
        public static Scene Build(int seed)
        {
            var random = new Random(seed * 7919 + 13);
            var scene = new Scene { Aperture = new[] { 1.0, 4.0, 12.0, 30.0 }[seed % 4] };
            double shift = seed % 5 == 4 ? 27000000.0 : 0.0;
            var hot = new List<GeoPoint2>();
            int count = 0;

            string Handle() => "H" + (++count).ToString("X4", CultureInfo.InvariantCulture);

            double Q(int low, int high) => random.Next(low * 2, high * 2 + 1) / 2.0;

            void Line(double x0, double y0, double x1, double y1) =>
                scene.Entities.Add(TestDrawings.Line(x0 + shift, y0 + shift, x1 + shift, y1 + shift, handle: Handle()));

            void Circle(double x, double y, double r) =>
                scene.Entities.Add(TestDrawings.Circle(x + shift, y + shift, r, handle: Handle()));

            void Arc(double x, double y, double r, double from, double to) =>
                scene.Entities.Add(TestDrawings.Arc(x + shift, y + shift, r, from, to, handle: Handle()));

            void Straight(string type, double x, double y, double dx, double dy) =>
                scene.Entities.Add(
                    TestDrawings.Entity(
                        type,
                        "0",
                        256,
                        Handle(),
                        100,
                        type == "RAY" ? "AcDbRay" : "AcDbXline",
                        10,
                        x + shift,
                        20,
                        y + shift,
                        30,
                        0.0,
                        11,
                        dx,
                        21,
                        dy,
                        31,
                        0.0
                    )
                );

            for (int i = 0, lines = random.Next(5, 13); i < lines; i++)
            {
                Line(Q(0, 100), Q(0, 100), Q(0, 100), Q(0, 100));
            }

            for (int i = 0, circles = random.Next(1, 5); i < circles; i++)
            {
                Circle(Q(10, 90), Q(10, 90), Q(3, 30));
            }

            for (int i = 0, arcs = random.Next(1, 4); i < arcs; i++)
            {
                double from = random.Next(0, 24) * 15.0;
                Arc(Q(10, 90), Q(10, 90), Q(3, 30), from, from + random.Next(2, 20) * 15.0);
            }

            double[] bulges = { 0.0, 0.5, -0.8, 1.0 };

            for (int i = 0, chains = random.Next(0, 3); i < chains; i++)
            {
                var xyBulge = new double[12];

                for (int v = 0; v < 4; v++)
                {
                    xyBulge[v * 3] = Q(0, 100) + shift;
                    xyBulge[v * 3 + 1] = Q(0, 100) + shift;
                    xyBulge[v * 3 + 2] = bulges[random.Next(bulges.Length)];
                }

                scene.Entities.Add(TestDrawings.Polyline("0", Handle(), random.Next(2) == 0, xyBulge));
            }

            if (seed % 3 == 0)
            {
                Straight(seed % 2 == 0 ? "RAY" : "XLINE", Q(20, 80), Q(20, 80), random.Next(1, 4), random.Next(-3, 4));
            }

            // A line ending on another, 0.0004 short, exactly on it, 0.0004 past it (inside the tolerance), or 0.0016 past it.
            double[] reach = { -0.0004, 0.0, 0.0004, 0.0016, -0.0016 };

            for (int i = 0; i < 2; i++)
            {
                double x = Q(10, 50);
                double y = Q(10, 90);
                double miss = reach[random.Next(reach.Length)];
                Line(x, y, x + 40.0, y);
                Line(x + 20.0, y - 10.0, x + 20.0, y + miss);
                hot.Add(new GeoPoint2(x + 20.0, y));
            }

            // Two circles that touch, are 0.0004 apart or 0.002 apart, outside and inside (a third touches the first from within
            // at its top); a line level with the top of the first, 0.0004 over it, 0.0004 under it, or 0.002 over it.
            double[] gap = { 0.0, 0.0004, 0.002, -0.0004, -0.002 };
            double cx = Q(20, 80);
            double cy = Q(20, 80);
            double r1 = Q(5, 15);
            double r2 = Q(2, 5);
            double between = r1 + r2 + gap[random.Next(gap.Length)];
            Circle(cx, cy, r1);
            Circle(cx + between, cy, r2);
            hot.Add(new GeoPoint2(cx + r1, cy));
            Circle(cx, cy + 4.0 + gap[random.Next(gap.Length)], r1 - 4.0);
            double top = gap[random.Next(gap.Length)];
            Line(cx - 30.0, cy + r1 + top, cx + 30.0, cy + r1 + top);
            hot.Add(new GeoPoint2(cx, cy + r1));

            // An arc that ends where a line touches its circle, and an arc that ends where two lines meet.
            Arc(cx, cy, r1, 0.0, 90.0);
            Line(cx - 5.0, cy + r1, cx + 5.0, cy + r1);
            Line(cx - 10.0, cy + r1 + 10.0, cx + 10.0, cy + r1 - 10.0);

            // Lines 2E-5 apart in angle that meet at their start, and a pair 3E-6 apart in angle, which are taken as parallel.
            double ay = Q(10, 90);
            Line(0.0, ay, 100.0, ay);
            Line(0.0, ay, 100.0, ay + 0.002);
            Line(0.0, ay + 0.0003, 100.0, ay + 0.0006);
            hot.Add(new GeoPoint2(0.0, ay));
            hot.Add(new GeoPoint2(50.0, ay));

            // The same line twice, as two entities.
            double dx = Q(0, 60);
            double dy = Q(0, 90);
            Line(dx, dy, dx + 30.0, dy + 20.0);
            Line(dx, dy, dx + 30.0, dy + 20.0);
            Line(dx + 10.0, dy - 5.0, dx + 20.0, dy + 25.0);
            hot.Add(new GeoPoint2(dx + 13.5, dy + 9.0));

            for (int i = 0; i < 3; i++)
            {
                scene.Cursors.Add(new GeoPoint2(shift + Q(0, 100), shift + Q(0, 100)));
            }

            for (int i = 0; i < 3 && i < hot.Count; i++)
            {
                GeoPoint2 spot = hot[random.Next(hot.Count)];
                scene.Cursors.Add(
                    new GeoPoint2(
                        shift + spot.X + (random.NextDouble() - 0.5) * 0.6,
                        shift + spot.Y + (random.NextDouble() - 0.5) * 0.6
                    )
                );
            }

            return scene;
        }
    }
}
