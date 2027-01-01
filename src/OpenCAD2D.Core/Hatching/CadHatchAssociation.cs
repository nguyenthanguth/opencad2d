using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// Keeps associative hatches (<c>HPASSOC = 1</c>) in sync with edits to their boundary objects: updates selected
    /// multi-object loops even when opened (flagging <see cref="DxfHatchLoopTypes.NotClosed"/> and clearing it when re-closed,
    /// matching AutoCAD 2021), and drops associativity with <c>Hatch boundary associativity removed.</c> when an outer boundary
    /// is erased, a picked (derived/polyline) multi-object outer boundary opens, a SOLID or gradient fill is left with no loop
    /// closed, or the hatch itself is transformed without all of its boundaries.
    /// </summary>
    internal static class CadHatchAssociation
    {
        /// <summary>The command-line message AutoCAD 2021 writes whenever an edit removes a hatch's boundary associativity.</summary>
        internal static readonly string DisassociatedNotice = CadTexts.Get(
            "cmd.hatch-association.hatch-boundary-associativity-removed"
        );

        /// <summary>
        /// Ties copies of associative hatches made by COPY or MIRROR to the copies of their boundary objects when every
        /// boundary object of the hatch was copied in the same command, matching AutoCAD 2021.
        /// </summary>
        internal static void TieCopies(CadEditScope s, IReadOnlyDictionary<string, DxfEntity> copies) =>
            TieCopies(copies, s.Document.FindEntity);

        /// <summary>
        /// As <see cref="TieCopies(CadEditScope, IReadOnlyDictionary{string, DxfEntity})"/>, for originals that stand in a
        /// block definition, which the drawing's index of handles does not hold.
        /// </summary>
        /// <param name="copies">Each copy by the handle of its original.</param>
        /// <param name="originalOf">The original of a handle.</param>
        internal static void TieCopies(
            IReadOnlyDictionary<string, DxfEntity> copies,
            Func<string, DxfEntity> originalOf
        )
        {
            var originals = new List<string>(copies.Keys);
            originals.Sort(StringComparer.Ordinal);

            foreach (string original in originals)
            {
                if (
                    !(originalOf(original) is DxfHatch source)
                    || !source.Associative
                    || !(copies[original] is DxfHatch copy)
                    || copy.IsErased
                    || copy.NumberOfLoops != source.NumberOfLoops
                )
                {
                    continue;
                }

                var mapped = new List<IReadOnlyList<DxfEntity>>(source.NumberOfLoops);
                bool allMapped = true;
                int totalObjects = 0;

                for (int i = 0; i < source.NumberOfLoops; i++)
                {
                    IReadOnlyList<DxfEntity> loopObjects = source.GetAssociatedObjectsAt(i);
                    var copiedLoop = new List<DxfEntity>(loopObjects.Count);

                    foreach (DxfEntity entity in loopObjects)
                    {
                        if (copies.TryGetValue(entity.Handle, out DxfEntity copiedEntity) && !copiedEntity.IsErased)
                        {
                            copiedLoop.Add(copiedEntity);
                            totalObjects++;
                        }
                        else
                        {
                            allMapped = false;
                            break;
                        }
                    }

                    if (!allMapped)
                    {
                        break;
                    }

                    mapped.Add(copiedLoop);
                }

                if (allMapped && totalObjects > 0)
                {
                    copy.SetAssociatedObjects(mapped);
                }
            }
        }

        /// <summary>
        /// Visual and metadata entity property names whose change never alters a boundary's 2D geometry. Any other
        /// <see cref="CadEditRecordKind.PropertyChanged"/> record (including Properties palette geometry edits and ActiveX
        /// edits such as <c>"Start point"</c>, <c>"End point"</c>, <c>"Position"</c>, <c>"Location"</c>) is treated as a
        /// boundary edit so associative hatches stay in sync.
        /// </summary>
        private static readonly HashSet<string> NonGeometricProperties = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase
        )
        {
            "Color",
            "Layer",
            "Linetype",
            "Linetype scale", // not translated: the name of an edit, read by programs
            "Lineweight",
            "Transparency",
            "Plot style", // not translated: the name of an edit, read by programs
            "Visible",
            "Hyperlink",
            "Material",
            "Annotation scale", // not translated: the name of an edit, read by programs
            "Thickness",
            "Linetype generation", // not translated: the name of an edit, read by programs
            "SetByLayer",
            "Match properties", // not translated: the name of an edit, read by programs
            "Associative",
            "Hatch",
            "Hatch origin", // not translated: the name of an edit, read by programs
            "VP Freeze", // not translated: the name of an edit, read by programs
            "Start segment width", // not translated: the name of an edit, read by programs
            "End segment width", // not translated: the name of an edit, read by programs
            "Global width", // not translated: the name of an edit, read by programs
        };

        private static bool IsNonGeometricProperty(string property) =>
            !string.IsNullOrEmpty(property) && NonGeometricProperties.Contains(property);

        /// <summary>What a block reference was before an edit, as <see cref="CaptureBlocks"/> reads it.</summary>
        internal sealed class BlockBefore
        {
            /// <summary>Where it placed its block.</summary>
            internal GeoTransform3 Transform;

            /// <summary>What it held, as <see cref="ContentsOf"/> gives it; null for one no hatch is made of or of no dynamic block.</summary>
            internal string Contents;
        }

        /// <summary>
        /// Captures what each block reference targeted by a geometric <see cref="CadEditRecordKind.PropertyChanged"/> or
        /// <see cref="CadEditRecordKind.Reshaped"/> record was before the edit, so that <see cref="Follow"/> can compute the
        /// exact placement delta (<c>after * before.Inverse()</c>) for Properties palette edits (Position, Scale, Rotation),
        /// and tell them from an edit of a dynamic block's properties, which changes what the block reference holds.
        /// </summary>
        internal static Dictionary<string, BlockBefore> CaptureBlocks(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned
        )
        {
            if (!document.HasHatch || planned == null || planned.Count == 0)
            {
                return null;
            }

            Dictionary<string, BlockBefore> captured = null;

            for (int r = 0; r < planned.Count; r++)
            {
                CadEditRecord record = planned[r];

                if (record.Handle == null || record.Transform != null)
                {
                    continue;
                }

                bool maybeBlockPlacement =
                    record.Kind == CadEditRecordKind.Reshaped
                    || (record.Kind == CadEditRecordKind.PropertyChanged && !IsNonGeometricProperty(record.Property));

                if (!maybeBlockPlacement)
                {
                    continue;
                }

                if (document.FindEntity(record.Handle) is DxfBlockReference blockRef && !blockRef.IsErased)
                {
                    if (captured == null)
                    {
                        captured = new Dictionary<string, BlockBefore>(StringComparer.OrdinalIgnoreCase);
                    }

                    if (!captured.ContainsKey(blockRef.Handle))
                    {
                        try
                        {
                            var before = new BlockBefore { Transform = blockRef.BlockTransform };

                            if (CadDynamicBlocks.IsDynamic(blockRef) && HasHatchReactor(document, blockRef))
                            {
                                before.Contents = ContentsOf(blockRef);
                            }

                            captured[blockRef.Handle] = before;
                        }
                        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { }
                    }
                }
            }

            return captured;
        }

        private static bool HasHatchReactor(CadDocument document, DxfEntity entity) =>
            entity
                .GetPersistentReactorIds()
                .Any(id => document.Database.TryGetObject(id, out DxfDBObject found) && found is DxfHatch);

        /// <summary>
        /// The block a block reference places and the values of its dynamic properties: a flip of AutoCAD's Door changes them and
        /// moves the INSERT 750 while the door stays in place, so its hatch is not to be moved by what the INSERT moved.
        /// </summary>
        private static string ContentsOf(DxfBlockReference insert) =>
            insert.BlockTableRecord.Name
            + "|"
            + string.Join(
                "|",
                CadDynamicBlocks
                    .PropertiesOf(insert)
                    .Select(p => p.PropertyName + "=" + Convert.ToString(p.Value, CultureInfo.InvariantCulture))
            );

        /// <summary>
        /// Captures the handles of closed polylines (<see cref="DxfPolyline"/> and <see cref="DxfPolyline2d"/> whose
        /// <c>Closed</c> flag is set) targeted by a geometric edit so <see cref="Follow"/> drops hatch associativity
        /// only when the closed flag transitions from set to clear (not for unclosed polylines whose endpoints merely
        /// met when the hatch was created, matching AutoCAD 2021).
        /// </summary>
        internal static HashSet<string> CaptureClosedPolylines(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned
        )
        {
            if (!document.HasHatch || planned == null || planned.Count == 0)
            {
                return null;
            }

            HashSet<string> captured = null;

            for (int r = 0; r < planned.Count; r++)
            {
                CadEditRecord record = planned[r];

                if (record.Handle == null)
                {
                    continue;
                }

                bool maybePolylineEdit =
                    record.Kind == CadEditRecordKind.Reshaped
                    || record.Kind == CadEditRecordKind.Transformed
                    || (record.Kind == CadEditRecordKind.PropertyChanged && !IsNonGeometricProperty(record.Property));

                if (!maybePolylineEdit)
                {
                    continue;
                }

                DxfEntity entity = document.FindEntity(record.Handle);

                if (
                    entity != null
                    && !entity.IsErased
                    && (
                        (entity is DxfPolyline polyline && polyline.Closed)
                        || (entity is DxfPolyline2d polyline2d && polyline2d.Closed)
                    )
                )
                {
                    if (captured == null)
                    {
                        captured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    }

                    captured.Add(entity.Handle);
                }
            }

            return captured;
        }

        /// <summary>
        /// Unties the hatches and boundaries among objects <c>entdel</c> brought back after a command erased them, as
        /// AutoCAD 2021 does at the end of the evaluation: a hatch one of whose boundaries did not come back with it, and a
        /// boundary whose hatch did not. Where both come back together they stay tied; OOPS and U tie them as they were.
        /// </summary>
        internal static void UntieRevived(CadCommandSession session, ISet<string> revived)
        {
            CadDocument document = session.Document;

            foreach (string handle in revived.OrderBy(h => h, StringComparer.OrdinalIgnoreCase))
            {
                DxfEntity entity = document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                if (entity is DxfHatch hatch)
                {
                    if (hatch.Associative && ReadLoopSourceHandles(hatch).Any(l => l.Any(h => !revived.Contains(h))))
                    {
                        Untie(session, hatch.Handle, s =>
                            ((DxfHatch)s.Document.FindEntity(hatch.Handle)).Associative = false
                        );
                    }

                    continue;
                }

                foreach (string reactor in entity.GetPersistentReactorIds())
                {
                    if (
                        revived.Contains(reactor)
                        || !document.Database.TryGetObject(reactor, out DxfDBObject found)
                        || !(found is DxfHatch)
                    )
                    {
                        continue;
                    }

                    // The hatch named is erased or untied already: the boundary lets go of it.
                    Untie(session, handle, s =>
                    {
                        DxfEntity bound = s.Document.FindEntity(handle);

                        if (s.Document.FindEntity(reactor) is DxfHatch tied && tied.Associative)
                        {
                            tied.Associative = false;
                        }

                        bound.Item.File.SetReactor(bound.Item, reactor, false);
                    });
                }
            }
        }

        private static void Untie(CadCommandSession session, string handle, Action<CadEditScope> untie) =>
            session.Apply(
                "ERASE",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Associative") },
                untie
            );

        /// <summary>
        /// Follows an edit: updates every associative hatch whose boundary objects changed, drops deleted island loops, and
        /// disassociates hatches whose outer boundary was erased/opened or that were transformed alone.
        /// </summary>
        internal static List<CadEditRecord> Follow(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made,
            List<string> notices,
            Dictionary<string, BlockBefore> insertBefore = null,
            HashSet<string> closedPolylinesBefore = null
        )
        {
            var followed = new List<CadEditRecord>();
            NoteRedefined(document, planned, 1);
            NoteRedefined(document, made, 1);

            if (!document.HasHatch)
            {
                return followed;
            }

            SortedSet<string> candidates = null;

            foreach (IReadOnlyList<CadEditRecord> records in new[] { planned, made })
            {
                for (int r = 0; r < records.Count; r++)
                {
                    CadEditRecord record = records[r];

                    if (record.Handle == null)
                    {
                        continue;
                    }

                    bool isTransformed = record.Kind == CadEditRecordKind.Transformed;
                    bool isBoundaryEdit =
                        isTransformed
                        || record.Kind == CadEditRecordKind.Reshaped
                        || record.Kind == CadEditRecordKind.Erased
                        || (
                            record.Kind == CadEditRecordKind.PropertyChanged && !IsNonGeometricProperty(record.Property)
                        );

                    if (!isBoundaryEdit)
                    {
                        continue;
                    }

                    DxfEntity entity = document.FindKept(record.Handle);

                    if (entity == null)
                    {
                        continue;
                    }

                    if (
                        isTransformed
                        && entity is DxfHatch transformedHatch
                        && !transformedHatch.IsErased
                        && transformedHatch.Associative
                    )
                    {
                        (candidates ?? (candidates = new SortedSet<string>(StringComparer.Ordinal))).Add(
                            transformedHatch.Handle.ToUpperInvariant()
                        );
                    }

                    foreach (string reactor in entity.GetPersistentReactorIds())
                    {
                        if (
                            document.Database.TryGetObject(reactor, out DxfDBObject found)
                            && found is DxfHatch reactorHatch
                            && !reactorHatch.IsErased
                            && reactorHatch.Associative
                        )
                        {
                            (candidates ?? (candidates = new SortedSet<string>(StringComparer.Ordinal))).Add(
                                reactorHatch.Handle.ToUpperInvariant()
                            );
                        }
                    }
                }
            }

            if (candidates == null || candidates.Count == 0)
            {
                return followed;
            }

            var transformed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var transforms = new Dictionary<string, GeoTransform3>(StringComparer.OrdinalIgnoreCase);
            var reshaped = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var erased = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var geoPropChanged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // What STRETCH moved whole: a hatch among them follows the boundaries the same STRETCH changed.
            var movedByStretch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (IReadOnlyList<CadEditRecord> records in new[] { planned, made })
            {
                for (int r = 0; r < records.Count; r++)
                {
                    CadEditRecord record = records[r];

                    if (record.Handle == null)
                    {
                        continue;
                    }

                    if (record.MovedByStretch)
                    {
                        movedByStretch.Add(record.Handle);
                    }

                    switch (record.Kind)
                    {
                        case CadEditRecordKind.Transformed:
                            transformed.Add(record.Handle);

                            if (record.Transform != null)
                            {
                                transforms[record.Handle] = record.Transform;
                            }

                            break;
                        case CadEditRecordKind.Reshaped:
                            reshaped.Add(record.Handle);
                            break;
                        case CadEditRecordKind.Erased:
                            erased.Add(record.Handle);
                            break;
                        case CadEditRecordKind.PropertyChanged when !IsNonGeometricProperty(record.Property):
                            geoPropChanged.Add(record.Handle);
                            break;
                    }
                }
            }

            // The dynamic block references whose properties the edit set: their loops are read out of them anew.
            var rewritten = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (insertBefore != null)
            {
                foreach (KeyValuePair<string, BlockBefore> pair in insertBefore)
                {
                    if (
                        !transforms.ContainsKey(pair.Key)
                        && !erased.Contains(pair.Key)
                        && document.FindEntity(pair.Key) is DxfBlockReference afterRef
                        && !afterRef.IsErased
                    )
                    {
                        if (pair.Value.Contents != null && pair.Value.Contents != ContentsOf(afterRef))
                        {
                            rewritten.Add(pair.Key);
                            continue;
                        }

                        GeoTransform3 delta = TryBlockDelta(pair.Value.Transform, afterRef);

                        if (delta != null)
                        {
                            transforms[pair.Key] = delta;
                        }
                    }
                }
            }

            // A block redefined: AutoCAD 2021 leaves the hatches of its references as they are until a reference is
            // modified, and reads its loops anew then.
            if (document.RedefinedBlocks.Count > 0)
            {
                foreach (string handle in transformed.Concat(insertBefore?.Keys ?? Enumerable.Empty<string>()))
                {
                    if (
                        document.FindEntity(handle) is DxfBlockReference moved
                        && !moved.IsErased
                        && document.RedefinedBlocks.ContainsKey(CadDynamicBlocks.NameOf(moved))
                    )
                    {
                        rewritten.Add(handle);
                    }
                }
            }

            bool anyDisassociated = false;

            foreach (string handle in candidates)
            {
                if (!(document.FindEntity(handle) is DxfHatch hatch) || hatch.IsErased || !hatch.Associative)
                {
                    continue;
                }

                try
                {
                    FollowResult outcome = FollowOne(
                        document,
                        hatch,
                        transformed,
                        transforms,
                        reshaped,
                        erased,
                        geoPropChanged,
                        closedPolylinesBefore,
                        rewritten,
                        movedByStretch.Contains(hatch.Handle)
                    );

                    if (outcome == FollowResult.Disassociated)
                    {
                        anyDisassociated = true;
                        followed.Add(
                            new CadEditRecord(CadEditRecordKind.PropertyChanged, hatch.Handle, "Associative")
                            {
                                Space = document.FindSpace(hatch.Handle)?.Name,
                            }
                        );
                    }
                    else if (outcome == FollowResult.Updated)
                    {
                        followed.Add(
                            new CadEditRecord(CadEditRecordKind.Reshaped, hatch.Handle)
                            {
                                Space = document.FindSpace(hatch.Handle)?.Name,
                            }
                        );
                    }
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    GeometryHelperLog.Warn(
                        "CadHatchAssociation: the associative hatch " + hatch.Handle + " could not be updated.",
                        exception
                    );
                }
            }

            if (anyDisassociated)
            {
                notices?.Add(DisassociatedNotice);
            }

            return followed;
        }

        private enum FollowResult
        {
            Unchanged,
            Updated,
            Disassociated,
        }

        private static bool IsBoundaryChanged(
            string handle,
            HashSet<string> transformed,
            HashSet<string> reshaped,
            HashSet<string> erased,
            HashSet<string> geoPropChanged
        ) =>
            transformed.Contains(handle)
            || reshaped.Contains(handle)
            || erased.Contains(handle)
            || geoPropChanged.Contains(handle);

        private static FollowResult FollowOne(
            CadDocument document,
            DxfHatch hatch,
            HashSet<string> transformed,
            Dictionary<string, GeoTransform3> transforms,
            HashSet<string> reshaped,
            HashSet<string> erased,
            HashSet<string> geoPropChanged,
            HashSet<string> closedPolylinesBefore,
            HashSet<string> rewritten,
            bool movedByStretch
        )
        {
            List<List<string>> rawLoopSources = ReadLoopSourceHandles(hatch);
            GiveBlockLoopsTheirSource(document, hatch, rawLoopSources);

            if (rawLoopSources.Count != hatch.NumberOfLoops || !rawLoopSources.Any(l => l.Count > 0))
            {
                return FollowResult.Unchanged;
            }

            // Case 1: the hatch itself was transformed in this edit.
            if (transformed.Contains(hatch.Handle))
            {
                bool allBoundariesTransformedTogether = true;

                foreach (List<string> loopSources in rawLoopSources)
                {
                    foreach (string sourceHandle in loopSources)
                    {
                        if (
                            !transformed.Contains(sourceHandle)
                            || erased.Contains(sourceHandle)
                            || reshaped.Contains(sourceHandle)
                        )
                        {
                            allBoundariesTransformedTogether = false;
                            break;
                        }
                    }

                    if (!allBoundariesTransformedTogether)
                    {
                        break;
                    }
                }

                if (allBoundariesTransformedTogether)
                {
                    return FollowResult.Unchanged;
                }

                if (
                    !movedByStretch
                    || !rawLoopSources.Any(l =>
                        l.Any(h => IsBoundaryChanged(h, transformed, reshaped, erased, geoPropChanged))
                    )
                )
                {
                    hatch.Associative = false;
                    return FollowResult.Disassociated;
                }

                // STRETCH moved the hatch by its centre and changed its boundary: every loop is read anew from its objects, the
                // ones that stayed too, whose stored loops went with the hatch.
                reshaped = new HashSet<string>(reshaped, StringComparer.OrdinalIgnoreCase);
                reshaped.UnionWith(rawLoopSources.SelectMany(l => l));
            }

            // Case 2: boundary object(s) were edited or erased while the hatch itself was not transformed.
            bool anySourceTouched = false;
            bool anyDirectGeometricChange = false;

            foreach (List<string> loopSources in rawLoopSources)
            {
                foreach (string sourceHandle in loopSources)
                {
                    if (IsBoundaryChanged(sourceHandle, transformed, reshaped, erased, geoPropChanged))
                    {
                        anySourceTouched = true;

                        if (
                            transformed.Contains(sourceHandle)
                            || reshaped.Contains(sourceHandle)
                            || erased.Contains(sourceHandle)
                        )
                        {
                            anyDirectGeometricChange = true;
                        }
                    }
                }
            }

            if (!anySourceTouched)
            {
                return FollowResult.Unchanged;
            }

            CadSpace space = document.FindSpace(hatch.Handle);
            Tolerance tolerance = document.EditTolerance;
            int loopCount = hatch.NumberOfLoops;
            var rebuiltEntries = new List<RebuiltLoop>(loopCount);
            bool anyLoopChanged = false;
            var reread = new Dictionary<string, IReadOnlyList<CadBoundaryLoop>>(StringComparer.OrdinalIgnoreCase);
            var takenIslands = new HashSet<CadBoundaryLoop>();
            var takenAreas = new List<CadBoundaryLoop>();
            int[] oldDepths = LoopDepths(hatch, tolerance);
            var oldIndexes = new Dictionary<CadGrips.HatchBoundary, int>();

            for (int i = 0; i < loopCount; i++)
            {
                DxfHatchLoopTypes originalType = hatch.LoopTypeAt(i);
                bool isTextbox = (originalType & DxfHatchLoopTypes.Textbox) != 0;
                bool isExternal = (!isTextbox && (originalType & DxfHatchLoopTypes.External) != 0) || loopCount == 1;
                bool wasPolyline = (originalType & DxfHatchLoopTypes.Polyline) != 0;
                List<string> sourceHandles = rawLoopSources[i];
                var liveEntities = new List<DxfEntity>(sourceHandles.Count);
                bool anyMissingOrErased = false;
                bool loopSourceTouched = false;

                foreach (string sourceHandle in sourceHandles)
                {
                    if (IsBoundaryChanged(sourceHandle, transformed, reshaped, erased, geoPropChanged))
                    {
                        loopSourceTouched = true;
                    }

                    DxfEntity entity = document.FindEntity(sourceHandle);

                    if (entity == null || entity.IsErased || erased.Contains(sourceHandle))
                    {
                        anyMissingOrErased = true;
                    }
                    else
                    {
                        liveEntities.Add(entity);
                    }
                }

                DxfHatchLoop existingLoop = hatch.GetLoopAt(i);
                bool isPickedLoop = wasPolyline || (originalType & DxfHatchLoopTypes.Derived) != 0;
                bool isSelectedMultiObject = !isTextbox && !isPickedLoop && sourceHandles.Count > 1;

                if (anyMissingOrErased)
                {
                    if (isExternal)
                    {
                        hatch.Associative = false;
                        return FollowResult.Disassociated;
                    }

                    // Select-objects multi-object island with remaining open curves (AutoCAD 2021): keep the island loop
                    // flagged NotClosed with its remaining edges and source handles while staying associative.
                    if (isSelectedMultiObject && liveEntities.Count > 0 && AllOpenBoundaryCurves(liveEntities))
                    {
                        DxfHatchLoop openIsland = BuildOpenEdgeLoop(
                            hatch,
                            liveEntities,
                            (originalType & ~DxfHatchLoopTypes.Polyline) | DxfHatchLoopTypes.NotClosed,
                            tolerance
                        );

                        if (openIsland != null)
                        {
                            anyLoopChanged = true;
                            rebuiltEntries.Add(new RebuiltLoop(openIsland, null, liveEntities, isExternal, null, null));
                            continue;
                        }
                    }

                    // Island boundary erased while outer boundary remains intact: drop the island loop and stay associative.
                    anyLoopChanged = true;
                    continue;
                }

                CadGrips.HatchBoundary oldShape = CadGrips.BoundaryOf(existingLoop, 0);

                if (oldShape != null)
                {
                    oldIndexes[oldShape] = i;
                }

                if (!loopSourceTouched || liveEntities.Count == 0)
                {
                    rebuiltEntries.Add(new RebuiltLoop(existingLoop, null, liveEntities, isExternal, null, oldShape));
                    continue;
                }

                DxfHatchLoopTypes flags = originalType & ~DxfHatchLoopTypes.Polyline;

                // A property of a dynamic block set: AutoCAD 2021 reads the loops of its block reference anew.
                if (liveEntities.Count == 1 && rewritten.Contains(liveEntities[0].Handle))
                {
                    // On a frozen layer it is not read, and the hatch stands as it is, associative.
                    if (CadZoom.IsLayerFrozen(document.Database, liveEntities[0].Layer))
                    {
                        rebuiltEntries.Add(
                            new RebuiltLoop(existingLoop, null, liveEntities, isExternal, null, oldShape)
                        );
                        continue;
                    }

                    string handle = liveEntities[0].Handle;
                    // A picked loop takes the areas the block's open objects close; a selected one its objects as selected.
                    string key = isPickedLoop ? "*" + handle : handle;
                    bool first = !reread.TryGetValue(key, out IReadOnlyList<CadBoundaryLoop> now);

                    if (first)
                    {
                        now = CadBoundaryFinder.LoopsOfObjects(
                            document,
                            new[] { handle },
                            tolerance,
                            isPickedLoop,
                            out _,
                            isPickedLoop ? ClimbOf(document) : 0.0
                        );
                        reread.Add(key, now);
                    }

                    if (!isPickedLoop)
                    {
                        anyLoopChanged = true;

                        if (first)
                        {
                            bool external = loopCount == 1 || HasExternalLoop(hatch, rawLoopSources, handle);
                            // A block whose closed shapes are gone, only open objects left of them, closes nothing.
                            bool nothing =
                                now.Count > 0 && now.All(l => l.IsOpen) && HasClosedLoop(hatch, rawLoopSources, handle);
                            AddReadAnew(
                                document,
                                hatch,
                                liveEntities,
                                nothing ? Array.Empty<CadBoundaryLoop>() : now,
                                external,
                                tolerance,
                                rebuiltEntries
                            );
                        }

                        continue;
                    }

                    GeoPoint2? seed = SeedOf(hatch, i);

                    if (seed.HasValue && now.Count > 0)
                    {
                        // The area round its own point is not always flagged external: AutoCAD writes 6 for one of two picks.
                        bool isArea =
                            isExternal
                            || EntryContainsPoint(
                                new RebuiltLoop(existingLoop, null, liveEntities, false, null, oldShape),
                                hatch.GetPlane(),
                                seed.Value,
                                tolerance
                            );
                        CadBoundaryLoop next = isArea
                            ? AreaAt(document, space, handle, seed.Value, tolerance)
                            : Nearest(now, seed.Value, takenIslands);
                        anyLoopChanged = true;

                        // Two points picked that now lie in one area leave one loop of it, and an island gone is left out.
                        if (next != null && !(isArea && takenAreas.Exists(l => SameShape(l, next, tolerance))))
                        {
                            if (isArea)
                            {
                                takenAreas.Add(next);
                            }
                            else
                            {
                                takenIslands.Add(next);
                            }

                            next.Flags = flags;
                            next.Selected = !wasPolyline;
                            next.Seed = null;
                            rebuiltEntries.Add(new RebuiltLoop(null, next, liveEntities, isExternal, null, oldShape));
                        }

                        continue;
                    }
                }

                GeoTransform3 commonTransform = CommonTransformOf(liveEntities, transforms, reshaped, geoPropChanged);

                // A moved/rotated/scaled INSERT or REGION (whether via MOVE/SCALE/ROTATE/MIRROR or via Properties Position/Scale/Rotation)
                // transforms ONLY the loops that came from that INSERT by the INSERT's placement delta, keeping every loop's
                // stored flags verbatim and never adding unhatched rooms from the block.
                if (liveEntities.Count == 1 && IsMovableWhole(liveEntities[0]))
                {
                    GeoTransform3 blockTransform = commonTransform;

                    if (
                        blockTransform == null
                        && transforms.TryGetValue(liveEntities[0].Handle, out GeoTransform3 propDelta)
                    )
                    {
                        if (SameTransform(propDelta, GeoTransform3.Identity))
                        {
                            rebuiltEntries.Add(
                                new RebuiltLoop(existingLoop, null, liveEntities, isExternal, null, oldShape)
                            );
                            continue;
                        }

                        blockTransform = propDelta;
                    }

                    if (blockTransform != null)
                    {
                        DxfHatchLoop transformedLoop = TransformExistingLoop(hatch, existingLoop, blockTransform);

                        if (transformedLoop == null)
                        {
                            hatch.Associative = false;
                            return FollowResult.Disassociated;
                        }

                        anyLoopChanged = true;
                        rebuiltEntries.Add(
                            new RebuiltLoop(transformedLoop, null, liveEntities, isExternal, blockTransform, oldShape)
                        );
                        continue;
                    }
                }

                if (isSelectedMultiObject && AllOpenBoundaryCurves(liveEntities))
                {
                    CadBoundaryLoop closedSelected = TryRebuildSelectedMultiObjectClosed(
                        document,
                        liveEntities,
                        flags,
                        tolerance
                    );

                    if (closedSelected != null)
                    {
                        List<DxfEntity> orderedSources = OrderSources(liveEntities, closedSelected.Sources);

                        if (
                            !anyDirectGeometricChange
                            && (originalType & DxfHatchLoopTypes.NotClosed) == 0
                            && LoopMatchesExisting(existingLoop, closedSelected, tolerance)
                        )
                        {
                            rebuiltEntries.Add(
                                new RebuiltLoop(existingLoop, null, orderedSources, isExternal, null, oldShape)
                            );
                            continue;
                        }

                        anyLoopChanged = true;
                        rebuiltEntries.Add(
                            new RebuiltLoop(null, closedSelected, orderedSources, isExternal, commonTransform, oldShape)
                        );
                        continue;
                    }

                    DxfHatchLoop openLoop = BuildOpenEdgeLoop(
                        hatch,
                        liveEntities,
                        flags | DxfHatchLoopTypes.NotClosed,
                        tolerance
                    );

                    if (openLoop != null)
                    {
                        if (!anyDirectGeometricChange && LoopGroupsMatch(existingLoop, openLoop))
                        {
                            rebuiltEntries.Add(
                                new RebuiltLoop(existingLoop, null, liveEntities, isExternal, null, oldShape)
                            );
                            continue;
                        }

                        anyLoopChanged = true;
                        rebuiltEntries.Add(
                            new RebuiltLoop(openLoop, null, liveEntities, isExternal, commonTransform, oldShape)
                        );
                        continue;
                    }

                    hatch.Associative = false;
                    return FollowResult.Disassociated;
                }

                CadBoundaryLoop rebuilt = RebuildLoop(
                    document,
                    space,
                    liveEntities,
                    hatch,
                    oldShape,
                    wasPolyline,
                    flags,
                    tolerance,
                    commonTransform,
                    closedPolylinesBefore
                );

                // A boundary opened under a hatch made from the objects themselves leaves its loop open and the hatch
                // associative, as AutoCAD 2021 does (a SOLID fill with no loop closed is another matter, below).
                if (rebuilt == null && !isPickedLoop && AllOpenBoundaryCurves(liveEntities))
                {
                    DxfHatchLoop opened = BuildOpenEdgeLoop(
                        hatch,
                        liveEntities,
                        flags | DxfHatchLoopTypes.NotClosed,
                        tolerance
                    );

                    if (opened != null)
                    {
                        anyLoopChanged = true;
                        rebuiltEntries.Add(
                            new RebuiltLoop(opened, null, liveEntities, isExternal, commonTransform, oldShape)
                        );
                        continue;
                    }
                }

                if (rebuilt == null)
                {
                    // Picked island opened (multi-object or closed polyline opened, AutoCAD 2021 D1/I1): drop the island
                    // loop and keep the outer hatch associative.
                    if (!isExternal && isPickedLoop)
                    {
                        anyLoopChanged = true;
                        continue;
                    }

                    hatch.Associative = false;
                    return FollowResult.Disassociated;
                }

                if (!anyDirectGeometricChange && LoopMatchesExisting(existingLoop, rebuilt, tolerance))
                {
                    rebuiltEntries.Add(new RebuiltLoop(existingLoop, null, liveEntities, isExternal, null, oldShape));
                    continue;
                }

                anyLoopChanged = true;
                rebuiltEntries.Add(new RebuiltLoop(null, rebuilt, liveEntities, isExternal, commonTransform, oldShape));
            }

            if (
                rebuiltEntries.Count == 0
                || (reread.Count > 0 && rebuiltEntries.TrueForAll(e => e.Kept != null && IsNotClosed(e.Kept)))
                // A SOLID or gradient fill that no loop closes any more: AutoCAD 2021 takes its association away and leaves
                // the hatch as it was (PEDIT Open, BREAK, LENGTHEN, entmod and Closed = No on a square's polyline, with
                // CONSTRAINTINFER 0 and 1); beside another square still closed it stays associative.
                || (
                    anyLoopChanged
                    && (hatch.IsSolidFill || hatch.IsGradient)
                    && rebuiltEntries.TrueForAll(e => e.Rebuilt?.IsOpen ?? IsNotClosed(e.Kept))
                )
            )
            {
                hatch.Associative = false;
                return FollowResult.Disassociated;
            }

            UpdateTextboxFlags(rebuiltEntries, hatch.GetPlane(), tolerance, ref anyLoopChanged);

            if (!anyLoopChanged)
            {
                return FollowResult.Unchanged;
            }

            for (int k = hatch.NumberOfLoops - 1; k >= 0; k--)
            {
                hatch.RemoveLoopAt(k);
            }

            var associated = new List<IReadOnlyList<DxfEntity>>(rebuiltEntries.Count);

            foreach (RebuiltLoop entry in rebuiltEntries)
            {
                if (entry.Rebuilt != null)
                {
                    CadCommands.AppendLoops(hatch, new List<CadBoundaryLoop> { entry.Rebuilt });
                }
                else
                {
                    hatch.AppendLoop(entry.Kept);
                }

                associated.Add(entry.Sources);
            }

            UpdateDepthFlags(hatch, rebuiltEntries, oldDepths, oldIndexes, tolerance);
            hatch.SetAssociatedObjects(associated);
            UpdateSeedPoints(hatch, rebuiltEntries, tolerance);
            return FollowResult.Updated;
        }

        /// <summary>
        /// How many loops of a hatch each loop lies wholly inside, text boxes apart (-1 for a text box, which
        /// <see cref="UpdateTextboxFlags"/> flags): a loop that crosses another does not lie inside it. With
        /// <paramref name="counted"/> only those loops are counted round a loop.
        /// </summary>
        private static int[] LoopDepths(DxfHatch hatch, Tolerance tolerance, Func<int, bool> counted = null)
        {
            int count = hatch.NumberOfLoops;
            GeoPlane3 plane = hatch.GetPlane();
            double margin = Math.Max(tolerance.EqualPoint, 1E-9);
            var outlines = new List<GeoPoint2>[count];
            var boxes = new DisplayBox[count];

            for (int i = 0; i < count; i++)
            {
                if ((hatch.LoopTypeAt(i) & DxfHatchLoopTypes.Textbox) != 0)
                {
                    continue;
                }

                outlines[i] = CadCommands.HatchLoopOutline2d(hatch.GetLoopAt(i), plane);
                boxes[i] = DisplayBox.Empty;

                foreach (GeoPoint2 p in outlines[i])
                {
                    boxes[i] = boxes[i].Union(new DisplayBox(p.X, p.Y, p.X, p.Y));
                }
            }

            bool Inside(int inner, int outer) =>
                boxes[inner].MinX >= boxes[outer].MinX - margin
                && boxes[inner].MaxX <= boxes[outer].MaxX + margin
                && boxes[inner].MinY >= boxes[outer].MinY - margin
                && boxes[inner].MaxY <= boxes[outer].MaxY + margin
                && outlines[inner]
                    .TrueForAll(p => PointInPolygon(outlines[outer], p) || IsOn(outlines[outer], p, margin));

            var depths = new int[count];

            for (int i = 0; i < count; i++)
            {
                depths[i] = outlines[i] == null ? -1 : 0;

                for (int j = 0; depths[i] >= 0 && j < count; j++)
                {
                    // Of two loops lying each in the other, the same ring twice, the earlier holds the later.
                    if (
                        j != i
                        && outlines[j] != null
                        && (counted == null || counted(j))
                        && Inside(i, j)
                        && (j < i || !Inside(j, i))
                    )
                    {
                        depths[i]++;
                    }
                }
            }

            return depths;
        }

        private static bool IsOn(List<GeoPoint2> polygon, GeoPoint2 point, double margin)
        {
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                if (
                    CadPrimitive.DistanceToSegment(
                        point.X,
                        point.Y,
                        polygon[j].X,
                        polygon[j].Y,
                        polygon[i].X,
                        polygon[i].Y
                    ) <= margin
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Flags anew the loops whose depth the edit changed, as AutoCAD 2021 does: a loop gone outside every other is external
        /// (1), and outermost (16) no more where loops lie in it; one come to depth 1 is outermost and not external; deeper it is
        /// neither. A loop whose depth stays keeps its flags.
        /// </summary>
        private static void UpdateDepthFlags(
            DxfHatch hatch,
            List<RebuiltLoop> entries,
            int[] oldDepths,
            Dictionary<CadGrips.HatchBoundary, int> oldIndexes,
            Tolerance tolerance
        )
        {
            int[] depths = LoopDepths(hatch, tolerance);
            var types = new DxfHatchLoopTypes[hatch.NumberOfLoops];
            bool changed = false;

            for (int i = 0; i < types.Length; i++)
            {
                types[i] = hatch.LoopTypeAt(i);

                if (
                    depths[i] < 0
                    || entries[i].OldShape == null
                    || !oldIndexes.TryGetValue(entries[i].OldShape, out int old)
                    || oldDepths[old] < 0
                    || oldDepths[old] == depths[i]
                )
                {
                    continue;
                }

                DxfHatchLoopTypes type = AtDepth(types[i], depths[i]);

                if (depths[i] == 0 && Array.IndexOf(depths, 1) >= 0)
                {
                    type &= ~DxfHatchLoopTypes.Outermost;
                }

                changed |= type != types[i];
                types[i] = type;
            }

            if (changed)
            {
                SetLoopTypes(hatch, types);
            }
        }

        /// <summary>A loop's flags at a depth: external (1) at none, outermost (16) at one, neither deeper; the rest kept.</summary>
        private static DxfHatchLoopTypes AtDepth(DxfHatchLoopTypes type, int depth) =>
            depth == 0
                ? type | DxfHatchLoopTypes.External
                : (type & ~(DxfHatchLoopTypes.External | DxfHatchLoopTypes.Outermost))
                    | (depth == 1 ? DxfHatchLoopTypes.Outermost : DxfHatchLoopTypes.Default);

        /// <summary>
        /// Flags the loops added to a hatch from <paramref name="first"/> on, as AutoCAD 2021's ADd boundaries flags them: by how
        /// many of the hatch's external loops and of the loops added lie round each, so that a circle selected inside a square is
        /// outermost (16) and not external; an external loop the added ones now lie round is flagged anew as well.
        /// </summary>
        internal static void FlagAddedLoops(DxfHatch hatch, int first, Tolerance tolerance)
        {
            var types = new DxfHatchLoopTypes[hatch.NumberOfLoops];

            for (int i = 0; i < types.Length; i++)
            {
                types[i] = hatch.LoopTypeAt(i);
            }

            int[] depths = LoopDepths(hatch, tolerance, j =>
                j >= first || (types[j] & DxfHatchLoopTypes.External) != 0
            );
            bool changed = false;

            for (int i = 0; i < types.Length; i++)
            {
                bool external = (types[i] & DxfHatchLoopTypes.External) != 0;

                if (depths[i] < 0 || (i < first && (!external || depths[i] == 0)))
                {
                    continue;
                }

                DxfHatchLoopTypes type = AtDepth(types[i], depths[i]);
                changed |= type != types[i];
                types[i] = type;
            }

            if (changed)
            {
                SetLoopTypes(hatch, types);
            }
        }

        /// <summary>Gives the loops of a hatch other flags, each keeping its shape and its place.</summary>
        private static void SetLoopTypes(DxfHatch hatch, DxfHatchLoopTypes[] types)
        {
            var loops = new List<DxfHatchLoop>(types.Length);

            for (int i = 0; i < types.Length; i++)
            {
                DxfHatchLoop loop = hatch.GetLoopAt(i);
                loops.Add(
                    loop.IsPolyline && loop.Polyline is GeoPolygonArc3 polygon
                        ? new DxfHatchLoop(types[i], polygon)
                        : new DxfHatchLoop(types[i], loop.Curves)
                );
            }

            for (int k = hatch.NumberOfLoops - 1; k >= 0; k--)
            {
                hatch.RemoveLoopAt(k);
            }

            foreach (DxfHatchLoop loop in loops)
            {
                hatch.AppendLoop(loop);
            }
        }

        /// <summary>
        /// Gives the loops of a selected block reference after its first their source: AutoCAD 2021 writes the INSERT with the
        /// first loop alone (330) and none (97 of 0) with those that follow, a door's leaf after its two jambs.
        /// </summary>
        private static void GiveBlockLoopsTheirSource(
            CadDocument document,
            DxfHatch hatch,
            List<List<string>> loopSources
        )
        {
            if (loopSources.Count != hatch.NumberOfLoops)
            {
                return;
            }

            for (int i = 1; i < loopSources.Count; i++)
            {
                if (
                    loopSources[i].Count == 0
                    && loopSources[i - 1].Count == 1
                    && !IsPicked(hatch.LoopTypeAt(i))
                    && !IsPicked(hatch.LoopTypeAt(i - 1))
                    && document.FindKept(loopSources[i - 1][0]) is DxfBlockReference
                )
                {
                    loopSources[i].Add(loopSources[i - 1][0]);
                }
            }
        }

        private static bool IsPicked(DxfHatchLoopTypes type) =>
            (type & (DxfHatchLoopTypes.Polyline | DxfHatchLoopTypes.Derived)) != 0;

        private static bool IsNotClosed(DxfHatchLoop loop) => (loop.LoopType & DxfHatchLoopTypes.NotClosed) != 0;

        /// <summary>Whether a loop of a source is external: none is where the source is an island of the hatch.</summary>
        private static bool HasExternalLoop(DxfHatch hatch, List<List<string>> loopSources, string handle)
        {
            for (int i = 0; i < loopSources.Count; i++)
            {
                if (
                    loopSources[i].Count == 1
                    && string.Equals(loopSources[i][0], handle, StringComparison.OrdinalIgnoreCase)
                    && (hatch.LoopTypeAt(i) & DxfHatchLoopTypes.External) != 0
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Counts the redefinitions of blocks that records made (<paramref name="change"/> 1) or that UNDO took back (-1).</summary>
        internal static void NoteRedefined(CadDocument document, IReadOnlyList<CadEditRecord> records, int change)
        {
            foreach (CadEditRecord record in records)
            {
                if (
                    record.Kind == CadEditRecordKind.TableChanged
                    && (
                        record.RedefinesBlock
                        || record.Property == "Redefine block"
                        || record.Property == "Reference edit"
                    )
                    && (record.NewValue ?? record.OldValue) is string name
                )
                {
                    document.RedefinedBlocks.TryGetValue(name, out int standing);

                    if (standing + change > 0)
                    {
                        document.RedefinedBlocks[name] = standing + change;
                    }
                    else
                    {
                        document.RedefinedBlocks.Remove(name);
                    }
                }
            }
        }

        /// <summary>Whether a loop of a source is closed.</summary>
        private static bool HasClosedLoop(DxfHatch hatch, List<List<string>> loopSources, string handle)
        {
            for (int i = 0; i < loopSources.Count; i++)
            {
                if (
                    loopSources[i].Count == 1
                    && string.Equals(loopSources[i][0], handle, StringComparison.OrdinalIgnoreCase)
                    && !IsNotClosed(hatch.GetLoopAt(i))
                )
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Adds the loops a selected block reference gives now, in place of those it gave: flagged by their depth, one deeper
        /// where it is an island. One that closes nothing leaves its open edges, as AutoCAD 2021 does, so that the hatch takes
        /// it up again once it closes; one that shows nothing leaves none.
        /// </summary>
        private static void AddReadAnew(
            CadDocument document,
            DxfHatch hatch,
            List<DxfEntity> source,
            IReadOnlyList<CadBoundaryLoop> now,
            bool external,
            Tolerance tolerance,
            List<RebuiltLoop> into
        )
        {
            if (now.Count == 0)
            {
                DxfHatchLoop open = BuildOpenEdgeLoop(
                    hatch,
                    CadBoundaryFinder.ObjectsOf(document, (DxfBlockReference)source[0]),
                    (external ? DxfHatchLoopTypes.External : DxfHatchLoopTypes.Outermost) | DxfHatchLoopTypes.NotClosed,
                    tolerance
                );

                if (open != null)
                {
                    into.Add(new RebuiltLoop(open, null, source, external, null, null));
                }

                return;
            }

            foreach (CadBoundaryLoop loop in now)
            {
                if (!external && !loop.IsTextbox)
                {
                    loop.Flags = loop.Depth == 0 ? DxfHatchLoopTypes.Outermost : DxfHatchLoopTypes.Default;
                }

                into.Add(new RebuiltLoop(null, loop, source, external, null, null));
            }
        }

        /// <summary>
        /// The seed point of a picked loop, null for a hatch with none: AutoCAD and HATCH write one for each loop, in the order of
        /// the loops, and keep them where a loop goes.
        /// </summary>
        private static GeoPoint2? SeedOf(DxfHatch hatch, int loop) =>
            hatch.NumSeedPoints == 0 ? (GeoPoint2?)null : hatch.GetSeedPointAt(Math.Min(loop, hatch.NumSeedPoints - 1));

        /// <summary>
        /// The rise a line is taken within as a picked boundary is looked for again, by the view of the edit at work, as
        /// AutoCAD 2021 looks again: a square picked with a side that rises 0.1 follows a MOVE made in a view 200 high and
        /// stays behind, no longer associative, at one made in a view 20 high. Nought where there is no view.
        /// </summary>
        private static double ClimbOf(CadDocument document) => document.EditClimb?.Invoke() ?? 0.0;

        /// <summary>
        /// The area of a block reference a picked point fills after its properties were set, as AutoCAD 2021 takes it: the one
        /// the point lies in, else the one nearest it. A door's leaf that a flip mirrored away from the point is followed.
        /// </summary>
        private static CadBoundaryLoop AreaAt(
            CadDocument document,
            CadSpace space,
            string handle,
            GeoPoint2 seed,
            Tolerance tolerance
        )
        {
            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.Find(
                document,
                space,
                seed,
                tolerance,
                null,
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { handle },
                Math.Max(document.HatchSettings.GapTolerance, 0.0),
                Math.Max(document.EditGapPixel, 0.0),
                climb: ClimbOf(document)
            );

            return found != null && found.Count > 0
                ? found[0]
                : Nearest(
                    CadBoundaryFinder.LoopsOfObjects(
                        document,
                        new[] { handle },
                        tolerance,
                        true,
                        out _,
                        ClimbOf(document)
                    ),
                    seed,
                    null
                );
        }

        /// <summary>The loop nearest a point that lies outside it, of those not taken yet; the last of those equally near.</summary>
        private static CadBoundaryLoop Nearest(
            IReadOnlyList<CadBoundaryLoop> loops,
            GeoPoint2 point,
            HashSet<CadBoundaryLoop> taken
        )
        {
            CadBoundaryLoop nearest = null;
            double least = double.PositiveInfinity;

            foreach (CadBoundaryLoop loop in loops)
            {
                if (loop.IsOpen || loop.IsTextbox || (taken != null && taken.Contains(loop)) || loop.Contains(point))
                {
                    continue;
                }

                double distance = double.PositiveInfinity;

                for (int i = 0; i < loop.Outline.Count; i++)
                {
                    GeoPoint2 a = loop.Outline[i];
                    GeoPoint2 b = loop.Outline[(i + 1) % loop.Outline.Count];
                    distance = Math.Min(distance, CadPrimitive.DistanceToSegment(point.X, point.Y, a.X, a.Y, b.X, b.Y));
                }

                if (distance <= least)
                {
                    least = distance;
                    nearest = loop;
                }
            }

            return nearest;
        }

        private static bool SameShape(CadBoundaryLoop a, CadBoundaryLoop b, Tolerance tolerance) =>
            a.Outline.Count == b.Outline.Count && a.Outline.All(p => b.Outline.Any(q => q.IsEqualTo(p, tolerance)));

        private sealed class RebuiltLoop
        {
            internal RebuiltLoop(
                DxfHatchLoop kept,
                CadBoundaryLoop rebuilt,
                IReadOnlyList<DxfEntity> sources,
                bool isExternal,
                GeoTransform3 commonTransform,
                CadGrips.HatchBoundary oldShape
            )
            {
                Kept = kept;
                Rebuilt = rebuilt;
                Sources = sources;
                IsExternal = isExternal;
                CommonTransform = commonTransform;
                OldShape = oldShape;
            }

            internal DxfHatchLoop Kept { get; }

            internal CadBoundaryLoop Rebuilt { get; }

            internal IReadOnlyList<DxfEntity> Sources { get; }

            internal bool IsExternal { get; }

            internal GeoTransform3 CommonTransform { get; }

            internal CadGrips.HatchBoundary OldShape { get; }
        }

        private static void UpdateSeedPoints(DxfHatch hatch, List<RebuiltLoop> entries, Tolerance tolerance)
        {
            int count = hatch.NumSeedPoints;

            if (count == 0)
            {
                return;
            }

            var externals = new List<RebuiltLoop>();

            foreach (RebuiltLoop entry in entries)
            {
                if (entry.IsExternal)
                {
                    externals.Add(entry);
                }
            }

            if (externals.Count == 0)
            {
                return;
            }

            bool anyDerived = false;

            for (int i = 0; i < hatch.NumberOfLoops; i++)
            {
                if ((hatch.LoopTypeAt(i) & DxfHatchLoopTypes.Derived) != 0)
                {
                    anyDerived = true;
                    break;
                }
            }

            double originTol = Math.Max(tolerance.EqualPoint, 1E-12);
            var updated = new List<GeoPoint2>(count);
            bool anyChanged = false;

            for (int i = 0; i < count; i++)
            {
                GeoPoint2 seed = hatch.GetSeedPointAt(i);

                // Select-objects hatches (no Derived loop) keep their (0, 0) seed point unchanged when boundaries move,
                // matching AutoCAD 2021.
                if (!anyDerived && Math.Abs(seed.X) <= originTol && Math.Abs(seed.Y) <= originTol)
                {
                    updated.Add(seed);
                    continue;
                }

                RebuiltLoop owner = FindSeedOwner(externals, seed);
                GeoPoint2 next = seed;

                if (owner != null && owner.Rebuilt != null)
                {
                    if (owner.CommonTransform != null)
                    {
                        GeoPoint2 moved = ApplyTransform2(owner.CommonTransform, seed);

                        if (owner.Rebuilt.Contains(moved) && IsOutsideIslands(entries, owner, moved))
                        {
                            next = moved;
                        }
                        else if (owner.Rebuilt.Seed.HasValue)
                        {
                            next = owner.Rebuilt.Seed.Value;
                        }
                    }
                    else if (!owner.Rebuilt.Contains(seed) && owner.Rebuilt.Seed.HasValue)
                    {
                        next = owner.Rebuilt.Seed.Value;
                    }
                }
                else if (owner != null && owner.CommonTransform != null)
                {
                    next = ApplyTransform2(owner.CommonTransform, seed);
                }

                if (Math.Abs(next.X - seed.X) > 1E-12 || Math.Abs(next.Y - seed.Y) > 1E-12)
                {
                    anyChanged = true;
                }

                updated.Add(next);
            }

            if (!anyChanged)
            {
                return;
            }

            for (int k = hatch.NumSeedPoints - 1; k >= 0; k--)
            {
                hatch.RemoveSeedPointAt(k);
            }

            foreach (GeoPoint2 seed in updated)
            {
                hatch.AppendSeedPoint(seed);
            }
        }

        private static RebuiltLoop FindSeedOwner(List<RebuiltLoop> externals, GeoPoint2 seed)
        {
            if (externals.Count == 1)
            {
                return externals[0];
            }

            foreach (RebuiltLoop entry in externals)
            {
                if (
                    TryShapeCenter(entry.OldShape, out _, out DisplayBox box)
                    && seed.X >= box.MinX
                    && seed.X <= box.MaxX
                    && seed.Y >= box.MinY
                    && seed.Y <= box.MaxY
                )
                {
                    return entry;
                }
            }

            return externals[0];
        }

        private static bool IsOutsideIslands(List<RebuiltLoop> entries, RebuiltLoop outer, GeoPoint2 point)
        {
            foreach (RebuiltLoop entry in entries)
            {
                if (ReferenceEquals(entry, outer) || entry.IsExternal)
                {
                    continue;
                }

                if (entry.Rebuilt != null && entry.Rebuilt.Contains(point))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether a boundary object is followed by transforming the hatch's stored loop with it instead of tracing a loop out of
        /// the object: an INSERT, and a REGION (which the boundary finder does not read as a loop).
        /// </summary>
        private static bool IsMovableWhole(DxfEntity entity) =>
            entity is DxfBlockReference || (entity is DxfUnknownEntity unknown && unknown.DxfName == "REGION");

        private static GeoTransform3 CommonTransformOf(
            List<DxfEntity> entities,
            Dictionary<string, GeoTransform3> transforms,
            HashSet<string> reshaped,
            HashSet<string> geoPropChanged
        )
        {
            if (entities.Count == 0 || transforms.Count == 0)
            {
                return null;
            }

            GeoTransform3 common = null;

            foreach (DxfEntity entity in entities)
            {
                if (
                    reshaped.Contains(entity.Handle)
                    || geoPropChanged.Contains(entity.Handle)
                    || !transforms.TryGetValue(entity.Handle, out GeoTransform3 t)
                )
                {
                    return null;
                }

                if (common == null)
                {
                    common = t;
                }
                else if (!SameTransform(common, t))
                {
                    return null;
                }
            }

            return common;
        }

        private static GeoTransform3 TryBlockDelta(GeoTransform3 before, DxfBlockReference afterRef)
        {
            try
            {
                GeoTransform3 after = afterRef.BlockTransform;
                GeoTransform3 inverse = before.Inverse();
                return after.Multiply(inverse);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                return null;
            }
        }

        private static bool SameTransform(GeoTransform3 a, GeoTransform3 b)
        {
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    if (Math.Abs(a[r, c] - b[r, c]) > 1E-9)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool AllOpenBoundaryCurves(List<DxfEntity> entities)
        {
            for (int i = 0; i < entities.Count; i++)
            {
                switch (entities[i])
                {
                    case DxfLine _:
                    case DxfArc _:
                        break;
                    case DxfPolyline pl when !pl.Closed:
                        break;
                    case DxfPolyline2d pl2d when !pl2d.Closed:
                        break;
                    case DxfEllipse ell when !ell.Closed:
                        break;
                    case DxfSpline sp when !sp.Closed:
                        break;
                    default:
                        return false;
                }
            }

            return entities.Count > 0;
        }

        /// <summary>
        /// Rebuilds a Select-objects multi-object loop when its open curve sources still chain end-to-end into a single
        /// closed loop (ignoring <c>HPGAPTOL</c> and crossing trim, matching AutoCAD 2021) by reusing
        /// <see cref="CadBoundaryFinder.FromObjects"/>.
        /// </summary>
        private static CadBoundaryLoop TryRebuildSelectedMultiObjectClosed(
            CadDocument document,
            List<DxfEntity> liveEntities,
            DxfHatchLoopTypes flags,
            Tolerance tolerance
        )
        {
            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.FromObjects(
                document,
                liveEntities.Select(e => e.Handle),
                tolerance,
                out int passed
            );

            if (found.Count == 1 && !found[0].IsOpen && passed == 0)
            {
                CadBoundaryLoop loop = found[0];

                if (loop.Sources != null && loop.Sources.Count == liveEntities.Count)
                {
                    loop.Flags = flags & ~DxfHatchLoopTypes.NotClosed;
                    loop.Selected = true;
                    return loop;
                }
            }

            return null;
        }

        private static List<DxfEntity> OrderSources(List<DxfEntity> liveEntities, IReadOnlyList<string> orderedHandles)
        {
            if (orderedHandles == null || orderedHandles.Count != liveEntities.Count)
            {
                return liveEntities;
            }

            var byHandle = new Dictionary<string, DxfEntity>(liveEntities.Count, StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in liveEntities)
            {
                byHandle[entity.Handle] = entity;
            }

            var ordered = new List<DxfEntity>(liveEntities.Count);

            foreach (string handle in orderedHandles)
            {
                if (!byHandle.TryGetValue(handle, out DxfEntity entity))
                {
                    return liveEntities;
                }

                ordered.Add(entity);
            }

            return ordered;
        }

        /// <summary>
        /// Builds a <see cref="DxfHatchLoopTypes.NotClosed"/> edge loop directly from the current geometry of each open
        /// curve in <paramref name="liveEntities"/> (matching AutoCAD 2021 when a Select-objects multi-object boundary or
        /// closed-polyline island opens), reusing <see cref="CadBoundaryFinder.OpenEdgesOf"/> and
        /// <see cref="CadHatchBoundaries.BuildEdgeLoop"/>.
        /// </summary>
        private static DxfHatchLoop BuildOpenEdgeLoop(
            DxfHatch hatch,
            List<DxfEntity> liveEntities,
            DxfHatchLoopTypes openType,
            Tolerance tolerance
        )
        {
            List<object> edges = CadBoundaryFinder.OpenEdgesOf(liveEntities, tolerance, hatch.Elevation);

            if (edges.Count == 0)
            {
                return null;
            }

            try
            {
                return CadHatchBoundaries.BuildEdgeLoop(openType, edges, hatch.Normal, hatch.Elevation);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                return null;
            }
        }

        private static bool LoopGroupsMatch(DxfHatchLoop existing, DxfHatchLoop candidate)
        {
            if (existing.LoopType != candidate.LoopType || existing.Groups == null || candidate.Groups == null)
            {
                return false;
            }

            int endExisting = existing.Groups.FindIndex(g => g.Key == 97);
            int endCandidate = candidate.Groups.FindIndex(g => g.Key == 97);
            int lenExisting = endExisting >= 0 ? endExisting : existing.Groups.Count;
            int lenCandidate = endCandidate >= 0 ? endCandidate : candidate.Groups.Count;

            if (lenExisting != lenCandidate)
            {
                return false;
            }

            for (int k = 0; k < lenExisting; k++)
            {
                if (
                    existing.Groups[k].Key != candidate.Groups[k].Key
                    || !string.Equals(existing.Groups[k].Value, candidate.Groups[k].Value, StringComparison.Ordinal)
                )
                {
                    return false;
                }
            }

            return true;
        }

        private static CadBoundaryLoop RebuildLoop(
            CadDocument document,
            CadSpace space,
            List<DxfEntity> liveEntities,
            DxfHatch hatch,
            CadGrips.HatchBoundary oldShape,
            bool wasPolyline,
            DxfHatchLoopTypes flags,
            Tolerance tolerance,
            GeoTransform3 commonTransform,
            HashSet<string> closedPolylinesBefore
        )
        {
            // A point picked inside a block reference is looked for from the hatch's seeds, not taken as the whole reference.
            if (liveEntities.Count == 1 && !(wasPolyline && liveEntities[0] is DxfBlockReference))
            {
                DxfEntity single = liveEntities[0];

                if (CadBoundaryFinder.IsWords(single))
                {
                    CadBoundaryLoop textLoop = CadBoundaryFinder
                        .TextLoopsOf(document, single, single.Handle, tolerance)
                        .FirstOrDefault();

                    if (textLoop == null || textLoop.Edges == null || textLoop.Edges.Count == 0)
                    {
                        return null;
                    }

                    textLoop.Flags = flags;
                    textLoop.Selected = true;
                    return textLoop;
                }

                IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.FromObjects(
                    document,
                    new[] { single.Handle },
                    tolerance,
                    out _
                );

                if (found.Count == 1)
                {
                    CadBoundaryLoop loop = found[0];
                    bool wasClosedFlag = closedPolylinesBefore != null && closedPolylinesBefore.Contains(single.Handle);
                    bool isClosedFlag =
                        (single is DxfPolyline polyline && polyline.Closed)
                        || (single is DxfPolyline2d polyline2d && polyline2d.Closed);

                    // A polyline's Closed flag gone from set to clear (entmod 70 = 0, PEDIT Open) leaves no loop to read,
                    // not one a polyline left open whose ends merely met bounds (AutoCAD 2021).
                    if (loop.IsOpen && wasClosedFlag && !isClosedFlag)
                    {
                        return null;
                    }

                    loop.Flags = loop.IsOpen ? flags : flags & ~DxfHatchLoopTypes.NotClosed;
                    loop.Selected = !wasPolyline;
                    return loop;
                }

                return null;
            }

            if (space == null)
            {
                return null;
            }

            var candidateHandles = new HashSet<string>(
                liveEntities.Select(e => e.Handle),
                StringComparer.OrdinalIgnoreCase
            );
            // DXF HATCH entities do not store a separate per-hatch HPGAPTOL value, so rebuild uses the document's current
            // HatchSettings.GapTolerance and the session's EditGapPixel.
            double gap = Math.Max(document.HatchSettings.GapTolerance, 0.0);
            double gapPixel = Math.Max(document.EditGapPixel, 0.0);
            // The sources are gathered and traced once for all the probes: a loop broken open is probed from every edge, and
            // a search of its own for each took 5 s for 400 lines, against 20 ms so.
            var scene = CadBoundaryFinder.Scene.ForPoints(
                document,
                space,
                tolerance,
                null,
                candidateHandles,
                gap,
                gapPixel,
                true,
                ClimbOf(document)
            );

            // Priority 1 & 2: probe from points that stay in the hatched region (the hatch's seed points and the old
            // loop's interior centre, transformed with the sources when all sources moved by one uniform transform).
            CadBoundaryLoop fallbackMatch = null;

            foreach (GeoPoint2 probe in SeedAndInteriorProbes(hatch, oldShape, commonTransform))
            {
                IReadOnlyList<CadBoundaryLoop> found = scene.Find(probe);

                if (found != null && found.Count > 0)
                {
                    CadBoundaryLoop outer = found[0];
                    outer.Seed = probe;

                    if (SourcesCoverLoop(outer, candidateHandles))
                    {
                        outer.Flags = flags;
                        outer.Selected = !wasPolyline;
                        return outer;
                    }

                    fallbackMatch = fallbackMatch ?? outer;
                }
            }

            if (fallbackMatch != null)
            {
                fallbackMatch.Flags = flags;
                fallbackMatch.Selected = !wasPolyline;
                return fallbackMatch;
            }

            // Priority 3: edge midpoint perpendicular fallback when all seeds and old interior points moved out of the loop.
            foreach (GeoPoint2 probe in EdgeMidpointProbes(liveEntities, tolerance))
            {
                IReadOnlyList<CadBoundaryLoop> found = scene.Find(probe);

                if (found != null && found.Count > 0)
                {
                    CadBoundaryLoop outer = found[0];
                    outer.Seed = probe;

                    if (SourcesCoverLoop(outer, candidateHandles))
                    {
                        outer.Flags = flags;
                        outer.Selected = !wasPolyline;
                        return outer;
                    }

                    fallbackMatch = fallbackMatch ?? outer;
                }
            }

            if (fallbackMatch != null)
            {
                fallbackMatch.Flags = flags;
                fallbackMatch.Selected = !wasPolyline;
                return fallbackMatch;
            }

            return null;
        }

        private static bool SourcesCoverLoop(CadBoundaryLoop loop, HashSet<string> expected)
        {
            if (loop.Sources == null || loop.Sources.Count == 0)
            {
                return true;
            }

            int matched = 0;

            foreach (string handle in loop.Sources)
            {
                if (expected.Contains(handle))
                {
                    matched++;
                }
            }

            return matched == expected.Count;
        }

        private static GeoPoint2 ApplyTransform2(GeoTransform3 transform, GeoPoint2 point)
        {
            GeoPoint3 moved = transform.Transform(new GeoPoint3(point.X, point.Y, 0.0));
            return new GeoPoint2(moved.X, moved.Y);
        }

        /// <summary>
        /// Produces prioritized interior probe points for rebuilding a multi-object loop:
        /// 1) the hatch's seed points (starting with those inside the old loop's box), moved by
        ///    <paramref name="commonTransform"/> when every source of the loop moved together by one transform;
        /// 2) the old loop's bounding-box centre (similarly transformed when applicable);
        /// 3) the untransformed seeds and centre if a transform was applied and missed.
        /// </summary>
        private static IEnumerable<GeoPoint2> SeedAndInteriorProbes(
            DxfHatch hatch,
            CadGrips.HatchBoundary oldShape,
            GeoTransform3 commonTransform
        )
        {
            bool hasOldBox = TryShapeCenter(oldShape, out GeoPoint2 oldCenter, out DisplayBox oldBox);
            var seeds = new List<GeoPoint2>(hatch.NumSeedPoints);

            for (int i = 0; i < hatch.NumSeedPoints; i++)
            {
                seeds.Add(hatch.GetSeedPointAt(i));
            }

            // Order seeds inside the old loop's box first, then the old loop's centre, then any remaining seeds.
            var ordered = new List<GeoPoint2>(seeds.Count + 1);

            if (hasOldBox)
            {
                foreach (GeoPoint2 seed in seeds)
                {
                    if (
                        seed.X >= oldBox.MinX
                        && seed.X <= oldBox.MaxX
                        && seed.Y >= oldBox.MinY
                        && seed.Y <= oldBox.MaxY
                    )
                    {
                        ordered.Add(seed);
                    }
                }

                ordered.Add(oldCenter);

                foreach (GeoPoint2 seed in seeds)
                {
                    if (seed.X < oldBox.MinX || seed.X > oldBox.MaxX || seed.Y < oldBox.MinY || seed.Y > oldBox.MaxY)
                    {
                        ordered.Add(seed);
                    }
                }
            }
            else
            {
                ordered.AddRange(seeds);
            }

            if (commonTransform != null)
            {
                foreach (GeoPoint2 point in ordered)
                {
                    yield return ApplyTransform2(commonTransform, point);
                }
            }

            foreach (GeoPoint2 point in ordered)
            {
                yield return point;
            }
        }

        private static bool TryShapeCenter(CadGrips.HatchBoundary shape, out GeoPoint2 center, out DisplayBox box)
        {
            center = default;
            box = DisplayBox.Empty;

            if (shape == null)
            {
                return false;
            }

            if (shape.IsCircle)
            {
                center = shape.Center;
                box = new DisplayBox(
                    shape.Center.X - shape.Radius,
                    shape.Center.Y - shape.Radius,
                    shape.Center.X + shape.Radius,
                    shape.Center.Y + shape.Radius
                );
                return true;
            }

            if (shape.Points == null || shape.Points.Count == 0)
            {
                return false;
            }

            double minX = double.PositiveInfinity;
            double minY = double.PositiveInfinity;
            double maxX = double.NegativeInfinity;
            double maxY = double.NegativeInfinity;
            bool any = false;

            for (int i = 0; i < shape.Points.Count; i++)
            {
                GeoPoint2 p = shape.Points[i];
                IncludePoint(p.X, p.Y, ref minX, ref minY, ref maxX, ref maxY, ref any);

                if (shape.Bulges != null && i < shape.Bulges.Count && Math.Abs(shape.Bulges[i]) > 1E-9)
                {
                    GeoPoint2 next = shape.Points[(i + 1) % shape.Points.Count];
                    double cx = next.X - p.X;
                    double cy = next.Y - p.Y;
                    double b = shape.Bulges[i] * 0.5;
                    double arcMidX = (p.X + next.X) * 0.5 + cy * b;
                    double arcMidY = (p.Y + next.Y) * 0.5 - cx * b;
                    IncludePoint(arcMidX, arcMidY, ref minX, ref minY, ref maxX, ref maxY, ref any);
                }
            }

            box = new DisplayBox(minX, minY, maxX, maxY);
            center = new GeoPoint2((minX + maxX) * 0.5, (minY + maxY) * 0.5);
            return true;
        }

        private static void IncludePoint(
            double x,
            double y,
            ref double minX,
            ref double minY,
            ref double maxX,
            ref double maxY,
            ref bool any
        )
        {
            if (x < minX)
                minX = x;
            if (y < minY)
                minY = y;
            if (x > maxX)
                maxX = x;
            if (y > maxY)
                maxY = y;
            any = true;
        }

        /// <summary>
        /// Fallback probes: perpendicular offsets on both sides of each curve's midpoint. Every curve, not the first alone: the
        /// walls of an alcove moved along a longer line close an area the line's own middle is far from.
        /// </summary>
        private static IEnumerable<GeoPoint2> EdgeMidpointProbes(List<DxfEntity> entities, Tolerance tolerance)
        {
            double minLen = Math.Max(tolerance.EqualPoint, 1E-9);
            double[] fractions = { 1E-3, 1E-2, 1E-4 };

            foreach (DxfEntity entity in entities)
            {
                if (TryEdgeSample(entity, minLen, out GeoPoint2 mid, out GeoVector2 normal, out double length))
                {
                    foreach (double fraction in fractions)
                    {
                        double eps = Math.Max(length * fraction, 1E-5);
                        yield return new GeoPoint2(mid.X + normal.X * eps, mid.Y + normal.Y * eps);
                        yield return new GeoPoint2(mid.X - normal.X * eps, mid.Y - normal.Y * eps);
                    }
                }
            }
        }

        private static bool TryEdgeSample(
            DxfEntity entity,
            double minLen,
            out GeoPoint2 mid,
            out GeoVector2 normal,
            out double length
        )
        {
            mid = default;
            normal = default;
            length = 0.0;

            if (entity is DxfLine line)
            {
                double dx = line.EndPoint.X - line.StartPoint.X;
                double dy = line.EndPoint.Y - line.StartPoint.Y;
                length = Math.Sqrt(dx * dx + dy * dy);

                if (length <= minLen)
                {
                    return false;
                }

                mid = new GeoPoint2(
                    (line.StartPoint.X + line.EndPoint.X) * 0.5,
                    (line.StartPoint.Y + line.EndPoint.Y) * 0.5
                );
                normal = new GeoVector2(-dy / length, dx / length);
                return true;
            }

            if (entity is DxfCurve curve)
            {
                try
                {
                    double start = curve.StartParam;
                    double end = curve.EndParam;
                    double half = (start + end) * 0.5;
                    GeoPoint3 p = curve.GetPointAtParameter(half);
                    GeoVector3 tangent = curve.GetFirstDerivative(half);
                    double tLen = Math.Sqrt(tangent.X * tangent.X + tangent.Y * tangent.Y);

                    if (tLen <= minLen)
                    {
                        return false;
                    }

                    length = Math.Max(curve.GetDistanceAtParameter(end), 1.0);
                    mid = new GeoPoint2(p.X, p.Y);
                    normal = new GeoVector2(-tangent.Y / tLen, tangent.X / tLen);
                    return true;
                }
                catch (Exception e)
                    when (e is InvalidOperationException || e is ArgumentException || e is NotSupportedException)
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        /// Transforms a single stored <see cref="DxfHatchLoop"/> in place using <see cref="DxfEntity.TransformBy(GeoTransform3)"/>,
        /// preserving all exact curve geometry (polylines with bulges, arcs, circles, ellipses, splines) and the loop's exact
        /// stored <see cref="DxfHatchLoopTypes"/> flags.
        /// </summary>
        private static DxfHatchLoop TransformExistingLoop(
            DxfHatch sourceHatch,
            DxfHatchLoop existingLoop,
            GeoTransform3 transform
        )
        {
            try
            {
                var probe = new DxfHatch { Normal = sourceHatch.Normal, Elevation = sourceHatch.Elevation };
                probe.AppendLoop(existingLoop);
                probe.TransformBy(transform);
                return probe.GetLoopAt(0);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>
        /// Updates <see cref="DxfHatchLoopTypes.Textbox"/> loop flags to match AutoCAD 2021:
        /// <c>External | Textbox</c> (9) when outside all non-textbox loops, <c>Outermost | Textbox</c> (24) at depth 1,
        /// and <c>TextIsland | Textbox</c> (136) at depth &gt;= 2.
        /// </summary>
        private static void UpdateTextboxFlags(
            List<RebuiltLoop> entries,
            GeoPlane3 plane,
            Tolerance tolerance,
            ref bool anyLoopChanged
        )
        {
            bool anyTextbox = false;

            for (int i = 0; i < entries.Count; i++)
            {
                if ((EntryLoopType(entries[i]) & DxfHatchLoopTypes.Textbox) != 0)
                {
                    anyTextbox = true;
                    break;
                }
            }

            if (!anyTextbox)
            {
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                RebuiltLoop entry = entries[i];
                DxfHatchLoopTypes current = EntryLoopType(entry);

                if ((current & DxfHatchLoopTypes.Textbox) == 0)
                {
                    continue;
                }

                if (!TryEntryCenter(entry, out GeoPoint2 center))
                {
                    continue;
                }

                int depth = 0;

                for (int j = 0; j < entries.Count; j++)
                {
                    if (j == i || (EntryLoopType(entries[j]) & DxfHatchLoopTypes.Textbox) != 0)
                    {
                        continue;
                    }

                    if (EntryContainsPoint(entries[j], plane, center, tolerance))
                    {
                        depth++;
                    }
                }

                DxfHatchLoopTypes desired =
                    depth == 0 ? DxfHatchLoopTypes.External | DxfHatchLoopTypes.Textbox
                    : depth == 1 ? DxfHatchLoopTypes.Outermost | DxfHatchLoopTypes.Textbox
                    : DxfHatchLoopTypes.TextIsland | DxfHatchLoopTypes.Textbox;

                if (entry.Rebuilt != null)
                {
                    if (entry.Rebuilt.Flags != desired)
                    {
                        entry.Rebuilt.Flags = desired;
                        anyLoopChanged = true;
                    }
                }
                else if (entry.Kept != null && entry.Kept.LoopType != desired)
                {
                    DxfHatchLoop updated =
                        entry.Kept.IsPolyline && entry.Kept.Polyline is GeoPolygonArc3 poly
                            ? new DxfHatchLoop(desired, poly)
                            : new DxfHatchLoop(desired, entry.Kept.Curves);
                    entries[i] = new RebuiltLoop(
                        updated,
                        null,
                        entry.Sources,
                        false,
                        entry.CommonTransform,
                        entry.OldShape
                    );
                    anyLoopChanged = true;
                }
            }
        }

        private static DxfHatchLoopTypes EntryLoopType(RebuiltLoop entry)
        {
            if (entry.Rebuilt != null)
            {
                return entry.Rebuilt.Flags ?? DxfHatchLoopTypes.Default;
            }

            return entry.Kept != null ? entry.Kept.LoopType : DxfHatchLoopTypes.Default;
        }

        private static bool TryEntryCenter(RebuiltLoop entry, out GeoPoint2 center)
        {
            center = default;

            if (entry.Rebuilt != null)
            {
                if (entry.Rebuilt.Edges != null && entry.Rebuilt.Edges.Count > 0)
                {
                    double sx = 0.0;
                    double sy = 0.0;
                    int n = 0;

                    foreach (object edge in entry.Rebuilt.Edges)
                    {
                        if (edge is GeoLine3 line)
                        {
                            sx += line.StartPoint.X;
                            sy += line.StartPoint.Y;
                            n++;
                        }
                    }

                    if (n > 0)
                    {
                        center = new GeoPoint2(sx / n, sy / n);
                        return true;
                    }
                }

                if (entry.Rebuilt.Outline != null && entry.Rebuilt.Outline.Count > 0)
                {
                    double sx = 0.0;
                    double sy = 0.0;

                    for (int k = 0; k < entry.Rebuilt.Outline.Count; k++)
                    {
                        sx += entry.Rebuilt.Outline[k].X;
                        sy += entry.Rebuilt.Outline[k].Y;
                    }

                    center = new GeoPoint2(sx / entry.Rebuilt.Outline.Count, sy / entry.Rebuilt.Outline.Count);
                    return true;
                }
            }

            if (entry.Kept != null)
            {
                CadGrips.HatchBoundary shape = CadGrips.BoundaryOf(entry.Kept, 0);

                if (TryShapeCenter(shape, out center, out _))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool EntryContainsPoint(RebuiltLoop entry, GeoPlane3 plane, GeoPoint2 point, Tolerance tolerance)
        {
            if (entry.Rebuilt != null)
            {
                return entry.Rebuilt.Contains(point);
            }

            if (entry.Kept == null)
            {
                return false;
            }

            double tol = Math.Max(tolerance.EqualPoint, 1E-9);
            CadGrips.HatchBoundary shape = CadGrips.BoundaryOf(entry.Kept, 0);

            if (shape != null && shape.IsCircle)
            {
                return point.DistanceTo(shape.Center) <= shape.Radius + tol;
            }

            List<GeoPoint2> outline = CadCommands.HatchLoopOutline2d(entry.Kept, plane);
            plane.GetAxes(out GeoVector3 xAxis, out GeoVector3 yAxis);
            GeoVector3 v = new GeoPoint3(point.X, point.Y, plane.Origin.Z) - plane.Origin;
            var projected = new GeoPoint2(v.DotProduct(xAxis), v.DotProduct(yAxis));
            return outline.Count >= 3 && PointInPolygon(outline, projected);
        }

        private static bool PointInPolygon(List<GeoPoint2> polygon, GeoPoint2 point)
        {
            bool inside = false;
            int n = polygon.Count;

            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                GeoPoint2 a = polygon[i];
                GeoPoint2 b = polygon[j];

                if (
                    ((a.Y > point.Y) != (b.Y > point.Y))
                    && (point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
                )
                {
                    inside = !inside;
                }
            }

            return inside;
        }

        /// <summary>Checks whether a rebuilt loop has the same 2D outline as an existing loop (to avoid rewriting on no-op geometric property edits).</summary>
        private static bool LoopMatchesExisting(DxfHatchLoop existing, CadBoundaryLoop rebuilt, Tolerance tolerance)
        {
            CadGrips.HatchBoundary shape = CadGrips.BoundaryOf(existing, 0);

            if (shape == null || shape.IsCircle || rebuilt.Curve != null)
            {
                return false;
            }

            double tol = Math.Max(tolerance.EqualPoint, 1E-9);

            if (rebuilt.Edges != null && rebuilt.Edges.Count > 0 && rebuilt.Vertices.Count == 0)
            {
                if (shape.Points.Count != rebuilt.Edges.Count)
                {
                    return false;
                }

                for (int i = 0; i < rebuilt.Edges.Count; i++)
                {
                    if (!(rebuilt.Edges[i] is GeoLine3 line))
                    {
                        return false;
                    }

                    GeoPoint2 p = shape.Points[i];

                    if (Math.Abs(p.X - line.StartPoint.X) > tol || Math.Abs(p.Y - line.StartPoint.Y) > tol)
                    {
                        return false;
                    }
                }

                return true;
            }

            if (shape.Points.Count != rebuilt.Vertices.Count)
            {
                return false;
            }

            for (int i = 0; i < shape.Points.Count; i++)
            {
                GeoPoint2 p = shape.Points[i];
                GeoPoint2 v = rebuilt.Vertices[i];

                if (
                    Math.Abs(p.X - v.X) > tol
                    || Math.Abs(p.Y - v.Y) > tol
                    || Math.Abs(shape.Bulges[i] - rebuilt.Bulges[i]) > tol
                )
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Reads the raw group 330 source handles of every boundary loop in the <c>AcDbHatch</c> record, including handles of
        /// entities that were just erased in the current edit.
        /// </summary>
        private static List<List<string>> ReadLoopSourceHandles(DxfHatch hatch)
        {
            var loops = new List<List<string>>();
            int start = CadHatchOrigin.AcDbHatchStart(hatch, out _, out IReadOnlyList<DxfTypedValue> groups);
            bool inPaths = false;
            List<string> current = null;

            for (int i = start; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (!inPaths)
                {
                    if (code == 91)
                    {
                        inPaths = true;
                    }

                    continue;
                }

                if (code == 92)
                {
                    current = new List<string>();
                    loops.Add(current);
                    continue;
                }

                if (code == 75 || code == 76 || code == 78 || code == 98 || code == 450)
                {
                    break;
                }

                if (current != null && code == 330)
                {
                    string handle = groups[i].Value?.Trim();

                    if (!string.IsNullOrEmpty(handle))
                    {
                        current.Add(handle);
                    }
                }
            }

            return loops;
        }
    }
}
