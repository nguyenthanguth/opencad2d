using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// What a copy of an entity in its own drawing is given of its original's extension dictionary, which the library does
    /// for its own copies and gives no member for: what OpenCAD2D.Mgd's DeepCloneObjects needs.
    /// </summary>
    internal static class CadEntityCopy
    {
        /// <summary>Gives a copy the data its original keeps in its extension dictionary, and a block reference its clip, as
        /// AutoCAD's COPY does.</summary>
        internal static void KeepExtension(DxfEntity copy, DxfEntity original)
        {
            KeepClip(copy, original);
            copy.KeepExtensionOf(original);
        }

        /// <summary>
        /// Gives the copy of a block reference, moved as the reference was, its clip (XCLIP), turned inside out where the
        /// original's is: the library's copy of an entity (<c>GetTransformedCopy</c>, <c>Explode</c>) comes without it. Nothing
        /// for any other entity, and for a reference with no clip. Run inside an edit, the copy in the drawing.
        /// </summary>
        internal static void KeepClip(DxfEntity copy, DxfEntity original)
        {
            if (copy is DxfBlockReference made && original is DxfBlockReference insert)
            {
                made.KeepClipOf(insert);
                CadSpatialClips.KeepInverted(insert, made);
            }
        }

        // The clipped reference each copy made in no drawing came from, until the copy stands in one and can be clipped.
        private static readonly ConditionalWeakTable<DxfEntity, DxfBlockReference> Awaiting =
            new ConditionalWeakTable<DxfEntity, DxfBlockReference>();

        /// <summary>
        /// Notes, for a copy of a block reference made in no drawing, the clipped reference it is a copy of, or the one its
        /// original was noted to be a copy of; <see cref="KeepClips"/> gives the copy its clip once it stands in the drawing.
        /// Returns the copy.
        /// </summary>
        internal static DxfEntity Remember(DxfEntity copy, DxfEntity original)
        {
            if (copy is DxfBlockReference && !Awaiting.TryGetValue(copy, out _))
            {
                if (!Awaiting.TryGetValue(original, out DxfBlockReference clipped))
                {
                    clipped = original is DxfBlockReference insert && insert.SpatialFilter != null ? insert : null;
                }

                if (clipped != null)
                {
                    Awaiting.Add(copy, clipped);
                }
            }

            return copy;
        }

        /// <summary>Gives the copies <see cref="Remember"/> noted their clips. Run inside an edit, the copies in the drawing.</summary>
        internal static void KeepClips(IEnumerable<DxfEntity> copies)
        {
            foreach (DxfEntity copy in copies)
            {
                if (Awaiting.TryGetValue(copy, out DxfBlockReference original))
                {
                    Awaiting.Remove(copy);
                    KeepClip(copy, original);
                }
            }
        }

        // How alike the three scales of a reference are in size for its explode to keep the clips of the references it holds:
        // AutoCAD 2021 keeps them at 1 and 1.0000000000001 and drops them at 1 and 1.00000000001.
        private static readonly Tolerance AlikeScales = new Tolerance(1E-12, 1E-12);

        /// <summary>
        /// Gives the references that exploding a block reference put into the drawing the clips of those its block holds, as
        /// AutoCAD 2021's EXPLODE does: each clip as it is (a clip is kept against the block, so that it turns, scales and
        /// mirrors with the reference), where the exploded reference's scales are alike in size (-1, 1, 1 and 2, 2, 2), and
        /// none where they are not (2, 3, 2 or 1, 1, 3). Run inside an edit, the pieces in the drawing.
        /// </summary>
        /// <param name="exploded">The reference exploded.</param>
        /// <param name="pieces">What took its place.</param>
        internal static void KeepNestedClips(DxfBlockReference exploded, IReadOnlyList<DxfEntity> pieces)
        {
            GeoVector3 scale = exploded.ScaleFactors;
            double x = Math.Abs(scale.X);

            if (
                exploded.BlockTableRecord == null
                || Math.Abs(x - Math.Abs(scale.Y)) > AlikeScales.EqualPoint
                || Math.Abs(x - Math.Abs(scale.Z)) > AlikeScales.EqualPoint
            )
            {
                return;
            }

            // The library moves the references of a block one by one, in the block's order, where the placing is alike in scale.
            Func<DxfEntity, bool> kept = CadConstructionGeometry.KeptByExploding(exploded);
            List<DxfBlockReference> held = exploded
                .BlockTableRecord.OfType<DxfBlockReference>()
                .Where(e => kept(e))
                .ToList();
            List<DxfBlockReference> made = pieces.OfType<DxfBlockReference>().ToList();

            if (
                held.Count != made.Count
                || held.Where((e, i) => !string.Equals(e.Name, made[i].Name, StringComparison.Ordinal)).Any()
            )
            {
                return;
            }

            for (int i = 0; i < held.Count; i++)
            {
                KeepClip(made[i], held[i]);
            }
        }

        /// <summary>
        /// Exchanges the extension dictionaries of two objects of one drawing, each with what it holds, for
        /// OpenCAD2D.Mgd's SwapIdWith.
        /// </summary>
        internal static void SwapExtensions(DxfDBObject one, DxfDBObject two)
        {
            DxfFile file = one.Item.File;
            string first = file.ExtensionDictionaryOf(one.Item);
            string second = file.ExtensionDictionaryOf(two.Item);
            DxfItem mine = first == null ? null : file.ObjectItem(first);
            DxfItem theirs = second == null ? null : file.ObjectItem(second);
            file.SetExtensionDictionary(one.Item, second);
            file.SetExtensionDictionary(two.Item, first);

            if (mine != null)
            {
                DxfField.Reown(file, mine, one.Handle, two.Handle);
            }

            if (theirs != null)
            {
                DxfField.Reown(file, theirs, two.Handle, one.Handle);
            }
        }
    }
}
