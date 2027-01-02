using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The edit commands: MOVE, COPY, ERASE, ROTATE, SCALE, MIRROR, EXPLODE, MATCHPROP, LAYER, UNDO, U, REDO.</summary>
    internal static partial class CadCommands
    {
        private static readonly GeoVector3 Up = new GeoVector3(0.0, 0.0, 1.0);

        private static IEnumerable<CadPrompt> Move(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            List<string> elements = BlockElementsSelected(c);

            if (c.Selected.Count == 0 && elements.Count == 0)
            {
                yield break;
            }

            var move = new Ref<GeoVector3?>();

            foreach (CadPrompt prompt in Displacement(c, move))
            {
                yield return prompt;
            }

            if (move.Value.HasValue)
            {
                // A constraint parameter goes where the objects moved with it take its geometry.
                List<string> alone =
                    c.Selected.Count == 0
                        ? elements
                        : elements.FindAll(h => c.Document.BlockEditor?.ElementOf(h)?.Constraint == null);

                if (alone.Count > 0)
                {
                    c.OpenUndoStep();
                    CadEditResult moved = c.Document.MoveBlockElements(alone, move.Value.Value);

                    if (!moved.Succeeded)
                    {
                        c.Write(moved.Message);
                    }
                }

                if (c.Selected.Count > 0)
                {
                    Transform(
                        c,
                        c.Selected,
                        GeoTransform3.Translation(move.Value.Value),
                        false,
                        "Move",
                        Values(move.Value.Value.X, move.Value.Value.Y)
                    );
                }
            }
        }

        /// <summary>The parameters and actions of the block open in the Block Editor among the objects selected.</summary>
        private static List<string> BlockElementsSelected(CadCommandContext c)
        {
            CadBlockEditor editor = c.Document.BlockEditor;

            return editor == null || editor.IsCurrentDrawing
                ? new List<string>()
                : c.RawSelected.Where(h => editor.ElementOf(h) != null).ToList();
        }

        /// <summary>One copy of what COPY selected, objects and parameters and actions alike; the handles of what was made.</summary>
        private static List<string> CopySelected(CadCommandContext c, List<string> elements, GeoTransform3 move)
        {
            List<string> made = c.Selected.Count > 0 ? Transform(c, c.Selected, move, true) : new List<string>();

            if (elements.Count > 0)
            {
                c.OpenUndoStep();
                var origin = new GeoPoint3(0.0, 0.0, 0.0);
                // The copies of the objects stand in the order of those copied.
                var objects = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                for (int i = 0; made.Count == c.Selected.Count && i < made.Count; i++)
                {
                    objects[c.Selected[i]] = made[i];
                }

                CadEditResult copied = c.Document.CopyBlockElements(
                    elements,
                    move.Transform(origin) - origin,
                    objects,
                    out List<string> copies,
                    out List<string> left
                );

                if (!copied.Succeeded)
                {
                    c.Write(copied.Message);
                }

                if (left.Count > 0)
                {
                    c.Write(CadTexts.Format("cmd.edit.not-copied", string.Join(", ", left)));
                }

                made.AddRange(copies);
            }

            return made;
        }

        /// <summary>Takes a copy back, COPY's Undo: the parameters and actions among it as the Block Editor erases them.</summary>
        private static void EraseCopies(CadCommandContext c, List<string> made)
        {
            CadBlockEditor editor = c.Document.BlockEditor;
            List<string> elements =
                editor == null || editor.IsCurrentDrawing
                    ? new List<string>()
                    : made.Where(h => editor.ElementOf(h) != null).ToList();

            if (elements.Count > 0)
            {
                c.OpenUndoStep();
                c.Document.EraseBlockElements(elements);
            }

            if (made.Count > elements.Count)
            {
                EraseAll(c, made.Where(h => !elements.Contains(h)).ToList());
            }
        }

        private static IEnumerable<CadPrompt> Copy(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            List<string> elements = BlockElementsSelected(c);

            if (c.Selected.Count == 0 && elements.Count == 0)
            {
                yield break;
            }

            // COPYMODE: 0, the default, copies again and again until Exit; 1 makes one copy. Typing Multiple for one run does not
            // change it, mOde does.
            bool setSingle = c.Remembered(CopyModeKey, 0.0) != 0.0;
            bool single = setSingle;
            c.Write(CadTexts.Format("cmd.edit.current-settings-copy-mode", single ? "Single" : "Multiple"));
            c.Remember(CopyArrayKey, 0.0);

            // Run by a routine's command, AutoCAD makes the one copy and ends (runs/hhh: the next command of the routine is not
            // taken as an answer to Specify second point).
            single |= c.Session.RunsForLisp;

            foreach (
                CadPrompt prompt in CopyToPoints(
                    c,
                    move => CopySelected(c, elements, move),
                    moves =>
                        elements.Count == 0
                            ? CopyItems(c, moves)
                            : moves.SelectMany(move => CopySelected(c, elements, move)).ToList(),
                    single,
                    setSingle,
                    true
                )
            )
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// The questions COPY and NCOPY share once they know what is copied: the base point or a displacement, then the second
        /// points. <paramref name="copyTo"/> makes one copy moved and gives what it made, <paramref name="copyItems"/> the copies
        /// of an array. COPY offers its mOde option (<paramref name="modeOption"/>); NCOPY offers Multiple while it makes one copy.
        /// </summary>
        private static IEnumerable<CadPrompt> CopyToPoints(
            CadCommandContext c,
            Func<GeoTransform3, List<string>> copyTo,
            Func<IReadOnlyList<GeoTransform3>, List<string>> copyItems,
            bool single,
            bool setSingle,
            bool modeOption
        )
        {
            while (true)
            {
                string[] options =
                    !modeOption ? (single ? new[] { "Displacement", "Multiple" } : new[] { "Displacement" })
                    : setSingle ? new[] { "Displacement", "mOde", "Multiple" }
                    : new[] { "Displacement", "mOde" };
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.common.specify-base-point"),
                    null,
                    options,
                    "Displacement"
                );

                if (c.Input.Is("mOde"))
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.edit.enter-a-copy-mode-option"),
                        new[] { "Single", "Multiple" },
                        single ? "Single" : "Multiple"
                    );

                    if (c.Input.Is("Single") || c.Input.Is("Multiple"))
                    {
                        single = c.Input.Is("Single");
                        setSingle = single;
                        c.Remember(CopyModeKey, single ? 1.0 : 0.0);
                    }

                    continue;
                }

                if (c.Input.Is("Multiple"))
                {
                    single = false;
                    continue;
                }

                break;
            }

            if (!c.Input.IsPoint)
            {
                var once = new Ref<GeoVector3?>();

                foreach (CadPrompt prompt in AskDisplacement(c, once))
                {
                    yield return prompt;
                }

                copyTo(GeoTransform3.Translation(once.Value.Value));
                yield break;
            }

            GeoPoint3 from = InputPoint3(c);
            var from2 = new GeoPoint2(from.X, from.Y);
            var placed = new List<List<string>>();
            bool firstPrompt = true;

            while (true)
            {
                if (firstPrompt)
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.common.specify-second-point"),
                            from2,
                            new[] { "Array" },
                            "use first point as displacement"
                        )
                        .FromZ(from.Z);

                    if (c.Input.IsNone)
                    {
                        placed.Add(copyTo(GeoTransform3.Translation(AsDisplacement3(c, from))));
                        yield break;
                    }

                    firstPrompt = false;
                }
                else
                {
                    yield return CadPrompt
                        .ForPoint(
                            CadTexts.Get("cmd.common.specify-second-point"),
                            from2,
                            new[] { "Array", "Exit", "Undo" },
                            "Exit"
                        )
                        .FromZ(from.Z);

                    if (c.Input.Is("Exit"))
                    {
                        yield break;
                    }
                }

                if (c.Input.IsPoint)
                {
                    GeoVector3 move = InputPoint3(c) - from;
                    placed.Add(copyTo(GeoTransform3.Translation(move)));

                    if (single)
                    {
                        yield break;
                    }
                }
                else if (c.Input.Is("Array"))
                {
                    var items = new List<string>();

                    foreach (CadPrompt prompt in CopyArray(c, from, copyItems, items))
                    {
                        yield return prompt;
                    }

                    if (items.Count > 0)
                    {
                        placed.Add(items);
                    }

                    if (single)
                    {
                        yield break;
                    }
                }
                else if (c.Input.Is("Undo"))
                {
                    if (placed.Count > 0)
                    {
                        EraseCopies(c, placed[placed.Count - 1]);
                        placed.RemoveAt(placed.Count - 1);

                        if (placed.Count == 0)
                        {
                            c.Write(CadTexts.Get("cmd.common.completely-undone"));
                            firstPrompt = true;
                        }
                    }
                }
                else
                {
                    yield break;
                }
            }
        }

        private static IEnumerable<CadPrompt> Erase(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            // In the Block Editor the parameters and actions selected go too, with what hangs on them.
            CadBlockEditor editor = c.Document.BlockEditor;

            if (editor != null && !editor.IsCurrentDrawing)
            {
                List<string> elements = c.RawSelected.Where(h => editor.ElementOf(h) != null).ToList();

                if (elements.Count > 0)
                {
                    c.OpenUndoStep();
                    CadEditResult erased = c.Document.EraseBlockElements(elements);

                    if (!erased.Succeeded)
                    {
                        c.Write(erased.Message);
                    }
                }
            }

            if (c.Selected.Count > 0)
            {
                ErasedSet snapshot = CaptureErased(c, c.Selected);

                if (EraseAll(c, c.Selected))
                {
                    CommitErased(c, snapshot);
                }
            }
        }

        private static IEnumerable<CadPrompt> Rotate(CadCommandContext c)
        {
            string angleBase = CadUnits.Angle(
                c.Database.Angbase,
                c.Database.Aunits == 4 ? 1 : c.Database.Aunits,
                c.Database.Auprec
            );
            c.Write(
                c.Database.Angdir
                    ? CadTexts.Format("cmd.edit.positive-angle-clockwise", angleBase)
                    : CadTexts.Format("cmd.edit.positive-angle-counterclockwise", angleBase)
            );

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-base-point")).RefusingEmpty();

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 center = c.Input.Point;
            bool copy = false;
            double last = c.Remembered("rotate", 0.0);

            double angle;

            // The objects turned about the base point by an angle, as they are turned once it is given: the angle taken from nought
            // up to a whole turn first, as AutoCAD 2021 takes it (a turn of 360 degrees is none, -90 is 270), which it writes into
            // a hatch's pattern lines as it does.
            GeoTransform3 Turned(double by) => CadEdits.Rotation(center, by);

            while (true)
            {
                yield return CadPrompt
                    .ForAngle(
                        CadTexts.Get("cmd.common.specify-rotation-angle"),
                        center,
                        new[] { "Copy", "Reference" },
                        Counted(c, last)
                    )
                    .Turning()
                    .Previewing(
                        CadPreview.MovingOne(c, c.Selected, input => CadPreview.Flat(Turned(input.Number)), true, !copy)
                    );

                if (c.Input.Is("Copy"))
                {
                    copy = true;
                    c.Write(CadTexts.Get("cmd.edit.rotating-a-copy-of-the-selected"));
                    continue;
                }

                if (c.Input.Is("Reference"))
                {
                    // The objects turned from a reference angle to a new one, each typed or given by two points; both
                    // directions are kept per drawing across commands as AutoCAD 2021 keeps them.
                    double lastReference = c.Remembered("rotate.reference", 0.0);
                    var reference = new Ref<double?>();

                    foreach (
                        CadPrompt prompt in Measured(
                            c,
                            CadTexts.Get("cmd.edit.specify-the-reference-angle"),
                            Counted(c, lastReference),
                            true,
                            reference,
                            lastReference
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
                    c.Remember("rotate.reference", from);

                    double lastNew = c.Remembered("rotate.new", 0.0);
                    yield return CadPrompt
                        .ForAngle(
                            CadTexts.Get("cmd.edit.specify-the-new-angle"),
                            center,
                            new[] { "Points" },
                            Counted(c, lastNew)
                        )
                        .Previewing(
                            CadPreview.MovingOne(
                                c,
                                c.Selected,
                                input => CadPreview.Flat(Turned(input.Number - from)),
                                true,
                                !copy
                            )
                        );
                    var target = new Ref<double?>();

                    if (c.Input.Is("Points"))
                    {
                        foreach (
                            CadPrompt prompt in TwoPoints(
                                c,
                                true,
                                target,
                                value => CadPreview.Flat(Turned(value - from)),
                                !copy
                            )
                        )
                        {
                            yield return prompt;
                        }
                    }
                    else if (c.Input.Kind == CadInputKind.Number)
                    {
                        target.Value = c.Input.Number;
                    }
                    else if (c.Input.IsNone)
                    {
                        target.Value = lastNew;
                    }

                    if (!target.Value.HasValue)
                    {
                        yield break;
                    }

                    c.Remember("rotate.new", target.Value.Value);
                    angle = target.Value.Value - from;
                    break;
                }

                angle = c.Input.Kind == CadInputKind.Number ? c.Input.Number : last;
                break;
            }

            c.Remember("rotate", angle);
            Transform(c, c.Selected, Turned(angle), copy, "Rotate", Values(center.X, center.Y, angle));
        }

        private static IEnumerable<CadPrompt> Scale(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-base-point")).RefusingEmpty();

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 center = c.Input.Point;
            bool copy = false;
            double last = c.Remembered("scale", 1.0);
            double factor;

            // The objects scaled about the base point by a factor, as they are scaled once it is given; none for a factor of nought.
            Affine2? Scaled(double by) =>
                by > 0.0 ? CadPreview.Flat(GeoTransform3.Scaling(P3(center), by)) : (Affine2?)null;

            while (true)
            {
                // AutoCAD 2021 shows no default here, and Enter takes the factor used last (1 at first).
                yield return CadPrompt
                    .ForDistance(CadTexts.Get("cmd.common.specify-scale-factor"), center, new[] { "Copy", "Reference" })
                    .Previewing(CadPreview.MovingOne(c, c.Selected, input => Scaled(input.Number), true, !copy));

                if (c.Input.Is("Copy"))
                {
                    copy = true;
                    c.Write(CadTexts.Get("cmd.edit.scaling-a-copy-of-the-selected"));
                    continue;
                }

                if (c.Input.Is("Reference"))
                {
                    // The objects scaled so that a reference length becomes a new one, each typed or given by two points;
                    // both lengths are kept per drawing across commands as AutoCAD 2021 keeps them.
                    double lastReference = c.Remembered("scale.reference", 1.0);
                    var reference = new Ref<double?>();

                    foreach (
                        CadPrompt prompt in Measured(
                            c,
                            CadTexts.Get("cmd.edit.specify-reference-length"),
                            Length(c, lastReference),
                            false,
                            reference,
                            lastReference
                        )
                    )
                    {
                        yield return prompt;
                    }

                    if (!reference.Value.HasValue)
                    {
                        yield break;
                    }

                    double length = reference.Value.Value;
                    c.Remember("scale.reference", length);

                    double lastNew = c.Remembered("scale.new", 1.0);
                    yield return CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.edit.specify-new-length"),
                            center,
                            new[] { "Points" },
                            Length(c, lastNew)
                        )
                        .PositiveOnly()
                        .Previewing(
                            CadPreview.MovingOne(c, c.Selected, input => Scaled(input.Number / length), true, !copy)
                        );
                    var target = new Ref<double?>();

                    if (c.Input.Is("Points"))
                    {
                        foreach (
                            CadPrompt prompt in TwoPoints(c, false, target, value => Scaled(value / length), !copy)
                        )
                        {
                            yield return prompt;
                        }
                    }
                    else if (c.Input.Kind == CadInputKind.Number)
                    {
                        target.Value = c.Input.Number;
                    }
                    else if (c.Input.IsNone)
                    {
                        target.Value = lastNew;
                    }

                    if (!target.Value.HasValue)
                    {
                        yield break;
                    }

                    double wanted = target.Value.Value;
                    factor = wanted / length;

                    if (factor > 0.0 && !double.IsInfinity(factor) && !double.IsNaN(factor))
                    {
                        c.Remember("scale.new", wanted);
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }
                else
                {
                    factor = c.Input.Kind == CadInputKind.Number ? c.Input.Number : last;
                }

                if (factor > 0.0 && !double.IsInfinity(factor) && !double.IsNaN(factor))
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
            }

            c.Remember("scale", factor);
            Transform(
                c,
                c.Selected,
                GeoTransform3.Scaling(P3(center), factor),
                copy,
                "Scale",
                Values(center.X, center.Y, factor)
            );
        }

        private static IEnumerable<CadPrompt> Mirror(CadCommandContext c)
        {
            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt
                .ForPoint(CadTexts.Get("cmd.edit.specify-first-point-of-mirror-line"))
                .Refusing(CadTexts.Get("cmd.common.invalid-2d-point"))
                .RefusingEmpty();

            if (!c.Input.IsPoint)
            {
                yield break;
            }

            GeoPoint2 first = c.Input.Point;
            GeoPoint2 second;
            GeoTransform3 mirror;
            bool apart = true;

            while (true)
            {
                yield return CadPrompt
                    .ForPoint(CadTexts.Get("cmd.edit.specify-second-point-of-mirror-line"), first)
                    .Refusing(CadTexts.Get("cmd.common.invalid-2d-point"))
                    .RefusingEmpty()
                    .Previewing(MirrorPreview(c, first));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                second = c.Input.Point;
                mirror = CadEdits.MirrorAcross(first, second, c.Session.Tolerance);

                if (mirror != null)
                {
                    break;
                }

                // Two points that are one are taken as AutoCAD 2021 takes them: the objects are copied in place.
                if (!((second - first).Length > c.Session.Tolerance.EqualPoint))
                {
                    mirror = GeoTransform3.Identity;
                    apart = false;
                    break;
                }

                c.Write(CadTexts.Get("cmd.edit.invalid-point-the-mirror-line-is"));
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.edit.erase-source-objects"),
                new[] { "Yes", "No" },
                "No"
            );

            // MIRRTEXT 0, AutoCAD's default, keeps texts readable; 1 mirrors them with the rest, in their plane. A dimension
            // stays readable under either, as AutoCAD keeps it; a multileader keeps its plane under either; an INSERT is written
            // with its x factor turned the other way, as AutoCAD writes it. MIRRHATCH 0, AutoCAD's default, keeps the pattern of
            // a hatch as it was; 1 mirrors it with the rest.
            Transform(
                c,
                c.Selected,
                mirror,
                !c.Input.Is("Yes"),
                "Mirror",
                Values(first.X, first.Y, second.X, second.Y),
                apart ? MirrorReadable(c.Session, mirror) : null
            );
        }

        /// <summary>The pieces an associative array explodes into; null for any other entity.</summary>
        private static IReadOnlyList<DxfEntity> ExplodedArray(CadCommandContext c, DxfEntity entity)
        {
            if (
                !(entity is DxfBlockReference insert)
                || !(CadArrays.Find(c.Database, insert) is CadArrays.Record record)
            )
            {
                return null;
            }

            List<DxfEntity> pieces = CadArrays.Explode(c.Document, record, insert);
            return pieces.Count == 0 ? null : pieces;
        }

        /// <summary>
        /// Whether exploding the entity would lose objects, which is then said and the entity left whole; see
        /// <see cref="LostByExploding"/>. An associative array breaks into its source objects, which loses none.
        /// </summary>
        private static bool LosesByExploding(CadCommandContext c, DxfEntity entity)
        {
            string lost =
                entity is DxfBlockReference insert && CadArrays.Find(c.Database, insert) == null
                    ? LostByExploding(insert)
                    : null;

            if (lost != null)
            {
                c.Write(CadTexts.Format("cmd.edit.the-block-reference-is-left-as", lost));
            }

            return lost != null;
        }

        /// <summary>
        /// What exploding a block reference would leave behind, as a sentence without its end, such as
        /// <c>2 objects of the block "PART" cannot be exploded (3DSOLID 1, PLANESURFACE 1)</c>; null where nothing is lost,
        /// and where the reference cannot be exploded at all, which the explode itself says. Entities of a DWG that are not
        /// read, and solids, shapes and surfaces that cannot be moved, are what is lost: AutoCAD explodes them with the rest.
        /// </summary>
        internal static string LostByExploding(DxfBlockReference insert)
        {
            SortedDictionary<string, int> lost;

            try
            {
                // Only what an explode would keep can be lost by it.
                Func<DxfEntity, bool> kept = CadConstructionGeometry.KeptByExploding(insert);
                lost = insert.LostByExplode((entity, placing) => kept(entity));
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is InvalidOperationException
                    || exception is NotSupportedException
                )
            {
                return null;
            }

            int count = lost.Values.Sum();

            if (count == 0)
            {
                return null;
            }

            return CadTexts.Plural(
                "cmd.edit.objects-of-the-block-cannot-be",
                count,
                count.ToString(CultureInfo.InvariantCulture),
                insert.Name,
                string.Join(
                    ", ",
                    lost.Select(kind => kind.Key + " " + kind.Value.ToString(CultureInfo.InvariantCulture))
                )
            );
        }

        /// <summary>
        /// Explodes <paramref name="entity"/> using the same rules as the EXPLODE body (associative array, MTEXT, or
        /// <see cref="DxfEntity.Explode"/>), returning null when the entity cannot be exploded.
        /// </summary>
        private static IReadOnlyList<DxfEntity> TryExplodePieces(
            CadCommandContext c,
            DxfEntity entity,
            IDictionary<string, string> styles,
            bool leavingSolids = false
        ) =>
            CadObjectOverrules.Current is { } overrules
                ? overrules.Explode(c.Document, entity, () => OwnPieces(c, entity, styles, leavingSolids))
                : OwnPieces(c, entity, styles, leavingSolids);

        private static IReadOnlyList<DxfEntity> OwnPieces(
            CadCommandContext c,
            DxfEntity entity,
            IDictionary<string, string> styles,
            bool leavingSolids
        )
        {
            if (!leavingSolids && LosesByExploding(c, entity))
            {
                return null;
            }

            try
            {
                // A helix is its spline, raised or flat, as AutoCAD 2021 explodes it.
                if (entity is DxfHelix helix)
                {
                    // A record that holds no spline has nothing to leave in its place.
                    return CadHelix.Ends(helix).Count > 0 ? new DxfEntity[] { helix.Spline } : null;
                }

                // An MTEXT breaks into its TEXTs where the picture draws them, one in columns into an MTEXT a column first;
                // one in no drawing as the library breaks it.
                // An associative array breaks into the source objects of each item, not into the INSERTs of its block.
                IReadOnlyList<DxfEntity> pieces = ExplodedArray(c, entity)
                    ?? (entity is DxfMText words ? ExplodedMText(words, styles) : null)
                    ?? (entity is DxfMLeader mleader ? ExplodedMLeader(c.Document, mleader) : null)
                    ?? (entity is DxfLeader leader ? CadAnnotativeLeaders.Shown(leader).Explode() : null)
                    ?? CadDefinitionWords.Explode(c.Document, entity);

                if (entity is DxfDimension dimension && pieces != null)
                {
                    TakeFromDimension(dimension, dimension.GetDimstyleData(), pieces);
                }

                if (pieces != null)
                {
                    CadLeaderNotes.PointToNone(pieces);

                    if (entity is DxfBlockReference insert)
                    {
                        CadTableEditor.ScaleStyledWords(insert, pieces);
                        TurnExplodedWords(c.Session, insert, pieces);
                    }
                }

                // A reference of construction geometry alone leaves nothing, and is exploded all the same.
                return pieces == null || pieces.Count == 0 ? null
                    : entity is DxfBlockReference reference ? CadConstructionGeometry.Exploded(reference, pieces)
                    : pieces;
            }
            catch (NotSupportedException exception)
            {
                // Of a solid, a region or a surface the library says why it is not broken, which "1 was not able to be
                // exploded." does not.
                if (IsSolidModel(entity))
                {
                    c.Write(exception.Message);
                }

                return null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        /// <summary>An MTEXT in columns into an MTEXT a column, another into its TEXTs and lines.</summary>
        private static IReadOnlyList<DxfEntity> ExplodedMText(DxfMText words, IDictionary<string, string> styles) =>
            words.ColumnType != DxfColumnType.NoColumns && words.ColumnWidth > 0.0
                ? CadMTextEdit.SplitColumns(words) ?? CadMTextEdit.Explode(words, styles)
                : CadMTextEdit.Explode(words, styles);

        /// <summary>Whether an object is held as ACIS data: a 3DSOLID, a REGION, a BODY or a surface.</summary>
        private static bool IsSolidModel(DxfEntity entity) =>
            entity is DxfUnknownEntity unknown && DxfUnknownEntity.IsAcisBody(unknown.DxfName);

        /// <summary>
        /// The solids, regions and surfaces of a block that exploding the reference cannot move, as it scales them unlike along
        /// its axes; null where there is none, and where something else would be lost too. AutoCAD 2021's EXPLODE breaks what
        /// else the block holds out of such a reference and leaves the solids in an INSERT of an anonymous block *E, and says
        /// "Cannot explode that block." where the block holds nothing else.
        /// </summary>
        private static List<DxfEntity> SolidsHeld(CadCommandContext c, DxfEntity entity)
        {
            if (
                !(entity is DxfBlockReference insert)
                || insert is DxfMInsertBlock
                || insert.BlockTableRecord == null
                || IsUniformScale(insert, c.Session.Tolerance)
                || CadArrays.Find(c.Database, insert) != null
            )
            {
                return null;
            }

            Func<DxfEntity, bool> kept = CadConstructionGeometry.KeptByExploding(insert);
            List<DxfEntity> solids = insert.BlockTableRecord.Where(e => IsSolidModel(e) && kept(e)).ToList();
            return solids.Count > 0 && insert.LostByExplode((e, placing) => kept(e)).Values.Sum() == solids.Count
                ? solids
                : null;
        }

        /// <summary>
        /// Puts the INSERT that keeps the solids of an exploded reference, placed and drawn as the reference was, of a new
        /// anonymous block *E that holds them as the reference's block does.
        /// </summary>
        private static DxfBlockReference AppendSolidsLeft(
            CadEditScope s,
            CadSpace space,
            DxfBlockReference insert,
            IReadOnlyList<DxfEntity> solids
        )
        {
            var block = new DxfBlockTableRecord
            {
                Name = s.Database.BlockTable.FreeAnonymousName("*E"),
                Origin = insert.BlockTableRecord.Origin,
                MadeFlags = 1,
            };
            s.Database.BlockTable.AddAnonymous(block);

            foreach (DxfEntity solid in solids)
            {
                block.AppendEntity((DxfEntity)solid.Clone());
            }

            var left = new DxfBlockReference(insert.Position, block)
            {
                Normal = insert.Normal,
                Rotation = insert.Rotation,
                ScaleFactors = insert.ScaleFactors,
                Layer = insert.Layer,
                Color = insert.Color,
                Linetype = insert.Linetype,
                LineWeight = insert.LineWeight,
                LinetypeScale = insert.LinetypeScale,
                Transparency = insert.Transparency,
            };
            s.Append(space, left);
            return left;
        }

        /// <summary>
        /// A multileader of Frame text exploded with the frame the display draws round its words, of the colour ByBlock.
        /// Null for a multileader of no frame, which the library explodes as it is.
        /// </summary>
        internal static IReadOnlyList<DxfEntity> ExplodedMLeader(CadDocument document, DxfMLeader mleader)
        {
            if (!mleader.EnableFrameText)
            {
                return null;
            }

            // The library is given no fonts, so that it adds no frame of its own beside the one drawn.
            using ((mleader.Item.File.Database ?? document.Database).BorrowFonts(string.Empty))
            {
                var pieces = new List<DxfEntity>(mleader.Explode());

                if (
                    pieces.Count > 0
                    && pieces[0] is DxfMText content
                    && DisplayBuilder.TextFrame(content, document.LayoutOf(content), mleader, document.LayoutOf)
                        is DxfPolyline frame
                )
                {
                    pieces.Add(frame);
                }

                return pieces;
            }
        }

        /// <summary>
        /// Gives the parts of an exploded dimension what they had from it, as AutoCAD 2021's EXPLODE does: a red dimension on
        /// the layer Blue gives lines, arrowheads and words of colour 1 on Blue, not ByBlock ones on layer 0.
        /// </summary>
        private static void TakeFromDimension(
            DxfDimension dimension,
            DxfDimStyleTableRecord style,
            IEnumerable<DxfEntity> pieces
        )
        {
            // AutoCAD 2021 gives a part of no linetype of its own the dimension's; a line stays ByLayer where the style
            // says ByLayer for it (DIMLTYPE, DIMLTEX1, DIMLTEX2).
            bool linesKeep = new[] { style.Dimltype, style.Dimltex1, style.Dimltex2 }.Any(t =>
                string.Equals(t?.Name, "ByLayer", StringComparison.OrdinalIgnoreCase)
            );

            foreach (DxfEntity piece in pieces)
            {
                if (
                    string.Equals(piece.Linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    && !(linesKeep && (piece is DxfLine || piece is DxfArc))
                )
                {
                    piece.Linetype = dimension.Linetype;
                }

                if (piece.Layer == "0")
                {
                    piece.Layer = dimension.Layer;
                }

                if (piece.Color.IsByBlock)
                {
                    piece.Color = dimension.Color;
                }

                if (string.Equals(piece.Linetype, "ByBlock", StringComparison.OrdinalIgnoreCase))
                {
                    piece.Linetype = dimension.Linetype;
                }

                // Arrowheads and words carry no lineweight of their own in our picture, and AutoCAD 2021's carries the
                // dimension's; a line stays ByLayer where the style says so (DIMLWD, DIMLWE).
                if (
                    piece.LineWeight == DxfLineWeight.ByBlock
                    || (piece.LineWeight == DxfLineWeight.ByLayer && !(piece is DxfLine || piece is DxfArc))
                )
                {
                    piece.LineWeight = dimension.LineWeight;
                }
            }
        }

        /// <summary>Whether EXPLMODE is 0, refusing non-uniformly or negatively scaled block references.</summary>
        private static bool IsExplodeModeOff(CadCommandContext c) => c.Remembered("explmode", 1.0) < 0.5;

        /// <summary>
        /// Whether a block reference has equal absolute scale factors and a positive product (|sx| == |sy| == |sz| &gt; 0
        /// and sx*sy*sz &gt; 0, so (-2,-2,2) explodes while reflections and non-uniform scales do not), as AutoCAD 2021 checks
        /// under EXPLMODE=0.
        /// </summary>
        private static bool IsUniformPositiveScale(DxfBlockReference insert, Tolerance tolerance)
        {
            GeoVector3 s = insert.ScaleFactors;
            return IsUniformScale(insert, tolerance) && s.X * s.Y * s.Z > 0.0;
        }

        /// <summary>Whether a block reference has equal absolute scale factors, none nought.</summary>
        private static bool IsUniformScale(DxfBlockReference insert, Tolerance tolerance)
        {
            GeoVector3 s = insert.ScaleFactors;
            double ax = Math.Abs(s.X);
            double ay = Math.Abs(s.Y);
            double az = Math.Abs(s.Z);
            double tol = tolerance.EqualPoint;
            return ax > tol
                && Math.Abs(ax - ay) <= tol * Math.Max(1.0, Math.Max(ax, ay))
                && Math.Abs(ax - az) <= tol * Math.Max(1.0, Math.Max(ax, az));
        }

        private static bool HasPolylineWidth(DxfEntity entity)
        {
            if (entity is DxfPolyline lw)
            {
                return lw.HasWidth;
            }

            if (entity is DxfPolyline2d heavy)
            {
                if (heavy.DefaultStartWidth > 0.0 || heavy.DefaultEndWidth > 0.0)
                {
                    return true;
                }

                foreach (DxfVertex2d vertex in heavy)
                {
                    if (vertex.StartWidth > 0.0 || vertex.EndWidth > 0.0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string CannotExplodeTypeName(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfTolerance _:
                    return "TOLERANCE";
                case DxfEllipse _:
                    return "ELLIPSE";
                case DxfSpline _:
                    return "SPLINE";
                case DxfRay _:
                    return "RAY";
                case DxfXline _:
                    return "XLINE";
                default:
                    return null;
            }
        }

        /// <summary>Whether EXPLMODE=0 refuses exploding <paramref name="entity"/> (a non-uniform or negatively scaled INSERT).</summary>
        private static bool BlockedByExplodeMode(CadCommandContext c, DxfEntity entity) =>
            IsExplodeModeOff(c)
            && entity is DxfBlockReference blockRef
            && !(entity is DxfMInsertBlock)
            && CadArrays.Find(c.Database, blockRef) == null
            && !IsUniformPositiveScale(blockRef, c.Session.Tolerance);

        /// <summary>
        /// Looks up cached explode pieces (merging SHX text styles) or falls back to <see cref="TryExplodePieces"/>,
        /// counting any associative hatch whose boundary associativity will be removed.
        /// </summary>
        private static IReadOnlyList<DxfEntity> ResolveExplodePieces(
            CadCommandContext c,
            string handle,
            DxfEntity entity,
            IDictionary<string, KeyValuePair<IReadOnlyList<DxfEntity>, Dictionary<string, string>>> cached,
            IDictionary<string, string> styles,
            ref int disassociatedHatches
        )
        {
            IReadOnlyList<DxfEntity> pieces;

            if (cached.TryGetValue(handle, out KeyValuePair<IReadOnlyList<DxfEntity>, Dictionary<string, string>> hit))
            {
                pieces = hit.Key;

                foreach (KeyValuePair<string, string> entry in hit.Value)
                {
                    styles[entry.Key] = entry.Value;
                }
            }
            else
            {
                pieces = TryExplodePieces(c, entity, styles);
            }

            if (pieces == null || (pieces.Count == 0 && !ReferenceEquals(pieces, CadObjectOverrules.Emptied)))
            {
                return null;
            }

            if (entity is DxfHatch associativeHatch && associativeHatch.Associative)
            {
                disassociatedHatches++;
            }

            return pieces;
        }

        /// <summary>Commits exploded entities, adds any SHX text styles, redraws exploded dimensions and reports warnings.</summary>
        private static CadEditResult ApplyExplodedParts(
            CadCommandContext c,
            List<KeyValuePair<string, IReadOnlyList<DxfEntity>>> parts,
            Dictionary<string, string> styles,
            int disassociatedHatches,
            int widePolylines = 0,
            ICollection<DxfEntity> added = null,
            Action<DxfEntity, DxfEntity> dressSolidsLeft = null
        )
        {
            var planned = new List<CadEditRecord>(parts.Count);

            foreach (KeyValuePair<string, IReadOnlyList<DxfEntity>> pair in parts)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.Erased, pair.Key));
            }

            var untied = new List<string>();
            using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.edit.exploding"));
            meter.SetLimit(parts.Count);
            CadEditResult applied = c.Apply(planned, s =>
            {
                var tied = new List<List<KeyValuePair<DxfEntity, DxfEntity>>>();

                // The styles of the runs of an MTEXT in SHX fonts of their own, before the TEXTs in them.
                CadMTextEdit.AddExplodedStyles(s.Database, styles);

                var explodedDimensions = new List<DxfDimension>();
                var constrained = new List<KeyValuePair<CadSpace, CadConstraints.Exploding>>();
                var noted = new List<KeyValuePair<DxfLeader, DxfEntity>>();

                // The pieces take the place of what they were exploded from; one order for each space, written once.
                bool takes = CadDrawPlaces.Inherits(c.Session);
                var places = new List<KeyValuePair<string, CadDrawPlaces>>();

                foreach (KeyValuePair<string, IReadOnlyList<DxfEntity>> pair in parts)
                {
                    meter.ThrowIfCancelled();
                    meter.MeterProgress();

                    if (s.IsHandled(pair.Key))
                    {
                        continue;
                    }

                    CadSpace space = s.Document.FindSpace(pair.Key);
                    DxfEntity entity = s.Document.FindEntity(pair.Key);

                    IReadOnlyList<DxfEntity> pieces = pair.Value;
                    // The dimensions and leaders of an exploded block are tied again, its pieces paired before any is left out.
                    if (
                        entity is DxfBlockReference exploded
                        && CadConstraints.PairExploded(exploded, pieces, added)
                            is List<KeyValuePair<DxfEntity, DxfEntity>> pairs
                    )
                    {
                        tied.Add(pairs);
                    }

                    if (entity is DxfBlockReference holder)
                    {
                        noted.AddRange(CadLeaderNotes.PairExploded(holder, pieces, added));
                    }

                    CadConstraints.Exploding held = entity is DxfBlockReference reference
                        ? CadConstraints.ReadExploded(s.Database, reference, ref pieces, added)
                        : null;

                    // Before the pieces, as AutoCAD 2021 gives the INSERT of the solids left the earlier handle.
                    if (SolidsHeld(c, entity) is List<DxfEntity> solids)
                    {
                        DxfBlockReference left = AppendSolidsLeft(s, space, (DxfBlockReference)entity, solids);
                        dressSolidsLeft?.Invoke(entity, left);
                    }

                    foreach (DxfEntity piece in pieces)
                    {
                        s.Append(space, piece);
                        CollectExplodedDimension(entity as DxfBlockReference, piece, explodedDimensions);
                    }

                    if (entity is DxfBlockReference clipper)
                    {
                        CadEntityCopy.KeepNestedClips(clipper, pieces);
                        CadEntityCopy.KeepClips(pieces);
                    }

                    CadDrawPlaces place = places.Find(p => p.Key == space.Name).Value;

                    if (place == null)
                    {
                        place = new CadDrawPlaces(space, takes, once: parts.Count == 1);
                        places.Add(new KeyValuePair<string, CadDrawPlaces>(space.Name, place));
                    }

                    place.Above(entity, pieces);

                    // One object's pieces are placed while it is there still.
                    if (parts.Count == 1)
                    {
                        place.Finish(s);
                    }

                    CadDimAssociation.ReleaseBeforeErase(entity);
                    Lisp.LispDrawing.NoteErased(s.Document, space.Block, new[] { entity });
                    entity.Erase();

                    if (held != null)
                    {
                        constrained.Add(new KeyValuePair<CadSpace, CadConstraints.Exploding>(space, held));
                    }
                }

                foreach (KeyValuePair<string, CadDrawPlaces> place in places)
                {
                    place.Value.Finish(s);
                }

                foreach (CadSpace space in constrained.Select(p => p.Key).Distinct().ToList())
                {
                    CadConstraints.WriteExploded(
                        s,
                        space,
                        constrained.Where(p => p.Key == space).Select(p => p.Value).ToList()
                    );
                }

                RedrawExplodedDimensions(s.Database, explodedDimensions);
                CadLeaderNotes.TieExploded(noted);
                // Reference by reference: two of one block have their pieces apart.
                untied.AddRange(tied.SelectMany(one => CadDimAssociation.TieExploded(s, one)).ToList());
            });

            if (applied.Succeeded)
            {
                foreach (string notice in untied)
                {
                    c.Write(notice);
                }

                for (int i = 0; i < widePolylines; i++)
                {
                    c.Write(CadTexts.Get("cmd.edit.exploding-this-polyline-has-lost-width"));
                    c.Write(CadTexts.Get("cmd.edit.the-undo-command-will-restore-it"));
                }

                for (int i = 0; i < disassociatedHatches; i++)
                {
                    c.Write(CadTexts.Get("cmd.edit.hatch-boundary-associativity-removed"));
                }
            }
            else
            {
                meter.Token.ThrowIfCancellationRequested();
            }

            return applied;
        }

        /// <summary>Writes AutoCAD 2021's refusal counts for objects EXPLODE or BURST could not explode.</summary>
        private static void WriteExplodeRefusals(
            CadCommandContext c,
            int minserted,
            int xrefs,
            int nonUniform,
            int couldNotExplode,
            int refused
        )
        {
            if (minserted > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.edit.were-minserted",
                        minserted,
                        minserted.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            if (xrefs > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.edit.were-external-references",
                        xrefs,
                        xrefs.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            if (nonUniform > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.edit.were-not-uniformly-and-positively-scaled",
                        nonUniform,
                        nonUniform.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }

            if (couldNotExplode > 0)
            {
                c.Write(CadTexts.Plural("cmd.edit.could-not-be-exploded", couldNotExplode));
            }

            if (refused > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.edit.were-not-able-to-be-exploded",
                        refused,
                        refused.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }
        }

        private static IEnumerable<CadPrompt> Explode(CadCommandContext c)
        {
            IReadOnlyList<string> chosen;
            bool interactive = !c.HasPreSelection;
            var cached = new Dictionary<string, KeyValuePair<IReadOnlyList<DxfEntity>, Dictionary<string, string>>>(
                StringComparer.OrdinalIgnoreCase
            );

            if (!interactive)
            {
                foreach (CadPrompt prompt in c.SelectObjects())
                {
                    yield return prompt;
                }

                chosen = c.Selected;
            }
            else
            {
                int rejected = 0;
                int foundMinserted = 0;
                int foundXrefs = 0;
                int foundNonUniform = 0;

                // From (command), AutoCAD 2021 asks "Select object:" and is done with the first one taken, the last of a set given,
                // unless QAFLAGS has bit 1.
                bool one = c.Session.RunsForLisp && ((int)c.Remembered("qaflags", 0.0) & 1) == 0;
                CadPrompt ask = CadPrompt
                    .ForSelection(
                        one ? CadTexts.Get("cmd.common.select-object") : CadTexts.Get("cmd.common.select-objects")
                    )
                    .FilteringFound(found =>
                    {
                        if (one && found.Count > 1)
                        {
                            found = new List<string> { found[found.Count - 1] };
                        }

                        rejected = 0;
                        foundMinserted = 0;
                        foundXrefs = 0;
                        foundNonUniform = 0;
                        Func<string, bool> held = c.Document.RefEditLockTest();
                        var kept = new List<string>(found.Count);

                        // Each object is exploded already here, to see that it can be: Esc stops that too.
                        using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.edit.exploding"));
                        meter.SetLimit(found.Count);

                        foreach (string handle in found)
                        {
                            meter.ThrowIfCancelled();
                            meter.MeterProgress();
                            DxfEntity entity = c.Document.FindEntity(handle);

                            if (entity == null)
                            {
                                continue;
                            }

                            if (CadCommandContext.IsOnLockedLayer(c.Document, entity, handle, held))
                            {
                                kept.Add(handle);
                                continue;
                            }

                            // AutoCAD 2021 rejects MINSERT right at Select objects with "N was/were minserted.".
                            if (entity is DxfMInsertBlock)
                            {
                                foundMinserted++;
                                continue;
                            }

                            // So does it an external reference: "1 was an external reference.".
                            if (IsExternalReference(entity))
                            {
                                foundXrefs++;
                                continue;
                            }

                            // Keep TOLERANCE, ELLIPSE, SPLINE, RAY, XLINE, HATCH and owner-restricted objects in the
                            // selection so the body writes their dedicated messages after Enter.
                            if (
                                CannotExplodeTypeName(entity) != null
                                || entity is DxfHatch
                                || c.Document.Owners.GetEditRule(entity) != CadEditRule.Free
                            )
                            {
                                kept.Add(handle);
                                continue;
                            }

                            // AutoCAD 2021 rejects non-uniform/negative inserts under EXPLMODE=0 right at Select objects.
                            if (BlockedByExplodeMode(c, entity))
                            {
                                foundNonUniform++;
                                continue;
                            }

                            // AutoCAD 2021 accepts non-explodable (280=0) blocks during selection and reports
                            // "N could not be exploded." after Enter.
                            if (
                                entity is DxfBlockReference blockRef
                                && blockRef.BlockTableRecord != null
                                && !blockRef.BlockTableRecord.Explodable
                            )
                            {
                                kept.Add(handle);
                                continue;
                            }

                            // A block of solids scaled unlike is taken and answered after Enter, as AutoCAD 2021 does.
                            if (cached.ContainsKey(handle) || SolidsHeld(c, entity) != null)
                            {
                                kept.Add(handle);
                                continue;
                            }

                            var localStyles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            IReadOnlyList<DxfEntity> preview = TryExplodePieces(c, entity, localStyles);

                            if (preview == null)
                            {
                                rejected++;
                                continue;
                            }

                            cached[handle] = new KeyValuePair<IReadOnlyList<DxfEntity>, Dictionary<string, string>>(
                                preview,
                                localStyles
                            );
                            kept.Add(handle);
                        }

                        return kept;
                    })
                    .LeavingOutLocked()
                    .WhenFound(found =>
                    {
                        c.ReportLocked(found);

                        if (foundMinserted > 0)
                        {
                            c.Write(
                                CadTexts.Plural(
                                    "cmd.edit.were-minserted",
                                    foundMinserted,
                                    foundMinserted.ToString(CultureInfo.InvariantCulture)
                                )
                            );
                        }

                        if (foundXrefs > 0)
                        {
                            c.Write(
                                CadTexts.Plural(
                                    "cmd.edit.were-external-references",
                                    foundXrefs,
                                    foundXrefs.ToString(CultureInfo.InvariantCulture)
                                )
                            );
                        }

                        if (foundNonUniform > 0)
                        {
                            c.Write(
                                CadTexts.Plural(
                                    "cmd.edit.were-not-uniformly-and-positively-scaled",
                                    foundNonUniform,
                                    foundNonUniform.ToString(CultureInfo.InvariantCulture)
                                )
                            );
                        }

                        if (rejected > 0)
                        {
                            c.Write(
                                CadTexts.Plural(
                                    "cmd.edit.were-not-able-to-be-exploded",
                                    rejected,
                                    rejected.ToString(CultureInfo.InvariantCulture)
                                )
                            );
                        }
                    });
                yield return one ? ask.TakingOne() : ask;

                IReadOnlyList<string> raw = c.Input.Handles ?? Array.Empty<string>();
                chosen = c.Unlocked(raw);
                c.ClearsSelection = true;

                if (chosen.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.edit.none-found"));
                    yield break;
                }
            }

            var parts = new List<KeyValuePair<string, IReadOnlyList<DxfEntity>>>();
            var styles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int refused = 0;
            int couldNotExplode = 0;
            int minserted = 0;
            int xrefs = 0;
            int nonUniform = 0;
            int widePolylines = 0;
            int disassociatedHatches = 0;
            using CadProgressMeter work = c.LongWork(CadTexts.Get("cmd.edit.exploding"));
            work.SetLimit(chosen.Count);

            foreach (string handle in chosen)
            {
                work.ThrowIfCancelled();
                work.MeterProgress();
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                // A MINSERT is not exploded, as AutoCAD 2021's EXPLODE says: "1 was minserted."
                if (entity is DxfMInsertBlock)
                {
                    minserted++;
                    continue;
                }

                if (IsExternalReference(entity))
                {
                    xrefs++;
                    continue;
                }

                // An entity of an owner is not exploded: its owner would take the erase as its own and the pieces be lost.
                if (c.Document.Owners.GetEditRule(entity) != CadEditRule.Free)
                {
                    c.Write(
                        CadTexts.Format(
                            "cmd.edit.this-belongs-to-the-model",
                            entity is DxfDimension
                                ? CadTexts.Get("cmd.common.kind-dimension")
                                : CadOwnerEditGate.Describe(entity)
                        )
                    );
                    continue;
                }

                // EXPLMODE=0 refuses non-uniform or negatively scaled inserts (including pre-selected ones).
                if (BlockedByExplodeMode(c, entity))
                {
                    nonUniform++;
                    continue;
                }

                // A block kept from exploding (Allow exploding cleared, 280=0) is reported after Enter as "N could not be exploded.".
                if (
                    entity is DxfBlockReference insert
                    && insert.BlockTableRecord != null
                    && !insert.BlockTableRecord.Explodable
                )
                {
                    couldNotExplode++;
                    continue;
                }

                // Entities refused by DXF type name after Enter (ELLIPSE, SPLINE, RAY, XLINE, TOLERANCE).
                string cannotName = CannotExplodeTypeName(entity);

                if (cannotName != null)
                {
                    c.Write(CadTexts.Format("cmd.edit.cannot-explode", cannotName));
                    continue;
                }

                if (SolidsHeld(c, entity) != null)
                {
                    IReadOnlyList<DxfEntity> others = TryExplodePieces(c, entity, styles, leavingSolids: true);

                    if (others == null)
                    {
                        c.Write(CadTexts.Get("cmd.edit.cannot-explode-that-block"));
                    }
                    else
                    {
                        refused++;
                        parts.Add(new KeyValuePair<string, IReadOnlyList<DxfEntity>>(handle, others));
                    }

                    continue;
                }

                IReadOnlyList<DxfEntity> pieces = ResolveExplodePieces(
                    c,
                    handle,
                    entity,
                    cached,
                    styles,
                    ref disassociatedHatches
                );

                if (pieces == null)
                {
                    if (entity is DxfHatch)
                    {
                        c.Write(CadTexts.Get("cmd.edit.cannot-explode-hatch"));
                    }
                    else
                    {
                        refused++;
                    }

                    continue;
                }

                if (HasPolylineWidth(entity))
                {
                    widePolylines++;
                }

                parts.Add(new KeyValuePair<string, IReadOnlyList<DxfEntity>>(handle, pieces));
            }

            WriteExplodeRefusals(c, minserted, xrefs, nonUniform, couldNotExplode, refused);

            if (parts.Count == 0)
            {
                yield break;
            }

            ApplyExplodedParts(c, parts, styles, disassociatedHatches, widePolylines);
        }

        /// <summary>Whether an object is an INSERT of an external reference, which EXPLODE and XPLODE leave alone.</summary>
        private static bool IsExternalReference(DxfEntity entity) =>
            entity is DxfBlockReference insert
            && insert.BlockTableRecord != null
            && insert.BlockTableRecord.IsFromExternalReference;

        private static readonly string[] XPlodeOptions =
        {
            "All",
            "Color",
            "LAyer",
            "LType",
            "LWeight",
            "Inherit from parent block", // not translated: keywords
            "Explode",
        };

        /// <summary>
        /// XPLODE: explodes compound objects while controlling colour, layer, linetype, lineweight or parent-block
        /// inheritance, either globally across the selection or individually per object, matching AutoCAD 2021.
        /// </summary>
        private static IEnumerable<CadPrompt> XPlode(CadCommandContext c)
        {
            if (!c.HasPreSelection)
            {
                c.Write(CadTexts.Get("cmd.edit.select-objects-to-xplode"));
            }

            foreach (CadPrompt prompt in c.SelectObjects())
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            var valid = new List<string>(c.Selected.Count);
            var cached = new Dictionary<string, KeyValuePair<IReadOnlyList<DxfEntity>, Dictionary<string, string>>>(
                StringComparer.OrdinalIgnoreCase
            );
            int invalid = 0;

            using (CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.edit.exploding")))
            {
                meter.SetLimit(c.Selected.Count);

                foreach (string handle in c.Selected)
                {
                    meter.ThrowIfCancelled();
                    meter.MeterProgress();
                    DxfEntity entity = c.Document.FindEntity(handle);

                    if (entity == null)
                    {
                        continue;
                    }

                    if (
                        entity is DxfMInsertBlock
                        || IsExternalReference(entity)
                        || entity is DxfTolerance
                        || c.Document.Owners.GetEditRule(entity) != CadEditRule.Free
                    )
                    {
                        invalid++;
                        continue;
                    }

                    // AutoCAD 2021 counts all non-MINSERT block references as valid during selection and checks
                    // 280=0 (non-explodable) and EXPLMODE=0 after the option prompt.
                    if (entity is DxfBlockReference)
                    {
                        valid.Add(handle);
                        continue;
                    }

                    var localStyles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    IReadOnlyList<DxfEntity> preview = TryExplodePieces(c, entity, localStyles);

                    if (preview == null)
                    {
                        invalid++;
                        continue;
                    }

                    cached[handle] = new KeyValuePair<IReadOnlyList<DxfEntity>, Dictionary<string, string>>(
                        preview,
                        localStyles
                    );
                    valid.Add(handle);
                }
            }

            int total = valid.Count + invalid;

            if (total == 0)
            {
                yield break;
            }

            c.Write(
                invalid > 0
                    ? CadTexts.Plural(
                        "cmd.edit.objects-found-invalid",
                        total,
                        invalid.ToString(CultureInfo.InvariantCulture)
                    )
                    : CadTexts.Plural("cmd.edit.objects-found", total)
            );

            if (valid.Count == 0)
            {
                yield break;
            }

            bool individually = false;

            if (valid.Count > 1)
            {
                yield return CadPrompt
                    .ForKeyword(
                        CadTexts.Prompt("cmd.edit.xplode", "Individually/<Globally>", null),
                        Array.Empty<string>(),
                        null
                    )
                    .Hiding("Individually", "Globally");
                individually = c.Input.Is("Individually");
            }

            if (individually)
            {
                foreach (string handle in valid)
                {
                    foreach (CadPrompt prompt in XPlodeBatch(c, new[] { handle }, cached, false))
                    {
                        yield return prompt;
                    }
                }
            }
            else
            {
                foreach (CadPrompt prompt in XPlodeBatch(c, valid, cached, valid.Count > 1))
                {
                    yield return prompt;
                }
            }
        }

        private static IEnumerable<CadPrompt> XPlodeBatch(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            Dictionary<string, KeyValuePair<IReadOnlyList<DxfEntity>, Dictionary<string, string>>> cached,
            bool plural
        )
        {
            yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), XPlodeOptions, "Explode");

            string option = c.Input.Kind == CadInputKind.Keyword ? c.Input.Text : "Explode";
            DxfColor chosenColor = null;
            string chosenLinetype = null;
            DxfLineWeight? chosenWeight = null;
            string chosenLayer = null;
            bool inherit = string.Equals(option, "Inherit from parent block", StringComparison.OrdinalIgnoreCase);

            if (
                string.Equals(option, "All", StringComparison.OrdinalIgnoreCase)
                || string.Equals(option, "Color", StringComparison.OrdinalIgnoreCase)
            )
            {
                foreach (CadPrompt prompt in AskXPlodeColor(c, v => chosenColor = v))
                {
                    yield return prompt;
                }

                if (chosenColor == null)
                {
                    yield break;
                }
            }

            if (
                string.Equals(option, "All", StringComparison.OrdinalIgnoreCase)
                || string.Equals(option, "LType", StringComparison.OrdinalIgnoreCase)
            )
            {
                foreach (CadPrompt prompt in AskXPlodeLinetype(c, v => chosenLinetype = v))
                {
                    yield return prompt;
                }

                if (chosenLinetype == null)
                {
                    yield break;
                }
            }

            if (
                string.Equals(option, "All", StringComparison.OrdinalIgnoreCase)
                || string.Equals(option, "LWeight", StringComparison.OrdinalIgnoreCase)
            )
            {
                foreach (CadPrompt prompt in AskXPlodeLineweight(c, v => chosenWeight = v))
                {
                    yield return prompt;
                }

                if (!chosenWeight.HasValue)
                {
                    yield break;
                }
            }

            if (
                string.Equals(option, "All", StringComparison.OrdinalIgnoreCase)
                || string.Equals(option, "LAyer", StringComparison.OrdinalIgnoreCase)
            )
            {
                foreach (CadPrompt prompt in AskXPlodeLayer(c, v => chosenLayer = v))
                {
                    yield return prompt;
                }

                if (chosenLayer == null)
                {
                    yield break;
                }
            }

            var parts = new List<KeyValuePair<string, IReadOnlyList<DxfEntity>>>();
            var styles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int disassociatedHatches = 0;
            int nonUniformBlocked = 0;
            int refused = 0;

            void ApplyXPlodeProperties(DxfEntity source, IReadOnlyList<DxfEntity> pieces)
            {
                DxfBlockReference parent = source as DxfBlockReference;

                foreach (DxfEntity piece in pieces)
                {
                    if (inherit && parent != null)
                    {
                        if (string.Equals(piece.Layer, "0", StringComparison.OrdinalIgnoreCase))
                        {
                            piece.Layer = parent.Layer;
                        }

                        if (piece.Color.IsByBlock)
                        {
                            piece.Color = parent.Color;
                        }
                    }

                    if (chosenColor != null)
                    {
                        piece.Color = chosenColor;
                    }

                    if (chosenLinetype != null)
                    {
                        piece.Linetype = chosenLinetype;
                    }

                    if (chosenWeight.HasValue)
                    {
                        piece.LineWeight = chosenWeight.Value;
                    }

                    if (chosenLayer != null)
                    {
                        piece.Layer = chosenLayer;
                    }
                }
            }

            using CadProgressMeter work = c.LongWork(CadTexts.Get("cmd.edit.exploding"));
            work.SetLimit(handles.Count);

            foreach (string handle in handles)
            {
                work.ThrowIfCancelled();
                work.MeterProgress();
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                if (
                    entity is DxfBlockReference blockRef
                    && blockRef.BlockTableRecord != null
                    && !blockRef.BlockTableRecord.Explodable
                )
                {
                    c.Write(CadTexts.Get("cmd.edit.cannot-explode-that-block"));
                    continue;
                }

                if (BlockedByExplodeMode(c, entity))
                {
                    nonUniformBlocked++;
                    continue;
                }

                IReadOnlyList<DxfEntity> pieces;

                // A block of solids scaled unlike is answered as EXPLODE answers it.
                if (SolidsHeld(c, entity) != null)
                {
                    pieces = TryExplodePieces(c, entity, styles, leavingSolids: true);

                    if (pieces == null)
                    {
                        c.Write(CadTexts.Get("cmd.edit.cannot-explode-that-block"));
                        continue;
                    }

                    refused++;
                }
                else
                {
                    pieces = ResolveExplodePieces(c, handle, entity, cached, styles, ref disassociatedHatches);
                }

                if (pieces == null)
                {
                    continue;
                }

                ApplyXPlodeProperties(entity, pieces);
                parts.Add(new KeyValuePair<string, IReadOnlyList<DxfEntity>>(handle, pieces));
            }

            WriteExplodeRefusals(c, 0, 0, 0, 0, refused);

            if (parts.Count > 0)
            {
                // The INSERT that keeps the solids of a block is given what the pieces are, as AutoCAD 2021 gives it.
                CadEditResult applied = ApplyExplodedParts(
                    c,
                    parts,
                    styles,
                    disassociatedHatches,
                    dressSolidsLeft: (source, left) => ApplyXPlodeProperties(source, new[] { left })
                );

                if (applied.Succeeded)
                {
                    // One object or several: the form of the count, which is not itself written.
                    int exploded = plural ? 2 : 1;

                    if (string.Equals(option, "All", StringComparison.OrdinalIgnoreCase))
                    {
                        c.Write(
                            CadTexts.Plural(
                                "cmd.edit.exploded-with-color-linetype-and-layer",
                                exploded,
                                XPlodeColorSummary(chosenColor),
                                chosenLinetype,
                                chosenLayer
                            )
                        );
                    }
                    else if (string.Equals(option, "Color", StringComparison.OrdinalIgnoreCase))
                    {
                        c.Write(
                            CadTexts.Plural("cmd.edit.exploded-with-color", exploded, XPlodeColorSummary(chosenColor))
                        );
                    }
                    else if (string.Equals(option, "LAyer", StringComparison.OrdinalIgnoreCase))
                    {
                        c.Write(CadTexts.Plural("cmd.edit.exploded-onto-layer", exploded, chosenLayer));
                    }
                    else if (string.Equals(option, "LType", StringComparison.OrdinalIgnoreCase))
                    {
                        c.Write(CadTexts.Plural("cmd.edit.exploded-with-linetype", exploded, chosenLinetype));
                    }
                    else if (string.Equals(option, "LWeight", StringComparison.OrdinalIgnoreCase))
                    {
                        c.Write(
                            CadTexts.Plural(
                                "cmd.edit.exploded-with-lineweight",
                                exploded,
                                XPlodeWeightSummary(chosenWeight.Value)
                            )
                        );
                    }
                    else
                    {
                        c.Write(CadTexts.Plural("cmd.edit.exploded", exploded));
                    }
                }
            }

            // Under EXPLMODE=0, AutoCAD 2021 writes "The object is not uniformly and positively scaled.",
            // "None found.", and loops at "Select object:" once per blocked insert until Enter without exploding picks
            // (measured in accoreconsole 03 R1, 05 F1b, 08 F1a and 09-round3). Known parked difference: when two or
            // more non-uniform inserts are selected with nothing exploded (09-round3), AutoCAD also prints
            // "Objects exploded." before the second loop, which OpenCAD2D omits.
            for (int i = 0; i < nonUniformBlocked; i++)
            {
                c.Write(CadTexts.Get("cmd.edit.the-object-is-not-uniformly-and"));
                c.Write(CadTexts.Get("cmd.edit.none-found"));

                while (true)
                {
                    yield return CadPrompt
                        .ForEntity(CadTexts.Get("cmd.common.select-object"))
                        .MissingWith(CadTexts.Get("cmd.edit.none-found"));

                    if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles == null || c.Input.Handles.Count == 0)
                    {
                        break;
                    }

                    DxfEntity picked = c.Document.FindEntity(c.Input.Handles[0]);

                    if (picked != null && BlockedByExplodeMode(c, picked))
                    {
                        c.Write(CadTexts.Get("cmd.edit.the-object-is-not-uniformly-and"));
                    }

                    c.Write(CadTexts.Get("cmd.edit.none-found"));
                }
            }
        }

        private static IEnumerable<CadPrompt> AskXPlodeColor(CadCommandContext c, Action<DxfColor> got)
        {
            DxfColor current = c.Database.CurrentColor;

            while (true)
            {
                yield return CadPrompt.ForKeywordOrText(
                    CadTexts.Get("cmd.edit.new-color"),
                    new[] { "Truecolor", "COlorbook" },
                    ColorOffered(current)
                );

                if (c.Input.Is("COlorbook"))
                {
                    while (true)
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.edit.enter-color-book-name"));

                        if (c.Input.Kind != CadInputKind.Text || string.IsNullOrWhiteSpace(c.Input.Text))
                        {
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.edit.color-book-not-found"));
                    }

                    continue;
                }

                string typed;
                bool expectRgb = false;

                if (c.Input.Is("Truecolor"))
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.edit.red-green-blue"));
                    typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : null;
                    expectRgb = true;
                }
                else if (c.Input.Kind == CadInputKind.None)
                {
                    got(current);
                    yield break;
                }
                else
                {
                    typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : null;
                }

                if (string.IsNullOrEmpty(typed))
                {
                    if (expectRgb)
                    {
                        continue;
                    }

                    got(current);
                    yield break;
                }

                if (CadPropertyEditor.ParseColor(typed, out DxfColor parsed) != null || (expectRgb != parsed.IsByColor))
                {
                    c.Write(CadTexts.Get("cmd.common.color-number-required"));
                    continue;
                }

                got(parsed);
                yield break;
            }
        }

        private static IEnumerable<CadPrompt> AskXPlodeLinetype(CadCommandContext c, Action<string> got)
        {
            DxfDatabase db = c.Database;
            string current = db.Celtype;

            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.edit.enter-new-linetype-name-for-exploded"), current)
                    .WithSpaceBeforeColon();
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : current;

                if (string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase))
                {
                    got("ByLayer");
                    yield break;
                }

                if (string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase))
                {
                    got("ByBlock");
                    yield break;
                }

                if (typed.Length > 0 && CadLinetypes.CanBeGiven(db, typed))
                {
                    got(db.LinetypeTable[typed].Name);
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.common.invalid-linetype-name"));
            }
        }

        private static IEnumerable<CadPrompt> AskXPlodeLineweight(CadCommandContext c, Action<DxfLineWeight> got)
        {
            DxfLineWeight current = c.Database.Celweight;

            while (true)
            {
                CadPrompt weightPrompt =
                    current == DxfLineWeight.ByLayer
                        ? CadPrompt.ForString(CadTexts.Get("cmd.edit.enter-new-lineweight"), "ByLayer")
                    : current == DxfLineWeight.ByBlock
                        ? CadPrompt.ForString(CadTexts.Get("cmd.edit.enter-new-lineweight"), "ByBlock")
                    : CadPrompt.ForString(CadTexts.Get("cmd.edit.enter-new-lineweight")).ShowingEmptyDefault();
                yield return weightPrompt;
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().TrimStart('_') : null;

                if (string.IsNullOrEmpty(typed))
                {
                    got(current);
                    yield break;
                }

                if (ChangeWeight(c, typed, out DxfLineWeight parsed))
                {
                    got(parsed);
                    yield break;
                }
            }
        }

        private static IEnumerable<CadPrompt> AskXPlodeLayer(CadCommandContext c, Action<string> got)
        {
            DxfDatabase db = c.Database;
            string current = db.Clayer;

            while (true)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.edit.enter-new-layer-name-for-exploded"), current);
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : current;

                if (typed.Length > 0 && db.LayerTable.Has(typed))
                {
                    got(db.LayerTable[typed].Name);
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.common.invalid-layer-name"));
            }
        }

        private static string XPlodeColorSummary(DxfColor color)
        {
            string name = CadPropertyEditor.ColorName(color);

            if (color.IsByLayer || color.IsByBlock)
            {
                return name.ToUpperInvariant();
            }

            if (color.IsByAci && color.ColorIndex >= 1 && color.ColorIndex <= 7)
            {
                return name.ToLowerInvariant();
            }

            return name;
        }

        private static string XPlodeWeightSummary(DxfLineWeight weight)
        {
            switch (weight)
            {
                case DxfLineWeight.ByLayer:
                    return "ByLayer";
                case DxfLineWeight.ByBlock:
                    return "ByBlock";
                case DxfLineWeight.ByLineWeightDefault:
                    return "Default";
                default:
                    return ((int)weight / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>The key of MATCHMODE in <see cref="CadCommandSession.Remembered"/>.</summary>
        internal const string MatchModeKey = "matchmode";

        /// <summary>The bits of MATCHMODE: 262143 (all 18 AutoCAD bits set) until changed.</summary>
        internal static int MatchMode(CadCommandSession session) =>
            (int)Kept(session, MatchModeKey, CadPropertyMatcher.AllMode);

        private static IEnumerable<CadPrompt> MatchProperties(CadCommandContext c)
        {
            string source;

            if (c.PreSelected.Count == 1)
            {
                source = c.PreSelected[0];
                c.ClearsSelection = true;
            }
            else
            {
                if (c.PreSelected.Count > 1)
                {
                    c.Write(CadTexts.Get("cmd.edit.only-one-entity-can-be-selected"));
                }

                c.ClearsSelection = c.PreSelected.Count > 0;
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.edit.select-source-object"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                source = c.Input.Handles[0];
            }

            c.Write(CadPropertyMatcher.ActiveSettingsLine(MatchMode(c.Session)));

            while (true)
            {
                yield return CadPrompt
                    .ForSelection(CadTexts.Get("cmd.edit.select-destination-object-s"), new[] { "Settings" })
                    .WhenFound(found => ApplyMatchTargets(c, source, found));

                if (!c.Input.Is("Settings"))
                {
                    yield break;
                }

                // The window's Property Settings dialog, given the source's handle to show its values, sets the session's
                // choice; the command goes on with it.
                if (!c.Session.Request("MATCHPROP", c.Document, source))
                {
                    c.Write(CadTexts.Get("cmd.edit.the-property-settings-dialog-is-shown"));
                }

                c.Write(CadPropertyMatcher.ActiveSettingsLine(MatchMode(c.Session)));
            }
        }

        private static void ApplyMatchTargets(CadCommandContext c, string source, IReadOnlyList<string> found)
        {
            List<string> candidates = found
                .Where(h => !string.Equals(h, source, StringComparison.OrdinalIgnoreCase))
                .ToList();
            IReadOnlyList<string> targets = c.Unlocked(candidates, out int locked, quiet: true);

            for (int i = 0; i < locked; i++)
            {
                c.Write(CadTexts.Get("cmd.edit.destination-object-on-a-locked-layer"));
            }

            if (targets.Count == 0)
            {
                return;
            }

            var planned = new List<CadEditRecord>(targets.Count);
            // Esc stops it at any object: the one edit takes itself back.
            using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.edit.matching-properties"));

            foreach (string handle in targets)
            {
                meter.ThrowIfCancelled();
                planned.Add(
                    new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Match properties", null, source) // not translated: the name of an edit, read by programs
                );
            }

            CadMatchProperties which = c.Session.MatchProperties;
            CadEditResult result = c.Apply(planned, s =>
            {
                DxfEntity from = s.Document.FindEntity(source);
                var shares = new CadPictureShares(s.Database);

                foreach (string handle in targets)
                {
                    meter.ThrowIfCancelled();

                    if (s.IsHandled(handle))
                    {
                        continue;
                    }

                    DxfEntity target = s.Document.FindEntity(handle);
                    string before = StartKey(target);
                    CadPropertyMatcher.Apply(s.Database, from, target, which, shares);

                    // AutoCAD 2021 fits an aligned or fitted TEXT to its two points again after it has taken the source's
                    // height and width factor: a TEXT 5 high of the width factor 0.5 matched onto an aligned one gives it the
                    // width factor and twice its height.
                    RefitOrRealignIfDriven(s.Document, target, before);
                }
            });

            if (!result.Succeeded)
            {
                meter.Token.ThrowIfCancellationRequested();
            }
        }

        private static IEnumerable<CadPrompt> Layer(CadCommandContext c)
        {
            if (c.Session.Request("LAYER"))
            {
                yield break;
            }

            foreach (CadPrompt prompt in LayerTyped(c))
            {
                yield return prompt;
            }
        }

        private static IEnumerable<CadPrompt> LayerClose(CadCommandContext c)
        {
            if (!c.Session.Request("LAYERCLOSE"))
            {
                c.Write(CadTexts.Get("cmd.edit.the-layer-properties-manager-is-a"));
            }

            yield break;
        }

        /// <summary>
        /// -LAYER: AutoCAD's options on the command line, stAte among them, until Enter; Make, Set, Rename, Color, Ltype and
        /// LWeight are asked as <see cref="LayerOption"/> asks them, and ?, MATerial, rEconcile and Xref, which AutoCAD lists and
        /// the presenter does not do, say so. A layer of an external reference
        /// (<c>grid|WALL</c>) is switched on and off, given a transparency, plotted or not, frozen, thawed, locked, unlocked
        /// and described, as AutoCAD 2021's -LAYER does, and Set refuses it in AutoCAD 2021's words: "Invalid layer name.".
        /// TRansparency and Plot ask their value first and offer the current layer, as AutoCAD 2021 asks "Enter transparency
        /// value (0-90):", then "Enter name list of layer(s) for transparency 50% &lt;0&gt;:".
        /// PStyle, offered where the drawing has named plot styles only, asks "Enter Plot Style Name or [?]" (a name the drawing's plot style
        /// names do not hold is "Unknown plot style."), then the layers.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerTyped(CadCommandContext c)
        {
            bool announce = true;
            bool again = true;

            while (again)
            {
                again = false;

                foreach (CadPrompt prompt in LayerAskingOptions(c, announce))
                {
                    announce = false;

                    // After its option, every prompt of -LAYER takes Esc back to the option prompt, as AutoCAD 2021 does.
                    yield return prompt.Message == LayerOptionMessage ? prompt : prompt.ReturningOnEscape();

                    if (c.Input.IsEscape)
                    {
                        again = true;
                        break;
                    }
                }
            }
        }

        private static readonly string LayerOptionMessage = CadTexts.Get("cmd.common.enter-an-option");

        /// <summary>The loop of -LAYER's options, announcing the current layer where <paramref name="announce"/> is true; it asks again when Esc ended it.</summary>
        private static IEnumerable<CadPrompt> LayerAskingOptions(CadCommandContext c, bool announce)
        {
            var optionList = new List<string>
            {
                "?",
                "Make",
                "Set",
                "New",
                "Rename",
                "ON",
                "OFF",
                "Color",
                "Ltype",
                "LWeight",
                "TRansparency",
                "MATerial",
                "Plot",
                "Freeze",
                "Thaw",
                "LOck",
                "Unlock",
                "stAte",
                "Description",
                "rEconcile",
                "Xref",
            };

            // PStyle is offered only where the drawing has named plot styles, as AutoCAD 2021 offers it.
            if (!c.Database.PlotStyleMode)
            {
                optionList.Insert(optionList.IndexOf("Plot") + 1, "PStyle");
            }

            string[] options = optionList.ToArray();
            if (announce)
            {
                c.Write(CadTexts.Format("cmd.edit.current-layer", c.Database.Clayer));
            }

            while (true)
            {
                yield return CadPrompt.ForKeyword(LayerOptionMessage, options);

                if (c.Input.IsNone)
                {
                    yield break;
                }

                string option = c.Input.Text;
                string ask;

                if (option == "stAte")
                {
                    foreach (CadPrompt prompt in LayerStateTyped(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (LayerOptionAsked(option))
                {
                    foreach (CadPrompt prompt in LayerOption(c, option))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                int percent = 0;
                bool plotted = true;
                string description = null;
                string plotStyle = null;

                if (option == "TRansparency")
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForInteger(CadTexts.Get("cmd.edit.enter-transparency-value-0-90"))
                            .Refusing(CadTexts.Get("error.edit.requires-an-integer-between-0-and"));

                        if (
                            c.Input.Kind != CadInputKind.Number
                            || (
                                c.Input.Number >= 0
                                && c.Input.Number <= 90
                                && c.Input.Number == Math.Floor(c.Input.Number)
                            )
                        )
                        {
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.edit.requires-an-integer-between-0-and"));
                    }

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        continue;
                    }

                    percent = (int)c.Input.Number;
                }
                else if (option == "Plot")
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.edit.enter-a-plotting-preference"),
                        new[] { "Plot", "No plot" },
                        "Plot"
                    );
                    plotted = !c.Input.Is("No plot");
                }
                else if (option == "PStyle")
                {
                    while (true)
                    {
                        yield return CadPrompt
                            .ForString(CadTexts.Prompt("cmd.edit.enter-plot-style-name-or", "[?]", null), "Normal")
                            .AllowingSpaces();

                        // Enter at the name goes back to the options, as AutoCAD 2021 does.
                        if (c.Input.Kind != CadInputKind.Text)
                        {
                            break;
                        }

                        string wanted = c.Input.Text.Trim().Trim('"');

                        if (wanted == "?")
                        {
                            WritePlotStyleNames(c);
                            continue;
                        }

                        plotStyle = FindNamedPlotStyle(c, wanted);

                        if (plotStyle != null)
                        {
                            break;
                        }

                        c.Write(CadTexts.Get("cmd.common.unknown-plot-style"));
                    }

                    if (plotStyle == null)
                    {
                        continue;
                    }
                }
                else if (option == "Description")
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.edit.enter-layer-description")).AllowingSpaces();

                    if (c.Input.Kind != CadInputKind.Text && !c.Input.IsNone)
                    {
                        continue;
                    }

                    description = c.Input.Kind == CadInputKind.Text ? c.Input.Text : string.Empty;
                }

                string current = null;

                // Freeze, OFF, LOck and Unlock take the layers of objects selected where Enter is given instead of names, as AutoCAD 2021 offers.
                bool selectable = option == "OFF" || option == "Freeze" || option == "LOck" || option == "Unlock";

                switch (option)
                {
                    case "New":
                        ask = CadTexts.Get("cmd.edit.enter-name-list-for-new-layer");
                        break;
                    case "ON":
                        ask = CadTexts.Get("cmd.edit.enter-name-list-of-layer-s");
                        break;
                    case "OFF":
                        ask = CadTexts.Get("cmd.edit.enter-name-list-of-layer-s-2");
                        break;
                    case "TRansparency":
                        ask = CadTexts.Format(
                            "cmd.edit.enter-name-list-of-layer-s-3",
                            percent.ToString(CultureInfo.InvariantCulture)
                        );
                        current = c.Database.Clayer;
                        break;
                    case "Plot":
                        ask = CadTexts.Get("cmd.edit.enter-layer-name-s-for-this");
                        current = c.Database.Clayer;
                        break;
                    case "Freeze":
                        ask = CadTexts.Get("cmd.edit.enter-name-list-of-layer-s-4");
                        break;
                    case "Thaw":
                        ask = CadTexts.Get("cmd.edit.enter-name-list-of-layer-s-5");
                        break;
                    case "LOck":
                        ask = CadTexts.Get("cmd.edit.enter-name-list-of-layer-s-6");
                        break;
                    case "PStyle":
                        ask = CadTexts.Format("cmd.edit.enter-name-list-of-layer-s-7", plotStyle);
                        current = c.Database.Clayer;
                        break;
                    case "Description":
                        ask = CadTexts.Join(
                            CadTexts.Prompt("cmd.edit.enter-name-list-of-layer-s-8", null, "<select objects>"),
                            " "
                        );
                        current = "*";
                        break;
                    default:
                        ask = CadTexts.Get("cmd.edit.enter-name-list-of-layer-s-9");
                        break;
                }

                yield return CadPrompt.ForString(
                    selectable ? CadTexts.Prompt("cmd.edit.or", null, "<select objects>", ask) : ask,
                    current
                );
                string names =
                    c.Input.Kind == CadInputKind.Text ? c.Input.Text
                    : c.Input.IsNone ? (option == "Description" ? current : EscapedLayerName(current))
                    : null;

                if (selectable && c.Input.IsNone)
                {
                    yield return CadPrompt.ForSelection();

                    if (c.Input.Kind == CadInputKind.Selection && c.Input.Handles.Count > 0)
                    {
                        // The layers of the objects, each once, as names with their back quotes: a name is not a pattern here.
                        names = string.Join(
                            ",",
                            c.Input.Handles.Select(h => c.Document.FindEntity(h)?.Layer)
                                .Where(l => l != null)
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .Select(EscapedLayerName)
                        );
                    }
                }

                if (names == null)
                {
                    continue;
                }

                c.OpenUndoStep();
                List<string> listed = LayerNameList(c.Database, names, option != "New");

                if (option == "PStyle" && listed.Count > 0)
                {
                    CadEditResult added = AddPlotStyle(c, plotStyle);

                    if (added != null && !added.Succeeded)
                    {
                        c.Write(added.Message);
                        continue;
                    }
                }

                if (listed.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.edit.no-matching-layer-names-found"));
                    continue;
                }

                // OFF of the current layer asks first, with no colon, and leaves it on for N or Enter, as AutoCAD 2021 asks it by
                // name and for a layer taken from objects alike (l2p pe).
                string clayer = c.Database.Clayer;

                if (
                    option == "OFF"
                    && listed.Exists(n => string.Equals(n, clayer, StringComparison.OrdinalIgnoreCase))
                    && !ExpertAtLeast(c, 1)
                )
                {
                    yield return ConfirmYesNo(
                        CadTexts.Format("cmd.edit.really-want-layer-the-current-layer", clayer),
                        "N"
                    );

                    if (!c.Input.Is("Yes"))
                    {
                        listed.RemoveAll(n => string.Equals(n, clayer, StringComparison.OrdinalIgnoreCase));
                    }
                }

                if (
                    option == "Description"
                    && listed.Exists(n =>
                        c.Database.LayerTable.Has(n) && !string.IsNullOrEmpty(c.Database.LayerTable[n].Description)
                    )
                )
                {
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.edit.replace-existing-description-s"),
                        new[] { "Yes", "No" },
                        "N"
                    );

                    if (!c.Input.Is("Yes"))
                    {
                        listed.Clear();
                    }
                }

                // ON, OFF, Freeze, Thaw, LOck and Unlock change the layers in one edit, so that the window is told once and not once
                // for each layer; the current layer asked to be frozen is left to the loop below, which says why it cannot be.
                if (
                    option == "ON"
                    || option == "OFF"
                    || option == "Freeze"
                    || option == "Thaw"
                    || option == "LOck"
                    || option == "Unlock"
                )
                {
                    List<string> alone =
                        option == "Freeze"
                            ? listed.FindAll(n =>
                                string.Equals(n, c.Database.Clayer, StringComparison.OrdinalIgnoreCase)
                            )
                            : new List<string>();
                    List<string> together = listed.FindAll(n => !alone.Contains(n));
                    CadEditResult all =
                        option == "ON" ? CadLayerEditor.SetOn(c.Document, together, true)
                        : option == "OFF" ? CadLayerEditor.SetOn(c.Document, together, false)
                        : option == "Freeze" ? CadLayerEditor.SetFrozen(c.Document, together, true)
                        : option == "Thaw" ? CadLayerEditor.SetFrozen(c.Document, together, false)
                        : CadLayerEditor.SetLocked(c.Document, together, option == "LOck");

                    if (!all.Succeeded)
                    {
                        c.Write(all.Message);
                    }

                    listed = alone;
                }

                foreach (string name in listed)
                {
                    CadEditResult result;

                    switch (option)
                    {
                        case "New":
                            result = CadLayerEditor.Add(c.Document, name);
                            break;
                        case "ON":
                            result = CadLayerEditor.SetOn(c.Document, name, true);
                            break;
                        case "OFF":
                            result = CadLayerEditor.SetOn(c.Document, name, false);
                            break;
                        case "Freeze":
                            result = CadLayerEditor.SetFrozen(c.Document, name, true);
                            break;
                        case "Thaw":
                            result = CadLayerEditor.SetFrozen(c.Document, name, false);
                            break;
                        case "LOck":
                            result = CadLayerEditor.SetLocked(c.Document, name, true);
                            break;
                        case "TRansparency":
                            result = CadLayerEditor.SetTransparency(c.Document, name, percent);
                            break;
                        case "Plot":
                            result = CadLayerEditor.SetPlottable(c.Document, name, plotted);
                            break;
                        case "PStyle":
                            result = CadLayerEditor.SetPlotStyle(c.Document, name, plotStyle);
                            break;
                        case "Description":
                            result = CadLayerEditor.SetDescription(c.Document, name, description);
                            break;
                        default:
                            result = CadLayerEditor.SetLocked(c.Document, name, false);
                            break;
                    }

                    if (!result.Succeeded)
                    {
                        c.Write(result.Message);
                    }
                }
            }
        }

        /// <summary>
        /// The layers a -LAYER name list stands for, as AutoCAD reads it: split at commas, each name is a wild-card pattern
        /// (<c>*</c>, <c>?</c>, <c>#</c>, <c>@</c>, <c>.</c>, <c>~</c>, <c>[</c>, a back quote before a character making it itself),
        /// in any case, matched against every layer in the order of the table, so that <c>Pl`#1`.b`@`[2]`~</c> is the layer
        /// <c>Pl#1.b@[2]~</c> and Thaw <c>*</c> thaws them all; a name that matches no layer gives none, and that layer typed as it
        /// is, <c>Pl#1.b@[2]~</c>, is a pattern that matches nothing. The names of -LAYER New (<paramref name="wildcards"/> false)
        /// are taken as typed.
        /// </summary>
        private static List<string> LayerNameList(DxfDatabase database, string names, bool wildcards)
        {
            var list = new List<string>();

            foreach (string piece in names.Split(','))
            {
                string name = piece.Trim();

                if (name.Length == 0)
                {
                    continue;
                }

                if (!wildcards)
                {
                    list.Add(name);
                    continue;
                }

                foreach (DxfLayerTableRecord layer in database.LayerTable)
                {
                    if (
                        Lisp.LispInterpreter.WildcardMatch(layer.Name.ToUpperInvariant(), name.ToUpperInvariant())
                        && !list.Contains(layer.Name)
                    )
                    {
                        list.Add(layer.Name);
                    }
                }
            }

            return list;
        }

        /// <summary>
        /// A layer name as a pattern that matches it alone: a back quote before each character a pattern gives a meaning, for the
        /// layer a prompt offers as its default (<c>Pl#1.b@[2]~</c> becomes <c>Pl`#1`.b`@`[2]`~</c>); null stays null.
        /// </summary>
        private static string EscapedLayerName(string name)
        {
            if (name == null)
            {
                return null;
            }

            var escaped = new System.Text.StringBuilder();

            foreach (char ch in name)
            {
                if ("*?#@.~[]`,".IndexOf(ch) >= 0)
                {
                    escaped.Append('`');
                }

                escaped.Append(ch);
            }

            return escaped.ToString();
        }

        /// <summary>A confirmation prompt with hidden Yes and No keywords, no colon, and AutoCAD's "Yes or No, please." refusal.</summary>
        private static CadPrompt ConfirmYesNo(string question, string defaultAnswer) =>
            CadPrompt
                .ForKeyword(question, Array.Empty<string>(), defaultAnswer)
                .Hiding("Yes", "No")
                .WithoutColon()
                .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

        /// <summary>"Current settings: Auto = On, Control = All, Combine = No, Layer = No", written by UNDO before it asks (Yes and Yes once UNDO Control Combine and Layer have been set).</summary>
        private static string UndoSettings(CadDocument document) =>
            CadTexts.Format(
                "cmd.edit.current-settings-undo",
                document.UndoAuto ? "On" : "Off",
                document.UndoControl,
                document.UndoCombine ? "Yes" : "No",
                document.UndoLayer ? "Yes" : "No"
            );

        /// <summary>
        /// UNDO's Control option: "Enter an UNDO control option [All/None/One/Combine/Layer] &lt;All&gt;:", All keeping every
        /// step, None turning U off and One keeping the last step alone; Combine and Layer ask "Combine zoom and pan
        /// operations? [Yes/No] &lt;Yes&gt;:" and "Combine layer dialog operations? [Yes/No] &lt;Yes&gt;:", Enter being Yes.
        /// Text that names none is "Invalid option keyword." and the prompt again, as it is for Yes and No "Yes or No, please."
        /// </summary>
        private static IEnumerable<CadPrompt> UndoControlOption(CadCommandContext c)
        {
            CadDocument document = c.Document;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.edit.enter-an-undo-control-option"),
                new[] { "All", "None", "One", "Combine", "Layer" },
                "All"
            );

            if (c.Input.Is("Combine") || c.Input.Is("Layer"))
            {
                bool combine = c.Input.Is("Combine");
                yield return CadPrompt
                    .ForKeyword(
                        combine
                            ? CadTexts.Get("cmd.edit.combine-zoom-and-pan-operations")
                            : CadTexts.Get("cmd.edit.combine-layer-dialog-operations"),
                        new[] { "Yes", "No" },
                        "Yes"
                    )
                    .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                if (combine)
                {
                    document.UndoCombine = c.Input.Is("Yes");
                }
                else
                {
                    document.UndoLayer = c.Input.Is("Yes");
                }
            }
            else if (c.Input.Is("All") || c.Input.Is("None") || c.Input.Is("One"))
            {
                document.SetUndoControl(
                    c.Input.Is("None") ? CadUndoControl.None
                    : c.Input.Is("One") ? CadUndoControl.One
                    : CadUndoControl.All
                );
                c.Session.RaiseUndoControl(document.UndoControl);
            }
        }

        private static IEnumerable<CadPrompt> Undo(CadCommandContext c)
        {
            string refused = CadTexts.Get("cmd.edit.requires-an-integer-between-1-and");
            c.Write(UndoSettings(c.Document));

            // With UNDO turned off the Control option is all there is to ask, as AutoCAD 2021 has it.
            if (c.Document.UndoControl == CadUndoControl.None)
            {
                foreach (CadPrompt prompt in UndoControlOption(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            // With Control One U takes back the last command and nothing before it: only that number or Control is asked.
            bool single = c.Document.UndoControl == CadUndoControl.One;

            // A number below 1 or past 32767, as well as text and 2.5, is refused and asked again, as AutoCAD 2021 refuses it.
            while (true)
            {
                yield return single
                    ? CadPrompt
                        .ForInteger(CadTexts.Get("cmd.common.enter-an-option"), new[] { "Control" }, "1")
                        .WithoutOr()
                        .Refusing(CadTexts.Get("error.edit.requires-an-integer-value-1-or"))
                    : CadPrompt
                        .ForInteger(
                            CadTexts.Get("cmd.edit.enter-the-number-of-operations-to"),
                            new[] { "Auto", "Control", "BEgin", "End", "Mark", "Back" },
                            "1"
                        )
                        .Refusing(refused);

                if (
                    c.Input.Kind != CadInputKind.Number
                    || (single ? c.Input.Number == 1.0 : c.Input.Number >= 1.0 && c.Input.Number <= 32767.0)
                )
                {
                    break;
                }

                c.Write(single ? CadTexts.Get("cmd.edit.requires-an-integer-value-1-or") : refused);
            }

            // Every option of UNDO, as U, REDO and MREDO, lets go of the objects selected before it (AutoCAD 2021). A program's
            // BEgin and End group the lines it types itself: the user's selection is not the program's to drop.
            if (!(c.Session.IsProgramFeeding && (c.Input.Is("BEgin") || c.Input.Is("End"))))
            {
                c.Document.Selection.Clear();
            }

            if (c.Input.Is("Control"))
            {
                c.Session.CloseGroup();
                foreach (CadPrompt prompt in UndoControlOption(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (c.Input.Is("Auto"))
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.edit.enter-undo-auto-mode"),
                    new[] { "ON", "OFF" },
                    c.Document.UndoAuto ? "On" : "Off"
                );
                c.Document.UndoAuto = c.Input.Is("ON");
                c.Session.RaiseUndoAuto(c.Document.UndoAuto);
                yield break;
            }

            if (c.Input.Is("BEgin"))
            {
                c.Session.CloseGroup();
                c.Session.RaiseUndoOption("Begin");
                c.Document.BeginUndoGroup();
                yield break;
            }

            if (c.Input.Is("End"))
            {
                c.Session.CloseGroup();
                c.Session.RaiseUndoOption("End");
                c.Document.EndUndoGroup(stepWhereEmpty: true);
                yield break;
            }

            if (c.Input.Is("Mark"))
            {
                c.Session.CloseGroup();
                c.Session.RaiseUndoOption("Mark");

                // A mark set while a form's group is open goes with the group (AutoCAD 2021: U and UNDO pass it).
                if (!c.Document.IsGroupLeftOpen)
                {
                    c.Document.MarkUndo();
                }

                yield break;
            }

            if (c.Input.Is("Back"))
            {
                c.Session.RaiseUndoOption("Back");
                // In a group still open UNDO Back goes to a mark of the group or to its start, and asks nothing.
                bool grouped = c.Document.IsUndoGroupOpen;
                bool marked = c.Document.PeekUndoMark(out int mark) && (!grouped || c.Document.HasGroupUndoMark);

                if (!marked && !grouped && !c.Document.IsGroupLeftOpen)
                {
                    yield return ConfirmYesNo(CadTexts.Get("cmd.edit.this-will-undo-everything-ok"), "Y");

                    if (!c.Input.Is("Yes"))
                    {
                        yield break;
                    }
                }

                UndoBack(c, marked ? mark : 0, marked);
                yield break;
            }

            UndoSteps(c, c.Input.Kind == CadInputKind.Number ? (int)c.Input.Number : 1);
        }

        /// <summary>UNDO Back: the steps taken back down to the latest mark UNDO Mark set, which is used up, and "Mark encountered"; all of them where no mark is left, and "Everything has been undone" once, then "Nothing to undo", as U says it.</summary>
        private static void UndoBack(CadCommandContext c, int mark, bool marked)
        {
            c.Session.CancelGroup();
            var names = new List<string>();
            int ops = 0;

            bool tookBase = false;
            bool leftOpen = false;

            c.Document.TakeTogether(true, () =>
            {
                while (c.Document.UndoPosition > mark && !c.Document.IsAtUndoGroupStart)
                {
                    // UNDO Back goes to the start of a group a form left open: it takes the command's word and stops.
                    if (c.Document.IsAtGroupLeftOpen)
                    {
                        if (!c.Document.GroupLeftOpen.WordedAsGroup)
                        {
                            names.Add(c.Document.TakeGroupLeftOpen());
                        }

                        leftOpen = true;
                        break;
                    }

                    string name = c.Document.NextUndoLabel;

                    if (name == null || !c.Document.Undo())
                    {
                        break;
                    }

                    // What was changed before the first step has no name (CadUndoStep.IsBase).
                    if (c.Document.UndoneWasBase)
                    {
                        tookBase = true;
                        break;
                    }

                    // A step made right after a mark is one with it: not named, and REDO puts the mark alone back.
                    if (!c.Document.UndoneStepTakesMark)
                    {
                        names.Add(name);
                        ops++;
                    }
                }
            });

            if (marked && c.Document.UndoMarkAtPosition())
            {
                ops++;
            }

            if (ops > 0)
            {
                c.Document.LastUndoBatch = ops;
                c.Document.UndoTookNothingAt = -1;
            }
            else
            {
                c.Document.UndoTookNothingAt = c.Document.UndoPosition;
            }

            // The names of the steps taken back stand on one line, as AutoCAD 2021 writes them: "LINE LINE", "Mark encountered".
            if (names.Count > 0)
            {
                c.Write(string.Join(" ", names));
            }

            if (leftOpen || (!marked && c.Document.IsUndoGroupOpen))
            {
                StoppedAtGroupStart(c, ops);
            }
            else if (marked)
            {
                c.Write(CadTexts.Get("cmd.edit.mark-encountered"));
            }
            else if (names.Count == 0 && !tookBase && c.Document.UndoListEnded)
            {
                // The list ended before, as U has said: AutoCAD 2021 asks "This will undo everything. OK?" again, and says so.
                c.Write(CadTexts.Get("cmd.edit.nothing-to-undo"));
            }
            else
            {
                c.Write(CadTexts.Get("cmd.edit.everything-has-been-undone"));
                c.Document.UndoListEnded = true;

                // As U: one that takes nothing and says so leaves REDO nothing it may put back.
                if (names.Count == 0)
                {
                    c.Document.LastUndoBatch = 0;
                    c.Document.LastUndoTookBaseOnly = tookBase;
                }
            }
        }

        /// <summary>
        /// What U and UNDO write where they stop at the start of a group UNDO BEgin left open, as AutoCAD 2021 words it. One that
        /// took nothing leaves REDO nothing it may put back ("REDO must immediately follow the U or UNDO command.").
        /// </summary>
        private static void StoppedAtGroupStart(CadCommandContext c, int taken)
        {
            if (taken == 0)
            {
                c.Document.LastUndoBatch = 0;
                c.Document.UndoTookNothingAt = -1;
            }

            c.Write(CadTexts.Get("cmd.edit.start-of-group-encountered"));
            c.Write(CadTexts.Get("cmd.edit.must-enter-undo-end-to-go"));
        }

        private static IEnumerable<CadPrompt> UndoOne(CadCommandContext c)
        {
            c.Document.Selection.Clear();

            // UNDO Control None turns U off; UNDO, which asks the control option then, turns it on again.
            if (c.Document.UndoControl == CadUndoControl.None)
            {
                c.Write(CadTexts.Get("cmd.edit.u-command-disabled-use-undo-command"));
                yield break;
            }

            UndoSteps(c, 1);
        }

        /// <summary>
        /// Takes back a number of steps and writes their names on one line, as AutoCAD 2021 writes them ("LINE LINE"; a group is
        /// "GROUP ARC CIRCLE LINE", and counts as one), stopping at an UNDO Mark with "Mark encountered", and writing
        /// "Everything has been undone" where it ran out of steps, or, under UNDO Control One, where the one it keeps is taken
        /// back; "Nothing to undo" where it ran out of steps a U had told were gone.
        /// </summary>
        private static void UndoSteps(CadCommandContext c, int count)
        {
            c.Session.RaiseUndoNumber(count);
            c.Session.CancelGroup();
            var names = new List<string>();
            int ops = 0;
            bool ranOut = false;
            bool hitMark = false;
            bool atGroupStart = false;
            bool tookWord = false;

            bool tookBase = false;

            c.Document.TakeTogether(true, () =>
            {
                for (int i = 0; i < count; i++)
                {
                    if (c.Document.IsAtUndoGroupStart)
                    {
                        atGroupStart = true;
                        break;
                    }

                    // A group a form left open: U takes the command's word off it and nothing else; UNDO 2 and more stop there.
                    if (c.Document.IsAtGroupLeftOpen)
                    {
                        bool worded = c.Document.GroupLeftOpen.WordedAsGroup;

                        if (!worded)
                        {
                            names.Add(c.Document.TakeGroupLeftOpen());
                            tookWord = true;
                        }

                        if (count > 1)
                        {
                            atGroupStart = true;
                            break;
                        }

                        if (!worded)
                        {
                            break;
                        }
                    }

                    if (c.Document.UndoMarkAtPosition())
                    {
                        ops++;
                        hitMark = true;
                        break;
                    }

                    string name = c.Document.NextUndoLabel;

                    if (name == null || !c.Document.Undo())
                    {
                        ranOut = true;
                        break;
                    }

                    // What was changed before the first step has no name, U writing "Everything has been undone" alone for
                    // it (CadUndoStep.IsBase).
                    if (c.Document.UndoneWasBase)
                    {
                        tookBase = true;
                        ranOut = true;
                        break;
                    }

                    // A step made right after a mark is one with it: U takes both at once, writing "Mark encountered" and no name.
                    if (c.Document.UndoneStepTakesMark && c.Document.UndoMarkAtPosition())
                    {
                        ops++;
                        hitMark = true;
                        break;
                    }

                    names.Add(name);
                    ops++;
                }
            });

            if (ops > 0)
            {
                c.Document.LastUndoBatch = ops;
                c.Document.UndoTookNothingAt = -1;
            }
            else if (tookWord)
            {
                // The word alone taken: REDO says "Nothing to redo".
                c.Document.LastUndoBatch = 0;
                c.Document.UndoTookNothingAt = -1;
            }
            else
            {
                c.Document.UndoTookNothingAt = c.Document.UndoPosition;
            }

            if (names.Count > 0)
            {
                c.Session.WriteOnEchoLine(string.Join(" ", names));
            }

            if (atGroupStart)
            {
                StoppedAtGroupStart(c, ops);
                return;
            }

            if (hitMark)
            {
                c.Write(CadTexts.Get("cmd.edit.mark-encountered"));

                if (
                    !c.Document.CanUndo
                    && !c.Document.HasUndoMarkAtPosition
                    && !c.Document.UndoListEnded
                    && !c.Document.IsUndoGroupOpen
                )
                {
                    c.Write(CadTexts.Get("cmd.edit.everything-has-been-undone"));
                    c.Document.UndoListEnded = true;
                }

                return;
            }

            // The beginning of the list is told once: after it, U finds nothing to undo until REDO puts a step again. Told with the
            // last step where the list had run out before (after UNDO Control One or None, or an earlier telling), as under One
            // where that step is all the list holds.
            if (names.Count == 0 && ranOut && !tookBase && c.Document.UndoListEnded)
            {
                c.Write(CadTexts.Get("cmd.edit.nothing-to-undo"));
                return;
            }

            if (
                ranOut
                || (names.Count > 0 && c.Document.UndoControl == CadUndoControl.One)
                || (names.Count > 0 && c.Document.UndoListEnded && !c.Document.CanUndo)
            )
            {
                c.Write(CadTexts.Get("cmd.edit.everything-has-been-undone"));
                c.Document.UndoListEnded = true;

                // A U that takes nothing and says so leaves REDO nothing it may put back; one that says "Nothing to undo" leaves the step before it.
                if (names.Count == 0)
                {
                    c.Document.LastUndoBatch = 0;
                    c.Document.LastUndoTookBaseOnly = tookBase;
                }
            }
        }

        /// <summary>Redoes up to <paramref name="count"/> undone operations (steps and marks) and writes their names on one line.</summary>
        private static void RedoSteps(CadCommandContext c, int count)
        {
            c.Session.CancelGroup();
            c.Document.LastUndoBatch = 0;
            c.Document.UndoTookNothingAt = -1;

            if (!c.Document.HasAnythingToRedo)
            {
                c.Write(CadTexts.Get("cmd.edit.nothing-to-redo"));
                return;
            }

            var names = new List<string>();
            int done = 0;

            c.Document.TakeTogether(false, () =>
            {
                while (done < count)
                {
                    if (c.Document.RedoMarkAtPosition())
                    {
                        done++;
                        continue;
                    }

                    // The step that went with the mark is put again as an operation of its own: REDO after that U brings back the mark
                    // alone, MREDO All both (AutoCAD 2021).
                    string name = c.Document.NextRedoLabel;
                    bool based = c.Document.IsNextRedoBase;

                    if (name == null || !c.Document.Redo())
                    {
                        break;
                    }

                    // What was changed before the first step goes with the step after it, unnamed: MREDO 1 puts both again
                    // (AutoCAD 2021).
                    if (!based)
                    {
                        names.Add(name);
                        done++;
                    }
                }
            });

            if (names.Count > 0)
            {
                c.Write(string.Join(" ", names));
            }

            // The last step put again is the end of the list, as AutoCAD 2021 says after a REDO/MREDO that brings the drawing back.
            if (!c.Document.HasAnythingToRedo)
            {
                c.Write(CadTexts.Get("cmd.edit.everything-has-been-redone"));
            }
        }

        private static IEnumerable<CadPrompt> Redo(CadCommandContext c)
        {
            c.Document.Selection.Clear();

            // UNDO Control None turns REDO off as it does U; under One the step just undone is put again, and "Nothing to redo" says a list made before One was set.
            if (c.Document.UndoControl == CadUndoControl.None)
            {
                c.Write(CadTexts.Get("cmd.edit.redo-command-disabled-use-undo-c"));
                yield break;
            }

            c.Session.CancelGroup();

            if (!c.Document.HasAnythingToRedo)
            {
                // Right after a U that took nothing, AutoCAD 2021 words it as for a REDO that does not follow a U.
                c.Write(
                    c.Document.UndoTookNothingAt == c.Document.UndoPosition
                        ? CadTexts.Get("cmd.edit.redo-must-immediately-follow-the-u")
                        : CadTexts.Get("cmd.edit.nothing-to-redo")
                );
                yield break;
            }

            int batch = c.Document.LastUndoBatch;

            if (batch <= 0)
            {
                c.Write(CadTexts.Get("cmd.edit.redo-must-immediately-follow-the-u"));
                yield break;
            }

            RedoSteps(c, batch);
        }

        private static IEnumerable<CadPrompt> MultiRedo(CadCommandContext c)
        {
            string refused = CadTexts.Get("cmd.edit.requires-an-integer-between-1-and");
            c.Document.Selection.Clear();

            if (c.Document.UndoControl == CadUndoControl.None)
            {
                c.Write(CadTexts.Get("cmd.edit.redo-and-mredo-commands-disabled-use"));
                yield break;
            }

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(CadTexts.Get("cmd.edit.enter-number-of-actions"), new[] { "All", "Last" })
                    .Refusing(refused);

                if (c.Input.Kind != CadInputKind.Number || (c.Input.Number >= 1.0 && c.Input.Number <= 32767.0))
                {
                    break;
                }

                c.Write(refused);
            }

            if (c.Input.Is("All"))
            {
                RedoSteps(c, int.MaxValue);
                yield break;
            }

            if (c.Input.Is("Last"))
            {
                c.Session.CancelGroup();
                int batch = c.Document.LastUndoBatch;

                if (batch <= 0 && c.Document.LastUndoTookBaseOnly)
                {
                    c.Document.LastUndoTookBaseOnly = false;
                    yield break;
                }

                if (batch <= 0)
                {
                    c.Write(CadTexts.Get("cmd.edit.the-last-undo-operation-has-been"));
                    yield break;
                }

                RedoSteps(c, batch);
                yield break;
            }

            RedoSteps(c, c.Input.Kind == CadInputKind.Number ? (int)c.Input.Number : 1);
        }

        /// <summary>
        /// Asks a reference angle or length as AutoCAD's Reference option does: typed in the drawing's AUNITS or LUNITS, Enter
        /// for <paramref name="fallback"/> (nought or a length of 1 when omitted), or by two points, the second asked after
        /// the first by the prompt itself.
        /// </summary>
        private static IEnumerable<CadPrompt> Measured(
            CadCommandContext c,
            string message,
            string offered,
            bool angle,
            Ref<double?> result,
            double? fallback = null
        )
        {
            yield return angle
                ? CadPrompt.ForAngle(message, null, null, offered)
                : CadPrompt.ForDistance(message, null, null, offered).PositiveOnly();

            if (c.Input.Kind == CadInputKind.Number)
            {
                result.Value = c.Input.Number;
            }
            else if (c.Input.IsNone)
            {
                result.Value = fallback ?? (angle ? 0.0 : 1.0);
            }
        }

        /// <summary>
        /// Asks two points (or a typed angle or positive length directly at "Specify first point:", as AutoCAD 2021 does) and
        /// gives the angle of the line from the first to the second, or its length; the second point previewing the objects
        /// selected moved as <paramref name="moved"/> moves them by the value to the cursor, where given, and with
        /// <paramref name="fade"/> the objects themselves faded where they stand. The objects are those selected, or
        /// <paramref name="objects"/> where given (a grip edit's).
        /// </summary>
        private static IEnumerable<CadPrompt> TwoPoints(
            CadCommandContext c,
            bool angle,
            Ref<double?> result,
            Func<double, Affine2?> moved = null,
            bool fade = false,
            IReadOnlyList<string> objects = null
        )
        {
            CadPrompt first = angle
                ? CadPrompt.ForAngle(CadTexts.Get("cmd.common.specify-first-point"))
                : CadPrompt.ForDistance(CadTexts.Get("cmd.common.specify-first-point")).PositiveOnly();

            if (moved != null)
            {
                first = first.PreviewingSecondPoint(from =>
                    CadPreview.MovingOne(
                        c,
                        objects ?? c.Selected,
                        input =>
                        {
                            GeoVector2 between = input.Point - from;
                            double value = angle ? c.Session.PickedAngle(first, between) : between.Length;
                            return moved(value);
                        },
                        true,
                        fade
                    )
                );
            }

            yield return first;

            if (c.Input.Kind == CadInputKind.Number)
            {
                result.Value = c.Input.Number;
            }
        }

        /// <summary>
        /// A point given as a displacement, as "use first point as displacement" takes one: its coordinates in the UCS, turned
        /// into the world's. In a UCS turned a quarter at (100, 0), 10,0 typed moves objects 10 up the world's Y.
        /// </summary>
        private static GeoVector2 AsDisplacement(CadCommandContext c, GeoPoint2 point)
        {
            CadUcs ucs = c.Session.Ucs;
            return ucs.IsWorld ? new GeoVector2(point.X, point.Y) : point - new GeoPoint2(ucs.Origin.X, ucs.Origin.Y);
        }

        /// <summary>
        /// A 3D point given as a displacement, as "use first point as displacement" takes one: its coordinates in the UCS,
        /// turned into world coordinates, preserving Z relative to the UCS origin.
        /// </summary>
        private static GeoVector3 AsDisplacement3(CadCommandContext c, GeoPoint3 point)
        {
            GeoVector2 xy = AsDisplacement(c, new GeoPoint2(point.X, point.Y));
            CadUcs ucs = c.Session.Ucs;
            double z = ucs.IsWorld ? point.Z : point.Z - ucs.Origin.Z;
            return new GeoVector3(xy.X, xy.Y, z);
        }

        /// <summary>
        /// Asks the base point and the second point, or a displacement, as MOVE asks them; the second point previewing what
        /// <paramref name="preview"/> makes of the displacement to the cursor, where it is given, and the objects of
        /// <paramref name="moved"/> drawn under it as MOVE draws them, none made anew, where they are given (at the base point
        /// itself they are not drawn, while what <paramref name="preview"/> makes is, as made by a displacement of nought).
        /// </summary>
        private static IEnumerable<CadPrompt> Displacement(
            CadCommandContext c,
            Ref<GeoVector3?> result,
            Func<GeoVector3, IEnumerable<DxfEntity>> preview = null,
            IReadOnlyList<string> moved = null
        )
        {
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.common.specify-base-point"),
                null,
                new[] { "Displacement" },
                "Displacement"
            );

            if (c.Input.IsPoint)
            {
                GeoPoint3 from = InputPoint3(c);
                var from2 = new GeoPoint2(from.X, from.Y);
                CadPrompt second = CadPrompt.ForPoint(
                    CadTexts.Get("cmd.edit.specify-second-point-or"),
                    from2,
                    null,
                    "use first point as displacement"
                );

                if (moved != null && moved.Count > 0)
                {
                    // The cursor on the base point moves nothing, as the copy moved by nought would stand on the object; what the
                    // preview makes is still made there, stretched by nought, and stands on its original as well.
                    second = second.Previewing(
                        CadPreview.MovingAndMaking(
                            c,
                            moved,
                            input =>
                            {
                                GeoVector3 by = InputPoint3(c, input) - from;
                                return Math.Abs(by.X) <= 1E-12 && Math.Abs(by.Y) <= 1E-12
                                    ? (Affine2?)null
                                    : Affine2.Translation(by.X, by.Y);
                            },
                            preview == null
                                ? (Func<CadInput, IEnumerable<DxfEntity>>)null
                                : input => preview(InputPoint3(c, input) - from),
                            true
                        )
                    );
                }
                else if (preview != null)
                {
                    second = second.Previewing(
                        CadPreview.Making(c, input => preview(InputPoint3(c, input) - from), true)
                    );
                }

                yield return second;
                result.Value = c.Input.IsPoint ? InputPoint3(c) - from : AsDisplacement3(c, from);
                yield break;
            }

            if (!c.Input.Is("Displacement"))
            {
                yield break;
            }

            foreach (CadPrompt prompt in AskDisplacement(c, result))
            {
                yield return prompt;
            }
        }

        private static IEnumerable<CadPrompt> AskDisplacement(CadCommandContext c, Ref<GeoVector3?> result)
        {
            var last = new GeoVector3(
                c.Remembered("displacement.x", 0.0),
                c.Remembered("displacement.y", 0.0),
                c.Remembered("displacement.z", 0.0)
            );
            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.edit.specify-displacement"),
                null,
                null,
                Length(c, last.X) + ", " + Length(c, last.Y) + ", " + Length(c, last.Z)
            );
            result.Value = c.Input.IsPoint ? AsDisplacement3(c, InputPoint3(c)) : last;
            Remember(c, result.Value.Value);
        }

        private static void Remember(CadCommandContext c, GeoVector3 displacement)
        {
            c.Remember("displacement.x", displacement.X);
            c.Remember("displacement.y", displacement.Y);
            c.Remember("displacement.z", displacement.Z);
        }

        /// <summary>
        /// Moves, turns, scales or mirrors entities, or copies of them; gives the handles of what it added. A mirror that keeps
        /// texts readable gives each its own move (<paramref name="readable"/>), worked out before it moves.
        /// </summary>
        private static List<string> Transform(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            GeoTransform3 transform,
            bool copy,
            string how = "Move",
            string value = null,
            Func<DxfEntity, ReadableMirror> readable = null
        )
        {
            handles = CadBodies.Going(c, handles, transform, copy ? "copied" : Done(how));

            if (handles.Count == 0)
            {
                return new List<string>();
            }

            CadEditPlan plan = CadEdits.Transform(handles, transform, copy, how, value, readable);
            bool told = copy && c.Session.HearsDeepClone;

            if (told)
            {
                c.Session.RaiseDeepCloneBegins(handles);
            }

            CadEditResult result = c.Apply(plan.Planned, plan.Write);

            if (told)
            {
                c.Session.RaiseDeepCloneEnds(handles, result.Succeeded ? plan.Made : null, result.Succeeded);
            }

            return result.Succeeded ? plan.Made : new List<string>();
        }

        /// <summary>The kind of change the owner of an entity is told, as what was done to it: <c>Move</c> is moved.</summary>
        private static string Done(string how) =>
            how.StartsWith("Mirror", StringComparison.Ordinal) ? "mirrored"
            : how == "Rotate" ? "rotated"
            : how == "Scale" ? "scaled"
            : how == "Align" ? "aligned"
            : "moved";

        private static bool EraseAll(CadCommandContext c, IReadOnlyList<string> handles)
        {
            CadEditPlan plan = CadEdits.Erase(handles);
            return c.Apply(plan.Planned, plan.Write).Succeeded;
        }

        /// <summary>A value an iterator gives back to the body that ran it.</summary>
        private sealed class Ref<T>
        {
            public T Value { get; set; }
        }
    }
}
