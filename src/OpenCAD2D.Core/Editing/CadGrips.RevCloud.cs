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
        /// Returns empty when GRIPS is 0 or the entity lies on a locked layer; when GRIPS is 1, <see cref="CadGripKind.SegmentMiddle"/>
        /// grips are omitted while each remaining grip keeps its original <see cref="CadGrip.Index"/>.
        /// </summary>
        /// <param name="document">The document the entity is in.</param>
        /// <param name="entity">The entity.</param>
        /// <returns>The grips in ascending <see cref="CadGrip.Index"/> order; empty for an entity with none, when GRIPS is 0, or on a locked layer.</returns>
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

        /// <summary>The grips as <see cref="Shown"/> gives them, those of an xline, ray or spline method switch as <see cref="OfAt"/> places them.</summary>
        internal static IReadOnlyList<CadGrip> ShownAt(
            CadDocument document,
            DxfEntity entity,
            double unitsPerPixel,
            int gripSize = 5
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (entity == null)
            {
                throw new ArgumentNullException(nameof(entity));
            }

            if (ShowsNoGrips(document, entity))
            {
                return Array.Empty<CadGrip>();
            }

            return CadObjectOverrules.Current is { } overrules
                ? ToolShown(overrules, document, entity, unitsPerPixel, gripSize)
                : AppShown(document, entity, unitsPerPixel, gripSize);
        }

        private static IReadOnlyList<CadGrip> ToolShown(
            CadObjectOverrules overrules,
            CadDocument document,
            DxfEntity entity,
            double unitsPerPixel,
            int gripSize
        ) =>
            overrules.Grips(document, entity, unitsPerPixel, gripSize)
            ?? AppShown(document, entity, unitsPerPixel, gripSize);

        // The app's own grips of an entity that shows some.
        private static IReadOnlyList<CadGrip> AppShown(
            CadDocument document,
            DxfEntity entity,
            double unitsPerPixel,
            int gripSize
        )
        {
            IReadOnlyList<CadGrip> grips = document.RevCloudGrips ? CadCommands.RevCloudFewGrips(entity) : null;

            if (grips == null)
            {
                IReadOnlyList<CadGrip> own = OfAt(entity, unitsPerPixel, document, gripSize);

                if (entity is DxfBlockReference insert && document.GripBlock)
                {
                    var combined = new List<CadGrip>(own);
                    AppendBlockSubEntityGrips(insert, unitsPerPixel, combined);
                    grips = combined;
                }
                else
                {
                    grips = own;
                }
            }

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

        /// <summary>Whether an entity shows no grip at all, as AutoCAD 2021 shows none with GRIPS = 0 or on a locked layer.</summary>
        internal static bool ShowsNoGrips(CadDocument document, DxfEntity entity) =>
            document.Grips == 0 || CadLayerEditor.IsLocked(document.Database, entity.Layer);

        /// <summary>Finds the grip with <see cref="CadGrip.Index"/> equal to <paramref name="gripIndex"/> in a grip list; null if absent.</summary>
        internal static CadGrip FindByIndex(IReadOnlyList<CadGrip> grips, int gripIndex)
        {
            if (grips == null || gripIndex < 0)
            {
                return null;
            }

            if (gripIndex < grips.Count && grips[gripIndex].Index == gripIndex)
            {
                return grips[gripIndex];
            }

            for (int i = 0; i < grips.Count; i++)
            {
                if (grips[i].Index == gripIndex)
                {
                    return grips[i];
                }
            }

            return null;
        }

        /// <summary>Finds the shown grip of <paramref name="entity"/> carrying <paramref name="gripIndex"/>; null if hidden or absent.</summary>
        internal static CadGrip FindShown(
            CadDocument document,
            DxfEntity entity,
            int gripIndex,
            double unitsPerPixel = 0.0,
            int gripSize = 5
        ) => FindByIndex(ShownAt(document, entity, unitsPerPixel, gripSize), gripIndex);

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
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-revision-cloud-would-be-too"));
            }

            return Reshape(document, handle, property, was, went, () =>
                CadCommands.RevCloudRegrow((DxfPolyline)document.FindEntity(handle), gripIndex, to, true)
            );
        }

        private static CadEditResult AddRevCloudVertex(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 point
        )
        {
            var cloud = (DxfPolyline)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, cloud.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            if (!CadCommands.RevCloudAddCorner(cloud, gripIndex, point, false))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-revision-cloud-cannot-add-a"));
            }

            CadGrip found = FindShown(document, cloud, gripIndex);
            GeoPoint2 was = found != null ? found.Point : default;
            return Reshape(
                document,
                handle,
                "Add vertex", // not translated: the name of an edit, read by programs
                CadCommands.Values(was.X, was.Y),
                CadCommands.Values(point.X, point.Y),
                () => CadCommands.RevCloudAddCorner((DxfPolyline)document.FindEntity(handle), gripIndex, point, true)
            );
        }

        private static CadEditResult RemoveRevCloudVertex(CadDocument document, string handle, int gripIndex)
        {
            var cloud = (DxfPolyline)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, cloud.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            if (!CadCommands.RevCloudRemoveCorner(cloud, gripIndex, false))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.a-revision-cloud-keeps-at-least"));
            }

            CadGrip found = FindShown(document, cloud, gripIndex);
            GeoPoint2 was = found != null ? found.Point : default;
            return Reshape(document, handle, "Remove vertex", CadCommands.Values(was.X, was.Y), null, () => // not translated: the name of an edit, read by programs
                CadCommands.RevCloudRemoveCorner((DxfPolyline)document.FindEntity(handle), gripIndex, true)
            );
        }

        private static CadEditResult ConvertRevCloudToArc(
            CadDocument document,
            string handle,
            int gripIndex,
            GeoPoint2 point
        )
        {
            var cloud = (DxfPolyline)document.FindEntity(handle);

            if (CadLayerEditor.IsLocked(document.Database, cloud.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            if (!CadCommands.RevCloudConvertToArc(cloud, gripIndex, point, false))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.grips.the-three-points-of-the-arc"));
            }

            CadGrip found = FindShown(document, cloud, gripIndex);
            GeoPoint2 was = found != null ? found.Point : default;
            return Reshape(
                document,
                handle,
                "Convert to arc", // not translated: the name of an edit, read by programs
                CadCommands.Values(was.X, was.Y),
                CadCommands.Values(point.X, point.Y),
                () => CadCommands.RevCloudConvertToArc((DxfPolyline)document.FindEntity(handle), gripIndex, point, true)
            );
        }
    }
}
