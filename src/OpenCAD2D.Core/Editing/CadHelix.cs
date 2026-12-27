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
        /// more, a height below nought as above it. False where the helix refuses the value, which leaves it as it was.
        /// </summary>
        /// <param name="helix">The helix.</param>
        /// <param name="change">What is done to it.</param>
        public static bool TrySet(DxfHelix helix, Action<DxfHelix> change)
        {
            try
            {
                change(helix);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        /// <summary>Sets the turns: false above <see cref="MostTurns"/> and where the helix refuses them.</summary>
        public static bool TrySetTurns(DxfHelix helix, double turns) =>
            turns > 0.0 && turns <= MostTurns && TrySet(helix, h => h.Turns = turns);
    }
}
