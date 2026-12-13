using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The upright flag of the text of a linetype's dash (flag 8 of group 74, the <c>U</c> of AutoCAD's <c>["GAS",STANDARD,S=2.54,U=0.0,X=-2.54,Y=-1.27]</c>),
    /// read and set through GeometryHelper's <c>ShapeIsUprightAt</c> and <c>SetShapeIsUprightAt</c> where the library has them
    /// (a library after 13.20.0). A library without them is read from the raw groups of the record, where the record is in a file, and
    /// cannot be written: it keeps the flag a record of a DXF came with and leaves it off in one made in code.
    /// </summary>
    internal static class CadLinetypeUpright
    {
        private static readonly MethodInfo Getter = typeof(DxfLinetypeTableRecord).GetMethod(
            "ShapeIsUprightAt",
            new[] { typeof(int) }
        );

        private static readonly MethodInfo Setter = typeof(DxfLinetypeTableRecord).GetMethod(
            "SetShapeIsUprightAt",
            new[] { typeof(int), typeof(bool) }
        );

        /// <summary>Gets whether the text of a dash is kept upright.</summary>
        /// <param name="record">The linetype.</param>
        /// <param name="index">The dash, from nought.</param>
        /// <returns>Whether flag 8 of its group 74 is set.</returns>
        internal static bool Of(DxfLinetypeTableRecord record, int index)
        {
            if (Getter != null)
            {
                return (bool)Call(Getter, record, index);
            }

            if (record.Item == null)
            {
                return false;
            }

            int dash = -1;

            foreach (DxfTypedValue group in record.Item.Groups)
            {
                if (group.TypeCode == 74 && ++dash == index)
                {
                    return int.TryParse(group.Value, out int flags) && (flags & 8) != 0;
                }
            }

            return false;
        }

        /// <summary>Sets whether the text of a dash is kept upright, where the library can write it.</summary>
        /// <param name="record">The linetype.</param>
        /// <param name="index">The dash, from nought.</param>
        /// <param name="upright">Whether it is.</param>
        internal static void Set(DxfLinetypeTableRecord record, int index, bool upright)
        {
            if (Setter != null)
            {
                Call(Setter, record, index, upright);
            }
        }

        private static object Call(MethodInfo method, DxfLinetypeTableRecord record, params object[] arguments)
        {
            try
            {
                return method.Invoke(record, arguments);
            }
            catch (TargetInvocationException e)
            {
                ExceptionDispatchInfo.Capture(e.InnerException).Throw();
                throw;
            }
        }
    }
}
