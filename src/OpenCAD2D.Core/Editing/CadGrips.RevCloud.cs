using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The grips of a revision cloud while REVCLOUDGRIPS is on, as AutoCAD 2021's <c>GetGripPoints</c> gives them.</summary>
    public static partial class CadGrips
    {
        /// <summary>
        /// Gets the grips of an entity as a document shows them: those <see cref="Of"/> gives, but for a revision
        /// cloud while the document's <see cref="CadDocument.RevCloudGrips"/> is on, which has the few grips of the shape it
        /// goes round. A cloud (a closed polyline of six vertices or more with REVCLOUD's data) round a rectangle (0, 0) to
        /// (60, 40) with arcs 10 long has eight: (0, 0), (0, 20), (0, 40), (30, 40), (60, 40), (60, 20), (60, 0) and (30, 0), a
        /// vertex grip at each corner and a middle grip at each side in turn from the first vertex. A cloud round the polygon
        /// (100, 0), (160, 0), (160, 40), (130, 60), (100, 40) has ten, (130, 60) among them, a corner the arcs cut off. A cloud
        /// round a circle has five, its centre and its quadrants to the right, left, above and below. Dragging one draws the
        /// cloud again along the new shape (see <see cref="Drag"/>); the grips of its vertices come back with REVCLOUDGRIPS 0.
        /// </summary>
        /// <param name="document">The document the entity is in.</param>
        /// <param name="entity">The entity.</param>
        /// <returns>The grips in the order of their indices; empty for an entity with none.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the entity is null.</exception>
        public static IReadOnlyList<CadGrip> Shown(CadDocument document, DxfEntity entity)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            return ShownAt(document, entity, 0.0);
        }

        /// <summary>The grips as <see cref="Shown"/> gives them, those of an xline or a ray as <see cref="OfAt"/> places them.</summary>
        internal static IReadOnlyList<CadGrip> ShownAt(CadDocument document, DxfEntity entity, double unitsPerPixel)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            // AutoCAD 2021: GRIPS = 0 hides all grips, and objects on locked layers show no grips.
            if (document.Grips == 0 || CadLayerEditor.IsLocked(document.Database, entity.Layer))
            {
                return Array.Empty<CadGrip>();
            }

            IReadOnlyList<CadGrip> grips = (document.RevCloudGrips ? CadCommands.RevCloudFewGrips(entity) : null)
                ?? OfAt(entity, unitsPerPixel);

            // AutoCAD 2021: GRIPS = 1 hides additional polyline segment midpoint grips while keeping vertex indices intact.
            if (document.Grips == 1 && grips.Count > 0)
            {
                bool hasMidpoint = false;

                for (int i = 0; i < grips.Count; i++)
                {
                    if (grips[i].Kind == CadGripKind.SegmentMiddle)
                    {
                        hasMidpoint = true;
                        break;
                    }
                }

                if (hasMidpoint)
                {
                    var filtered = new List<CadGrip>(grips.Count);

                    for (int i = 0; i < grips.Count; i++)
                    {
                        if (grips[i].Kind != CadGripKind.SegmentMiddle)
                        {
                            filtered.Add(grips[i]);
                        }
                    }

                    return filtered;
                }
            }

            return grips;
        }

        /// <summary>A grip of a cloud with few grips dragged: the cloud drawn again along its shape as the grip changes it.</summary>
        private static CadEditResult DragRevCloud(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 to,
            string property,
            string was,
            string went
        )
        {
            if (!CadCommands.RevCloudRegrow((DxfPolyline)document.FindEntity(handle), gripIndex, to, false))
            {
                return CadEditResult.Refuse("The revision cloud would be too small for its arcs.");
            }

            return Reshape(document, handle, property, was, went, () =>
                CadCommands.RevCloudRegrow((DxfPolyline)document.FindEntity(handle), gripIndex, to, true)
            );
        }
    }
}
