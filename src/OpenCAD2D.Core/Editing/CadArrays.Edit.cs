using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    internal static partial class CadArrays
    {
        /// <summary>Whether the drawing can hold an associative array: an OBJECTS section, handles, and the file version that brought associations (R2010, AC1024).</summary>
        internal static bool CanTie(DxfDatabase database) => CadCenterMarks.CanTie(database);

        /// <summary>
        /// Makes an associative array of source objects: a block of the sources as they lie from the base point (turned by
        /// <see cref="CadAssocArray.SourceTurn"/>), a block of the items, the INSERT of that in the space of the first source,
        /// and the objects of the network. The sources are taken out of the space, as AutoCAD's command takes them into the
        /// array. Returns the INSERT.
        /// </summary>
        /// <param name="s">The edit that makes it.</param>
        /// <param name="space">The space.</param>
        /// <param name="array">The parameters.</param>
        /// <param name="sources">The objects arrayed, in the space.</param>
        /// <param name="look">Gives the INSERT the layer and properties new objects take.</param>
        internal static DxfBlockReference Make(
            CadEditScope s,
            CadSpace space,
            CadAssocArray array,
            IReadOnlyList<DxfEntity> sources,
            Action<DxfBlockReference> look
        )
        {
            CheckSize(array);
            DxfDatabase database = s.Database;
            GeoPoint3 baseAt = array.BasePoint;
            GeoTransform3 toSource =
                GeoTransform3.RotationZ(array.SourceTurn())
                * GeoTransform3.Translation(new GeoVector3(-baseAt.X, -baseAt.Y, -baseAt.Z));
            var source = new DxfBlockTableRecord { Name = "*U", MadeFlags = 1 };
            database.BlockTable.AddAnonymous(source);

            var redrawDimensions = new List<DxfDimension>();
            var copied = new List<KeyValuePair<DxfEntity, DxfEntity>>(sources.Count);

            foreach (DxfEntity entity in sources)
            {
                DxfEntity copy = entity.GetTransformedCopy(toSource);
                CadOwnerTag.Remove(copy);
                source.AppendEntity(copy);
                // A tool's array is made of copies in no drawing, which remember what they were copied from.
                CadEntityCopy.KeepClips(new[] { CadEntityCopy.Remember(copy, entity) });
                copied.Add(new KeyValuePair<DxfEntity, DxfEntity>(entity, copy));

                if (entity is DxfOle2Frame frame && copy is DxfOle2Frame frameCopy)
                {
                    DisplayBuilder.ShareOlePicture(frame, frameCopy);
                }

                if (copy is DxfDimension dimension && dimension.HasFlatNormal)
                {
                    redrawDimensions.Add(dimension);
                }
            }

            CadLeaderNotes.TieCopies(copied);
            CadCommands.RedrawDimensions(database, redrawDimensions);

            var block = new DxfBlockTableRecord
            {
                Name = "*U",
                MadeFlags = 1,
                BlockScaling = DxfBlockScaling.Uniform,
            };
            database.BlockTable.AddAnonymous(block);
            List<CadArrayItem> items = array.MakeItems();
            AddItems(block, source, items);

            var insert = new DxfBlockReference(
                array.Kind == CadArrayKind.Rectangular ? array.Origin : GeoPoint3.Origin,
                block
            );
            look?.Invoke(insert);
            s.Append(space, insert);
            WriteObjects(database, space.Block, array, insert, source, block, items);
            return insert;
        }

        /// <summary>An anonymous block of entities, which items of an array take in place of the source objects.</summary>
        internal static DxfBlockTableRecord ItemsBlock(DxfDatabase database, IEnumerable<DxfEntity> entities)
        {
            var block = new DxfBlockTableRecord { Name = "*U", MadeFlags = 1 };
            database.BlockTable.AddAnonymous(block);

            foreach (DxfEntity entity in entities)
            {
                block.AppendEntity(entity);
            }

            return block;
        }

        /// <summary>Refuses an array of more items than AutoCAD 2021 makes.</summary>
        private static void CheckSize(CadAssocArray array)
        {
            if (array.TotalItems > CadAssocArray.MostItems)
            {
                throw new InvalidOperationException(
                    CadTexts.Plural("cmd.arrays.an-array-of-more-than-items", CadAssocArray.MostItems)
                );
            }
        }

        /// <summary>Puts an INSERT of the source block (or an item's replacement block) in the block of items for each non-erased item, ByBlock in everything, the matrix of the item applied.</summary>
        private static void AddItems(
            DxfBlockTableRecord block,
            DxfBlockTableRecord source,
            IReadOnlyList<CadArrayItem> items,
            IReadOnlyDictionary<CadArrayItem, DxfBlockReference> moved = null
        )
        {
            foreach (CadArrayItem item in items)
            {
                if (item.Erased)
                {
                    item.Handle = "0";
                    continue;
                }

                DxfBlockTableRecord itemSource = item.ReplacementBlock ?? source;

                if (moved != null && moved.TryGetValue(item, out DxfBlockReference drawn))
                {
                    var kept = (DxfBlockReference)drawn.GetTransformedCopy(GeoTransform3.Identity);
                    CadOwnerTag.Remove(kept);
                    kept.BlockTableRecord = itemSource;
                    block.AppendEntity(kept);
                    item.Handle = kept.Handle;
                    continue;
                }

                var one = new DxfBlockReference(GeoPoint3.Origin, itemSource)
                {
                    Color = DxfColor.ByBlock,
                    Linetype = "ByBlock",
                    LineWeight = DxfLineWeight.ByBlock,
                    Transparency = DxfTransparency.ByBlock,
                };
                one.TransformBy(item.Placed);
                block.AppendEntity(one);
                item.Handle = one.Handle;
            }
        }

        /// <summary>
        /// Gives the copy of an array's INSERT blocks of its own, as AutoCAD's COPY makes a new array of an array: a copy of the
        /// source objects, a block of items, and the objects of the network too, so that the copy is an associative array and a
        /// change of the one leaves the other as it is. A path array copied alone keeps its curve inline in <c>RowProfile</c>
        /// without a dependency on the original path curve, matching AutoCAD 2021.
        /// </summary>
        /// <param name="s">The edit that makes the copy.</param>
        /// <param name="space">The space the copy is in.</param>
        /// <param name="original">The INSERT copied.</param>
        /// <param name="copy">Its copy, which still places the blocks of the original.</param>
        internal static void Reassociate(
            CadEditScope s,
            CadSpace space,
            DxfBlockReference original,
            DxfBlockReference copy
        ) => Reassociate(s.Database, space.Block, original, copy, null);

        /// <summary>
        /// Gives the copies made within one drawing of arrays that <c>WblockCloneObjects</c> copied as plain blocks, as BLOCK
        /// and LAYOUT Copy make them, blocks and an association of their own, a path array copied with its path tied to the
        /// copy of it, as AutoCAD 2021 leaves them; one whose copy is scaled keeps the curve and no path.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="space">The block the copies are in.</param>
        /// <param name="originals">The objects copied, not yet erased.</param>
        /// <param name="copies">The copy of each, in the same order, all transformed alike.</param>
        internal static void ReassociateCopies(
            DxfDatabase database,
            DxfBlockTableRecord space,
            IReadOnlyList<DxfEntity> originals,
            IReadOnlyList<DxfEntity> copies
        )
        {
            if (!originals.Any(e => e is DxfBlockReference) || !Holds(database))
            {
                return;
            }

            var paths = new Dictionary<string, DxfCurve>(StringComparer.OrdinalIgnoreCase);
            int count = Math.Min(originals.Count, copies.Count);

            for (int i = 0; i < count; i++)
            {
                if (originals[i].Handle != null && copies[i] is DxfCurve curve && curve.IsResident)
                {
                    paths[originals[i].Handle] = curve;
                }
            }

            // The lists of the networks are written once for all the copies.
            using (CadCenterMarks.Gather(database.File))
            {
                for (int i = 0; i < count; i++)
                {
                    if (
                        originals[i] is DxfBlockReference original
                        && copies[i] is DxfBlockReference copy
                        && copy.IsResident
                        && Find(database, original, false) is Record record
                    )
                    {
                        DxfCurve path = null;

                        if (
                            record.PathHandle != null
                            && Rigid(copy.BlockTransform * original.BlockTransform.Inverse(Tolerance.Default), out _)
                        )
                        {
                            paths.TryGetValue(record.PathHandle, out path);
                        }

                        Reassociate(database, space, original, copy, path);
                    }
                }
            }
        }

        /// <summary>
        /// Gives the array of an INSERT to another that places the same block of items, in the block given: the way a
        /// reference edit saves an array of its working set, the blocks of the array as the edit left them.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="space">The block the INSERT taking the array is in.</param>
        /// <param name="from">The INSERT that has the array.</param>
        /// <param name="to">The INSERT to take it.</param>
        /// <param name="path">The curve a path array is tied to there; null for none.</param>
        internal static void MoveInto(
            DxfDatabase database,
            DxfBlockTableRecord space,
            DxfBlockReference from,
            DxfBlockReference to,
            DxfCurve path
        )
        {
            Record record = Find(database, from);
            List<CadArrayItem> items = null;
            CadAssocArray array = record == null ? null : ReadArray(database, record, out items);

            if (array == null)
            {
                return;
            }

            DxfBlockTableRecord source = SourceBlock(database, record, from);

            if (array.Kind == CadArrayKind.Path)
            {
                if (path != null)
                {
                    TieTo(array, path, to);
                }
                else
                {
                    Untie(array, array.Path);
                }
            }

            Release(database, record);
            WriteObjects(database, space, array, to, source, to.BlockTableRecord, items);
        }

        // The copy tied to the path given, or without a path.
        private static void Reassociate(
            DxfDatabase database,
            DxfBlockTableRecord space,
            DxfBlockReference original,
            DxfBlockReference copy,
            DxfCurve path
        )
        {
            Record record = Find(database, original);
            List<CadArrayItem> items = null;
            CadAssocArray array = record == null ? null : ReadArray(database, record, out items);

            if (array == null)
            {
                return;
            }

            DxfBlockTableRecord origSource = SourceBlock(database, record, original);
            var source = CloneBlock(database, origSource);
            var repClones = new Dictionary<DxfBlockTableRecord, DxfBlockTableRecord>();

            foreach (CadArrayItem item in items)
            {
                if (item.ReplacementBlock == null)
                {
                    continue;
                }

                if (!repClones.TryGetValue(item.ReplacementBlock, out DxfBlockTableRecord clonedRep))
                {
                    clonedRep = CloneBlock(database, item.ReplacementBlock);
                    repClones[item.ReplacementBlock] = clonedRep;
                }

                item.ReplacementBlock = clonedRep;
            }

            // An item moved by itself is drawn where the original draws it, not at its place.
            var moved = new Dictionary<CadArrayItem, DxfBlockReference>();

            foreach (CadArrayItem item in items.Where(i => i.Own != null && !i.Erased))
            {
                if (
                    original
                        .BlockTableRecord.OfType<DxfBlockReference>()
                        .FirstOrDefault(r => string.Equals(r.Handle, item.Handle, StringComparison.OrdinalIgnoreCase))
                    is DxfBlockReference drawn
                )
                {
                    moved[item] = drawn;
                }
            }

            var block = new DxfBlockTableRecord
            {
                Name = "*U",
                MadeFlags = 1,
                BlockScaling = DxfBlockScaling.Uniform,
            };
            database.BlockTable.AddAnonymous(block);
            AddItems(block, source, items, moved);
            copy.BlockTableRecord = block;

            if (array.Kind == CadArrayKind.Path)
            {
                if (path != null)
                {
                    TieTo(array, path, copy);
                }
                else
                {
                    Untie(array, array.Path);
                }
            }

            WriteObjects(database, space, array, copy, source, block, items);
        }

        /// <summary>
        /// Keeps the arrays among entities just transformed as AutoCAD 2021 keeps them
        /// (<see cref="DxfDatabase.TransformAssociativeArrays"/>). One the library leaves is followed as after any other edit.
        /// </summary>
        /// <param name="s">The edit.</param>
        /// <param name="entities">The entities transformed.</param>
        /// <param name="transform">What they were transformed by.</param>
        internal static void Transformed(CadEditScope s, IReadOnlyList<DxfEntity> entities, GeoTransform3 transform)
        {
            if (entities.Count > 0 && Holds(s.Database))
            {
                foreach (DxfBlockReference insert in s.Database.TransformAssociativeArrays(entities, transform))
                {
                    s.ArraysKept.Add(insert.Handle);
                }
            }
        }

        /// <summary>
        /// Ties each path array copied together with its path to the copy of that path, as AutoCAD 2021's COPY, ROTATE with
        /// Copy and MIRROR do (measured: a path array and its path copied 300 up leave the new action depending on the new
        /// line). A copy moved is written again on the copied path with the transformation the original's body keeps; a
        /// turned or mirrored one keeps its INSERT turned or mirrored. A scaled copy, and a copy without its path, keep the
        /// curve in the array and no path.
        /// </summary>
        /// <param name="s">The edit that made the copies.</param>
        /// <param name="handles">The handles of the objects copied, in order.</param>
        /// <param name="copies">The copy of each, by the handle of the original.</param>
        /// <param name="transform">What moved the copies.</param>
        internal static void TieCopies(
            CadEditScope s,
            IEnumerable<string> handles,
            IReadOnlyDictionary<string, DxfEntity> copies,
            GeoTransform3 transform
        )
        {
            DxfDatabase database = s.Database;

            if (!Holds(database))
            {
                return;
            }

            bool rigid = Rigid(transform, out bool turned);

            // No path is copied where no curve is: a thousand arrays copied alone are not read once more.
            if (!copies.Values.Any(e => e is DxfCurve))
            {
                if (!rigid)
                {
                    Transformed(s, copies.Values.OrderBy(e => e.Handle, StringComparer.Ordinal).ToList(), transform);
                }

                return;
            }

            bool indexed = false;

            // The lists of the networks are written once for all the copies.
            using (CadCenterMarks.Gather(database.File))
            {
                foreach (string handle in handles)
                {
                    if (
                        !copies.TryGetValue(handle, out DxfEntity made)
                        || !(made is DxfBlockReference insert)
                        || !(s.Document.FindEntity(handle) is DxfBlockReference original)
                        || !(Find(database, original, false) is Record source)
                        || source.PathHandle == null
                        || !copies.TryGetValue(source.PathHandle, out DxfEntity path)
                        || !(path is DxfCurve curve)
                    )
                    {
                        continue;
                    }

                    // The copies are not in the index of handles yet.
                    if (!indexed)
                    {
                        s.Document.InvalidateHandles();
                        indexed = true;
                    }

                    Record record = Find(database, insert);
                    List<CadArrayItem> items = null;
                    CadAssocArray array = record == null ? null : ReadArray(database, record, out items);

                    if (array == null)
                    {
                        continue;
                    }

                    if (!rigid)
                    {
                        // Tied as it lay before the scaling, which the library then gives the array.
                        array.PathUnlinked = false;
                        array.PathEntity = curve;
                        array.PathBefore = (DxfCurve)s.Document.FindEntity(source.PathHandle);
                        Rewrite(database, record, array, insert, items);
                        continue;
                    }

                    if (turned)
                    {
                        TieTo(array, curve, insert);
                        Rewrite(database, record, array, insert, items);
                        continue;
                    }

                    insert.BlockTransform = StoredTransform(source);
                    TieTo(array, curve, insert);
                    array.PathLength = CurveLength(array.Path);

                    Rebuild(s.Document, record, array, insert, array.SourceTurn());
                }
            }

            if (!rigid)
            {
                Transformed(s, copies.Values.OrderBy(e => e.Handle, StringComparer.Ordinal).ToList(), transform);
            }
        }

        // Whether a transformation only moves, turns and mirrors, and whether it does more than move.
        internal static bool Rigid(GeoTransform3 transform, out bool turned)
        {
            GeoPoint3 origin = transform.Transform(GeoPoint3.Origin);
            GeoVector3 x = transform.Transform(new GeoPoint3(1, 0, 0)) - origin;
            GeoVector3 y = transform.Transform(new GeoPoint3(0, 1, 0)) - origin;
            double tolerance = Tolerance.Default.EqualVector;
            turned = Math.Abs(x.X - 1.0) > tolerance || Math.Abs(y.Y - 1.0) > tolerance;
            return Math.Abs(x.Length - 1.0) <= tolerance
                && Math.Abs(y.Length - 1.0) <= tolerance
                && Math.Abs(x.X * y.X + x.Y * y.Y + x.Z * y.Z) <= tolerance;
        }

        // Ties an array to a curve of the drawing, held as well in the frame of the INSERT where that is not the drawing's.
        private static void TieTo(CadAssocArray array, DxfCurve curve, DxfBlockReference insert)
        {
            array.PathUnlinked = false;
            array.PathEntity = null;
            array.PathReversed = false;
            array.Path = curve;

            // An INSERT just scaled is not tied to its path any more, and its frame holds no circle.
            if (
                insert != null
                && !insert.BlockTransform.IsIdentity(Tolerance.Default)
                && Rigid(insert.BlockTransform, out _)
            )
            {
                GeoTransform3 into = insert.BlockTransform.Inverse(Tolerance.Default);
                array.PathEntity = curve;
                array.Path = (DxfCurve)curve.GetTransformedCopy(into);
                array.PathReversed = RunsBack(curve, array.Path, into);
            }
        }

        // Leaves an array a curve of its own, in the frame of its INSERT, and no path.
        private static void Untie(CadAssocArray array, DxfCurve curve)
        {
            array.PathUnlinked = true;
            array.PathEntity = null;
            array.PathReversed = false;
            array.Path = curve;
        }

        // Whether the copy of a curve runs the other way than the curve, as an arc, always counterclockwise, does mirrored.
        private static bool RunsBack(DxfCurve curve, DxfCurve copy, GeoTransform3 into)
        {
            double at = curve.GetParameterAtDistance(CurveLength(curve) / 3.0);
            GeoVector3 along = into.Transform(curve.GetFirstDerivative(at));
            GeoPoint3 there = copy.GetClosestPointTo(into.Transform(curve.GetPointAtParameter(at)), false);
            return along.DotProduct(copy.GetFirstDerivative(copy.GetParameterAtPoint(there))) < 0.0;
        }

        // Writes the objects of an array anew over its INSERT, blocks and items as they are.
        private static void Rewrite(
            DxfDatabase database,
            Record record,
            CadAssocArray array,
            DxfBlockReference insert,
            List<CadArrayItem> items
        )
        {
            DxfBlockTableRecord source = SourceBlock(database, record, insert);
            Release(database, record);
            WriteObjects(database, BlockOf(database, insert), array, insert, source, insert.BlockTableRecord, items);
        }

        // The block an INSERT stands in, whether a space or a definition.
        private static DxfBlockTableRecord BlockOf(DxfDatabase database, DxfBlockReference insert) =>
            database.BlockTable.ByHandle(database.File.OwnerOf(insert.Item)) ?? database.ModelSpace;

        private static DxfBlockTableRecord CloneBlock(DxfDatabase database, DxfBlockTableRecord from)
        {
            var made = new DxfBlockTableRecord { Name = "*U", MadeFlags = 1 };
            database.BlockTable.AddAnonymous(made);

            if (from != null)
            {
                foreach (DxfEntity entity in from.Where(e => !e.IsErased))
                {
                    DxfEntity clone = entity.Clone();
                    made.AppendEntity(clone);
                    CadEntityCopy.KeepClip(clone, entity);
                }
            }

            return made;
        }

        /// <summary>The associative array an INSERT of a handle is, read from the drawing; null where the entity is none.</summary>
        /// <param name="document">The drawing.</param>
        /// <param name="handle">The INSERT's handle.</param>
        internal static CadAssocArray TryRead(CadDocument document, string handle)
        {
            DxfEntity entity = document.FindEntity(handle);
            Record record = entity == null ? null : Find(document.Database, entity);
            return record == null ? null : ReadArray(document, record, out _);
        }

        /// <summary>
        /// Changes the parameters of the array of an INSERT and writes it again, one undo step named ARRAYEDIT: what the Array
        /// tab and ARRAYEDIT do. Refused where the INSERT is no associative array.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="handle">The INSERT's handle.</param>
        /// <param name="change">Changes the parameters it is given.</param>
        /// <param name="reset">When true (Reset Array), clears all per-item overrides.</param>
        internal static CadEditResult Edit(
            CadDocument document,
            string handle,
            Action<CadAssocArray> change,
            bool reset = false
        )
        {
            DxfEntity entity = document.FindEntity(handle);
            Record record = entity == null ? null : Find(document.Database, entity);
            CadAssocArray array = record == null ? null : ReadArray(document, record, out _);

            if (array == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.arrays.the-object-is-not-an-associative"));
            }

            if (CadLayerEditor.IsLocked(document.Database, entity.Layer))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.on-locked-layer"));
            }

            double turn = array.SourceTurn();
            change(array);
            return document.ApplyEdit(
                "ARRAYEDIT",
                new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "ARRAYEDIT") },
                s =>
                {
                    var now = (DxfBlockReference)s.Document.FindEntity(handle);
                    Rebuild(s.Document, Find(s.Database, now), array, now, turn, reset);
                }
            );
        }

        // The INSERT of an array; null where it is erased.
        private static DxfBlockReference InsertOf(DxfDatabase database, Record record) =>
            record.InsertHandle != null
            && database.TryGetObject(record.InsertHandle, out DxfDBObject found)
            && found is DxfBlockReference insert
            && !insert.IsErased
                ? insert
                : null;

        /// <summary>The block that holds the main source objects of an array, resolving the action's source-block dependency first so a replaced first item cannot shadow it.</summary>
        internal static DxfBlockTableRecord SourceBlock(DxfDatabase database, Record record, DxfBlockReference insert)
        {
            if (database != null && !string.IsNullOrEmpty(record?.SourceBlockHandle))
            {
                if (database.BlockTable.ByHandle(record.SourceBlockHandle) is DxfBlockTableRecord source)
                {
                    return source;
                }
            }

            return SourceBlock(insert);
        }

        /// <summary>The blocks an array draws with: of its items, of its source objects and of the items replaced.</summary>
        internal static IEnumerable<DxfBlockTableRecord> BlocksOf(
            DxfDatabase database,
            Record record,
            DxfBlockReference insert
        )
        {
            ReadArray(database, record, out List<CadArrayItem> items);
            return new[] { insert.BlockTableRecord, SourceBlock(database, record, insert) }
                .Concat(items?.Select(i => i.ReplacementBlock) ?? Enumerable.Empty<DxfBlockTableRecord>())
                .Where(b => b != null)
                .ToList();
        }

        /// <summary>The block that holds the source objects of an array: the block its item INSERTs name.</summary>
        internal static DxfBlockTableRecord SourceBlock(DxfBlockReference insert)
        {
            if (insert?.BlockTableRecord == null)
            {
                return null;
            }

            foreach (DxfEntity entity in insert.BlockTableRecord)
            {
                if (entity is DxfBlockReference one && !one.IsErased)
                {
                    return one.BlockTableRecord;
                }
            }

            return null;
        }

        /// <summary>
        /// Reads the <c>Origin</c> vertex parameter of an associative polar array, without parsing every item. Returns false
        /// for any non-polar or non-array block reference.
        /// </summary>
        internal static bool TryPolarOrigin(DxfDatabase database, DxfBlockReference insert, out GeoPoint3 origin)
        {
            origin = GeoPoint3.Origin;

            if (database == null || insert == null)
            {
                return false;
            }

            Record record = Find(database, insert, collectModifyActions: false);

            if (record == null)
            {
                return false;
            }

            IReadOnlyList<DxfTypedValue> groups = record.Body.Groups;
            int at = CadCenterMarks.Start(groups, "AcDbAssocArrayActionBody");

            if (
                at < 0
                || at + 1 >= groups.Count
                || groups[at + 1].TypeCode != 1
                || !string.Equals(
                    groups[at + 1].Value.Trim(),
                    "AcDbAssocArrayPolarParameters",
                    StringComparison.Ordinal
                )
            )
            {
                return false;
            }

            origin = VertexParameterPoint(record, "Origin");
            return true;
        }

        /// <summary>
        /// The world-space grip and INSertion snap point of a block reference: for an associative polar array, its centre
        /// (<see cref="CadAssocArray.Origin"/> in the INSERT's frame); for any other block reference, its
        /// <see cref="DxfBlockReference.Position"/>.
        /// </summary>
        internal static GeoPoint3 InsertionPointOf(DxfBlockReference insert)
        {
            if (insert == null)
            {
                return GeoPoint3.Origin;
            }

            DxfDatabase database = insert.Item?.File?.Database;
            return database != null && TryPolarOrigin(database, insert, out GeoPoint3 origin)
                ? insert.BlockTransform.Transform(origin)
                : insert.Position;
        }

        /// <summary>The source objects of an array, using the action's source-block dependency first when available.</summary>
        internal static List<DxfEntity> SourcesOf(DxfDatabase database, Record record, DxfBlockReference insert)
        {
            DxfBlockTableRecord source = SourceBlock(database, record, insert);
            return source == null ? new List<DxfEntity>() : source.Where(e => !e.IsErased).ToList();
        }

        /// <summary>The source objects of an array.</summary>
        internal static List<DxfEntity> SourcesOf(DxfBlockReference insert)
        {
            DxfBlockTableRecord source = SourceBlock(insert);
            return source == null ? new List<DxfEntity>() : source.Where(e => !e.IsErased).ToList();
        }

        /// <summary>
        /// The array an INSERT is, read back from the drawing: its kind, parameters and items as the action and its body hold
        /// them. Null where the INSERT is no array, or its parameters are not ones this reads (a kind it does not know).
        /// </summary>
        internal static CadAssocArray ReadArray(CadDocument document, Record record, out List<CadArrayItem> items) =>
            ReadArray(document.Database, record, out items);

        /// <summary>
        /// The array an INSERT is, read back from a database: its kind, parameters and items as the action and its body hold
        /// them. Null where the INSERT is no array, or its parameters are not ones this reads (a kind it does not know).
        /// When <paramref name="readItems"/> is false, rectangular and polar arrays skip reading individual item records
        /// (O(1) parameter read) and path arrays read only the handful of items needed to place path parameter grips.
        /// An item moved by itself keeps the matrix it stands off its place by, in every kind of array; one flagged as moved
        /// with no matrix to say by how much makes the array null.
        /// </summary>
        internal static CadAssocArray ReadArray(
            DxfDatabase database,
            Record record,
            out List<CadArrayItem> items,
            bool readItems = true
        )
        {
            items = new List<CadArrayItem>();
            DxfFile file = database.File;
            IReadOnlyList<DxfTypedValue> groups = record.Body.Groups;
            int at = CadCenterMarks.Start(groups, "AcDbAssocArrayActionBody");

            if (at < 0 || at + 4 >= groups.Count || groups[at + 1].TypeCode != 1)
            {
                return null;
            }

            string name = groups[at + 1].Value.Trim();
            var array = new CadAssocArray();

            switch (name)
            {
                case "AcDbAssocArrayRectangularParameters":
                    array.Kind = CadArrayKind.Rectangular;
                    break;
                case "AcDbAssocArrayPolarParameters":
                    array.Kind = CadArrayKind.Polar;
                    break;
                case "AcDbAssocArrayPathParameters":
                    array.Kind = CadArrayKind.Path;
                    break;
                default:
                    return null;
            }

            Dictionary<string, double> values = ValuesOf(record);
            double Number(string key, double fallback) => values.TryGetValue(key, out double v) ? v : fallback;
            array.Rows = (int)Math.Round(Number("Rows", 1.0));
            array.RowSpacing = Number("RowSpacing", 1.0);
            array.RowElevation = Number("RowElevation", 0.0);
            array.Levels = (int)Math.Round(Number("Levels", 1.0));
            array.LevelSpacing = Number("LevelSpacing", 1.0);

            switch (array.Kind)
            {
                case CadArrayKind.Rectangular:
                    array.Columns = (int)Math.Round(Number("Items", 1.0));
                    array.ColumnSpacing = Number("ItemSpacing", 1.0);
                    array.AxesAngle = Number("AxesAngle", Math.PI / 2.0);
                    array.RowAngle = ProfileAngle(record);
                    break;
                case CadArrayKind.Polar:
                    array.Origin = VertexParameterPoint(record, "Origin");
                    array.Items = (int)Math.Round(Number("Items", 1.0));
                    array.Between = Math.Abs(Number("ItemSpacing", 0.0));
                    array.Clockwise = Number("Direction", 1.0) < 0.5;
                    array.Rotate = Number("AlignItems", 1.0) > 0.5;
                    double radius = Number("Radius", 0.0);
                    double start = Number("StartAngle", 0.0);
                    array.BasePoint = new GeoPoint3(
                        array.Origin.X + radius * Math.Cos(start),
                        array.Origin.Y + radius * Math.Sin(start),
                        array.Origin.Z
                    );
                    break;
                default:
                    array.Items = (int)Math.Round(Number("Items", 1.0));
                    array.Spacing = Number("ItemSpacing", 1.0);
                    array.Align = Number("AlignItems", 1.0) > 0.5;
                    array.MaintainZ = Number("MaintainZ", 1.0) > 0.5;
                    array.Tangent = Number("Orientation", 1.0) > 1.5 ? CadPathTangent.Normal : CadPathTangent.Path;
                    array.TangentAngle = Number("TangentOrientationAngle", 0.0);

                    if (array.Tangent == CadPathTangent.Path && Math.Abs(array.TangentAngle) > 1E-9)
                    {
                        array.Tangent = CadPathTangent.Vector;
                    }

                    array.Divide = Number("Method", 1.0) < 0.5;
                    array.FillPath = !array.Divide && Number("FillPath", 0.0) > 0.5;

                    // The second bit says that the INSERT was turned or mirrored with the path.
                    array.FromEnd = ((int)Math.Round(Number("PathDirection", 1.0)) & 1) == 0;

                    // Looked up among the entities only: TryGetObject, not finding an erased path there, indexes the whole drawing
                    // again after every edit.
                    DxfCurve path =
                        record.PathHandle != null
                        && database.EntityByHandle(record.PathHandle) is DxfCurve foundCurve
                        && !foundCurve.IsErased
                            ? foundCurve
                            : null;

                    if (path != null)
                    {
                        // AutoCAD 2021 leaves the INSERT turned or mirrored with the path it is tied to.
                        TieTo(array, path, InsertOf(database, record));
                        array.FromEnd ^= array.PathReversed;
                        path = array.Path;
                    }
                    else
                    {
                        path = ReadEdgeCurve(record.ProfileEdge);

                        if (path == null)
                        {
                            return null;
                        }

                        array.PathUnlinked = true;
                        array.Path = path;
                    }

                    array.PathLength = CurveLength(path);

                    if (!(array.PathLength > 0.0))
                    {
                        return null;
                    }

                    array.PathClosed =
                        path is DxfCircle
                        || path.Closed
                        || path.StartPoint.DistanceTo(path.EndPoint) <= 1E-10 * Math.Max(1.0, array.PathLength);
                    array.BasePoint = array.FirstPoint();
                    break;
            }

            if (!readItems && array.Kind != CadArrayKind.Path)
            {
                return array;
            }

            DxfBlockTableRecord mainSource = null;
            Dictionary<string, DxfBlockReference> itemInserts = null;
            int neededPathGripItems = 0;

            bool needPathItem10 = !array.Divide && array.Items > 1;
            bool needPathLastRow = array.Rows > 1;
            bool needPathRow1 = array.Rows > 2;

            if (readItems)
            {
                DxfBlockReference arrayInsert = InsertOf(database, record);
                mainSource = SourceBlock(database, record, arrayInsert);

                if (arrayInsert?.BlockTableRecord != null)
                {
                    itemInserts = new Dictionary<string, DxfBlockReference>(StringComparer.OrdinalIgnoreCase);

                    foreach (DxfEntity child in arrayInsert.BlockTableRecord)
                    {
                        if (
                            child is DxfBlockReference childRef
                            && !childRef.IsErased
                            && !string.IsNullOrEmpty(childRef.Handle)
                        )
                        {
                            itemInserts[childRef.Handle] = childRef;
                        }
                    }
                }
            }
            else
            {
                neededPathGripItems = 1 + (needPathItem10 ? 1 : 0) + (needPathLastRow ? 1 : 0) + (needPathRow1 ? 1 : 0);
            }

            // The items, with their handles, matrices and any per-item overrides as the body keeps them.
            for (int i = at + 5; i < groups.Count; i++)
            {
                if (groups[i].TypeCode != 100 || groups[i].Value.Trim() != "AcDbAssocArrayItem")
                {
                    continue;
                }

                if (i + 5 >= groups.Count)
                {
                    break;
                }

                int index = WholeAt(groups, i + 2);
                int row = WholeAt(groups, i + 3);
                int level = WholeAt(groups, i + 4);

                if (
                    !readItems
                    && !(
                        level == 0
                        && (
                            (
                                index == 0
                                && (
                                    row == 0 || (needPathRow1 && row == 1) || (needPathLastRow && row == array.Rows - 1)
                                )
                            ) || (needPathItem10 && index == 1 && row == 0)
                        )
                    )
                )
                {
                    continue;
                }

                int flags = WholeAt(groups, i + 5);
                // AutoCAD 2021 sets 32 with 2 on an item it has just moved (42), and writes it as 10 at the next edit of the array.
                int knownFlags = 1 | 2 | 4 | 8 | 16 | ((flags & 2) != 0 ? 32 : 0);

                if (readItems && ((flags & 8) == 0 || (flags & ~knownFlags) != 0))
                {
                    // An item changed in a way not read here: refuse rather than silently dropping the override.
                    return null;
                }

                var item = new CadArrayItem
                {
                    Index = index,
                    Row = row,
                    Level = level,
                    Erased = (flags & 1) != 0,
                };

                int k = i + 6;
                var m = new double[4, 4];
                m[0, 0] = m[1, 1] = m[2, 2] = m[3, 3] = 1.0;

                if ((flags & 4) != 0)
                {
                    for (int n = 0; n < 16 && k < groups.Count && groups[k].TypeCode == 40; n++)
                    {
                        m[n / 4, n % 4] = RealAt(groups, k++);
                    }
                }
                else if (k + 2 < groups.Count && groups[k].TypeCode == 11)
                {
                    m[0, 3] = RealAt(groups, k);
                    m[1, 3] = RealAt(groups, k + 1);
                    m[2, 3] = RealAt(groups, k + 2);
                    k += 3;
                }

                item.Matrix = new GeoTransform3(m);

                if ((flags & 2) != 0)
                {
                    var own = new List<double>(16);

                    while (own.Count < 16 && k < groups.Count && groups[k].TypeCode == 40)
                    {
                        own.Add(RealAt(groups, k++));
                    }

                    // Not read: no matrix to say by how much.
                    if (readItems && own.Count < 16)
                    {
                        return null;
                    }

                    item.Own = own.ToArray();
                }

                if (k < groups.Count && groups[k].TypeCode == 330)
                {
                    item.Handle = groups[k++].Value.Trim();
                }

                if (k < groups.Count && groups[k].TypeCode == 330)
                {
                    string modHandle = groups[k++].Value.Trim();

                    if (modHandle != "0")
                    {
                        item.ModifyBodyHandle = modHandle;
                    }
                }

                if (
                    !item.Erased
                    && itemInserts != null
                    && item.Handle != null
                    && itemInserts.TryGetValue(item.Handle, out DxfBlockReference childRef)
                    && childRef.BlockTableRecord != null
                    && mainSource != null
                    && !ReferenceEquals(childRef.BlockTableRecord, mainSource)
                )
                {
                    item.ReplacementBlock = childRef.BlockTableRecord;
                }

                items.Add(item);

                if (!readItems && items.Count >= neededPathGripItems)
                {
                    break;
                }
            }

            return array;
        }

        private static int WholeAt(IReadOnlyList<DxfTypedValue> groups, int at) =>
            at < groups.Count
            && int.TryParse(groups[at].Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                ? v
                : 0;

        private static double RealAt(IReadOnlyList<DxfTypedValue> groups, int at) =>
            at < groups.Count
            && double.TryParse(groups[at].Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                ? v
                : 0.0;

        /// <summary>The values of an array action by name: from the R2013+ action or the R2010 <c>AcDbAssocParamBasedActionBody</c> section of the body.</summary>
        private static Dictionary<string, double> ValuesOf(Record record)
        {
            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            ReadValuesInto(record.Action.Groups, record.Action.Groups.Count, values);

            if (values.Count == 0 && record.Body != null)
            {
                int stop = CadCenterMarks.Start(record.Body.Groups, "AcDbAssocArrayActionBody");
                ReadValuesInto(record.Body.Groups, stop > 0 ? stop : record.Body.Groups.Count, values);
            }

            return values;
        }

        private static void ReadValuesInto(
            IReadOnlyList<DxfTypedValue> groups,
            int limit,
            Dictionary<string, double> values
        )
        {
            for (int i = 0; i + 3 < limit; i++)
            {
                if (groups[i].TypeCode == 1 && groups[i + 1].TypeCode == 90 && groups[i + 2].TypeCode == 90)
                {
                    values[groups[i].Value] = RealAt(groups, i + 3);
                }
            }
        }

        /// <summary>The 3D point held by a named <c>ACDBASSOCVERTEXACTIONPARAM</c> (such as <c>Origin</c>); <see cref="GeoPoint3.Origin"/> where absent.</summary>
        private static GeoPoint3 VertexParameterPoint(Record record, string name)
        {
            foreach (DxfItem param in record.Parameters)
            {
                if (param.Type != "ACDBASSOCVERTEXACTIONPARAM")
                {
                    continue;
                }

                IReadOnlyList<DxfTypedValue> groups = param.Groups;
                int at = CadCenterMarks.Start(groups, "AcDbAssocActionParam");

                if (at < 0)
                {
                    continue;
                }

                string found = null;

                for (int i = at; i < groups.Count && groups[i].TypeCode != 100; i++)
                {
                    if (groups[i].TypeCode == 1)
                    {
                        found = groups[i].Value.Trim();
                        break;
                    }
                }

                if (!string.Equals(found, name, StringComparison.Ordinal))
                {
                    continue;
                }

                int vAt = CadCenterMarks.Start(groups, "AcDbAssocVertexActionParam");

                if (vAt < 0)
                {
                    continue;
                }

                for (int i = vAt; i + 2 < groups.Count; i++)
                {
                    if (groups[i].TypeCode == 10 && groups[i + 1].TypeCode == 20 && groups[i + 2].TypeCode == 30)
                    {
                        return new GeoPoint3(RealAt(groups, i), RealAt(groups, i + 1), RealAt(groups, i + 2));
                    }
                }
            }

            return GeoPoint3.Origin;
        }

        /// <summary>Reconstructs the inline path curve stored in an <c>ACDBASSOCEDGEACTIONPARAM</c> (the inverse of <c>Edge</c>).</summary>
        private static DxfCurve ReadEdgeCurve(DxfItem profileEdge)
        {
            if (profileEdge == null)
            {
                return null;
            }

            IReadOnlyList<DxfTypedValue> groups = profileEdge.Groups;
            int at = CadCenterMarks.Start(groups, "AcDbAssocEdgeActionParam");

            // 90 0, 330, 290 1, then 90 kind.
            int k = at + 3;

            if (at < 0 || k >= groups.Count || groups[k].TypeCode != 90)
            {
                return null;
            }

            int kind = WholeAt(groups, k++);
            return ReadEdgeKind(groups, kind, ref k);
        }

        private static GeoPoint3 ReadPoint10(IReadOnlyList<DxfTypedValue> groups, ref int k)
        {
            double x = RealAt(groups, k++);
            double y = RealAt(groups, k++);
            double z = RealAt(groups, k++);
            return new GeoPoint3(x, y, z);
        }

        private static DxfCurve ReadEdgeKind(IReadOnlyList<DxfTypedValue> groups, int kind, ref int k)
        {
            switch (kind)
            {
                case 23:
                {
                    if (k + 5 >= groups.Count)
                    {
                        return null;
                    }

                    GeoPoint3 start = ReadPoint10(groups, ref k);
                    GeoPoint3 delta = ReadPoint10(groups, ref k);
                    return new DxfLine(start, new GeoPoint3(start.X + delta.X, start.Y + delta.Y, start.Z + delta.Z));
                }
                case 11:
                {
                    if (k + 11 >= groups.Count)
                    {
                        return null;
                    }

                    GeoPoint3 center = ReadPoint10(groups, ref k);
                    GeoPoint3 normalPt = ReadPoint10(groups, ref k);
                    GeoPoint3 axisPt = ReadPoint10(groups, ref k);
                    double radius = RealAt(groups, k++);
                    double startAngle = RealAt(groups, k++);
                    double endAngle = RealAt(groups, k++);
                    var normal = new GeoVector3(normalPt.X, normalPt.Y, normalPt.Z);
                    double sweep = endAngle - startAngle;

                    if (Math.Abs(sweep - 2.0 * Math.PI) <= 1E-9)
                    {
                        return new DxfCircle(center, normal, radius);
                    }

                    // Convert from the stored reference axis angle to standard OCS X-axis angle.
                    GeoVector3 ocsAxis = CadCenterMarks.AxisOf(normal);
                    double refOff = Math.Atan2(
                        axisPt.X * (-ocsAxis.Y) + axisPt.Y * ocsAxis.X,
                        axisPt.X * ocsAxis.X + axisPt.Y * ocsAxis.Y
                    );
                    return new DxfArc(center, normal, radius, startAngle + refOff, endAngle + refOff);
                }
                case 17:
                {
                    if (k + 12 >= groups.Count)
                    {
                        return null;
                    }

                    GeoPoint3 center = ReadPoint10(groups, ref k);
                    GeoPoint3 majorUnit = ReadPoint10(groups, ref k);
                    GeoPoint3 minorUnit = ReadPoint10(groups, ref k);
                    double majorR = RealAt(groups, k++);
                    double minorR = RealAt(groups, k++);
                    double startParam = RealAt(groups, k++);
                    double endParam = RealAt(groups, k++);
                    var majorVec = new GeoVector3(majorUnit.X, majorUnit.Y, majorUnit.Z);
                    var minorVec = new GeoVector3(minorUnit.X, minorUnit.Y, minorUnit.Z);
                    GeoVector3 normal = majorVec.CrossProduct(minorVec);
                    double nLen = normal.Length;
                    normal = nLen > 1E-12 ? normal.Divide(nLen) : GeoVector3.ZAxis;
                    double ratio = majorR > 1E-12 ? minorR / majorR : 1.0;
                    // The two numbers are parameters, which the constructor does not take: it takes angles.
                    var ellipse = new DxfEllipse(center, normal, majorVec.Multiply(majorR), ratio, 0.0, 2.0 * Math.PI);
                    ellipse.StartParam = startParam;
                    ellipse.EndParam = endParam;
                    return ellipse;
                }
                case 42:
                {
                    if (k + 7 >= groups.Count)
                    {
                        return null;
                    }

                    k += 2; // 70, 70
                    int degree = WholeAt(groups, k++);
                    double knotTol = RealAt(groups, k++);
                    int knotCount = WholeAt(groups, k++);
                    k += 2; // capacity, grow
                    var knots = new double[knotCount];

                    for (int i = 0; i < knotCount && k < groups.Count; i++)
                    {
                        knots[i] = RealAt(groups, k++);
                    }

                    int weightCount = WholeAt(groups, k++);
                    k += 2;
                    var weights = new double[weightCount];

                    for (int i = 0; i < weightCount && k < groups.Count; i++)
                    {
                        weights[i] = RealAt(groups, k++);
                    }

                    int ptCount = WholeAt(groups, k++);
                    k += 2;
                    var pts = new GeoPoint3[ptCount];

                    for (int i = 0; i < ptCount && k + 2 < groups.Count; i++)
                    {
                        pts[i] = ReadPoint10(groups, ref k);
                    }

                    bool rational = weightCount == ptCount && weightCount > 0;
                    bool closed = ptCount >= 2 && pts[0].DistanceTo(pts[ptCount - 1]) <= 1E-9;
                    return new DxfSpline(degree, rational, closed, false, pts, knots, weights, 1E-10, knotTol);
                }
                case 47:
                {
                    if (k >= groups.Count)
                    {
                        return null;
                    }

                    int segments = WholeAt(groups, k++);

                    if (segments <= 0)
                    {
                        return null;
                    }

                    var poly = new DxfPolyline();
                    GeoPoint2 firstPt = default;
                    GeoPoint2 lastPt = default;
                    double z = 0.0;
                    var space = new List<GeoPoint3>();
                    bool straight = true;
                    bool flat = true;

                    for (int s = 0; s < segments && k < groups.Count; s++)
                    {
                        int segKind = WholeAt(groups, k++);
                        GeoPoint2 a;
                        GeoPoint2 b;
                        double bulge = 0.0;

                        if (segKind == 23 && k + 5 < groups.Count)
                        {
                            GeoPoint3 p0 = ReadPoint10(groups, ref k);
                            GeoPoint3 d = ReadPoint10(groups, ref k);
                            z = p0.Z;
                            a = new GeoPoint2(p0.X, p0.Y);
                            b = new GeoPoint2(p0.X + d.X, p0.Y + d.Y);
                            flat &= Math.Abs(d.Z) <= 1E-9 && (space.Count == 0 || Math.Abs(p0.Z - space[0].Z) <= 1E-9);

                            if (space.Count == 0)
                            {
                                space.Add(p0);
                            }

                            space.Add(new GeoPoint3(p0.X + d.X, p0.Y + d.Y, p0.Z + d.Z));
                        }
                        else if (segKind == 11 && k + 11 < groups.Count)
                        {
                            GeoPoint3 center = ReadPoint10(groups, ref k);
                            GeoPoint3 normalPt = ReadPoint10(groups, ref k);
                            GeoPoint3 axisPt = ReadPoint10(groups, ref k);
                            double r = RealAt(groups, k++);
                            double a0 = RealAt(groups, k++);
                            double a1 = RealAt(groups, k++);

                            // A nought follows the end angle, except in AutoCAD's drawings of R2010.
                            if (k < groups.Count && groups[k].TypeCode == 40)
                            {
                                k++;
                            }

                            straight = false;
                            z = center.Z;
                            bool ccw = normalPt.Z >= 0.0;
                            double sweep = a1 - a0;
                            // The angles go from the axis: (1, 0, 0) here, (-1, 0, 0) in AutoCAD's arc seen from below.
                            double from = Math.Atan2(axisPt.Y, axisPt.X);
                            double startAng = ccw ? from + a0 : from - a0;
                            double endAng = ccw ? from + a1 : from - a1;
                            a = new GeoPoint2(center.X + r * Math.Cos(startAng), center.Y + r * Math.Sin(startAng));
                            b = new GeoPoint2(center.X + r * Math.Cos(endAng), center.Y + r * Math.Sin(endAng));
                            bulge = Math.Tan((ccw ? sweep : -sweep) / 4.0);
                        }
                        else
                        {
                            return null;
                        }

                        if (s == 0)
                        {
                            firstPt = a;
                        }

                        poly.AddVertexAt(s, a, bulge, 0.0, 0.0);
                        lastPt = b;
                    }

                    // Lines that climb are a 3D polyline's.
                    if (straight && !flat)
                    {
                        bool closed = segments >= 2 && space[space.Count - 1].DistanceTo(space[0]) <= 1E-9;

                        if (closed)
                        {
                            space.RemoveAt(space.Count - 1);
                        }

                        return new DxfPolyline3d(DxfPoly3dType.SimplePoly, space, closed);
                    }

                    poly.Elevation = z;

                    if (segments >= 2 && lastPt.DistanceTo(firstPt) <= 1E-9)
                    {
                        poly.Closed = true;
                    }
                    else
                    {
                        poly.AddVertexAt(segments, lastPt, 0.0, 0.0, 0.0);
                    }

                    return poly;
                }
                default:
                    return null;
            }
        }

        /// <summary>The angle of the row profile of a rectangular array: the way the line from the origin points; nought where it has none.</summary>
        private static double ProfileAngle(Record record)
        {
            if (record.ProfileEdge == null)
            {
                return 0.0;
            }

            IReadOnlyList<DxfTypedValue> groups = record.ProfileEdge.Groups;
            int at = CadCenterMarks.Start(groups, "AcDbAssocEdgeActionParam");

            // 90 0, 330, 290 1, 90 kind, then the two points.
            if (at < 0 || at + 9 >= groups.Count)
            {
                return 0.0;
            }

            double x = RealAt(groups, at + 7);
            double y = RealAt(groups, at + 8);
            return Math.Sqrt(x * x + y * y) > 1E-12 ? Math.Atan2(y, x) : 0.0;
        }

        private static double CurveLength(DxfCurve curve)
        {
            try
            {
                return curve.GetDistanceAtParameter(curve.EndParam);
            }
            catch (Exception e)
                when (e is InvalidOperationException || e is ArgumentException || e is NotSupportedException)
            {
                return 0.0;
            }
        }

        /// <summary>
        /// Takes the objects of an array out of the network, as AutoCAD does where its INSERT is erased or the array is made
        /// plain: the reactors they set on the INSERT, the blocks and the path taken off, the dependencies linked out of the
        /// chains on those objects, the action taken out of its network and its objects erased, and the network and the
        /// dictionaries round it where it was the last. The INSERT and the blocks stay.
        /// </summary>
        internal static void Release(CadDocument document, Record record) => Release(document.Database, record);

        /// <summary>Releases an array of a drawing, as <see cref="Release(CadDocument, Record)"/> does.</summary>
        internal static void Release(DxfDatabase database, Record record)
        {
            DxfFile file = database.File;
            DxfItem network = file.ObjectItem(file.OwnerOf(record.Action) ?? string.Empty);

            foreach (DxfItem modAction in record.ModifyActions)
            {
                ReleaseAction(file, network, modAction);
            }

            foreach (DxfItem dependency in record.Dependencies)
            {
                ReleaseDependency(file, dependency);
            }

            if (network != null && !network.IsRemoved)
            {
                CadCenterMarks.Unlist(file, network, record.Action.Handle);
            }

            var doomed = new List<DxfItem>(record.Dependencies);
            doomed.AddRange(record.Parameters);
            doomed.Add(record.Body);

            foreach (DxfItem item in doomed)
            {
                if (item != null && !item.IsRemoved)
                {
                    file.RemoveRecord(item);
                }
            }

            if (!record.Action.IsRemoved)
            {
                file.RemoveRecord(record.Action);
            }

            if (network != null && !network.IsRemoved && CadCenterMarks.Listed(network) == 0)
            {
                CadCenterMarks.ReleaseNetwork(database, file, network);
            }
        }

        private static void ReleaseAction(DxfFile file, DxfItem network, DxfItem action)
        {
            if (action == null || action.IsRemoved)
            {
                return;
            }

            var owned = new List<DxfItem>();

            foreach (DxfTypedValue group in action.Groups)
            {
                if (group.TypeCode != 360)
                {
                    continue;
                }

                DxfItem child = file.ObjectItem(group.Value.Trim());

                if (child == null || child.IsRemoved)
                {
                    continue;
                }

                owned.Add(child);

                if (child.Type == ModifyBodyType)
                {
                    foreach (DxfTypedValue bg in child.Groups)
                    {
                        if (bg.TypeCode == 360 && file.ObjectItem(bg.Value.Trim()) is DxfItem bp && !bp.IsRemoved)
                        {
                            owned.Add(bp);
                        }
                    }
                }
            }

            foreach (DxfItem child in owned)
            {
                if (child.Type == "ACDBASSOCDEPENDENCY")
                {
                    ReleaseDependency(file, child);
                }
            }

            if (network != null && !network.IsRemoved)
            {
                CadCenterMarks.Unlist(file, network, action.Handle);
            }

            foreach (DxfItem child in owned)
            {
                if (!child.IsRemoved)
                {
                    file.RemoveRecord(child);
                }
            }

            if (!action.IsRemoved)
            {
                file.RemoveRecord(action);
            }
        }

        private static void ReleaseDependency(DxfFile file, DxfItem dependency)
        {
            if (dependency == null || dependency.IsRemoved)
            {
                return;
            }

            string target = ObjectOf(dependency);
            int at = CadCenterMarks.Start(dependency.Groups, "AcDbAssocDependency");

            if (at >= 0 && at + 10 < dependency.Groups.Count)
            {
                string previous = dependency.Groups[at + 9].Value.Trim();
                string next = dependency.Groups[at + 10].Value.Trim();
                CadCenterMarks.Relink(file, previous, 10, next);
                CadCenterMarks.Relink(file, next, 9, previous);
            }

            if (target != null && file.ObjectItem(target) is DxfItem on && !on.IsRemoved)
            {
                file.SetReactor(on, dependency.Handle, false);
            }
        }

        /// <summary>
        /// Releases the array an INSERT is, before an edit that records no erase takes the INSERT out, so that no action is
        /// left behind in the network; nothing for any other entity.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="entity">The entity about to be erased.</param>
        internal static void ReleaseOf(DxfDatabase database, DxfEntity entity)
        {
            if (entity != null && !entity.IsErased && Find(database, entity) is Record record)
            {
                Release(database, record);
            }
        }

        /// <summary>
        /// Gives the association of an array to the INSERT that takes the place of its own, as REFEDIT saves an object back
        /// into its block as a new one: the dependency on the INSERT names the new one, that on the path the new path, and the
        /// body keeps the new INSERT's transformation. A path changed while the edit was open has the items written again
        /// along it, an INSERT moved without its path leaves it, and the array is released where its path is gone.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="record">The array, read from the old INSERT before it was erased.</param>
        /// <param name="insert">The INSERT that takes its place.</param>
        /// <param name="path">The entity that takes the place of the path; null where the array has none or it has none.</param>
        internal static void Retie(CadDocument document, Record record, DxfBlockReference insert, DxfEntity path)
        {
            DxfDatabase database = document.Database;

            if (record.PathHandle != null && path == null)
            {
                Release(database, record);
                return;
            }

            DxfFile file = database.File;
            Name(file, record.InsertDependency, insert);

            if (record.PathHandle == null)
            {
                KeepTransform(file, record, insert);
                return;
            }

            Name(file, record.PathDependency, path);
            Record now = Read(file, record.Action);
            GeoTransform3 by = insert.BlockTransform * StoredTransform(record).Inverse(Tolerance.Default);

            if (!by.IsIdentity(Tolerance.Default))
            {
                FollowInsert(database, now, insert);
            }
            else if (WentWith(now, path as DxfCurve, by))
            {
                KeepTransform(file, now, insert);
            }
            else
            {
                FollowPath(document, now, insert);
            }
        }

        // An INSERT of a path array was moved, turned, mirrored or scaled: tied still where its path went with it and neither
        // was scaled, else an array that keeps its curve and no path, as AutoCAD 2021 leaves one moved alone.
        private static void FollowInsert(DxfDatabase database, Record record, DxfBlockReference insert)
        {
            GeoTransform3 stored = StoredTransform(record);
            CadAssocArray array = ReadArray(database, record, out List<CadArrayItem> items);

            if (array == null || !(ReadEdgeCurve(record.ProfileEdge) is DxfCurve edge))
            {
                Release(database, record);
                return;
            }

            // The way along the path is the one of the curve as it was.
            GeoTransform3 into = stored.Inverse(Tolerance.Default);
            DxfCurve path = array.PathEntity ?? array.Path;
            var was = (DxfCurve)edge.GetTransformedCopy(into);
            array.FromEnd ^= array.PathReversed ^ RunsBack(edge, was, into);

            if (WentWith(record, path, insert.BlockTransform * into))
            {
                TieTo(array, path, insert);
            }
            else
            {
                Untie(array, was);
            }

            Rewrite(database, record, array, insert, items);
        }

        // Whether the path of an array is where a move, a turn or a mirror takes the curve its parameters keep of it.
        private static bool WentWith(Record record, DxfCurve path, GeoTransform3 by)
        {
            if (path == null || !Rigid(by, out _) || !(ReadEdgeCurve(record.ProfileEdge) is DxfCurve was))
            {
                return false;
            }

            double length = CurveLength(was);
            double tolerance = Tolerance.Default.EqualPoint;

            if (Math.Abs(length - CurveLength(path)) > tolerance)
            {
                return false;
            }

            const int Parts = 8;

            for (int i = 0; i <= Parts; i++)
            {
                GeoPoint3 there = by.Transform(was.GetPointAtDist(length * i / Parts));

                if (path.GetClosestPointTo(there, false).DistanceTo(there) > tolerance)
                {
                    return false;
                }
            }

            return true;
        }

        // Points a dependency at an entity, which lists it among its reactors.
        private static void Name(DxfFile file, DxfItem dependency, DxfEntity entity)
        {
            int at = CadCenterMarks.Start(dependency.Groups, "AcDbAssocDependency");
            file.SetValueAt(dependency, at + 7, entity.Handle);
            file.SetReactor(entity.Item, dependency.Handle, true);
        }

        /// <summary>
        /// Writes the array again after its parameters were changed: the sources turned where the way they are held changed
        /// (the path array's Align items or tangent), the block of items made again, and the objects of the network written
        /// anew over the same INSERT and blocks, so that the INSERT keeps its handle, place and properties. Returns the new record.
        /// </summary>
        /// <param name="document">The drawing.</param>
        /// <param name="record">The array as it was.</param>
        /// <param name="array">The array as it is to be.</param>
        /// <param name="insert">The INSERT.</param>
        /// <param name="turnBefore">The turn the sources were held by (<see cref="CadAssocArray.SourceTurn"/> of the old parameters).</param>
        /// <param name="reset">When true (RESet), clears all per-item overrides and restores every item to the main source block.</param>
        /// <param name="extraReplacements">Additional per-item replacement blocks keyed by <c>(Index, Row, Level)</c> to apply.</param>
        /// <param name="alter">Changes single items after what was done to them before is kept: erases or moves one.</param>
        internal static Record Rebuild(
            CadDocument document,
            Record record,
            CadAssocArray array,
            DxfBlockReference insert,
            double turnBefore,
            bool reset = false,
            Dictionary<string, DxfBlockTableRecord> extraReplacements = null,
            Action<List<CadArrayItem>> alter = null
        )
        {
            CheckSize(array);
            DxfDatabase database = document.Database;
            DxfBlockTableRecord block = insert.BlockTableRecord;
            DxfBlockTableRecord source = SourceBlock(database, record, insert);

            if (block == null || source == null)
            {
                return null;
            }

            Dictionary<string, DxfBlockTableRecord> keptReplacements = null;
            var keptMoved = new Dictionary<string, double[]>(StringComparer.Ordinal);
            HashSet<string> keptErased = null;
            var priorReplacementBlocks = new List<DxfBlockTableRecord>();
            var seenPriorReplacements = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            ReadArray(document, record, out List<CadArrayItem> priorItems);

            foreach (CadArrayItem prior in priorItems)
            {
                if (prior.ReplacementBlock != null && seenPriorReplacements.Add(prior.ReplacementBlock.Handle))
                {
                    priorReplacementBlocks.Add(prior.ReplacementBlock);
                }

                if (reset)
                {
                    continue;
                }

                string key = ItemKey(prior.Index, prior.Row, prior.Level);

                if (prior.Own != null)
                {
                    keptMoved[key] = prior.Own;
                }

                if (prior.Erased)
                {
                    if (keptErased == null)
                    {
                        keptErased = new HashSet<string>(StringComparer.Ordinal);
                    }

                    keptErased.Add(key);
                }
                else if (prior.ReplacementBlock != null)
                {
                    if (keptReplacements == null)
                    {
                        keptReplacements = new Dictionary<string, DxfBlockTableRecord>(StringComparer.Ordinal);
                    }

                    keptReplacements[key] = prior.ReplacementBlock;
                }
            }

            if (!reset && extraReplacements != null)
            {
                if (keptReplacements == null)
                {
                    keptReplacements = new Dictionary<string, DxfBlockTableRecord>(StringComparer.Ordinal);
                }

                foreach (KeyValuePair<string, DxfBlockTableRecord> pair in extraReplacements)
                {
                    keptReplacements[pair.Key] = pair.Value;
                    keptErased?.Remove(pair.Key);
                }
            }

            DxfBlockTableRecord space = BlockOf(database, insert);
            double turn = array.SourceTurn() - turnBefore;

            if (source != null && Math.Abs(turn) > 1E-12)
            {
                GeoTransform3 by = GeoTransform3.RotationZ(turn);
                var redrawDimensions = new List<DxfDimension>();

                foreach (DxfEntity entity in source.Where(e => !e.IsErased).ToList())
                {
                    entity.TransformBy(by);
                    CadCommands.CollectTurnedDimension(entity, by, Tolerance.Default, redrawDimensions);
                }

                CadCommands.RedrawDimensions(database, redrawDimensions);
            }

            Release(document, record);

            foreach (DxfEntity old in block.Where(e => !e.IsErased).ToList())
            {
                old.Erase();
            }

            List<CadArrayItem> items = array.MakeItems();

            // An item moved by itself stays off its new place by the same amount.
            foreach (CadArrayItem item in items)
            {
                if (keptMoved.TryGetValue(ItemKey(item.Index, item.Row, item.Level), out double[] own))
                {
                    item.Own = own;
                }
            }

            if (!reset && (keptReplacements != null || keptErased != null))
            {
                foreach (CadArrayItem item in items)
                {
                    string key = ItemKey(item.Index, item.Row, item.Level);

                    if (keptErased != null && keptErased.Contains(key))
                    {
                        item.Erased = true;
                    }
                    else if (keptReplacements != null && keptReplacements.TryGetValue(key, out DxfBlockTableRecord rep))
                    {
                        item.ReplacementBlock = rep;
                    }
                }
            }

            // What a caller does to single items, over what was kept of them.
            alter?.Invoke(items);
            AddItems(block, source, items);
            Record written = WriteObjects(database, space, array, insert, source, block, items);
            PurgeUnreferencedReplacementBlocks(database, source, block, priorReplacementBlocks, items);
            return written;
        }

        private static void PurgeUnreferencedReplacementBlocks(
            DxfDatabase database,
            DxfBlockTableRecord source,
            DxfBlockTableRecord outerBlock,
            List<DxfBlockTableRecord> candidates,
            List<CadArrayItem> activeItems
        )
        {
            if (candidates.Count == 0)
            {
                return;
            }

            var stillUsed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (source != null)
            {
                stillUsed.Add(source.Handle);
            }

            if (outerBlock != null)
            {
                stillUsed.Add(outerBlock.Handle);
            }

            foreach (CadArrayItem item in activeItems)
            {
                if (item.ReplacementBlock != null)
                {
                    stillUsed.Add(item.ReplacementBlock.Handle);
                }
            }

            foreach (DxfBlockTableRecord candidate in candidates)
            {
                if (
                    candidate == null
                    || candidate.IsErased
                    || stillUsed.Contains(candidate.Handle)
                    || !candidate.Name.StartsWith("*U", StringComparison.OrdinalIgnoreCase)
                )
                {
                    continue;
                }

                if (!IsBlockReferenced(database, candidate))
                {
                    candidate.Erase();
                }
            }
        }

        private static bool IsBlockReferenced(DxfDatabase database, DxfBlockTableRecord target)
        {
            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (block.IsErased || ReferenceEquals(block, target))
                {
                    continue;
                }

                foreach (DxfEntity entity in block)
                {
                    if (
                        !entity.IsErased
                        && entity is DxfBlockReference reference
                        && ReferenceEquals(reference.BlockTableRecord, target)
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        internal static string ItemKey(int index, int row, int level) =>
            index.ToString(CultureInfo.InvariantCulture)
            + ":"
            + row.ToString(CultureInfo.InvariantCulture)
            + ":"
            + level.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// The pieces an array explodes into: a copy of each source object (or replacement object) for each non-erased item,
        /// in the order of the items, put where the item stands in the drawing.
        /// </summary>
        internal static List<DxfEntity> Explode(CadDocument document, Record record, DxfBlockReference insert)
        {
            var pieces = new List<DxfEntity>();
            CadAssocArray array = ReadArray(document, record, out List<CadArrayItem> items);

            if (array == null)
            {
                return pieces;
            }

            DxfBlockTableRecord mainSource = SourceBlock(document.Database, record, insert);
            List<DxfEntity> defaultSources =
                mainSource == null ? new List<DxfEntity>() : mainSource.Where(e => !e.IsErased).ToList();
            GeoTransform3 world = insert.BlockTransform;

            foreach (CadArrayItem item in items)
            {
                if (item.Erased)
                {
                    continue;
                }

                List<DxfEntity> sources =
                    item.ReplacementBlock != null
                        ? item.ReplacementBlock.Where(e => !e.IsErased).ToList()
                        : defaultSources;
                GeoTransform3 move = world * item.Placed;

                foreach (DxfEntity entity in sources)
                {
                    DxfEntity piece = CadCommands.TransformedCopy(entity, move);

                    if (entity is DxfTable table && piece is DxfTable scaled)
                    {
                        CadTableEditor.ScaleStyledWords(table, scaled, move);
                    }

                    pieces.Add(CadEntityCopy.Remember(piece, entity));
                }
            }

            return pieces;
        }

        /// <summary>
        /// Follows an edit: an array whose INSERT was moved, turned or scaled has its transformation kept in the body. A path
        /// array moved with its path has the items written again on the path where it is and the INSERT put back as it was; one
        /// turned or mirrored with its path stays tied to it; one moved alone, or scaled, stays an array that keeps the curve
        /// and no path. One whose INSERT was erased is taken out of the network; one whose path curve was erased stays an array
        /// that keeps the curve and no path; one whose path curve was changed is written again from the curve as it is now. Returns the records of the INSERTs it changed, for the edit's step.
        /// </summary>
        internal static List<CadEditRecord> Follow(
            CadDocument document,
            IReadOnlyList<CadEditRecord> planned,
            IReadOnlyList<CadEditRecord> made,
            HashSet<string> kept = null
        )
        {
            var followed = new List<CadEditRecord>();

            if (!Holds(document.Database))
            {
                return followed;
            }

            DxfFile file = document.Database.File;
            var moved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var erased = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (IReadOnlyList<CadEditRecord> records in new[] { planned, made })
            {
                foreach (CadEditRecord record in records)
                {
                    if (record.Handle == null || record.Property == "ARRAYEDIT")
                    {
                        continue;
                    }

                    switch (record.Kind)
                    {
                        case CadEditRecordKind.Transformed:
                        case CadEditRecordKind.Reshaped:
                            moved.Add(record.Handle);
                            changed.Add(record.Handle);
                            break;
                        case CadEditRecordKind.Erased when record.ReplacesObject:
                            // CHSPACE and entmod move it to another space under its handle: moved, not erased.
                            moved.Add(record.Handle);
                            changed.Add(record.Handle);
                            break;
                        case CadEditRecordKind.Erased:
                            erased.Add(record.Handle);
                            break;
                    }
                }
            }

            var records2 = new SortedDictionary<string, Record>(StringComparer.Ordinal);

            foreach (string handle in changed.Concat(erased).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                DxfEntity entity = document.FindKept(handle);

                if (entity == null)
                {
                    continue;
                }

                foreach (string reactor in entity.GetPersistentReactorIds())
                {
                    DxfItem dependency = file.ObjectItem(reactor);
                    DxfItem action =
                        dependency == null || dependency.IsRemoved
                            ? null
                            : file.ObjectItem(file.OwnerOf(dependency) ?? string.Empty);

                    if (action == null || action.IsRemoved || action.Type != "ACDBASSOCACTION")
                    {
                        continue;
                    }

                    Record found = Read(file, action);

                    if (found != null)
                    {
                        records2[action.Handle] = found;
                    }
                }
            }

            // The lists of the networks are written once for all the arrays.
            using (CadCenterMarks.Gather(file))
            {
                foreach (Record record in records2.Values)
                {
                    string space = document.FindSpace(record.InsertHandle)?.Name;

                    if (erased.Contains(record.InsertHandle))
                    {
                        Release(document, record);
                        continue;
                    }

                    if (record.PathHandle != null && erased.Contains(record.PathHandle))
                    {
                        KeepCurve(document, record);
                        continue;
                    }

                    if (!(document.FindEntity(record.InsertHandle) is DxfBlockReference insert))
                    {
                        continue;
                    }

                    // A path the constraints brought back after the array was kept with it is followed as any other.
                    if (
                        kept != null
                        && kept.Contains(insert.Handle)
                        && (
                            record.PathHandle == null
                            || WentWith(
                                record,
                                document.FindEntity(record.PathHandle) as DxfCurve,
                                GeoTransform3.Identity
                            )
                        )
                    )
                    {
                        // Its items may have moved in their block, and not the INSERT.
                        followed.Add(new CadEditRecord(CadEditRecordKind.Reshaped, insert.Handle) { Space = space });
                        continue;
                    }

                    bool pathMoved = record.PathHandle != null && moved.Contains(record.PathHandle);

                    if (
                        record.PathHandle != null
                        && moved.Contains(record.InsertHandle)
                        && !(pathMoved && OnlyMoved(document, record))
                    )
                    {
                        FollowInsert(document.Database, record, insert);
                        continue;
                    }

                    if (pathMoved)
                    {
                        // Moved with its path, the INSERT goes back to the transformation its items are written from.
                        if (moved.Contains(record.InsertHandle))
                        {
                            insert.BlockTransform = StoredTransform(record);
                        }

                        if (FollowPath(document, record, insert))
                        {
                            followed.Add(
                                new CadEditRecord(CadEditRecordKind.Reshaped, insert.Handle) { Space = space }
                            );
                        }

                        continue;
                    }

                    if (moved.Contains(record.InsertHandle))
                    {
                        KeepTransform(file, record, insert);
                    }
                }
            }

            return followed;
        }

        // The array of an erased path keeps the curve and no path, as AutoCAD 2021's ERASE leaves it: the curve in the frame of
        // its INSERT, its items as they stand.
        private static void KeepCurve(CadDocument document, Record record)
        {
            CadAssocArray array = ReadArray(document, record, out List<CadArrayItem> items);

            if (array == null || !(document.FindEntity(record.InsertHandle) is DxfBlockReference insert))
            {
                Release(document, record);
                return;
            }

            // Read without its path, the curve is the drawing's, as the action of a tied array holds it.
            TieTo(array, array.Path, insert);
            array.FromEnd ^= array.PathReversed;
            Untie(array, array.Path);
            Rewrite(document.Database, record, array, insert, items);
        }

        // Writes the items of a path array again along its path where it now runs; false where the array is not read.
        internal static bool FollowPath(CadDocument document, Record record, DxfBlockReference insert)
        {
            CadAssocArray array = ReadArray(document, record, out List<CadArrayItem> oldItems);

            if (array == null)
            {
                return false;
            }

            if (array.Divide)
            {
                array.Spacing = CadPathArray.DivideSpacing(array.PathLength, array.PathClosed, array.Items);
            }
            else if (array.FillPath)
            {
                long other = (long)Math.Max(1, array.Rows) * Math.Max(1, array.Levels);
                int fit = array.MostAlongPath(array.Spacing);
                array.Items = (int)Math.Max(1L, Math.Min(fit, CadAssocArray.MostItems / other));
            }

            Rebuild(document, record, array, insert, array.SourceTurn());
            return true;
        }

        /// <summary>
        /// Follows copies brought from another drawing and then transformed where they were put, as <see cref="Follow"/>
        /// follows what MOVE moves: each array keeps the new transformation of its INSERT in its body, and a path array
        /// pasted with its path is written again on the pasted path (without a path where the paste scaled both). A paste
        /// of a path array and its path 500 up so ends with the INSERT where the original's stood and the items on the path.
        /// Nothing where no copy is an array.
        /// </summary>
        /// <param name="document">The drawing copied into, inside the edit that made the copies.</param>
        /// <param name="copies">The copies, already transformed.</param>
        internal static void FollowCopies(CadDocument document, IReadOnlyList<DxfEntity> copies)
        {
            if (
                !copies.Any(e => e is DxfBlockReference && e.GetPersistentReactorIds().Count > 0)
                || !Holds(document.Database)
            )
            {
                return;
            }

            // The copies are not in the index of handles yet, which the edit brings up to date once it is written.
            document.InvalidateHandles();
            var moved = copies
                .Where(e => !e.IsErased && !string.IsNullOrEmpty(e.Handle))
                .Select(e => new CadEditRecord(CadEditRecordKind.Transformed, e.Handle))
                .ToList();
            Follow(document, moved, Array.Empty<CadEditRecord>());
        }

        /// <summary>
        /// Follows copies written into a drawing no document shows, as WBLOCK's, after they were moved by the base point: as
        /// <see cref="FollowCopies(CadDocument, IReadOnlyList{DxfEntity})"/> does. The drawing is opened as a document only
        /// where a path array was copied with its path, which is then written again on it.
        /// </summary>
        /// <param name="database">The drawing copied into.</param>
        /// <param name="copies">The copies, already transformed.</param>
        internal static void FollowCopies(DxfDatabase database, IReadOnlyList<DxfEntity> copies)
        {
            var records = new List<KeyValuePair<DxfBlockReference, Record>>();

            foreach (DxfBlockReference insert in copies.OfType<DxfBlockReference>())
            {
                if (!insert.IsErased && Find(database, insert) is Record record)
                {
                    records.Add(new KeyValuePair<DxfBlockReference, Record>(insert, record));
                }
            }

            if (records.Exists(r => r.Value.PathHandle != null))
            {
                FollowCopies(CadDocument.From(database), copies);
                return;
            }

            foreach (KeyValuePair<DxfBlockReference, Record> array in records)
            {
                KeepTransform(database.File, array.Value, array.Key);
            }
        }

        /// <summary>
        /// Whether the edit only moved the INSERT of an array: its transformation now has the turn, scale and mirror (the linear
        /// part) the body of the array kept for it, whatever those were, so that a translation is told from a turn or a scale.
        /// </summary>
        private static bool OnlyMoved(CadDocument document, Record record)
        {
            if (!(document.FindEntity(record.InsertHandle) is DxfBlockReference insert))
            {
                return false;
            }

            GeoTransform3 before = StoredTransform(record);
            GeoTransform3 now = insert.BlockTransform;

            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    if (Math.Abs(now[row, column] - before[row, column]) > 1E-9)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>The transformation of the INSERT as the body of the array keeps it, its last 16 numbers by rows; the identity where it has none.</summary>
        internal static GeoTransform3 StoredTransform(Record record)
        {
            IReadOnlyList<DxfTypedValue> groups = record.Body.Groups;
            int end = groups.Count;

            while (end > 0 && groups[end - 1].TypeCode != 40)
            {
                end--;
            }

            var m = new double[4, 4];

            if (end - 16 < 0)
            {
                return GeoTransform3.Identity;
            }

            for (int n = 0; n < 16; n++)
            {
                m[n / 4, n % 4] = RealAt(groups, end - 16 + n);
            }

            return new GeoTransform3(m);
        }

        /// <summary>Writes the transformation of the INSERT over the 16 numbers that end the body, as AutoCAD keeps it when its array is moved.</summary>
        private static void KeepTransform(DxfFile file, Record record, DxfBlockReference insert)
        {
            IReadOnlyList<DxfTypedValue> groups = record.Body.Groups;
            int end = groups.Count;

            while (end > 0 && groups[end - 1].TypeCode != 40)
            {
                end--;
            }

            int start = end - 16;

            if (start < 0)
            {
                return;
            }

            GeoTransform3 matrix = insert.BlockTransform;

            for (int n = 0; n < 16; n++)
            {
                file.SetValueAt(record.Body, start + n, Numbers.Exact(matrix[n / 4, n % 4] + 0.0));
            }
        }
    }
}
