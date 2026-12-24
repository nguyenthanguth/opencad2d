using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    // The points of a body that are no end of an edge: the apex of a cone and the centres of its spheres and tori, worked out
    // from the isolines, as the library gives the wires and not the surfaces they lie on.
    internal static partial class CadSolids
    {
        // ISOLINES at which an apex and a centre show in the wires, whatever the drawing has.
        private const int EnoughIsolines = 4;

        // How many isolines on from one those of its face are looked for.
        private const int Reach = 24;

        /// <summary>A sphere (its ring nought) or a torus some isolines of a body lie on.</summary>
        private sealed class Round
        {
            internal GeoPoint3 Centre;
            internal GeoVector3 Axis;
            internal double Ring;
            internal double Tube;

            /// <summary>Whether it is a torus thicker than its ring, which runs in to two points on its axis.</summary>
            internal bool HasTips => Ring > Tolerance.Default.EqualPoint && Tube > Ring + Tolerance.Default.EqualPoint;

            private bool Holds(GeoPoint3 point)
            {
                GeoVector3 v = point - Centre;
                double h = v.DotProduct(Axis);
                double d = (v - Axis * h).Length;
                return Near(d - Ring, h) || Near(d + Ring, h);
            }

            private bool Near(double across, double up) =>
                Math.Abs(Math.Sqrt(across * across + up * up) - Tube) <= Tolerance.Default.EqualPoint;

            /// <summary>Whether a curve lies on the surface: its start, its middle and a point between them do.</summary>
            internal bool Holds(object curve) =>
                PointOf(curve, 0.0) is GeoPoint3 start
                && Holds(start)
                && Holds(PointOf(curve, 0.5).Value)
                && Holds(PointOf(curve, 0.2).Value);
        }

        private static GeoPoint3? PointOf(object curve, double parameter)
        {
            switch (curve)
            {
                case GeoArc3 arc:
                    return arc.GetPointAtParameter(parameter);
                case GeoCircle3 circle:
                    return circle.GetPointAtParameter(parameter);
                case GeoEllipse3 ellipse:
                    return ellipse.GetPointAtParameter(parameter);
                case GeoSpline3 spline:
                    return spline.GetPointAtParameter(parameter);
                default:
                    return null;
            }
        }

        private static bool TryCircular(object curve, out GeoPoint3 centre, out GeoVector3 normal, out double radius)
        {
            switch (curve)
            {
                case GeoArc3 arc:
                    centre = arc.Center;
                    normal = arc.Normal;
                    radius = arc.Radius;
                    return true;
                case GeoCircle3 circle:
                    centre = circle.Center;
                    normal = circle.Normal;
                    radius = circle.Radius;
                    return true;
                default:
                    centre = default;
                    normal = default;
                    radius = 0.0;
                    return false;
            }
        }

        private static bool Crosses(GeoVector3 one, GeoVector3 other) =>
            one.CrossProduct(other).Length > Tolerance.Default.EqualVector * one.Length * other.Length;

        // A sphere and a torus are drawn by circles through their axis and circles about it: two square to one another give the
        // surface, and it is the one that holds the most of the isolines after them, as a circle of a torus and one of its tube
        // taken the wrong way round make a torus too, which holds those two alone.
        private static Round RoundAt(object[] isolines, int first)
        {
            if (!TryCircular(isolines[first], out GeoPoint3 c1, out GeoVector3 n1, out double r1))
            {
                return null;
            }

            int last = Math.Min(isolines.Length, first + Reach);
            Round best = null;
            int most = 2;

            for (int i = first + 1; i < last; i++)
            {
                if (
                    !TryCircular(isolines[i], out GeoPoint3 c2, out GeoVector3 n2, out double r2)
                    || Math.Abs(n1.DotProduct(n2)) > Tolerance.Default.EqualVector
                )
                {
                    continue;
                }

                foreach (Round tried in new[] { Turned(c1, r1, c2, n2), Turned(c2, r2, c1, n1) })
                {
                    int held = 0;

                    for (int k = first; k < last; k++)
                    {
                        held += tried.Holds(isolines[k]) ? 1 : 0;
                    }

                    if (held > most)
                    {
                        most = held;
                        best = tried;
                    }
                }

                if (best != null)
                {
                    break;
                }
            }

            return best;
        }

        // The surface a circle makes, turned about an axis in its plane.
        private static Round Turned(GeoPoint3 centre, double radius, GeoPoint3 onAxis, GeoVector3 axis)
        {
            GeoPoint3 middle = onAxis + axis * (centre - onAxis).DotProduct(axis);
            return new Round
            {
                Centre = middle,
                Axis = axis,
                Ring = (centre - middle).Length,
                Tube = radius,
            };
        }

        private static IReadOnlyList<Round> RoundsOf(object[] isolines)
        {
            var rounds = new List<Round>();

            for (int i = 0; i < isolines.Length; i++)
            {
                if (RoundHolding(rounds, isolines[i]) == null && RoundAt(isolines, i) is Round found)
                {
                    rounds.Add(found);
                }
            }

            return rounds;
        }

        // The isolines come face by face, so the last surface found is asked first.
        private static Round RoundHolding(IReadOnlyList<Round> rounds, object curve)
        {
            for (int i = rounds.Count - 1; i >= 0; i--)
            {
                if (rounds[i].Holds(curve))
                {
                    return rounds[i];
                }
            }

            return null;
        }

        /// <summary>
        /// The apexes of a body: where three isolines or more of a cone end, none along another, and the two points a torus
        /// thicker than its ring runs in to. The poles of a sphere, where its isolines end too, are none.
        /// </summary>
        private static IReadOnlyList<GeoPoint3> ApexesOf(object[] isolines, IReadOnlyList<Round> rounds)
        {
            var apexes = new List<GeoPoint3>();

            void Add(GeoPoint3 point)
            {
                if (!apexes.Exists(p => p.IsEqualTo(point, Tolerance.Default)))
                {
                    apexes.Add(point);
                }
            }

            for (int i = 0; i < isolines.Length; i++)
            {
                if (isolines[i] is GeoLine3 line)
                {
                    foreach (bool atEnd in new[] { false, true })
                    {
                        GeoPoint3 end = atEnd ? line.EndPoint : line.StartPoint;
                        GeoVector3 way = (atEnd ? line.StartPoint : line.EndPoint) - end;
                        int meet = 1;

                        for (int k = i + 1; k < isolines.Length && k < i + Reach && meet < 3; k++)
                        {
                            if (
                                isolines[k] is GeoLine3 other
                                && (
                                    other.StartPoint.IsEqualTo(end, Tolerance.Default)
                                    || other.EndPoint.IsEqualTo(end, Tolerance.Default)
                                )
                                && Crosses(way, other.EndPoint - other.StartPoint)
                            )
                            {
                                meet++;
                            }
                        }

                        if (meet == 3)
                        {
                            Add(end);
                        }
                    }
                }
                else if (isolines[i] is GeoArc3 arc && RoundHolding(rounds, arc) is Round round && round.HasTips)
                {
                    GeoVector3 up = round.Axis * Math.Sqrt(round.Tube * round.Tube - round.Ring * round.Ring);

                    foreach (GeoPoint3 tip in new[] { round.Centre + up, round.Centre - up })
                    {
                        if (
                            arc.StartPoint.IsEqualTo(tip, Tolerance.Default)
                            || arc.EndPoint.IsEqualTo(tip, Tolerance.Default)
                        )
                        {
                            Add(tip);
                        }
                    }
                }
            }

            return apexes;
        }
    }
}
