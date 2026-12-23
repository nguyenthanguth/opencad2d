using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The construction geometry of a block, BCONSTRUCTION's, as AutoCAD 2021 keeps it: an object made invisible, so that no
    /// block reference draws it, with the extended data of ACAD_BCONSTRUCTION, a 1070 of 1, which tells it from an object a
    /// visibility state hides. The Block Editor draws it dashed and grey.
    /// </summary>
    internal static class CadConstructionGeometry
    {
        private const string Application = "ACAD_BCONSTRUCTION";

        /// <summary>Whether an object is construction geometry.</summary>
        internal static bool Is(DxfEntity entity)
        {
            IReadOnlyList<DxfTypedValue> data = entity.GetXDataForApplication(Application);

            if (data == null)
            {
                return false;
            }

            foreach (DxfTypedValue group in data)
            {
                if (group.TypeCode == 1070)
                {
                    return group.Value?.Trim() == "1";
                }
            }

            return false;
        }

        /// <summary>The construction geometry of a block, in the block's order.</summary>
        internal static List<DxfEntity> Of(DxfBlockTableRecord block) =>
            block.Where(e => !e.IsErased && Is(e)).ToList();

        /// <summary>Makes an object construction geometry.</summary>
        internal static void Convert(DxfEntity entity)
        {
            entity.XData = new[] { new DxfTypedValue(1001, Application), new DxfTypedValue(1070, "1") };
            entity.Visible = false;
        }

        /// <summary>
        /// Gives construction geometry back as ordinary geometry. An object a visibility parameter governs is left as the first
        /// state has it, which <see cref="DxfBlockVisibility.KeepFirstState"/> sees to.
        /// </summary>
        internal static void Revert(DxfEntity entity)
        {
            entity.XData = new[] { new DxfTypedValue(1001, Application) };
            entity.Visible = true;
        }

        /// <summary>
        /// Keeps the construction geometry of a block invisible, after the library has shown the objects of a visibility state:
        /// in the definition, and in the anonymous block of a block reference set to a state that lists one.
        /// </summary>
        internal static void KeepHidden(DxfBlockTableRecord block)
        {
            foreach (DxfEntity entity in block)
            {
                if (!entity.IsErased && entity.Visible && Is(entity))
                {
                    entity.Visible = false;
                }
            }
        }
    }
}
