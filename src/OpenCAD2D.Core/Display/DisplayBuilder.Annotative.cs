using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    internal sealed partial class DisplayBuilder
    {
        private const string ContextManagerName = "AcDbContextDataManager";
        private const string ContextDataMarker = "AcDbObjectContextData";
        private const string ScaleContextMarker = "AcDbAnnotScaleObjectContextData";
        private const string HatchContextMarker = "AcDbHatchObjectContextData";
        private const string HatchScaleContextType = "ACDB_HATCHSCALECONTEXTDATA_CLASS";

        private bool? _allVisibleOverride;

        /// <summary>Per-scale position, alignment and rotation read from an annotative text's context object.</summary>
        internal struct TextContextOverride
        {
            public bool HasPosition;
            public GeoPoint3 Position;
            public double OcsPosX;
            public double OcsPosY;
            public bool HasAlignment;
            public GeoPoint3 AlignmentPoint;
            public double OcsAlignX;
            public double OcsAlignY;
            public bool HasRotation;
            public double Rotation;
            public bool HasHorizontalMode;
            public DxfTextHorizontalMode HorizontalMode;
        }

        /// <summary>Resolves the <see cref="CadSpace"/> owning <paramref name="space"/> in <see cref="_document"/>, or null when unavailable.</summary>
        private CadSpace SpaceOf(DxfBlockTableRecord space)
        {
            if (_document == null || space == null)
            {
                return null;
            }

            foreach (CadSpace each in _document.Spaces)
            {
                if (ReferenceEquals(each.Block, space))
                {
                    return each;
                }
            }

            return null;
        }

        /// <summary>
        /// Resolves the <see cref="DxfLayout"/> owning <paramref name="space"/> (Model or Paper Space), or null when not found.
        /// </summary>
        private DxfLayout LayoutOf(DxfBlockTableRecord space)
        {
            if (space == null)
            {
                return null;
            }

            if (_document != null)
            {
                foreach (CadSpace each in _document.Spaces)
                {
                    if (ReferenceEquals(each.Block, space) && each.Layout != null)
                    {
                        return each.Layout;
                    }
                }
            }

            foreach (DxfLayout layout in _database.Layouts)
            {
                if (ReferenceEquals(layout.BlockTableRecord, space))
                {
                    return layout;
                }
            }

            return null;
        }

        /// <summary>
        /// Finds the context record (<see cref="DxfItem"/>) of <paramref name="entity"/> for <paramref name="at"/>:
        /// the context whose scale handle matches <paramref name="at"/>, or the default context when <paramref name="allVisible"/>
        /// is true and <paramref name="at"/> is unsupported. Returns false when no context applies or the entity has none.
        /// </summary>
        internal static bool TryResolveScaleContext(
            DxfDBObject entity,
            DxfAnnotationScale at,
            bool allVisible,
            string primaryType,
            string secondaryType,
            out DxfItem target
        )
        {
            target = null;
            DxfItem item = entity?.Item;

            if (
                item == null
                || at == null
                || (string.IsNullOrEmpty(at.Handle) && string.IsNullOrEmpty(at.Name))
                || (item.CopiedContexts == null && item.File.ExtensionDictionaryOf(item) == null)
                || entity.Annotative != DxfAnnotativeStates.True
            )
            {
                return false;
            }

            IReadOnlyList<DxfItem> contexts = ContextItemsOf(entity);

            if (contexts == null || contexts.Count == 0)
            {
                return false;
            }

            DxfItem matched = null;
            DxfItem fallback = null;
            DxfItem first = null;
            DxfFile targetFile = at.Item?.File;

            for (int i = 0; i < contexts.Count; i++)
            {
                DxfItem ctx = contexts[i];

                if (ctx.Type != primaryType && ctx.Type != secondaryType)
                {
                    continue;
                }

                string marker = null;
                string scaleHandle = null;
                bool isDefault = false;

                foreach (DxfTypedValue group in ctx.File.ObjectGroupsOf(ctx))
                {
                    if (group.TypeCode == 100)
                    {
                        marker = group.Value.Trim();
                    }
                    else if (group.TypeCode == 290 && marker == ContextDataMarker)
                    {
                        isDefault = group.Value.Trim() == "1";
                    }
                    else if (group.TypeCode == 340 && marker == ScaleContextMarker && scaleHandle == null)
                    {
                        scaleHandle = group.Value.Trim();
                    }
                }

                if (first == null)
                {
                    first = ctx;
                }

                if (fallback == null && isDefault)
                {
                    fallback = ctx;
                }

                if (matched == null && !string.IsNullOrEmpty(scaleHandle))
                {
                    DxfFile ctxSource =
                        ctx.File != null && ctx.File.IsDetached && ctx.File.Origin != null ? ctx.File.Origin : ctx.File;
                    bool sameFile = targetFile != null && ReferenceEquals(ctxSource, targetFile);
                    bool isMatch;

                    if (sameFile)
                    {
                        isMatch = string.Equals(scaleHandle, at.Handle, StringComparison.OrdinalIgnoreCase);
                    }
                    else if (!string.IsNullOrEmpty(at.Name))
                    {
                        string scaleName = ScaleNameOf(ctx, scaleHandle);
                        isMatch =
                            !string.IsNullOrEmpty(scaleName)
                            && string.Equals(scaleName, at.Name, StringComparison.OrdinalIgnoreCase);
                    }
                    else
                    {
                        isMatch = false;
                    }

                    if (isMatch)
                    {
                        matched = ctx;
                    }
                }
            }

            target = matched ?? (allVisible ? fallback ?? first : null);
            return target != null;
        }

        /// <summary>
        /// Reads the scale name (group 300) of the <c>SCALE</c> object referenced by <paramref name="scaleHandle"/> in
        /// <paramref name="ctx"/>'s owning or origin DXF file, enabling scale matching for detached clones across databases.
        /// </summary>
        private static string ScaleNameOf(DxfItem ctx, string scaleHandle)
        {
            if (ctx?.File == null || string.IsNullOrEmpty(scaleHandle))
            {
                return null;
            }

            DxfFile source = ctx.File.IsDetached && ctx.File.Origin != null ? ctx.File.Origin : ctx.File;
            DxfItem scaleItem = source.ObjectItem(scaleHandle);

            if (scaleItem == null)
            {
                return null;
            }

            foreach (DxfTypedValue group in source.ObjectGroupsOf(scaleItem))
            {
                if (group.TypeCode == 300)
                {
                    return group.Value?.Trim();
                }
            }

            return null;
        }

        // An object of the drawing that is marked annotative and whose context data manager holds no context of a scale is shown
        // at none, so AutoCAD 2021 draws it nowhere, in a space or a block, whatever ANNOALLVISIBLE and CANNOSCALE say (C68).
        // An INSERT and its ATTRIBs are shown at 1:1 then, as their block makes them annotative; an entity in no block, as a
        // preview draws one, is not yet in the drawing. One with no manager at all AutoCAD does not draw either, but it is
        // drawn here: a copy into a drawing older than R2007 leaves the flag and no manager, as copies made by older versions
        // of this program did, and the object would be lost from sight. A save writes it without the flag
        // (HasLostItsScales), so that AutoCAD draws it too. A dimension whose list of scales is there and empty is drawn as well:
        // of 1,589 such in one drawing AutoCAD 2021 took the flag off 1,003 as it opened it and drew them, and what tells
        // those from the 586 it left out is not known.
        // The cheap questions first: nearly every object of a drawing has no extension dictionary.
        internal static bool HasNoAnnotationScale(DxfEntity entity) =>
            HoldsScalesOfItsOwn(entity)
            && entity.Item.File.ExtensionDictionaryOf(entity.Item) != null
            && SaysAnnotative(entity)
            && entity.Owner is DxfBlockTableRecord
            && HasContextManager(entity)
            && HoldsNoScale(entity, ScaleContextsOf(entity));

        private static bool HoldsNoScale(DxfEntity entity, DxfDBDictionary scales) =>
            scales == null || (!(entity is DxfDimension) && scales.Count == 0);

        // An object marked annotative that holds no context data manager: what a copy that could not take its scales leaves.
        internal static bool HasLostItsScales(DxfEntity entity) =>
            HoldsScalesOfItsOwn(entity) && SaysAnnotative(entity) && !HasContextManager(entity);

        private static bool HoldsScalesOfItsOwn(DxfEntity entity) =>
            (
                entity is DxfDBText
                || entity is DxfMText
                || entity is DxfHatch
                || entity is DxfDimension
                || entity is DxfMLeader
                || entity is DxfLeader
                || entity is DxfTolerance
            ) && !(entity is DxfAttributeReference);

        private static bool SaysAnnotative(DxfEntity entity) =>
            MayBeAnnotative(entity.Item) && entity.Annotative == DxfAnnotativeStates.True;

        private static bool HasContextManager(DxfEntity entity)
        {
            if (entity.Item.File.ExtensionDictionaryOf(entity.Item) == null)
            {
                return false;
            }

            return entity.ExtensionDictionary?.Contains(ContextManagerName) == true;
        }

        private static readonly byte[] AnnotativeMark = System.Text.Encoding.ASCII.GetBytes("AcadAnnotative");

        // Whether the record of an entity can say it is annotative: it names the application of the flag, or it is a
        // multileader, whose own groups say so too. Looked for in the record's bytes, which makes nothing: reading the extended
        // data of every text of a drawing made more than the budget of a cold display allows.
        internal static bool MayBeAnnotative(DxfItem item)
        {
            if (item.Type == "MULTILEADER")
            {
                return true;
            }

            DxfFile.Rec record = item.File.RecordAt(item, 0);
            byte[] bytes = record.Bytes;
            byte[] mark = AnnotativeMark;
            int last = record.End - mark.Length;

            for (int at = record.Start; at <= last; at++)
            {
                at = Array.IndexOf(bytes, mark[0], at, last - at + 1);

                if (at < 0)
                {
                    return false;
                }

                int same = 1;

                while (same < mark.Length && bytes[at + same] == mark[same])
                {
                    same++;
                }

                if (same == mark.Length)
                {
                    return true;
                }
            }

            return false;
        }

        private static IReadOnlyList<DxfItem> ContextItemsOf(DxfDBObject entity)
        {
            DxfItem item = entity.Item;

            if (item.CopiedContexts != null)
            {
                var copied = new List<DxfItem>(item.CopiedContexts.Count);

                for (int i = 0; i < item.CopiedContexts.Count; i++)
                {
                    copied.Add(item.CopiedContexts[i].Value);
                }

                return copied;
            }

            DxfDBDictionary scales = ScaleContextsOf(entity);

            if (scales == null)
            {
                return null;
            }

            var items = new List<DxfItem>();

            foreach (DxfDBDictionaryEntry entry in scales)
            {
                if (entry.Value?.Item != null)
                {
                    items.Add(entry.Value.Item);
                }
            }

            return items;
        }

        /// <summary>The dictionary of an entity's annotation scale contexts, in its extension dictionary; null where it has none.</summary>
        internal static DxfDBDictionary ScaleContextsOf(DxfDBObject entity)
        {
            DxfDBDictionary extension = entity.ExtensionDictionary;

            if (extension == null || !extension.Contains(ContextManagerName))
            {
                return null;
            }

            if (!(extension.GetAt(ContextManagerName) is DxfDBDictionary manager))
            {
                return null;
            }

            if (!manager.Contains(DxfObjectContextManager.AnnotationScales))
            {
                return null;
            }

            return manager.GetAt(DxfObjectContextManager.AnnotationScales) as DxfDBDictionary;
        }

        /// <summary>Reads per-scale position, alignment point, rotation and horizontal mode for an annotative TEXT/ATTDEF/ATTRIB.</summary>
        internal static bool TryReadTextContext(
            DxfDBText text,
            DxfAnnotationScale at,
            bool allVisible,
            out TextContextOverride result
        )
        {
            result = default;

            if (
                !TryResolveScaleContext(
                    text,
                    at,
                    allVisible,
                    DxfDBText.TextContextType,
                    DxfDBText.AttributeContextType,
                    out DxfItem ctx
                )
            )
            {
                return false;
            }

            bool inScale = false;
            bool hasX = false;
            bool hasY = false;
            bool hasAX = false;
            bool hasAY = false;
            double x = 0.0;
            double y = 0.0;
            double ax = 0.0;
            double ay = 0.0;

            foreach (DxfTypedValue group in ctx.File.ObjectGroupsOf(ctx))
            {
                int code = group.TypeCode;

                if (code == 100)
                {
                    inScale = group.Value.Trim() == ScaleContextMarker;
                    continue;
                }

                if (!inScale)
                {
                    continue;
                }

                if (code == 290 || code == 101)
                {
                    break;
                }

                if (code == 70 && !result.HasHorizontalMode && TryReadInt(group.Value, out int hMode))
                {
                    result.HasHorizontalMode = true;
                    result.HorizontalMode = (DxfTextHorizontalMode)hMode;
                }
                else if (code == 50 && !result.HasRotation && TryReadDouble(group.Value, out double deg))
                {
                    result.HasRotation = true;
                    result.Rotation = deg * (Math.PI / 180.0);
                }
                else if (code == 10 && !hasX && TryReadDouble(group.Value, out x))
                {
                    hasX = true;
                }
                else if (code == 20 && !hasY && TryReadDouble(group.Value, out y))
                {
                    hasY = true;
                }
                else if (code == 11 && !hasAX && TryReadDouble(group.Value, out ax))
                {
                    hasAX = true;
                }
                else if (code == 21 && !hasAY && TryReadDouble(group.Value, out ay))
                {
                    hasAY = true;
                }
            }

            var axes = new DxfOcsTransform.Axes(text.Normal);
            GeoPoint3 ownPos = text.Position;
            double z = axes.FromWorld(new GeoVector3(ownPos.X, ownPos.Y, ownPos.Z)).Z;

            if (hasX && hasY)
            {
                result.HasPosition = true;
                result.OcsPosX = x;
                result.OcsPosY = y;
                GeoVector3 world = axes.ToWorld(new GeoVector3(x, y, z));
                result.Position = new GeoPoint3(world.X, world.Y, world.Z);
            }

            if (hasAX && hasAY)
            {
                result.HasAlignment = true;
                result.OcsAlignX = ax;
                result.OcsAlignY = ay;
                GeoVector3 worldAlign = axes.ToWorld(new GeoVector3(ax, ay, z));
                result.AlignmentPoint = new GeoPoint3(worldAlign.X, worldAlign.Y, worldAlign.Z);
            }

            return result.HasPosition || result.HasAlignment || result.HasRotation || result.HasHorizontalMode;
        }

        /// <summary>Clones an annotative attribute and places it by its per-scale context position, alignment, rotation and height.</summary>
        private static DxfAttributeReference AttributeFromContext(
            DxfAttributeReference attribute,
            double heightFactor,
            TextContextOverride ctx
        )
        {
            var copy = (DxfAttributeReference)attribute.Clone();

            if (ctx.HasPosition)
            {
                copy.Position = ctx.Position;
            }

            if (
                ctx.HasAlignment
                && (
                    attribute.HorizontalMode != DxfTextHorizontalMode.TextLeft
                    || attribute.VerticalMode != DxfTextVerticalMode.TextBase
                )
            )
            {
                copy.AlignmentPoint = ctx.AlignmentPoint;
            }

            if (ctx.HasRotation)
            {
                copy.Rotation = ctx.Rotation;
            }

            if (heightFactor != 1.0)
            {
                copy.Height = attribute.Height * heightFactor;
            }

            if (
                ctx.HasPosition
                && ctx.HasAlignment
                && attribute.VerticalMode == DxfTextVerticalMode.TextBase
                && (
                    attribute.HorizontalMode == DxfTextHorizontalMode.TextAlign
                    || attribute.HorizontalMode == DxfTextHorizontalMode.TextFit
                )
            )
            {
                double cdx = ctx.OcsAlignX - ctx.OcsPosX;
                double cdy = ctx.OcsAlignY - ctx.OcsPosY;
                double ctxSpan = Math.Sqrt(cdx * cdx + cdy * cdy);
                var axes = new DxfOcsTransform.Axes(attribute.Normal);
                GeoPoint3 ownPos = attribute.Position;
                GeoPoint3 ownAlign = attribute.AlignmentPoint;
                GeoVector3 ocsPos = axes.FromWorld(new GeoVector3(ownPos.X, ownPos.Y, ownPos.Z));
                GeoVector3 ocsAlign = axes.FromWorld(new GeoVector3(ownAlign.X, ownAlign.Y, ownAlign.Z));
                double sdx = ocsAlign.X - ocsPos.X;
                double sdy = ocsAlign.Y - ocsPos.Y;
                double shownSpan = Math.Sqrt(sdx * sdx + sdy * sdy);

                if (ctxSpan > 1E-12)
                {
                    copy.Rotation = Math.Atan2(cdy, cdx);

                    if (shownSpan > 1E-12)
                    {
                        if (attribute.HorizontalMode == DxfTextHorizontalMode.TextAlign)
                        {
                            copy.Height = attribute.Height * (ctxSpan / shownSpan);
                        }
                        else
                        {
                            copy.WidthFactor = attribute.WidthFactor * (ctxSpan / (shownSpan * heightFactor));
                        }
                    }
                }
            }

            MoveLines(copy);
            return copy;
        }

        /// <summary>
        /// Builds a cloned <see cref="DxfMText"/> positioned, oriented, wrapped and sized according to the target annotation
        /// scale's <c>ACDB_MTEXTOBJECTCONTEXTDATA_CLASS</c> context (or scalar <paramref name="factor"/> fallback).
        /// </summary>
        internal static DxfMText MTextAtScale(DxfMText original, DxfAnnotationScale at, bool allVisible, double factor)
        {
            bool hasCtx = TryResolveScaleContext(
                original,
                at,
                allVisible,
                DxfMText.ContextType,
                DxfMText.ContextType,
                out DxfItem ctx
            );

            if (!hasCtx && factor == 1.0)
            {
                return original;
            }

            var words = (DxfMText)original.Clone();
            words.TextHeight = original.TextHeight * factor;

            if (!hasCtx)
            {
                if (original.Width > 0.0)
                {
                    words.Width = original.Width * factor;
                }

                return words;
            }

            bool inScale = false;
            bool hasDirX = false;
            bool hasDirY = false;
            bool hasDirZ = false;
            bool hasLocX = false;
            bool hasLocY = false;
            bool hasLocZ = false;
            bool hasWidth = false;
            bool hasAttach = false;
            double dx = 1.0;
            double dy = 0.0;
            double dz = 0.0;
            double lx = 0.0;
            double ly = 0.0;
            double lz = original.Location.Z;
            double width = 0.0;
            int attach = 1;

            foreach (DxfTypedValue group in ctx.File.ObjectGroupsOf(ctx))
            {
                int code = group.TypeCode;

                if (code == 100)
                {
                    inScale = group.Value.Trim() == ScaleContextMarker;
                    continue;
                }

                if (!inScale)
                {
                    continue;
                }

                if (code == 70 && !hasAttach && TryReadInt(group.Value, out attach))
                {
                    hasAttach = true;
                }
                else if (code == 10 && !hasDirX && TryReadDouble(group.Value, out dx))
                {
                    hasDirX = true;
                }
                else if (code == 20 && !hasDirY && TryReadDouble(group.Value, out dy))
                {
                    hasDirY = true;
                }
                else if (code == 30 && !hasDirZ && TryReadDouble(group.Value, out dz))
                {
                    hasDirZ = true;
                }
                else if (code == 11 && !hasLocX && TryReadDouble(group.Value, out lx))
                {
                    hasLocX = true;
                }
                else if (code == 21 && !hasLocY && TryReadDouble(group.Value, out ly))
                {
                    hasLocY = true;
                }
                else if (code == 31 && !hasLocZ && TryReadDouble(group.Value, out lz))
                {
                    hasLocZ = true;
                }
                else if (code == 40 && !hasWidth && TryReadDouble(group.Value, out width))
                {
                    hasWidth = true;
                }
            }

            if (hasLocX && hasLocY)
            {
                words.Location = new GeoPoint3(lx, ly, hasLocZ ? lz : original.Location.Z);
            }

            if (hasDirX && hasDirY)
            {
                var dir = new GeoVector3(dx, dy, hasDirZ ? dz : 0.0);

                if (dir.Length > 1E-12)
                {
                    words.Direction = dir;
                }
            }

            if (hasWidth && width >= 0.0)
            {
                words.Width = width;
            }
            else if (original.Width > 0.0 && factor != 1.0)
            {
                words.Width = original.Width * factor;
            }

            if (hasAttach && attach >= 1 && attach <= 9)
            {
                words.Attachment = (DxfAttachmentPoint)attach;
            }

            return words;
        }

        /// <summary>
        /// Reads the per-scale placement transform (position, rotation and XYZ scale factors) from an annotative
        /// <see cref="DxfBlockReference"/>'s <c>ACDB_BLKREFOBJECTCONTEXTDATA_CLASS</c> context.
        /// </summary>
        private static bool TryBuildInsertContextTransform(
            DxfBlockReference reference,
            DxfBlockTableRecord block,
            DxfAnnotationScale at,
            bool allVisible,
            out GeoTransform3 transform,
            out GeoPoint3 worldPosition
        )
        {
            transform = null;
            worldPosition = default;

            if (
                !TryResolveScaleContext(
                    reference,
                    at,
                    allVisible,
                    DxfBlockReference.ContextType,
                    DxfBlockReference.ContextType,
                    out DxfItem ctx
                )
            )
            {
                return false;
            }

            bool inScale = false;
            bool hasX = false;
            bool hasY = false;
            bool hasZ = false;
            bool hasRot = false;
            bool hasSX = false;
            bool hasSY = false;
            bool hasSZ = false;
            double x = 0.0;
            double y = 0.0;
            double z = 0.0;
            double deg = 0.0;
            double sx = 1.0;
            double sy = 1.0;
            double sz = 1.0;

            foreach (DxfTypedValue group in ctx.File.ObjectGroupsOf(ctx))
            {
                int code = group.TypeCode;

                if (code == 100)
                {
                    inScale = group.Value.Trim() == ScaleContextMarker;
                    continue;
                }

                if (!inScale)
                {
                    continue;
                }

                if (code == 50 && !hasRot && TryReadDouble(group.Value, out deg))
                {
                    hasRot = true;
                }
                else if (code == 10 && !hasX && TryReadDouble(group.Value, out x))
                {
                    hasX = true;
                }
                else if (code == 20 && !hasY && TryReadDouble(group.Value, out y))
                {
                    hasY = true;
                }
                else if (code == 30 && !hasZ && TryReadDouble(group.Value, out z))
                {
                    hasZ = true;
                }
                else if (code == 41 && !hasSX && TryReadDouble(group.Value, out sx))
                {
                    hasSX = true;
                }
                else if (code == 42 && !hasSY && TryReadDouble(group.Value, out sy))
                {
                    hasSY = true;
                }
                else if (code == 43 && !hasSZ && TryReadDouble(group.Value, out sz))
                {
                    hasSZ = true;
                }
            }

            if (!hasX && !hasY && !hasRot && !hasSX && !hasSY && !hasSZ)
            {
                return false;
            }

            GeoVector3 normal = reference.Normal;
            var axes = new DxfOcsTransform.Axes(normal);
            GeoPoint3 ownPos = reference.Position;
            GeoVector3 ownOcs = axes.FromWorld(new GeoVector3(ownPos.X, ownPos.Y, ownPos.Z));
            GeoVector3 ownScale = reference.ScaleFactors;
            double rotation = hasRot ? deg * (Math.PI / 180.0) : reference.Rotation;
            GeoVector3 worldVec = axes.ToWorld(
                new GeoVector3(hasX ? x : ownOcs.X, hasY ? y : ownOcs.Y, hasZ ? z : ownOcs.Z)
            );
            worldPosition = new GeoPoint3(worldVec.X, worldVec.Y, worldVec.Z);
            double scaleX = hasSX ? sx : ownScale.X;
            double scaleY = hasSY ? sy : ownScale.Y;
            double scaleZ = hasSZ ? sz : ownScale.Z;

            // Matches GeometryHelper's DxfBlockReference.BuildPlacement exactly.
            GeoPoint3 origin = block?.Origin ?? new GeoPoint3(0.0, 0.0, 0.0);
            double cos = Math.Cos(rotation);
            double sin = Math.Sin(rotation);
            GeoVector3 ax = axes.X.Multiply(cos).Add(axes.Y.Multiply(sin)).Multiply(scaleX);
            GeoVector3 ay = axes.Y.Multiply(cos).Subtract(axes.X.Multiply(sin)).Multiply(scaleY);
            GeoVector3 az = normal.Multiply(scaleZ);
            double ox = ax.X * origin.X + ay.X * origin.Y + az.X * origin.Z;
            double oy = ax.Y * origin.X + ay.Y * origin.Y + az.Y * origin.Z;
            double oz = ax.Z * origin.X + ay.Z * origin.Y + az.Z * origin.Z;
            transform = new GeoTransform3(
                new[,]
                {
                    { ax.X, ay.X, az.X, worldPosition.X - ox },
                    { ax.Y, ay.Y, az.Y, worldPosition.Y - oy },
                    { ax.Z, ay.Z, az.Z, worldPosition.Z - oz },
                    { 0.0, 0.0, 0.0, 1.0 },
                }
            );
            return true;
        }

        /// <summary>
        /// Replaces the pattern definition lines (groups 78, 53, 43, 44, 45, 46, 79, 49) of a cloned
        /// <see cref="DxfHatch"/> with those stored in its <c>ACDB_HATCHSCALECONTEXTDATA_CLASS</c> context for
        /// <paramref name="at"/>. Returns false when no per-scale pattern definition lines exist.
        /// </summary>
        private static bool TryApplyHatchContext(
            DxfHatch original,
            DxfHatch copy,
            DxfAnnotationScale at,
            bool allVisible
        )
        {
            if (
                original.IsSolidFill
                || original.IsGradient
                || !TryResolveScaleContext(
                    original,
                    at,
                    allVisible,
                    HatchScaleContextType,
                    HatchScaleContextType,
                    out DxfItem ctx
                )
            )
            {
                return false;
            }

            var contextLines = new List<KeyValuePair<int, string>>();
            bool inHatch = false;
            bool inLines = false;
            int lineCount = 0;

            foreach (DxfTypedValue group in ctx.File.ObjectGroupsOf(ctx))
            {
                int code = group.TypeCode;

                if (code == 100)
                {
                    inHatch = group.Value.Trim() == HatchContextMarker;
                    inLines = false;
                    continue;
                }

                if (!inHatch)
                {
                    continue;
                }

                if (code == 78 && !inLines)
                {
                    inLines = true;
                    TryReadInt(group.Value, out lineCount);
                    contextLines.Add(new KeyValuePair<int, string>(78, group.Value.Trim()));
                    continue;
                }

                if (!inLines)
                {
                    continue;
                }

                if (code == 53 || code == 43 || code == 44 || code == 45 || code == 46 || code == 79 || code == 49)
                {
                    contextLines.Add(new KeyValuePair<int, string>(code, group.Value.Trim()));
                }
                else
                {
                    break;
                }
            }

            if (lineCount <= 0 || contextLines.Count <= 1)
            {
                return false;
            }

            DxfItem copyItem = copy.Item;
            IReadOnlyList<DxfTypedValue> record = copyItem.File.GroupsOf(copyItem);
            int start = -1;
            int end = -1;

            for (int i = 0; i < record.Count; i++)
            {
                int code = record[i].TypeCode;

                if (start < 0)
                {
                    if (code == 78)
                    {
                        start = i;
                    }
                }
                else if (code == 98 || code == 47 || code >= 1000 || code == 450 || code == 100)
                {
                    end = i;
                    break;
                }
            }

            if (start < 0)
            {
                return false;
            }

            if (end < 0)
            {
                end = record.Count;
            }

            var replacement = new List<KeyValuePair<int, string>>(contextLines.Count + (record.Count - end));
            replacement.AddRange(contextLines);

            // ReplaceTail keeps the extended data where it is, so none of it is given here.
            for (int i = end; i < record.Count && record[i].TypeCode < 1000; i++)
            {
                replacement.Add(new KeyValuePair<int, string>(record[i].TypeCode, record[i].Value));
            }

            copyItem.File.ReplaceTail(copyItem, start, replacement);
            return true;
        }

        /// <summary>
        /// Builds the alternate scale representations of selected annotative entities in <paramref name="space"/> for every
        /// scale they support other than the scale already shown in the main display list (AutoCAD 2021's
        /// <c>SELECTIONANNODISPLAY = 1</c>): <paramref name="activeScaleName"/> when supported, or the entity's default scale
        /// when <paramref name="allVisible"/> is on and <paramref name="activeScaleName"/> is unsupported.
        /// </summary>
        internal IReadOnlyList<DisplayItem2> BuildAlternateScales(
            DxfBlockTableRecord space,
            IReadOnlyCollection<string> handles,
            string activeScaleName,
            bool? allVisible = null
        )
        {
            if (space == null || handles == null || handles.Count == 0 || _database == null)
            {
                return Array.Empty<DisplayItem2>();
            }

            bool effectiveAllVisible = allVisible
                ?? _allVisibleOverride
                ?? (
                    _document != null && SpaceOf(space) is CadSpace cadSpace
                        ? CadLayouts.AnnoAllVisibleOf(_document, cadSpace)
                        : CadLayouts.AnnoAllVisibleOf(_database, LayoutOf(space))
                );

            var candidates = new List<DxfEntity>();

            if (_document != null)
            {
                var unique = new List<string>(handles.Count);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (string handle in handles)
                {
                    if (!string.IsNullOrEmpty(handle) && seen.Add(handle))
                    {
                        unique.Add(handle);
                    }
                }

                unique.Sort(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; i < unique.Count; i++)
                {
                    string handle = unique[i];
                    DxfEntity entity = _document.FindEntity(handle);

                    if (
                        entity != null
                        && !entity.IsErased
                        && ReferenceEquals(_document.FindSpace(handle)?.Block, space)
                    )
                    {
                        candidates.Add(entity);
                    }
                }
            }
            else
            {
                var selected =
                    handles as ISet<string> ?? new HashSet<string>(handles, StringComparer.OrdinalIgnoreCase);
                int remaining = selected.Count;

                foreach (DxfEntity entity in space)
                {
                    if (!entity.IsErased && !string.IsNullOrEmpty(entity.Handle) && selected.Contains(entity.Handle))
                    {
                        candidates.Add(entity);

                        if (--remaining <= 0)
                        {
                            break;
                        }
                    }
                }
            }

            var byScale = new Dictionary<string, List<DxfEntity>>(StringComparer.OrdinalIgnoreCase);
            var scaleOrder = new List<string>();

            for (int c = 0; c < candidates.Count; c++)
            {
                DxfEntity entity = candidates[c];

                if (
                    entity.Item == null
                    || (
                        entity.Item.CopiedContexts == null
                        && entity.Item.File.ExtensionDictionaryOf(entity.Item) == null
                    )
                    || entity.Annotative != DxfAnnotativeStates.True
                )
                {
                    continue;
                }

                IReadOnlyList<DxfObjectContext> contexts;

                try
                {
                    contexts = entity.GetContexts();
                }
                catch (Exception)
                {
                    continue;
                }

                if (contexts == null || contexts.Count <= 1)
                {
                    continue;
                }

                var scales = contexts.OfType<DxfAnnotationScale>().ToList();

                if (scales.Count <= 1)
                {
                    continue;
                }

                bool supportsActive = false;

                for (int i = 0; i < scales.Count; i++)
                {
                    if (string.Equals(scales[i].Name, activeScaleName, StringComparison.OrdinalIgnoreCase))
                    {
                        supportsActive = true;
                        break;
                    }
                }

                if (!supportsActive && !effectiveAllVisible)
                {
                    continue;
                }

                string shownScale = supportsActive ? activeScaleName : DefaultScaleNameOf(entity, scales);

                for (int i = 0; i < scales.Count; i++)
                {
                    DxfAnnotationScale scale = scales[i];

                    if (
                        string.IsNullOrEmpty(scale.Name)
                        || string.Equals(scale.Name, shownScale, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        continue;
                    }

                    if (!byScale.TryGetValue(scale.Name, out List<DxfEntity> bucket))
                    {
                        bucket = new List<DxfEntity>();
                        byScale[scale.Name] = bucket;
                        scaleOrder.Add(scale.Name);
                    }

                    bucket.Add(entity);
                }
            }

            if (scaleOrder.Count == 0)
            {
                return Array.Empty<DisplayItem2>();
            }

            var items = new List<DisplayItem2>();

            for (int s = 0; s < scaleOrder.Count; s++)
            {
                string scaleName = scaleOrder[s];
                DxfAnnotationScale scale = DxfObjectContextCollection.Find(_database, scaleName);

                if (scale == null)
                {
                    continue;
                }

                var inner = new DisplayBuilder(_database, _document, _resolveAlpha, _isPlot)
                {
                    _annotationScale = scale,
                    _allVisible = false,
                    _scaleOverride = scaleName,
                    _allVisibleOverride = false,
                };
                var list = new DisplayList2();
                List<DxfEntity> bucket = byScale[scaleName];

                var root = new Frame(Affine2.Identity, inner._defaultWeight);

                for (int i = 0; i < bucket.Count; i++)
                {
                    try
                    {
                        inner.Draw(bucket[i], root, list, null);
                    }
                    catch (Exception)
                    {
                        // One alternate representation that cannot be drawn never hides the others.
                    }
                }

                for (int i = 0; i < list.Items.Count; i++)
                {
                    items.Add(list.Items[i]);
                }
            }

            return items;
        }

        /// <summary>Returns the scale name of <paramref name="entity"/>'s default scale context (<c>290 = 1</c>), or its first scale.</summary>
        private static string DefaultScaleNameOf(DxfEntity entity, IReadOnlyList<DxfAnnotationScale> scales)
        {
            IReadOnlyList<DxfItem> contexts = ContextItemsOf(entity);

            if (contexts != null)
            {
                for (int i = 0; i < contexts.Count; i++)
                {
                    DxfItem ctx = contexts[i];
                    string marker = null;
                    string scaleHandle = null;
                    bool isDefault = false;

                    foreach (DxfTypedValue group in ctx.File.ObjectGroupsOf(ctx))
                    {
                        if (group.TypeCode == 100)
                        {
                            marker = group.Value.Trim();
                        }
                        else if (group.TypeCode == 290 && marker == ContextDataMarker)
                        {
                            isDefault = group.Value.Trim() == "1";
                        }
                        else if (group.TypeCode == 340 && marker == ScaleContextMarker && scaleHandle == null)
                        {
                            scaleHandle = group.Value.Trim();
                        }
                    }

                    if (isDefault && !string.IsNullOrEmpty(scaleHandle))
                    {
                        for (int s = 0; s < scales.Count; s++)
                        {
                            if (string.Equals(scales[s].Handle, scaleHandle, StringComparison.OrdinalIgnoreCase))
                            {
                                return scales[s].Name;
                            }
                        }

                        string byName = ScaleNameOf(ctx, scaleHandle);

                        if (!string.IsNullOrEmpty(byName))
                        {
                            return byName;
                        }
                    }
                }
            }

            return scales.Count > 0 ? scales[0].Name : null;
        }

        private static bool TryReadDouble(string text, out double value) =>
            double.TryParse(
                text?.Trim(),
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out value
            )
            && !double.IsNaN(value)
            && !double.IsInfinity(value);

        private static bool TryReadInt(string text, out int value) =>
            int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
