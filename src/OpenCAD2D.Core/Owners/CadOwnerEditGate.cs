using System;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The gate a document asks before it changes an entity, made from the owners registered with it: an entity with no
    /// owner tag is edited freely, one of an owner is edited as that owner's <see cref="CadEditRule"/> says (a move only,
    /// nothing at all, or anything), and a refusal says why in the words the command line shows.
    /// </summary>
    public sealed class CadOwnerEditGate : ICadEditGate
    {
        private readonly CadOwnerRegistry _registry;

        /// <summary>Makes a gate over a registry of owners.</summary>
        /// <param name="registry">The registry.</param>
        /// <exception cref="ArgumentNullException">Thrown when the registry is null.</exception>
        public CadOwnerEditGate(CadOwnerRegistry registry)
        {
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        }

        /// <inheritdoc/>
        public bool Allows(CadDocument document, DxfEntity entity, CadEditRecord record, out string reason)
        {
            reason = null;

            if (entity == null || record == null || record.Kind == CadEditRecordKind.Added)
            {
                return true;
            }

            CadEditRule rule = _registry.GetEditRule(entity);

            if (rule == CadEditRule.Free || CadOwnerRegistry.Allows(rule, KindOf(record)))
            {
                return true;
            }

            reason = Refusal(rule == CadEditRule.MoveOnly, Describe(entity));
            return false;
        }

        private static string Refusal(bool moveOnly, string kind) =>
            moveOnly
                ? CadTexts.Format("cmd.owners.belongs-to-the-model-move-only", kind)
                : CadTexts.Format("cmd.owners.belongs-to-the-model-fixed", kind);

        // A refusal about a dimension, naming it "dimension" and not by its type; another gate's words are only cut.
        internal static string AsADimension(string reason, DxfEntity entity)
        {
            string kind = Describe(entity);
            string dimension = CadTexts.Get("cmd.common.kind-dimension");

            foreach (bool moveOnly in new[] { true, false })
            {
                if (reason == Refusal(moveOnly, kind))
                {
                    return Refusal(moveOnly, dimension);
                }
            }

            return reason.Replace("This " + kind + " ", "This dimension "); // not translated: another gate's words
        }

        /// <summary>Gets which kind of edit of the owner contract a planned change is: a transformation is the move, rotation, scale or mirror its property names, a grip drag that only translates (an insertion point, a centre, a middle grip) is a move, and reshaping is a grip edit.</summary>
        /// <param name="record">The planned change.</param>
        /// <returns>The kind.</returns>
        public static CadEditKind KindOf(CadEditRecord record)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            switch (record.Kind)
            {
                case CadEditRecordKind.Erased:
                    return CadEditKind.Erase;
                case CadEditRecordKind.PropertyChanged:
                    return CadEditKind.Property;
                case CadEditRecordKind.Transformed:
                    switch (record.Property)
                    {
                        case "Move":
                            return CadEditKind.Move;
                        case "Rotate":
                            return CadEditKind.Rotate;
                        case "Scale":
                            return CadEditKind.Scale;
                        case "Mirror":
                            return CadEditKind.Mirror;
                        default:
                            return
                                record.Property != null && record.Property.StartsWith("Grip", StringComparison.Ordinal)
                                ? CadEditKind.Move
                                : CadEditKind.Grip;
                    }

                default:
                    return CadEditKind.Grip;
            }
        }

        internal static string Describe(DxfEntity entity)
        {
            string name = entity.GetType().Name;

            if (name.StartsWith("Dxf", StringComparison.Ordinal))
            {
                name = name.Substring(3);
            }

            if (name == "DBText")
            {
                name = "text";
            }

            if (name == "MText")
            {
                name = "multiline text"; // not translated: what a sentence is chosen by
            }

            if (name == "BlockReference")
            {
                name = "block";
            }

            return KindWord(name.ToLowerInvariant());
        }

        // The word a refusal says of the object, by a key for each kind there is, so that it is translated in the sentence.
        internal static string KindWord(string name)
        {
            switch (name)
            {
                case "aligneddimension":
                    return CadTexts.Get("cmd.common.kind-aligneddimension");
                case "arc":
                    return CadTexts.Get("cmd.common.kind-arc");
                case "arcdimension":
                    return CadTexts.Get("cmd.common.kind-arcdimension");
                case "block":
                    return CadTexts.Get("cmd.common.kind-block");
                case "circle":
                    return CadTexts.Get("cmd.common.kind-circle");
                case "dbpoint":
                    return CadTexts.Get("cmd.common.kind-dbpoint");
                case "text":
                    return CadTexts.Get("cmd.common.kind-text");
                case "diametricdimension":
                    return CadTexts.Get("cmd.common.kind-diametricdimension");
                case "ellipse":
                    return CadTexts.Get("cmd.common.kind-ellipse");
                case "face":
                    return CadTexts.Get("cmd.common.kind-face");
                case "hatch":
                    return CadTexts.Get("cmd.common.kind-hatch");
                case "helix":
                    return CadTexts.Get("cmd.common.kind-helix");
                case "leader":
                    return CadTexts.Get("cmd.common.kind-leader");
                case "line":
                    return CadTexts.Get("cmd.common.kind-line");
                case "lineangulardimension2":
                    return CadTexts.Get("cmd.common.kind-lineangulardimension2");
                case "minsertblock":
                    return CadTexts.Get("cmd.common.kind-minsertblock");
                case "mleader":
                    return CadTexts.Get("cmd.common.kind-mleader");
                case "multiline text":
                    return CadTexts.Get("cmd.common.kind-multiline-text");
                case "ole2frame":
                    return CadTexts.Get("cmd.common.kind-ole2frame");
                case "ordinatedimension":
                    return CadTexts.Get("cmd.common.kind-ordinatedimension");
                case "pdfunderlay":
                    return CadTexts.Get("cmd.common.kind-pdfunderlay");
                case "point3angulardimension":
                    return CadTexts.Get("cmd.common.kind-point3angulardimension");
                case "polyfacemesh":
                    return CadTexts.Get("cmd.common.kind-polyfacemesh");
                case "polygonmesh":
                    return CadTexts.Get("cmd.common.kind-polygonmesh");
                case "polyline":
                    return CadTexts.Get("cmd.common.kind-polyline");
                case "polyline2d":
                    return CadTexts.Get("cmd.common.kind-polyline2d");
                case "polyline3d":
                    return CadTexts.Get("cmd.common.kind-polyline3d");
                case "radialdimension":
                    return CadTexts.Get("cmd.common.kind-radialdimension");
                case "radialdimensionlarge":
                    return CadTexts.Get("cmd.common.kind-radialdimensionlarge");
                case "rasterimage":
                    return CadTexts.Get("cmd.common.kind-rasterimage");
                case "ray":
                    return CadTexts.Get("cmd.common.kind-ray");
                case "rotateddimension":
                    return CadTexts.Get("cmd.common.kind-rotateddimension");
                case "solid":
                    return CadTexts.Get("cmd.common.kind-solid");
                case "spline":
                    return CadTexts.Get("cmd.common.kind-spline");
                case "table":
                    return CadTexts.Get("cmd.common.kind-table");
                case "tolerance":
                    return CadTexts.Get("cmd.common.kind-tolerance");
                case "unknownentity":
                    return CadTexts.Get("cmd.common.kind-unknownentity");
                case "viewport":
                    return CadTexts.Get("cmd.common.kind-viewport");
                case "wipeout":
                    return CadTexts.Get("cmd.common.kind-wipeout");
                case "xline":
                    return CadTexts.Get("cmd.common.kind-xline");
                case "mline":
                    return CadTexts.Get("cmd.common.kind-mline");
                case "shape":
                    return CadTexts.Get("cmd.common.kind-shape");
                case "trace":
                    return CadTexts.Get("cmd.common.kind-trace");
                case "attributedefinition":
                    return CadTexts.Get("cmd.common.kind-attributedefinition");
                case "attribute":
                    return CadTexts.Get("cmd.common.kind-attribute");
                case "dbtext":
                    return CadTexts.Get("cmd.common.kind-dbtext");
                case "mtext":
                    return CadTexts.Get("cmd.common.kind-mtext");
                case "multiline":
                    return CadTexts.Get("cmd.common.kind-multiline");
                case "blockreference":
                    return CadTexts.Get("cmd.common.kind-blockreference");
                case "3dsolid":
                    return CadTexts.Get("cmd.common.kind-3dsolid");
                case "region":
                    return CadTexts.Get("cmd.common.kind-region");
                case "body":
                    return CadTexts.Get("cmd.common.kind-body");
                case "surface":
                    return CadTexts.Get("cmd.common.kind-surface");
                default:
                    return name;
            }
        }
    }
}
