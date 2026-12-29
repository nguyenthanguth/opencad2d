using System;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The conversions and checks the wrappers made from Tables/Wrappers.tsv call.</summary>
    internal static partial class Wrapping
    {
        // AutoCAD 2021 refuses a normal of length 9e-6 and takes one of 1e-5.
        private const double ShortestNormal = 1e-5;

        // A new object of the library, what it refuses told as AutoCAD's exception.
        internal static T Made<T>(Func<T> make)
        {
            T made = default;
            Refusals.Run(() => made = make());
            return made;
        }

        internal static void Direction(Vector3d normal)
        {
            if (normal.Length < ShortestNormal)
            {
                throw new Exception(ErrorStatus.DegenerateGeometry);
            }
        }

        internal static void Corner(short index)
        {
            if (index < 0 || index > 3)
            {
                throw new Exception(ErrorStatus.InvalidIndex);
            }
        }
    }
}
