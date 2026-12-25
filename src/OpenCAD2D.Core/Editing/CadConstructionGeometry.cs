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

        /// <summary>
        /// The piece an explode of a block reference makes of each object of its block, by the object's handle: the objects
        /// the explode keeps and the pieces, read side by side; null where they do not go one for one, as with a nested
        /// reference taken apart. Attribute definitions are left out of both.
        /// </summary>
        /// <param name="insert">The reference, not yet erased.</param>
        /// <param name="pieces">What the explode makes of it.</param>
        /// <param name="added">The pieces that are no object of the block, as the texts BURST makes of attributes; null for none.</param>
        internal static Dictionary<string, DxfEntity> PiecesOf(
            DxfBlockReference insert,
            IReadOnlyList<DxfEntity> pieces,
            ICollection<DxfEntity> added = null
        )
        {
            DxfBlockTableRecord block = insert.BlockTableRecord;

            if (block == null)
            {
                return null;
            }

            Func<DxfEntity, bool> kept = KeptByExploding(insert);
            List<DxfEntity> definitions = block
                .Where(e => !e.IsErased && kept(e) && !(e is DxfAttributeDefinition))
                .ToList();
            List<DxfEntity> of = pieces
                .Where(p => !(p is DxfAttributeDefinition) && added?.Contains(p) != true)
                .ToList();

            if (
                definitions.Count != of.Count
                || definitions.Zip(of, (d, p) => d.GetType() != p.GetType()).Any(differs => differs)
            )
            {
                return null;
            }

            var made = new Dictionary<string, DxfEntity>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < definitions.Count; i++)
            {
                made[definitions[i].Handle] = of[i];
            }

            return made;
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
