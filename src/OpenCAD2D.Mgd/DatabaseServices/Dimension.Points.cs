using System;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The points AutoCAD 2021 puts where it wants them as it draws a dimension, which the picture's maker takes from the
    /// record: a linear dimension's line point at the foot of the second extension line, an arc's a third of the way round,
    /// and the words of a new radius at the end of its leader.
    /// </summary>
    public abstract partial class Dimension
    {
        // In the dimension's own plane, as AutoCAD 2021 places them for one tilted or seen from below too.
        private static void SetPoints(DxfDimension dimension)
        {
            if (
                dimension
                is DxfAlignedDimension
                    or DxfRotatedDimension
                    or DxfLineAngularDimension2
                    or DxfPoint3AngularDimension
                    or DxfArcDimension
            )
            {
                CadCommands.InItsPlane(dimension, SetInPlane);
            }
        }

        private static void SetInPlane(DxfDimension dimension)
        {
            switch (dimension)
            {
                case DxfAlignedDimension aligned:
                    aligned.DimLinePoint = Foot(
                        dimension,
                        aligned.XLine2Point,
                        LineThrough(aligned, aligned.DimLinePoint)
                    );
                    break;
                case DxfRotatedDimension rotated:
                    rotated.DimLinePoint = Foot(
                        dimension,
                        rotated.XLine2Point,
                        LineThrough(rotated, rotated.DimLinePoint)
                    );
                    break;
                case DxfLineAngularDimension2 two when dimension.UsingDefaultTextPosition:
                    two.ArcPoint = ThirdBetween(two);
                    break;
                case DxfPoint3AngularDimension three when dimension.UsingDefaultTextPosition:
                    three.ArcPoint = Third(three.CenterPoint, three.XLine1Point, three.XLine2Point, three.ArcPoint);
                    break;
                case DxfArcDimension arc when dimension.UsingDefaultTextPosition && !arc.IsPartial:
                    arc.ArcPoint = Third(arc.CenterPoint, arc.XLine1Point, arc.XLine2Point, arc.ArcPoint);
                    break;
            }
        }

        // Words put by hand on the line take the line with them, where DIMTMOVE says so (0).
        private static GeoPoint3 LineThrough(DxfDimension dimension, GeoPoint3 given) =>
            !dimension.UsingDefaultTextPosition && dimension.Dimtmove == 0 && dimension.Dimtad == 0
                ? dimension.TextPosition
                : given;

        private static GeoPoint3 Foot(DxfDimension dimension, GeoPoint3 point, GeoPoint3 onLine)
        {
            double angle = CadCommands.LineAngleOf(dimension);
            GeoPoint2 foot = CadCommands.Foot(
                new GeoPoint2(point.X, point.Y),
                new GeoPoint2(onLine.X, onLine.Y),
                new GeoVector2(Math.Cos(angle), Math.Sin(angle)),
                CadCommands.ObliqueOf(dimension)
            );
            return new GeoPoint3(foot.X, foot.Y, onLine.Z);
        }

        // The point of the arc through the given one, a third of the angle round from the first side.
        private static GeoPoint3 Third(GeoPoint3 vertex, GeoPoint3 first, GeoPoint3 second, GeoPoint3 on)
        {
            double radius = Math.Sqrt(
                ((on.X - vertex.X) * (on.X - vertex.X)) + ((on.Y - vertex.Y) * (on.Y - vertex.Y))
            );
            double from = Math.Atan2(first.Y - vertex.Y, first.X - vertex.X);
            double sweep = Round(Math.Atan2(second.Y - vertex.Y, second.X - vertex.X) - from);

            // The angle measured is the one the arc point lies in.
            if (Round(Math.Atan2(on.Y - vertex.Y, on.X - vertex.X) - from) > sweep)
            {
                sweep -= 2.0 * Math.PI;
            }

            double at = from + (sweep / 3.0);
            return radius <= Tolerance.Default.EqualPoint
                ? on
                : new GeoPoint3(vertex.X + (radius * Math.Cos(at)), vertex.Y + (radius * Math.Sin(at)), on.Z);
        }

        // As Third between two lines: the sides of the angle are the halves of the lines the arc point lies between.
        private static GeoPoint3 ThirdBetween(DxfLineAngularDimension2 two)
        {
            GeoVector3 first = two.XLine1End - two.XLine1Start;
            GeoVector3 second = two.XLine2End - two.XLine2Start;
            double across = (first.X * second.Y) - (first.Y * second.X);

            if (Math.Abs(across) <= Tolerance.Default.EqualVector * first.Length * second.Length)
            {
                return two.ArcPoint;
            }

            GeoVector3 between = two.XLine2Start - two.XLine1Start;
            GeoPoint3 vertex = two.XLine1Start + (first * (((between.X * second.Y) - (between.Y * second.X)) / across));
            GeoVector3 to = two.ArcPoint - vertex;

            // The arc point as so much of each line: a half with a negative share is turned round.
            if (((to.X * second.Y) - (to.Y * second.X)) / across < 0.0)
            {
                first = first * -1.0;
            }

            if (((first.X * to.Y) - (first.Y * to.X)) / ((first.X * second.Y) - (first.Y * second.X)) < 0.0)
            {
                second = second * -1.0;
            }

            return Third(vertex, vertex + first, vertex + second, two.ArcPoint);
        }

        private static double Round(double angle) => angle - (2.0 * Math.PI * Math.Floor(angle / (2.0 * Math.PI)));

        // What a dimension just appended is given before its first picture.
        private static void PlaceWords(DxfDimension dimension)
        {
            if (!dimension.UsingDefaultTextPosition)
            {
                return;
            }

            switch (dimension)
            {
                case DxfRadialDimension radial when radial.LeaderLength > 0.0:
                    Lead(radial, radial.Center, radial.ChordPoint, radial.LeaderLength);
                    radial.LeaderLength = 0.0;
                    break;
                case DxfDiametricDimension across when across.LeaderLength > 0.0:
                    Lead(
                        across,
                        across.ChordPoint + ((across.FarChordPoint - across.ChordPoint) * 0.5),
                        across.ChordPoint,
                        across.LeaderLength
                    );
                    across.LeaderLength = 0.0;
                    break;
                case DxfRadialDimensionLarge jogged:
                    // Half way from the point measured to the far end of the jog, on the radius, as AutoCAD 2021: the maker
                    // lays the words out from there.
                    GeoVector3 out1 = jogged.ChordPoint - jogged.Center;

                    if (out1.Length > Tolerance.Default.EqualPoint)
                    {
                        GeoVector3 unit = out1 / out1.Length;
                        GeoVector3 to = jogged.JogPoint - jogged.Center;
                        double jog = (to.X * unit.X) + (to.Y * unit.Y);
                        double across = (to.Y * unit.X) - (to.X * unit.Y);
                        double far = jog - CadCommands.JogReach(2.0 * across, jogged.Dimjogang);
                        jogged.TextPosition = jogged.Center + (unit * ((far + out1.Length) / 2.0));
                        jogged.UsingDefaultTextPosition = true;
                    }

                    break;
            }
        }

        private static void Lead(DxfDimension dimension, GeoPoint3 center, GeoPoint3 chord, double length)
        {
            GeoVector3 outward = chord - center;

            if (outward.Length > Tolerance.Default.EqualPoint)
            {
                GeoPoint3 end = chord + (outward * (length / outward.Length));
                DxfDimStyleTableRecord style = dimension.GetDimstyleData();

                // Level words stand beyond the leader's end: past a landing of one arrow and the gap.
                if (style.Dimtoh)
                {
                    double measured = dimension.Measurement;
                    double reach =
                        ((style.Dimasz + Math.Abs(style.Dimgap)) * CadCommands.PositiveScale(style.Dimscale))
                        + (CadCommands.RoundWordsWidth(dimension, measured) / 2.0);
                    end = new GeoPoint3(end.X + (outward.X < 0.0 ? -reach : reach), end.Y, end.Z);
                }

                dimension.TextPosition = end;
                dimension.UsingDefaultTextPosition = false;
            }
        }
    }
}
