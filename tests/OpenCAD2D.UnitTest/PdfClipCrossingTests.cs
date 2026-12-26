using System;
using System.Reflection;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The sweep PDFIMPORT finds crossing sides of a clip path by answers as every pair looked at would.</summary>
    public sealed class PdfClipCrossingTests
    {
        private static double Turn(double[] r, int a, int b, int c) =>
            ((r[2 * b] - r[2 * a]) * (r[2 * c + 1] - r[2 * a + 1]))
            - ((r[2 * b + 1] - r[2 * a + 1]) * (r[2 * c] - r[2 * a]));

        private static bool Apart(double one, double other) =>
            (one > 1E-9 && other < -1E-9) || (one < -1E-9 && other > 1E-9);

        private static bool EveryPair(double[] ring)
        {
            int n = ring.Length / 2;

            for (int i = 0; n >= 4 && i < n; i++)
            {
                for (int j = i + 2; j < n; j++)
                {
                    int b = (i + 1) % n;
                    int d = (j + 1) % n;

                    if (
                        Apart(Turn(ring, i, b, j), Turn(ring, i, b, d))
                        && Apart(Turn(ring, j, d, i), Turn(ring, j, d, b))
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        [Fact]
        public void AThousandRandomPathsAreAnsweredAlike()
        {
            MethodInfo crosses = typeof(CadDocument)
                .Assembly.GetType("OpenCAD2D.PdfInterpreter", true)
                .GetMethod("CrossesItself", BindingFlags.NonPublic | BindingFlags.Static);
            var random = new Random(20261226);
            int crossing = 0;

            for (int path = 0; path < 1000; path++)
            {
                int n = 3 + random.Next(60);
                var ring = new double[2 * n];

                // Star shaped rings cross nothing; a swapped pair of corners crosses; a coarse grid touches and overlaps.
                for (int i = 0; i < n; i++)
                {
                    double a = 2.0 * Math.PI * i / n;
                    double radius = 1.0 + random.NextDouble();
                    bool grid = path % 4 == 3;
                    ring[2 * i] = grid ? random.Next(5) : radius * Math.Cos(a) * (path % 4 == 2 ? 1000.0 : 1.0);
                    ring[2 * i + 1] = grid ? random.Next(5) : radius * Math.Sin(a);
                }

                if (path % 4 == 1)
                {
                    int one = random.Next(n);
                    int other = random.Next(n);
                    (ring[2 * one], ring[2 * other]) = (ring[2 * other], ring[2 * one]);
                    (ring[2 * one + 1], ring[2 * other + 1]) = (ring[2 * other + 1], ring[2 * one + 1]);
                }

                bool expected = EveryPair(ring);
                crossing += expected ? 1 : 0;

                Assert.Equal(expected, (bool)crosses.Invoke(null, new object[] { ring }));
            }

            // Both answers are among them.
            Assert.InRange(crossing, 100, 900);
        }
    }
}
