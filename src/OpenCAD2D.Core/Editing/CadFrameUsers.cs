using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The entities whose frames a system variable decides: the images IMAGEFRAME frames, and the clipped references XCLIPFRAME
    /// shows the boundary of. A change of the variable draws these again and nothing else (see
    /// <see cref="CadEditRecord.RedrawsFrames"/>).
    /// </summary>
    internal static class CadFrameUsers
    {
        /// <summary>
        /// The images of the drawing, as the records <see cref="CadEditRecord.Redrawn"/> keeps: each in a space as itself, each in a
        /// block as the INSERTs that draw the block. A drawing with no image gives none, and nothing is drawn again.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="label">The label of the change the records are made for.</param>
        /// <returns>The records, in the order of the blocks and of the entities in them.</returns>
        internal static IReadOnlyList<CadEditRecord> OfImages(CadDocument document, string label) =>
            Redrawn(document, label, "IMAGE", entity => entity is DxfRasterImage);

        /// <summary>
        /// The references of the drawing that are clipped (XCLIP), as the records <see cref="CadEditRecord.Redrawn"/> keeps: each
        /// in a space as itself, each in a block as the INSERTs that draw the block. A reference whose clip is off is among them,
        /// for its frame is drawn again when the clip is switched on.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="label">The label of the change the records are made for.</param>
        /// <returns>The records, in the order of the blocks and of the entities in them.</returns>
        internal static IReadOnlyList<CadEditRecord> OfClippedReferences(CadDocument document, string label) =>
            Redrawn(document, label, "INSERT", entity =>
                entity is DxfBlockReference reference && reference.DrawnFilter != null
            );

        private static IReadOnlyList<CadEditRecord> Redrawn(
            CadDocument document,
            string label,
            string type,
            Func<DxfEntity, bool> draws
        )
        {
            var reading = new List<KeyValuePair<DxfBlockTableRecord, DxfEntity>>();

            foreach (DxfBlockTableRecord holder in document.Database.BlockTable)
            {
                foreach (DxfItem item in holder.WalkedItems(out _, out _, out _))
                {
                    if (item.IsRemoved || !string.Equals(item.Type, type, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    DxfEntity entity = DxfEntity.Of(item);

                    if (entity != null && !entity.IsErased && draws(entity))
                    {
                        reading.Add(new KeyValuePair<DxfBlockTableRecord, DxfEntity>(holder, entity));
                    }
                }
            }

            return CadDimStyleEditor.Redrawn(document, reading, label, false);
        }
    }
}
