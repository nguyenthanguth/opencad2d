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
    /// ARRAYEDIT as AutoCAD 2021 asks it on the command line (probed through its console): the array is picked ("Select
    /// array:", and "Object selected is not an associative array." for any other object), then the options of its kind are
    /// offered until eXit or Enter, each change made at once to the array's parameters and the items made again. A
    /// rectangular array of 3 columns 20 apart edited to 5 columns 40 apart has 5 columns at 0, 40, 80, 120 and 160.
    /// Source (in-place source editing closed by ARRAYCLOSE/-ARRAYCLOSE), single-item REPlace (ACDBASSOCARRAYMODIFYACTIONBODY),
    /// and RESet are also supported.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] ArrayEditRectangular =
        {
            "Source",
            "REPlace",
            "Base point", // not translated: a keyword
            "Rows",
            "Columns",
            "Levels",
            "RESet",
            "eXit",
        };

        private static readonly string[] ArrayEditPolar =
        {
            "Source",
            "REPlace",
            "Base point", // not translated: a keyword
            "Items",
            "Angle between", // not translated: a keyword
            "Fill angle", // not translated: a keyword
            "Rows",
            "Levels",
            "ROTate items", // not translated: a keyword
            "RESet",
            "eXit",
        };

        private static readonly string[] ArrayEditPath =
        {
            "Source",
            "REPlace",
            "Method",
            "Base point", // not translated: a keyword
            "Items",
            "Rows",
            "Levels",
            "Align items", // not translated: a keyword
            "Z direction",
            "RESet",
            "eXit",
        };

        /// <summary>
        /// Makes the array the objects selected become, one undo step, as one associative array in the space of the first of
        /// them: its INSERT of an anonymous block, the objects taken into it. True where it was made; false where the
        /// objects give no array to make (they are not in a space).
        /// </summary>
        /// <param name="c">The command.</param>
        /// <param name="build">Gives the parameters; called once.</param>
        private static bool MakeAssociative(CadCommandContext c, Func<CadAssocArray> build)
        {
            IReadOnlyList<string> handles = c.Selected;

            if (handles.Count == 0 || c.Document.FindSpace(handles[0]) == null)
            {
                return false;
            }

            // Every item stands where a move puts its source: what cannot be moved stays out of the array, said.
            handles = CadBodies.Going(c, handles, GeoTransform3.Translation(GeoVector3.XAxis), "arrayed");

            if (handles.Count == 0)
            {
                return true;
            }

            CadAssocArray array = build();
            var planned = new List<CadEditRecord>();

            foreach (string handle in handles)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.Erased, handle));
            }

            c.Apply(planned, s =>
            {
                CadSpace space = s.Document.FindSpace(handles[0]);
                var sources = new List<DxfEntity>();

                foreach (string handle in handles)
                {
                    DxfEntity entity = s.Document.FindEntity(handle);

                    if (entity != null)
                    {
                        sources.Add(entity);
                    }
                }

                CadArrays.Make(s, space, array, sources, insert => Current(c, insert));

                foreach (DxfEntity entity in sources)
                {
                    if (!s.IsHandled(entity.Handle))
                    {
                        entity.Erase();
                    }
                }
            });
            return true;
        }

        /// <summary>ARRAYCLOSE: saves and exits an active ARRAYEDIT Source editing state, or reports AutoCAD 2021's refusal when none is active.</summary>
        private static IEnumerable<CadPrompt> ArrayClose(CadCommandContext c) => ArrayCloseCore(c, ask: false);

        /// <summary>-ARRAYCLOSE: prompts whether to save changes to array source objects and exits the active ARRAYEDIT Source editing state.</summary>
        private static IEnumerable<CadPrompt> ArrayCloseTyped(CadCommandContext c) => ArrayCloseCore(c, ask: true);

        private static IEnumerable<CadPrompt> ArrayCloseCore(CadCommandContext c, bool ask)
        {
            CadRefEdit edit = c.Document.RefEdit;

            if (edit == null || !edit.IsArraySource)
            {
                c.Write(CadRefEdit.NotEditingArraySource);
                yield break;
            }

            bool save = true;

            if (ask)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.array-edit.save-changes-to-array"),
                    new[] { "Yes", "No" },
                    "Yes"
                );

                if (c.Input.Kind == CadInputKind.Keyword)
                {
                    save = !c.Input.Is("No");
                }
            }

            // A transparent ZOOM or PAN at the question opened the command's undo step: it ends here, so that the edit can close.
            c.Session.CloseGroup();
            CadEditResult result = c.Document.CloseArraySourceEdit(save);

            if (!result.Succeeded)
            {
                WriteLines(c, result.Message);
                yield break;
            }

            foreach (string note in c.Document.RefEditNotes)
            {
                c.Write(note);
            }

            c.Write(CadTexts.Get("cmd.common.regenerating"));
        }

        private static IEnumerable<CadPrompt> ArrayEdit(CadCommandContext c)
        {
            DxfBlockReference insert = null;
            CadArrays.Record record = null;
            CadAssocArray array = null;
            List<CadArrayItem> items = null;

            // Consume any pickfirst selection so it cannot leak into later selection prompts such as REPlace.
            IReadOnlyList<string> pre = c.TakePreSelection(null, false);

            if (pre.Count == 1 && c.Unlocked(pre).Count == 1)
            {
                DxfEntity candidate = c.Document.FindEntity(pre[0]);
                DxfBlockReference candidateInsert = candidate as DxfBlockReference;
                CadArrays.Record candidateRecord =
                    candidateInsert == null ? null : CadArrays.Find(c.Database, candidateInsert);
                CadAssocArray candidateArray =
                    candidateRecord == null ? null : CadArrays.ReadArray(c.Document, candidateRecord, out items);

                if (candidateArray != null)
                {
                    insert = candidateInsert;
                    record = candidateRecord;
                    array = candidateArray;
                }
            }

            while (array == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.array-edit.select-array"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                if (picked != null && c.Unlocked(new[] { picked.Handle }).Count == 0)
                {
                    continue;
                }

                insert = picked as DxfBlockReference;
                record = insert == null ? null : CadArrays.Find(c.Database, insert);
                array = record == null ? null : CadArrays.ReadArray(c.Document, record, out items);

                if (array != null)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.array-edit.object-selected-is-not-an-associative"));
                c.Write(CadTexts.Get("cmd.array-edit.1-was-filtered-out"));
            }

            string handle = insert.Handle;
            double turnBefore = array.SourceTurn();
            var count = new Ref<int?>();
            var distance = new Ref<double?>();
            var fillExpression = new Ref<double?>();
            string[] options =
                array.Kind == CadArrayKind.Rectangular ? ArrayEditRectangular
                : array.Kind == CadArrayKind.Polar ? ArrayEditPolar
                : ArrayEditPath;

            // Writes the array as it stands now over the drawing's: the items made again, the objects of the network written anew.
            bool Commit(Action<DxfBlockReference> beforehand = null, bool reset = false)
            {
                bool done = false;
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle, "ARRAYEDIT") }, s =>
                {
                    var now = s.Document.FindEntity(handle) as DxfBlockReference;
                    CadArrays.Record old = now == null ? null : CadArrays.Find(s.Database, now);

                    if (old == null)
                    {
                        return;
                    }

                    beforehand?.Invoke(now);
                    record = CadArrays.Rebuild(s.Document, old, array, now, turnBefore, reset);
                    turnBefore = array.SourceTurn();
                    done = true;
                });

                if (!done)
                {
                    // The change was refused (too many items, say) and taken back: the parameters are those of the drawing again.
                    CadArrays.Record kept = CadArrays.Find(c.Database, c.Document.FindEntity(handle));
                    CadAssocArray back = kept == null ? null : CadArrays.ReadArray(c.Document, kept, out _);

                    if (back != null)
                    {
                        array = back;
                        record = kept;
                        turnBefore = array.SourceTurn();
                    }
                }

                return done;
            }

            while (true)
            {
                yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), options, "eXit");

                if (c.Input.IsNone || c.Input.Is("eXit") || c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                if (c.Input.Is("Source"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForEntity(CadTexts.Get("cmd.array-edit.select-item-in-array"));

                        if (c.Input.Kind != CadInputKind.Selection)
                        {
                            break;
                        }

                        var live = c.Document.FindEntity(handle) as DxfBlockReference;
                        CadArrays.Record liveRecord = live == null ? null : CadArrays.Find(c.Database, live);
                        List<CadArrayItem> liveItems = null;
                        CadAssocArray liveArray =
                            liveRecord == null ? null : CadArrays.ReadArray(c.Document, liveRecord, out liveItems);
                        CadArrayItem pickedItem =
                            live != null
                            && liveArray != null
                            && c.Input.Handles.Count > 0
                            && string.Equals(c.Input.Handles[0], handle, StringComparison.OrdinalIgnoreCase)
                            && c.Input.IsPickedAt
                                ? FindPickedArrayItem(c, live, liveRecord, liveItems, c.Input.Point)
                                : null;

                        if (pickedItem == null || string.IsNullOrEmpty(pickedItem.Handle))
                        {
                            c.Write(CadTexts.Get("cmd.array-edit.1-was-filtered-out"));
                            continue;
                        }

                        CadEditResult opened = c.Document.OpenArraySourceEdit(new[] { handle, pickedItem.Handle });

                        if (!opened.Succeeded)
                        {
                            WriteLines(c, opened.Message);
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.array-edit.enter-arrayclose-to-exit-array-editing"));
                        yield break;
                    }

                    continue;
                }

                if (c.Input.Is("RESet"))
                {
                    Commit(reset: true);
                    continue;
                }

                if (c.Input.Is("REPlace"))
                {
                    foreach (CadPrompt prompt in ArrayReplace(c, handle, () => record, () => array, () => turnBefore))
                    {
                        yield return prompt;
                    }

                    CadArrays.Record again = CadArrays.Find(c.Database, c.Document.FindEntity(handle));

                    if (again != null)
                    {
                        record = again;
                        array = CadArrays.ReadArray(c.Document, again, out _) ?? array;
                        turnBefore = array.SourceTurn();
                    }

                    continue;
                }

                if (c.Input.Is("Base point"))
                {
                    var picked = new Ref<GeoPoint2?>();
                    var live = c.Document.FindEntity(handle) as DxfBlockReference;

                    foreach (
                        CadPrompt prompt in AskArrayBasePoint(
                            c,
                            null,
                            picked,
                            (GeoPoint2 pick, out bool hitNonSourceItem) =>
                                TryKeyPointOnArray(c, live, pick, out hitNonSourceItem),
                            handle
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (picked.Value.HasValue)
                    {
                        GeoPoint3 at = P3(picked.Value.Value);
                        Commit(now =>
                            RebaseArray(c.Database, CadArrays.Find(c.Database, now), now, array, at, turnBefore)
                        );
                    }

                    continue;
                }

                if (c.Input.Is("Rows"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array-edit.enter-the-number-of-rows"),
                            array.Rows,
                            count,
                            array.AcrossItems * Math.Max(1, array.Levels),
                            reaskExpressionOverLimit: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.Rows = count.Value ?? array.Rows;

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.array-edit.specify-the-distance-between-rows"),
                            CadTexts.Get("cmd.array-edit.enter-total-distance-between-start-and"),
                            array.RowSpacing,
                            array.Rows,
                            distance,
                            offerExpressionDefault: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.RowSpacing = distance.Value ?? array.RowSpacing;

                    foreach (CadPrompt prompt in AskArrayElevation(c, array.RowElevation, distance, false))
                    {
                        yield return prompt;
                    }

                    array.RowElevation = distance.Value ?? array.RowElevation;
                    Commit();
                    continue;
                }

                if (c.Input.Is("Levels"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array-edit.enter-the-number-of-levels"),
                            array.Levels,
                            count,
                            array.AcrossItems * Math.Max(1, array.Rows),
                            reaskExpressionOverLimit: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.Levels = count.Value ?? array.Levels;

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.array-edit.specify-the-distance-between-levels"),
                            CadTexts.Get("cmd.array-edit.enter-total-distance-between-start-and-2"),
                            array.LevelSpacing,
                            array.Levels,
                            distance,
                            offerExpressionDefault: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.LevelSpacing = distance.Value ?? array.LevelSpacing;
                    Commit();
                    continue;
                }

                if (c.Input.Is("Columns"))
                {
                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array-edit.enter-the-number-of-columns"),
                            array.Columns,
                            count,
                            (long)Math.Max(1, array.Rows) * Math.Max(1, array.Levels)
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.Columns = count.Value ?? array.Columns;

                    foreach (
                        CadPrompt prompt in Spacing(
                            c,
                            CadTexts.Get("cmd.array-edit.specify-the-distance-between-columns"),
                            CadTexts.Get("cmd.array-edit.enter-total-distance-between-start-and-3"),
                            array.ColumnSpacing,
                            array.Columns,
                            distance
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.ColumnSpacing = distance.Value ?? array.ColumnSpacing;
                    Commit();
                    continue;
                }

                if (c.Input.Is("Items") && array.Kind == CadArrayKind.Polar)
                {
                    double fill = Fill(array.Items, array.Clockwise ? -array.Between : array.Between);

                    foreach (
                        CadPrompt prompt in Count(
                            c,
                            CadTexts.Get("cmd.array-edit.enter-number-of-items-in-array"),
                            array.Items,
                            count,
                            (long)Math.Max(1, array.Rows) * Math.Max(1, array.Levels),
                            reaskExpressionOverLimit: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.Items = count.Value ?? array.Items;
                    array.Between = Math.Abs(StepOf(array.Items, fill));
                    fillExpression.Value = null;
                    Commit();
                    continue;
                }

                if (c.Input.Is("Angle between"))
                {
                    foreach (
                        CadPrompt prompt in AskArrayAngle(
                            c,
                            CadTexts.Get("cmd.array-edit.specify-angle-between-items"),
                            array.Between,
                            distance,
                            positiveOnly: true
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (distance.Value.HasValue)
                    {
                        array.Between = Math.Abs(distance.Value.Value);
                        fillExpression.Value = null;
                        Commit();
                    }

                    continue;
                }

                if (c.Input.Is("Fill angle"))
                {
                    double fill = Fill(array.Items, array.Between);

                    foreach (
                        CadPrompt prompt in AskArrayAngle(
                            c,
                            CadTexts.Get("cmd.array-edit.specify-the-angle-to-fill-ccw"),
                            fill,
                            distance,
                            expressionDefaultDeg: fillExpression.Value,
                            expressionOut: fillExpression
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (distance.Value.HasValue)
                    {
                        double step = StepOf(array.Items, distance.Value.Value);
                        array.Between = Math.Abs(step);
                        array.Clockwise = step < 0.0;
                        Commit();
                    }

                    continue;
                }

                if (c.Input.Is("ROTate items"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.array-edit.rotate-arrayed-items"),
                        new[] { "Yes", "No" },
                        array.Rotate ? "Yes" : "No"
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        array.Rotate = c.Input.Is("Yes");
                        Commit();
                    }

                    continue;
                }

                if (c.Input.Is("Method"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.array-edit.enter-path-method"),
                        new[] { "Divide", "Measure" },
                        array.Divide ? "Divide" : "Measure"
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        array.Divide = c.Input.Is("Divide");

                        if (array.Divide)
                        {
                            array.FillPath = false;
                            array.Spacing = CadPathArray.DivideSpacing(array.PathLength, array.PathClosed, array.Items);
                        }
                        else
                        {
                            array.Items = Math.Min(array.Items, array.MostAlongPath(array.Spacing));
                        }

                        Commit();
                    }

                    continue;
                }

                if (c.Input.Is("Items"))
                {
                    long otherItems = (long)Math.Max(1, array.Rows) * Math.Max(1, array.Levels);

                    if (array.Divide)
                    {
                        foreach (
                            CadPrompt prompt in Count(
                                c,
                                CadTexts.Get("cmd.array-edit.enter-number-of-items-along-path"),
                                array.Items,
                                count,
                                otherItems
                            )
                        )
                        {
                            yield return prompt;
                        }

                        array.Items = count.Value ?? array.Items;
                        array.Spacing = CadPathArray.DivideSpacing(array.PathLength, array.PathClosed, array.Items);
                        Commit();
                        continue;
                    }

                    var spacingRef = new Ref<double> { Value = array.Spacing };
                    var itemsRef = new Ref<int> { Value = array.Items };
                    var fillRef = new Ref<bool> { Value = array.FillPath };

                    foreach (
                        CadPrompt prompt in AskPathMeasureItems(
                            c,
                            array.Spacing,
                            array.Items,
                            fillRef.Value,
                            otherItems,
                            array.MostAlongPath,
                            spacingRef,
                            itemsRef,
                            fillRef
                        )
                    )
                    {
                        yield return prompt;
                    }

                    array.Spacing = spacingRef.Value;
                    array.Items = itemsRef.Value;
                    array.FillPath = fillRef.Value;
                    Commit();
                    continue;
                }

                if (c.Input.Is("Align items"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.array-edit.align-arrayed-items-to-path"),
                        new[] { "Yes", "No" },
                        array.Align ? "Yes" : "No"
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        array.Align = c.Input.Is("Yes");
                        Commit();
                    }

                    continue;
                }

                if (c.Input.Is("Z direction"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.array-edit.maintain-z-direction-for-all-items"),
                        new[] { "Yes", "No" },
                        array.MaintainZ ? "Yes" : "No"
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        array.MaintainZ = c.Input.Is("Yes");
                        Commit();
                    }

                    continue;
                }
            }
        }

        /// <summary>
        /// Resolves an ARRAYEDIT Key point pick on any unreplaced, non-erased item of the associative array to the
        /// corresponding nearest constraint point on the first (source) item, reusing
        /// <see cref="CadArrays.ReadArray(CadDocument, CadArrays.Record, out List{CadArrayItem})"/>,
        /// <see cref="TryHitArrayItem"/> and <see cref="TryEntityKeyPoint"/>. Picks on a replaced item's visible
        /// geometry set <paramref name="hitNonSourceItem"/> so the caller refuses them as AutoCAD 2021 does.
        /// </summary>
        private static GeoPoint2? TryKeyPointOnArray(
            CadCommandContext c,
            DxfBlockReference insert,
            GeoPoint2 pick,
            out bool hitNonSourceItem
        )
        {
            hitNonSourceItem = false;
            CadArrays.Record record = insert == null ? null : CadArrays.Find(c.Database, insert);

            if (record == null || CadArrays.ReadArray(c.Document, record, out List<CadArrayItem> items) == null)
            {
                return null;
            }

            if (
                !TryHitArrayItem(
                    c,
                    insert,
                    record,
                    items,
                    pick,
                    includeExtentsFallback: false,
                    out CadArrayItem hitItem,
                    out DxfEntity hitSource,
                    out GeoPoint2 hitLocalPick,
                    // Any hit on a replaced item counts, so it is refused below even when its entity has no key point.
                    (item, source, localPick) =>
                        item.ReplacementBlock != null || TryEntityKeyPoint(c, source, localPick, out _)
                )
            )
            {
                return null;
            }

            if (hitItem.ReplacementBlock != null)
            {
                hitNonSourceItem = true;
                return null;
            }

            if (!TryEntityKeyPoint(c, hitSource, hitLocalPick, out GeoPoint2 localHit))
            {
                return null;
            }

            CadArrayItem firstItem = items.FirstOrDefault(it => it.Index == 0 && it.Row == 0 && it.Level == 0)
                ?? (items.Count > 0 ? items[0] : null);
            GeoTransform3 firstWorld =
                insert.BlockTransform * (firstItem != null ? firstItem.Placed : GeoTransform3.Identity);
            return P2(firstWorld.Transform(P3(localHit)));
        }

        /// <summary>
        /// Re-anchors the array on a new base point, the sources held from it: a rectangular array's INSERT is moved to the
        /// point and the sources kept where they stand (the items do not move), a polar array's radius and start angle are
        /// those of the point and the sources keep their place from it, and a path array's sources are held from the point,
        /// which the first item then puts on the path.
        /// </summary>
        private static void RebaseArray(
            DxfDatabase database,
            CadArrays.Record record,
            DxfBlockReference insert,
            CadAssocArray array,
            GeoPoint3 at,
            double turnBefore
        )
        {
            GeoTransform3 world = insert.BlockTransform;
            GeoPoint3 local = world.Inverse().Transform(at);
            List<DxfEntity> sources = CadArrays.SourcesOf(database, record, insert);

            switch (array.Kind)
            {
                case CadArrayKind.Rectangular:
                    foreach (DxfEntity entity in sources)
                    {
                        entity.TransformBy(GeoTransform3.Translation(new GeoVector3(-local.X, -local.Y, -local.Z)));
                    }

                    insert.Position = at;
                    break;
                case CadArrayKind.Polar:
                    GeoPoint3 old = array.BasePoint;

                    foreach (DxfEntity entity in sources)
                    {
                        entity.TransformBy(
                            GeoTransform3.Translation(new GeoVector3(old.X - local.X, old.Y - local.Y, old.Z - local.Z))
                        );
                    }

                    array.BasePoint = local;
                    break;
                default:
                {
                    List<CadArrayItem> items = array.MakeItems();
                    GeoTransform3 first = items.Count > 0 ? items[0].Matrix : GeoTransform3.Identity;
                    GeoTransform3 to =
                        GeoTransform3.RotationZ(turnBefore)
                        * GeoTransform3.Translation(new GeoVector3(-local.X, -local.Y, -local.Z))
                        * first;

                    var redrawDimensions = new List<DxfDimension>();

                    foreach (DxfEntity entity in sources)
                    {
                        entity.TransformBy(to);
                        CollectTurnedDimension(entity, to, Tolerance.Default, redrawDimensions);
                    }

                    RedrawDimensions(database, redrawDimensions);

                    array.BasePoint = local;
                    break;
                }
            }
        }

        /// <summary>
        /// Resolves a pick point on an associative array to the closest hit <see cref="CadArrayItem"/> (shared by
        /// ARRAYEDIT Source and ARRAYEDIT REPlace single-item picking, reusing <see cref="TryHitArrayItem"/>).
        /// </summary>
        private static CadArrayItem FindPickedArrayItem(
            CadCommandContext c,
            DxfBlockReference insert,
            CadArrays.Record record,
            List<CadArrayItem> items,
            GeoPoint2 pick
        )
        {
            if (insert == null || items == null || items.Count == 0)
            {
                return null;
            }

            if (
                TryHitArrayItem(
                    c,
                    insert,
                    record,
                    items,
                    pick,
                    includeExtentsFallback: true,
                    out CadArrayItem hit,
                    out _,
                    out _
                )
            )
            {
                return hit;
            }

            // Fallback: pick nearest item origin within aperture for non-curve entities without extents.
            double aperture = Math.Max(c.Session.PickAperture, c.Session.Tolerance.EqualPoint);
            GeoTransform3 blockWorld = insert.BlockTransform;
            CadArrayItem best = null;
            double bestDist = double.PositiveInfinity;

            foreach (CadArrayItem item in items)
            {
                if (item.Erased)
                {
                    continue;
                }

                GeoPoint2 itemOrigin = P2((blockWorld * item.Placed).Transform(GeoPoint3.Origin));
                double dist = itemOrigin.DistanceTo(pick);

                if (dist <= aperture && dist < bestDist)
                {
                    bestDist = dist;
                    best = item;
                }
            }

            return best;
        }

        /// <summary>
        /// Shared item/source hit loop for ARRAYEDIT (Key point, Source and REPlace): walks every non-erased item,
        /// transforms <paramref name="pick"/> into item-local space, and returns the closest hit within the session's
        /// pick aperture that satisfies <paramref name="accept"/> (if given).
        /// </summary>
        private static bool TryHitArrayItem(
            CadCommandContext c,
            DxfBlockReference insert,
            CadArrays.Record record,
            IReadOnlyList<CadArrayItem> items,
            GeoPoint2 pick,
            bool includeExtentsFallback,
            out CadArrayItem hitItem,
            out DxfEntity hitSource,
            out GeoPoint2 hitLocalPick,
            Func<CadArrayItem, DxfEntity, GeoPoint2, bool> accept = null
        )
        {
            hitItem = null;
            hitSource = null;
            hitLocalPick = default;

            if (insert == null || items == null || items.Count == 0)
            {
                return false;
            }

            DxfBlockTableRecord mainSource = CadArrays.SourceBlock(c.Database, record, insert);
            List<DxfEntity> defaultSources =
                mainSource == null ? new List<DxfEntity>() : mainSource.Where(e => !e.IsErased).ToList();
            double aperture = Math.Max(c.Session.PickAperture, c.Session.Tolerance.EqualPoint);
            GeoTransform3 blockWorld = insert.BlockTransform;
            double bestDist = double.PositiveInfinity;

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

                if (sources.Count == 0)
                {
                    continue;
                }

                GeoTransform3 itemWorld = blockWorld * item.Placed;

                if (!itemWorld.TryGetInverse(out GeoTransform3 inv))
                {
                    continue;
                }

                GeoPoint2 localPick = P2(inv.Transform(P3(pick)));

                foreach (DxfEntity source in sources)
                {
                    double dist = DistanceToSourceEntity(source, itemWorld, localPick, pick, includeExtentsFallback);

                    if (dist <= aperture && dist < bestDist && (accept == null || accept(item, source, localPick)))
                    {
                        bestDist = dist;
                        hitItem = item;
                        hitSource = source;
                        hitLocalPick = localPick;
                    }
                }
            }

            return hitItem != null;
        }

        private static double DistanceToSourceEntity(
            DxfEntity source,
            GeoTransform3 itemWorld,
            GeoPoint2 localPick,
            GeoPoint2 worldPick,
            bool includeExtentsFallback
        )
        {
            if (source is DxfCurve curve)
            {
                try
                {
                    GeoPoint3 localNear = curve.GetClosestPointTo(P3(localPick), false);
                    return P2(itemWorld.Transform(localNear)).DistanceTo(worldPick);
                }
                catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                {
                    return double.PositiveInfinity;
                }
            }

            if (source is DxfDBPoint pt)
            {
                return P2(itemWorld.Transform(pt.Position)).DistanceTo(worldPick);
            }

            if (!includeExtentsFallback)
            {
                return double.PositiveInfinity;
            }

            try
            {
                GeoAabb3 box = CadSolids.ExtentsOf(source);

                if (!box.IsEmpty)
                {
                    GeoPoint3 clamped = new GeoPoint3(
                        Math.Max(box.Min.X, Math.Min(localPick.X, box.Max.X)),
                        Math.Max(box.Min.Y, Math.Min(localPick.Y, box.Max.Y)),
                        (box.Min.Z + box.Max.Z) * 0.5
                    );
                    return P2(itemWorld.Transform(clamped)).DistanceTo(worldPick);
                }
            }
            catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException) { }

            return double.PositiveInfinity;
        }

        /// <summary>
        /// The REPlace option: replacement objects picked, their base point, then either individual array items are picked
        /// (each replaced via <c>ACDBASSOCARRAYMODIFYACTIONBODY</c>) or "Source objects" puts them in the place of the main
        /// source objects of every unreplaced item.
        /// </summary>
        private static IEnumerable<CadPrompt> ArrayReplace(
            CadCommandContext c,
            string handle,
            Func<CadArrays.Record> record,
            Func<CadAssocArray> array,
            Func<double> turnBefore
        )
        {
            string pathHandle = record()?.PathHandle;

            bool AllowedReplacement(string h) =>
                !string.Equals(h, handle, StringComparison.OrdinalIgnoreCase)
                && (pathHandle == null || !string.Equals(h, pathHandle, StringComparison.OrdinalIgnoreCase));

            foreach (
                CadPrompt prompt in c.SelectObjectsOf(CadTexts.Get("cmd.array-edit.select-replacement-objects"), e =>
                    e != null && AllowedReplacement(e.Handle)
                )
            )
            {
                yield return prompt;
            }

            List<string> chosen = c.Selected.Where(AllowedReplacement).ToList();

            if (chosen.Count == 0)
            {
                yield break;
            }

            var picked = new Ref<GeoPoint2?>();

            foreach (
                CadPrompt prompt in AskArrayBasePoint(
                    c,
                    "centroid",
                    picked,
                    sourceHandles: chosen,
                    message: CadTexts.Get("cmd.array-edit.select-base-point-of-replacement-objects"),
                    keyWord: "Key Point" // not translated: a keyword
                )
            )
            {
                yield return prompt;
            }

            GeoPoint3 base3 = picked.Value.HasValue ? P3(picked.Value.Value) : CentreOfHandles(c, chosen);
            bool replaceSource = false;
            var replacedKeys = new List<string>();
            var replacedKeySet = new HashSet<string>(StringComparer.Ordinal);

            while (true)
            {
                yield return CadPrompt.ForEntity(
                    CadTexts.Get("cmd.array-edit.select-an-item-in-the-array"),
                    new[] { "Source objects" }
                );

                if (c.Input.Is("Source objects"))
                {
                    replaceSource = true;
                    break;
                }

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    break;
                }

                var live = c.Document.FindEntity(handle) as DxfBlockReference;
                CadArrays.Record liveRecord = live == null ? null : CadArrays.Find(c.Database, live);
                List<CadArrayItem> liveItems = null;
                CadAssocArray liveArray =
                    liveRecord == null ? null : CadArrays.ReadArray(c.Document, liveRecord, out liveItems);
                CadArrayItem hitItem =
                    live != null
                    && liveArray != null
                    && c.Input.Handles.Count > 0
                    && string.Equals(c.Input.Handles[0], handle, StringComparison.OrdinalIgnoreCase)
                    && c.Input.IsPickedAt
                        ? FindPickedArrayItem(c, live, liveRecord, liveItems, c.Input.Point)
                        : null;

                if (hitItem == null)
                {
                    c.Write(CadTexts.Get("cmd.array-edit.1-was-filtered-out"));
                    continue;
                }

                c.Write(CadTexts.Get("cmd.array-edit.1-found"));
                string itemKey = CadArrays.ItemKey(hitItem.Index, hitItem.Row, hitItem.Level);

                if (replacedKeySet.Add(itemKey))
                {
                    replacedKeys.Add(itemKey);
                }
            }

            if (!replaceSource && replacedKeys.Count == 0)
            {
                yield break;
            }

            CadAssocArray model = array();
            double before = turnBefore();
            var planned = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.Reshaped, handle, "ARRAYEDIT"),
            };

            foreach (string h in chosen)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.Erased, h));
            }

            c.Apply(planned, s =>
            {
                var now = s.Document.FindEntity(handle) as DxfBlockReference;
                CadArrays.Record old = now == null ? null : CadArrays.Find(s.Database, now);

                if (old == null)
                {
                    return;
                }

                GeoTransform3 world = now.BlockTransform;
                GeoPoint3 held = world.Inverse().Transform(base3);
                GeoTransform3 into =
                    GeoTransform3.RotationZ(model.SourceTurn())
                    * GeoTransform3.Translation(new GeoVector3(-held.X, -held.Y, -held.Z))
                    * world.Inverse();

                if (model.Kind != CadArrayKind.Path)
                {
                    // Held in the frame of the INSERT: the replacement objects' base point lands on the array's, which is
                    // the origin of the source block for a polar array as it is for a rectangular one.
                    GeoPoint3 there = world.Transform(GeoPoint3.Origin);
                    into =
                        world.Inverse()
                        * GeoTransform3.Translation(
                            new GeoVector3(there.X - base3.X, there.Y - base3.Y, there.Z - base3.Z)
                        );
                }

                DxfBlockTableRecord targetBlock;

                if (replaceSource)
                {
                    targetBlock = CadArrays.SourceBlock(s.Database, old, now);

                    foreach (DxfEntity entity in targetBlock.Where(e => !e.IsErased).ToList())
                    {
                        entity.Erase();
                    }
                }
                else
                {
                    targetBlock = new DxfBlockTableRecord { Name = "*U", MadeFlags = 1 };
                    s.Database.BlockTable.AddAnonymous(targetBlock);
                }

                var redrawDimensions = new List<DxfDimension>();
                var moved = new List<KeyValuePair<DxfEntity, DxfEntity>>();

                foreach (string h in chosen)
                {
                    DxfEntity entity = s.Document.FindEntity(h);

                    if (entity == null)
                    {
                        continue;
                    }

                    DxfEntity copy = entity.GetTransformedCopy(into);
                    CadOwnerTag.Remove(copy);
                    targetBlock.AppendEntity(copy);
                    moved.Add(new KeyValuePair<DxfEntity, DxfEntity>(entity, copy));

                    if (copy is DxfDimension dimension && dimension.HasFlatNormal)
                    {
                        redrawDimensions.Add(dimension);
                    }

                    entity.Erase();
                }

                CadLeaderNotes.TieCopies(moved);

                RedrawDimensions(s.Database, redrawDimensions);

                Dictionary<string, DxfBlockTableRecord> overrides = null;

                if (!replaceSource)
                {
                    overrides = new Dictionary<string, DxfBlockTableRecord>(StringComparer.Ordinal);

                    foreach (string key in replacedKeys)
                    {
                        overrides[key] = targetBlock;
                    }
                }

                CadArrays.Rebuild(s.Document, old, model, now, before, reset: false, extraReplacements: overrides);
            });
        }

        private static GeoPoint3 CentreOfHandles(CadCommandContext c, IReadOnlyList<string> handles) =>
            CentreOfBox(Extents(c, handles));

        /// <summary>The centre of the box of the objects an array is made of, the base point it takes where none is given; the origin for no box.</summary>
        private static GeoPoint3 CentreOfBox(GeoAabb3 box)
        {
            return box.IsEmpty
                ? GeoPoint3.Origin
                : new GeoPoint3(
                    (box.Min.X + box.Max.X) / 2.0,
                    (box.Min.Y + box.Max.Y) / 2.0,
                    (box.Min.Z + box.Max.Z) / 2.0
                );
        }
    }
}
