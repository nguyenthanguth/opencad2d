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

        /// <summary>
        /// What AutoCAD 2021's EXPLODE leaves of the pieces of a block reference: no construction geometry, and of a block with
        /// visibility states nothing invisible; an invisible object of another block stays, invisible.
        /// </summary>
        internal static IReadOnlyList<DxfEntity> Exploded(DxfBlockReference insert, IReadOnlyList<DxfEntity> pieces)
        {
            Func<DxfEntity, bool> kept = KeptByExploding(insert);
            return pieces.Where(kept).ToList();
        }

        /// <summary>Which objects of a block reference an explode of it keeps, as <see cref="Exploded"/> says.</summary>
        internal static Func<DxfEntity, bool> KeptByExploding(DxfBlockReference insert)
        {
            bool states =
                (insert.DynamicBlockTableRecord ?? insert.BlockTableRecord)?.GetVisibilityStates().Any() == true;
            return piece => !Is(piece) && (piece.Visible || !states);
        }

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
    }
}
