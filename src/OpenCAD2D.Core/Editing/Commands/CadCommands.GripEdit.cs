using System;
using System.Collections.Generic;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The grip modes of AutoCAD 2021, which a click on a grip starts (<see cref="CadCommandSession.StartGripEdit"/>): STRETCH,
    /// MOVE, ROTATE, SCALE and MIRROR in turn as Enter or Space is pressed, each with Base point, Copy, Undo and eXit, ROTATE and
    /// SCALE with Reference as well.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] GripModes = { "STRETCH", "MOVE", "ROTATE", "SCALE", "MIRROR" };

        // The modes typed at a grip prompt, STRETCH or ST and the others, taken but not shown, in the order of GripModes.
        private static readonly string[] GripModeWords = { "STretch", "MOve", "ROtate", "SCale", "MIrror" };

        // The five grip-mode command names AutoCAD 2021 registers in its command table (getcname returns _GRIP_*).
        private static readonly string[] GripCommandNames =
        {
            "GRIP_STRETCH",
            "GRIP_MOVE",
            "GRIP_ROTATE",
            "GRIP_SCALE",
            "GRIP_MIRROR",
        };

        /// <summary>Registers GRIP_STRETCH, GRIP_MOVE, GRIP_ROTATE, GRIP_SCALE and GRIP_MIRROR as AutoCAD 2021 does.</summary>
        internal static void AddGripModeCommandsTo(CadCommandRegistry registry)
        {
            foreach (string name in GripCommandNames)
            {
                registry.Add(new CadCommand(name, GripModeCommand));
            }
        }

        /// <summary>
        /// Runs GRIP_STRETCH / GRIP_MOVE / GRIP_ROTATE / GRIP_SCALE / GRIP_MIRROR from the command line: does nothing and
        /// exits quietly with no prompt, leaving a step of no edits as any command typed does (AutoCAD 2021 was measured only without hot grips).
        /// </summary>
        private static IEnumerable<CadPrompt> GripModeCommand(CadCommandContext c)
        {
            yield break;
        }

        private enum GripUndoKind
        {
            Placed,
            BasePoint,
            Copy,
        }

        /// <summary>One reversible action inside a grip edit or grip-menu loop, for clean Undo without leaving empty steps.</summary>
        private readonly struct GripUndoStep
        {
            internal GripUndoStep(
                GripUndoKind kind,
                CadGroupMark mark,
                GeoPoint2 previousBase,
                bool previousCopy,
                bool previousFirst
            )
            {
                Kind = kind;
                Mark = mark;
                PreviousBase = previousBase;
                PreviousCopy = previousCopy;
                PreviousFirst = previousFirst;
            }

            internal GripUndoKind Kind { get; }

            internal CadGroupMark Mark { get; }

            internal GeoPoint2 PreviousBase { get; }

            internal bool PreviousCopy { get; }

            internal bool PreviousFirst { get; }
        }

        /// <summary>
        /// A grip edit: "** STRETCH **" (or another mode when entered from a grip-menu prompt) and
        /// "Specify stretch point or [Base point/Copy/Undo/eXit]:" first, the base point the first hot grip's. A point given
        /// makes the mode's edit and ends the grip edit, or with Copy on leaves the originals, asks again and ends at eXit,
        /// Enter or Esc. Every edit of it is one undo step; Undo inside the loop reverses placed copies cleanly via
        /// <see cref="CadDocument.BackTo"/> as well as Base point and Copy changes.
        /// </summary>
        internal static IEnumerable<CadPrompt> GripEdit(
            CadCommandContext c,
            IReadOnlyList<KeyValuePair<string, int>> hot,
            int initialMode = 0
        )
        {
            var origins = new List<GeoPoint2>();

            foreach (KeyValuePair<string, int> grip in hot)
            {
                CadGrip shown = CadGrips.FindShown(
                    c.Document,
                    c.Document.FindEntity(grip.Key),
                    grip.Value,
                    c.Session.GripUnitsPerPixel
                );
                origins.Add(shown.Tool?.BasePoint ?? shown.Point);
            }

            GeoPoint2 basePoint = origins[0];
            var undoStack = new List<GripUndoStep>();
            int placedCount = 0;
            int mode = initialMode >= 0 && initialMode < GripModes.Length ? initialMode : 0;
            bool copy = false;
            bool first = true;

            CadPreview reshaped = GripStretchPreview(c, hot, () => basePoint);

            while (true)
            {
                c.Write(
                    copy
                        ? CadTexts.Format("cmd.grip-menu.header-multiple", GripModes[mode])
                        : CadTexts.Format("cmd.grip-menu.header", GripModes[mode])
                );
                CadPrompt asked = GripPrompt(mode, basePoint);
                yield return mode == 0 && reshaped != null ? asked.Previewing(reshaped) : asked;
                CadInput input = c.Input;

                if (input.IsNone)
                {
                    // Enter or Space goes on to the next mode, after MIRROR back to STRETCH; once copies are made it ends.
                    if (placedCount > 0)
                    {
                        yield break;
                    }

                    mode = (mode + 1) % GripModes.Length;
                    continue;
                }

                if (input.Kind == CadInputKind.Keyword)
                {
                    int jumped = Array.FindIndex(GripModeWords, w => input.Is(w));

                    if (jumped >= 0)
                    {
                        mode = jumped;
                    }
                    else if (input.Is("eXit"))
                    {
                        yield break;
                    }
                    else if (input.Is("Copy"))
                    {
                        if (!copy)
                        {
                            undoStack.Add(new GripUndoStep(GripUndoKind.Copy, null, basePoint, false, first));
                            copy = true;
                        }
                    }
                    else if (input.Is("Undo"))
                    {
                        if (undoStack.Count > 0)
                        {
                            GripUndoStep last = undoStack[undoStack.Count - 1];
                            undoStack.RemoveAt(undoStack.Count - 1);

                            switch (last.Kind)
                            {
                                case GripUndoKind.BasePoint:
                                    basePoint = last.PreviousBase;
                                    reshaped?.Forget();
                                    break;
                                case GripUndoKind.Copy:
                                    copy = last.PreviousCopy;
                                    break;
                                case GripUndoKind.Placed:
                                    c.Document.BackTo(last.Mark);
                                    placedCount--;
                                    copy = last.PreviousCopy;
                                    first = last.PreviousFirst;
                                    reshaped?.Forget();
                                    break;
                            }
                        }
                    }
                    else if (input.Is("Base point"))
                    {
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-base-point"));

                        if (c.Input.IsPoint)
                        {
                            undoStack.Add(new GripUndoStep(GripUndoKind.BasePoint, null, basePoint, copy, first));
                            basePoint = c.Input.Point;
                            reshaped?.Forget();
                        }
                    }
                    else if (input.Is("Reference"))
                    {
                        var amount = new Ref<double?>();

                        foreach (
                            CadPrompt prompt in GripReference(c, mode == 2, basePoint, GripObjects(c, hot), amount)
                        )
                        {
                            yield return prompt;
                        }

                        if (amount.Value.HasValue)
                        {
                            CadGroupMark mark = null;

                            if (copy)
                            {
                                c.OpenUndoStep();
                                mark = c.Document.MarkGroup();
                            }

                            if (
                                GripApply(
                                    c,
                                    mode,
                                    GripObjects(c, hot),
                                    hot,
                                    basePoint,
                                    amount.Value.Value,
                                    default,
                                    copy
                                )
                            )
                            {
                                if (!copy)
                                {
                                    yield break;
                                }

                                undoStack.Add(new GripUndoStep(GripUndoKind.Placed, mark, basePoint, copy, first));
                                placedCount++;
                            }
                            else if (mark != null)
                            {
                                c.Document.BackTo(mark);
                            }
                        }
                    }

                    continue;
                }

                if (input.Kind != CadInputKind.Point && input.Kind != CadInputKind.Number)
                {
                    continue;
                }

                // Ctrl held as the first point is picked turns Copy on, as AutoCAD's.
                if (first && input.Control && !copy)
                {
                    undoStack.Add(new GripUndoStep(GripUndoKind.Copy, null, basePoint, false, first));
                    copy = true;
                }

                bool previousFirst = first;
                first = false;
                CadGroupMark placedMark = null;

                if (copy)
                {
                    c.OpenUndoStep();
                    placedMark = c.Document.MarkGroup();
                }

                if (GripApply(c, mode, GripObjects(c, hot), hot, basePoint, input.Number, input.Point, copy))
                {
                    if (!copy)
                    {
                        yield break;
                    }

                    undoStack.Add(new GripUndoStep(GripUndoKind.Placed, placedMark, basePoint, copy, previousFirst));
                    placedCount++;
                }
                else if (placedMark != null)
                {
                    c.Document.BackTo(placedMark);
                }
            }
        }

        /// <summary>
        /// Groups hot grips by entity handle in order of first appearance, preserving per-entity grip index order.
        /// </summary>
        private static List<KeyValuePair<string, List<int>>> GroupHotGrips(IReadOnlyList<KeyValuePair<string, int>> hot)
        {
            var groups = new List<KeyValuePair<string, List<int>>>();
            var byHandle = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < hot.Count; i++)
            {
                string handle = hot[i].Key;
                int index = hot[i].Value;

                if (!byHandle.TryGetValue(handle, out List<int> list))
                {
                    list = new List<int>();
                    byHandle[handle] = list;
                    groups.Add(new KeyValuePair<string, List<int>>(handle, list));
                }

                if (!list.Contains(index))
                {
                    list.Add(index);
                }
            }

            return groups;
        }

        /// <summary>
        /// Builds the live STRETCH preview for all hot grips: every unlocked entity with hot grips is reshaped at the cursor
        /// through <see cref="CadPreview.Stretching"/> (<see cref="CadGrips.DragMany"/>); a single clipped viewport dragged
        /// by its centre moves with its boundary.
        /// </summary>
        private static CadPreview GripStretchPreview(
            CadCommandContext c,
            IReadOnlyList<KeyValuePair<string, int>> hot,
            Func<GeoPoint2> basePoint
        )
        {
            double unitsPerPixel = c.Session.GripUnitsPerPixel;

            // Fast path: a single clipped viewport moved by its centre drags its clip boundary along with it.
            if (hot.Count == 1 && c.Document.FindEntity(hot[0].Key) is DxfViewport clipped)
            {
                IReadOnlyList<CadGrip> vpGrips = CadGrips.ShownAt(c.Document, clipped, unitsPerPixel);

                CadGrip vpFound = CadGrips.FindByIndex(vpGrips, hot[0].Value);

                if (
                    vpFound != null
                    && vpFound.Kind == CadGripKind.Center
                    && clipped.NonRectClipEntity is DxfEntity boundary
                )
                {
                    return CadPreview.MovingOne(
                        c,
                        new[] { hot[0].Key, boundary.Handle },
                        input => Affine2.Translation(input.Point.X - basePoint().X, input.Point.Y - basePoint().Y),
                        true
                    );
                }
            }

            List<KeyValuePair<string, List<int>>> grouped = GroupHotGrips(hot);
            var handles = new List<string>(grouped.Count);
            var hotIndices = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            bool movesWhole = true;

            for (int i = 0; i < grouped.Count; i++)
            {
                string handle = grouped[i].Key;
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null || CadLayerEditor.IsLocked(c.Database, entity.Layer))
                {
                    continue;
                }

                IReadOnlyList<CadGrip> entityGrips = CadGrips.ShownAt(c.Document, entity, unitsPerPixel);
                List<int> entityIndices = grouped[i].Value;

                if (!CanStretchPreview(entity, entityGrips, entityIndices))
                {
                    continue;
                }

                handles.Add(handle);
                hotIndices[handle] = entityIndices;
                movesWhole = movesWhole && MovesWholeReference(entity, entityGrips, entityIndices);
            }

            if (handles.Count == 0)
            {
                return null;
            }

            // A grip that only moves a block reference as it stands needs no copy of it stretched at each cursor point: its
            // objects are drawn under the move, as MOVE draws them, so that a reference of 22 000 objects follows the cursor
            // at once. The cursor on the base point previews nothing, as the stretched copy does.
            if (movesWhole)
            {
                return CadPreview.MovingOne(
                    c,
                    handles,
                    input =>
                    {
                        GeoVector2 offset = input.Point - basePoint();
                        return Math.Abs(offset.X) <= 1E-12 && Math.Abs(offset.Y) <= 1E-12
                            ? (Affine2?)null
                            : Affine2.Translation(offset.X, offset.Y);
                    },
                    true
                );
            }

            return CadPreview.Stretching(c, handles, hotIndices, basePoint, unitsPerPixel);
        }

        /// <summary>
        /// Whether the one hot grip of a block reference only moves it whole, as its insertion point does and, with GRIPBLOCK 1, a
        /// grip of an object inside it (<see cref="CadGrips.DragAt"/> moves the reference by the way it is dragged): not an
        /// attribute's grip, a custom grip of a dynamic block, a clip boundary's or an array's.
        /// </summary>
        private static bool MovesWholeReference(
            DxfEntity entity,
            IReadOnlyList<CadGrip> grips,
            IReadOnlyList<int> indices
        )
        {
            if (!(entity is DxfBlockReference) || indices.Count != 1)
            {
                return false;
            }

            CadGrip grip = CadGrips.FindByIndex(grips, indices[0]);
            return grip != null
                && grip.Custom == null
                && (
                    grip.Role == CadGripRole.BlockSubEntity
                    || (grip.Kind == CadGripKind.Insertion && grip.Role == CadGripRole.None)
                );
        }

        /// <summary>
        /// Whether an entity's hot grips support live STRETCH preview: click-only grips (flip/list arrows), multiple custom
        /// grips on a dynamic block, and table resize grips (handled by CadTableDrag) return false.
        /// </summary>
        private static bool CanStretchPreview(
            DxfEntity entity,
            IReadOnlyList<CadGrip> grips,
            IReadOnlyList<int> indices
        )
        {
            if (indices.Count == 0)
            {
                return false;
            }

            bool anyCustom = false;
            bool anyInsertion = false;

            for (int i = 0; i < indices.Count; i++)
            {
                CadGrip g = CadGrips.FindByIndex(grips, indices[i]);

                if (g == null)
                {
                    return false;
                }

                if (
                    g.Kind == CadGripKind.CustomFlip
                    || g.Kind == CadGripKind.CustomList
                    || g.Kind == CadGripKind.ClipFlip
                )
                {
                    return false;
                }

                if (g.Custom != null)
                {
                    anyCustom = true;
                }

                if (g.Kind == CadGripKind.Insertion)
                {
                    anyInsertion = true;
                }
            }

            if (anyCustom && indices.Count > 1)
            {
                return false;
            }

            if (entity is DxfTable && !anyInsertion)
            {
                return false;
            }

            return true;
        }

        /// <summary>The prompt of a mode: a point for STRETCH, MOVE and MIRROR, an angle for ROTATE, a factor for SCALE, each from the base point.</summary>
        private static CadPrompt GripPrompt(int mode, GeoPoint2 basePoint)
        {
            switch (mode)
            {
                case 2:
                    return CadPrompt
                        .ForAngle(
                            CadTexts.Get("cmd.common.specify-rotation-angle"),
                            basePoint,
                            new[] { "Base point", "Copy", "Undo", "Reference", "eXit" }
                        )
                        .Turning()
                        .Hiding(GripModeWords);
                case 3:
                    return CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.common.specify-scale-factor"),
                            basePoint,
                            new[] { "Base point", "Copy", "Undo", "Reference", "eXit" }
                        )
                        .Hiding(GripModeWords);
                default:
                    string message =
                        mode == 0 ? CadTexts.Get("cmd.grip-edit.specify-stretch-point")
                        : mode == 1 ? CadTexts.Get("cmd.grip-edit.specify-move-point")
                        : CadTexts.Get("cmd.common.specify-second-point");
                    return CadPrompt
                        .ForPoint(message, basePoint, new[] { "Base point", "Copy", "Undo", "eXit" })
                        .Hiding(GripModeWords);
            }
        }

        /// <summary>The objects scaled about the base point by a factor, as <see cref="GripApply"/> scales them; none for a factor it refuses, of nought or below or without end.</summary>
        private static Affine2? GripScaled(GeoPoint2 basePoint, double factor) =>
            factor > 0.0 && !double.IsInfinity(factor)
                ? CadPreview.Flat(GeoTransform3.Scaling(P3(basePoint), factor))
                : (Affine2?)null;

        /// <summary>
        /// ROTATE's or SCALE's Reference: the reference angle or length, typed or given by two points, then the new one; the
        /// angle turned through or the factor scaled by. The new angle or length, typed or given by two points (the second of them), previews the objects turned or scaled as the
        /// edit then turns or scales them.
        /// </summary>
        private static IEnumerable<CadPrompt> GripReference(
            CadCommandContext c,
            bool angle,
            GeoPoint2 basePoint,
            IReadOnlyList<string> objects,
            Ref<double?> result
        )
        {
            var reference = new Ref<double?>();

            foreach (
                CadPrompt prompt in Measured(
                    c,
                    angle
                        ? CadTexts.Get("cmd.grip-edit.specify-reference-angle")
                        : CadTexts.Get("cmd.grip-edit.specify-reference-length"),
                    angle ? Counted(c, 0.0) : Length(c, 1.0),
                    angle,
                    reference
                )
            )
            {
                yield return prompt;
            }

            if (!reference.Value.HasValue)
            {
                yield break;
            }

            double from = reference.Value.Value;
            Func<double, Affine2?> moved = value =>
                angle
                    ? CadPreview.Flat(CadEdits.Rotation(basePoint, value - from))
                    : GripScaled(basePoint, value / from);
            yield return (
                angle
                    ? CadPrompt.ForAngle(
                        CadTexts.Get("cmd.grip-edit.specify-new-angle"),
                        basePoint,
                        new[] { "Points" },
                        Counted(c, 0.0)
                    )
                    : CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.grip-edit.specify-new-length"),
                            basePoint,
                            new[] { "Points" },
                            Length(c, 1.0)
                        )
                        .PositiveOnly()
            ).Previewing(CadPreview.MovingOne(c, objects, input => moved(input.Number), true));
            var target = new Ref<double?>();

            if (c.Input.Is("Points"))
            {
                foreach (CadPrompt prompt in TwoPoints(c, angle, target, moved, false, objects))
                {
                    yield return prompt;
                }
            }
            else
            {
                target.Value =
                    c.Input.Kind == CadInputKind.Number ? c.Input.Number
                    : angle ? 0.0
                    : 1.0;
            }

            if (!target.Value.HasValue)
            {
                yield break;
            }

            result.Value = angle
                ? target.Value.Value - reference.Value.Value
                : target.Value.Value / reference.Value.Value;
        }

        /// <summary>
        /// Makes a mode's edit: STRETCH moves each entity's hot grips simultaneously by the way from the base point to the
        /// point, MOVE moves the objects so, ROTATE turns them by the angle about the base point, SCALE scales them by the
        /// factor from it, MIRROR mirrors them across the line from it to the point; with Copy on, copies are made and the
        /// originals stay.
        /// </summary>
        /// <returns>Whether an edit was made.</returns>
        private static bool GripApply(
            CadCommandContext c,
            int mode,
            IReadOnlyList<string> objects,
            IReadOnlyList<KeyValuePair<string, int>> hot,
            GeoPoint2 basePoint,
            double number,
            GeoPoint2 point,
            bool copy
        )
        {
            GeoVector2 way = point - basePoint;

            switch (mode)
            {
                case 0:
                    return GripStretch(c, hot, way, copy);
                case 1:
                    return GripTransform(
                        c,
                        objects,
                        GeoTransform3.Translation(new GeoVector3(way.X, way.Y, 0.0)),
                        copy,
                        "Move",
                        Values(way.X, way.Y)
                    );
                case 2:
                    return GripTransform(
                        c,
                        objects,
                        CadEdits.Rotation(basePoint, number),
                        copy,
                        "Rotate",
                        Values(basePoint.X, basePoint.Y, number)
                    );
                case 3:
                    if (!(number > 0.0) || double.IsInfinity(number))
                    {
                        c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                        return false;
                    }

                    return GripTransform(
                        c,
                        objects,
                        GeoTransform3.Scaling(P3(basePoint), number),
                        copy,
                        "Scale",
                        Values(basePoint.X, basePoint.Y, number)
                    );
                default:
                    GeoTransform3 mirror = CadEdits.MirrorAcross(basePoint, point, c.Session.Tolerance);

                    if (mirror == null)
                    {
                        c.Write(
                            way.Length > c.Session.Tolerance.EqualPoint
                                ? CadTexts.Get("cmd.grip-edit.invalid-point-the-mirror-line-is")
                                : CadTexts.Get("cmd.grip-edit.invalid-point-the-mirror-line-needs")
                        );
                        return false;
                    }

                    return GripTransform(
                        c,
                        objects,
                        mirror,
                        copy,
                        "Mirror",
                        Values(basePoint.X, basePoint.Y, point.X, point.Y),
                        MirrorReadable(c.Session, mirror)
                    );
            }
        }

        /// <summary>Moves, turns, scales or mirrors the objects, or copies of them.</summary>
        private static bool GripTransform(
            CadCommandContext c,
            IReadOnlyList<string> objects,
            GeoTransform3 transform,
            bool copy,
            string how,
            string value,
            Func<DxfEntity, ReadableMirror> each = null
        )
        {
            if (objects.Count == 0)
            {
                return true;
            }

            Transform(c, objects, transform, copy, how, value, each);
            return true;
        }

        /// <summary>
        /// STRETCH: each entity's hot grips stretched simultaneously by <paramref name="way"/> via
        /// <see cref="CadGrips.DragMany"/>; with Copy on, each entity is copied once first and the copy is stretched.
        /// </summary>
        private static bool GripStretch(
            CadCommandContext c,
            IReadOnlyList<KeyValuePair<string, int>> hot,
            GeoVector2 way,
            bool copy
        )
        {
            c.OpenUndoStep();
            List<KeyValuePair<string, List<int>>> grouped = GroupHotGrips(hot);
            var unused = new List<string>();
            bool any = false;

            for (int i = 0; i < grouped.Count; i++)
            {
                string sourceHandle = grouped[i].Key;
                List<int> indices = grouped[i].Value;
                string handle = sourceHandle;

                if (copy)
                {
                    List<string> copied = Transform(
                        c,
                        new[] { sourceHandle },
                        GeoTransform3.Translation(new GeoVector3(0.0, 0.0, 0.0)),
                        true
                    );

                    if (copied.Count == 0)
                    {
                        continue;
                    }

                    handle = copied[0];
                }

                if (c.Document.FindEntity(handle) == null)
                {
                    continue;
                }

                CadEditResult result = CadGrips.DragMany(c.Document, handle, indices, way, c.Session.GripUnitsPerPixel);

                // Esc stopped the solve of the constraints: the grip edit ends cancelled, what it had done taken back.
                if (result.IsStopped)
                {
                    throw new OperationCanceledException();
                }

                if (!result.Succeeded)
                {
                    c.Write(result.Message);

                    if (copy)
                    {
                        unused.Add(handle);
                    }
                }
                else
                {
                    any = true;
                }
            }

            if (copy && any && unused.Count > 0)
            {
                EraseAll(c, unused);
            }

            return any;
        }

        /// <summary>The objects MOVE, ROTATE, SCALE and MIRROR take: those selected and those of the hot grips, those on a locked layer left out, in ordinal order.</summary>
        private static List<string> GripObjects(CadCommandContext c, IReadOnlyList<KeyValuePair<string, int>> hot)
        {
            var handles = new SortedSet<string>(c.Document.Selection.Handles, StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, int> grip in hot)
            {
                handles.Add(grip.Key);
            }

            var kept = new List<string>();

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && !CadLayerEditor.IsLocked(c.Database, entity.Layer))
                {
                    kept.Add(handle);
                }
            }

            return kept;
        }
    }
}
