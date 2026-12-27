using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What the palette, LISP and the commands share about a HELIX: whether it is flat and how a value of it is set.</summary>
    internal static class CadHelix
    {
        /// <summary>The most turns of a helix: AutoCAD 2021 takes 500 and refuses 501.</summary>
        public const double MostTurns = 500.0;

        /// <summary>
        /// The two points STRETCH and the grips take a helix by; none for a record that holds no spline, which has no shape.
        /// </summary>
        public static IReadOnlyList<GeoPoint3> Ends(DxfHelix helix) =>
            helix.Spline.NumControlPoints > 0 ? helix.GetStretchPoints() : Array.Empty<GeoPoint3>();

        /// <summary>Whether a helix lies in one plane, a spiral of no height: what AutoCAD 2021 offsets.</summary>
        public static bool IsFlat(DxfHelix helix) => Math.Abs(helix.Height) <= Tolerance.Default.EqualPoint;

        /// <summary>
        /// Sets one value of a helix as AutoCAD 2021's <c>setpropertyvalue</c> takes it: turns up to 500, radii of nought or
        /// more. False where the helix refuses the value, which leaves it as it was, and where the value would leave it no
        /// turns: AutoCAD 2021 cannot open the DWG it saves of a helix of no turns. Where false for that reason the helix
        /// given is changed all the same, so a value is tried on a copy first.
        /// </summary>
        /// <param name="helix">The helix.</param>
        /// <param name="change">What is done to it.</param>
        public static bool TrySet(DxfHelix helix, Action<DxfHelix> change)
        {
            bool wound = helix.Turns > 0.0;

            try
            {
                change(helix);
                return !wound || helix.Turns > 0.0;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>
        /// Sets the height. One below nought turns the axis round and is that high the other way, as in AutoCAD 2021: -5 makes
        /// a helix up the Z axis 5 high down it, and -7 after it 7 high up again.
        /// </summary>
        public static bool TrySetHeight(DxfHelix helix, double height) => TrySet(helix, h =>
            {
                if (height < 0.0)
                {
                    h.AxisVector = h.AxisVector.Multiply(-1.0);
                }

                h.Height = Math.Abs(height);
            });

        /// <summary>
        /// Sets the axis, kept of length one as AutoCAD 2021 keeps (1, 1, 1) as (0.5774, 0.5774, 0.5774), and the start brought
        /// into the plane of the base about the new axis, where AutoCAD's helix starts once it is made again.
        /// </summary>
        public static bool TrySetAxis(DxfHelix helix, GeoVector3 axis) => TrySet(helix, h =>
            {
                h.AxisVector = axis.Length > 0.0 ? axis.Normalize() : axis;
                h.BaseRadius = h.BaseRadius;
            });

        /// <summary>Sets the turns: false above <see cref="MostTurns"/> and where the helix refuses them.</summary>
        public static bool TrySetTurns(DxfHelix helix, double turns) =>
            turns > 0.0 && turns <= MostTurns && TrySet(helix, h => h.Turns = turns);
    }
}
