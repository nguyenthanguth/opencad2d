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
    /// CHANGE (-CH), as AutoCAD 2021 asks it: the objects, then a change point or Properties. A change point moves the end of
    /// each line nearest it, sets the radius of a lone circle, and (or Enter) asks each text for its insertion point, style,
    /// height, rotation and words, and each block for its insertion point and rotation; Properties asks Color, Elev, LAyer,
    /// LType, ltScale, LWeight, Thickness, TRansparency, Material and Annotative until Enter. One undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] ChangeProperties =
        {
            "Color",
            "Elev",
            "LAyer",
            "LType",
            "ltScale",
            "LWeight",
            "Thickness",
            "TRansparency",
            "Material",
            "Annotative",
        };

        private static IEnumerable<CadPrompt> Change(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectObjectsFiltering(
                    found => FilterUcsParallelForChange(c, found),
                    found => ReportNotParallelToUcs(c, found)
                )
            )
            {
                yield return prompt;
            }

            if (c.Selected.Count == 0)
            {
                yield break;
            }

            yield return CadPrompt.ForPoint(
                CadTexts.Get("cmd.change.specify-change-point"),
                null,
                new[] { "Properties" }
            );

            if (c.Input.Is("Properties"))
            {
                foreach (CadPrompt prompt in ChangeProperty(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (c.Input.Kind != CadInputKind.Point && c.Input.Kind != CadInputKind.None)
            {
                yield break;
            }

            GeoPoint3? at3 = c.Input.Kind == CadInputKind.Point ? InputPoint3(c) : (GeoPoint3?)null;
            GeoPoint2? at = at3.HasValue ? Flat(at3.Value) : (GeoPoint2?)null;
            var objects = new List<DxfEntity>();

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity is DxfLine || entity is DxfCircle || entity is DxfDBText || entity is DxfBlockReference)
                {
                    objects.Add(entity);
                }
            }

            if (objects.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.change.no-changeable-object-selected"));
                yield break;
            }

            // A change point serves a lone circle, text or block; with several objects it is for the lines only.
            bool lone = c.Selected.Count == 1;

            // The lines in a row are changed together, as one change of the drawing; what comes between them waits for them.
            var lines = new List<PendingChange>();

            foreach (DxfEntity entity in objects)
            {
                if (!(entity is DxfLine))
                {
                    ChangeApplyAll(c, lines);
                }

                switch (entity)
                {
                    case DxfLine line:
                        if (at3.HasValue)
                        {
                            ChangeLine(c, line, at3.Value, lines);
                        }

                        break;
                    case DxfCircle circle:
                        if (at.HasValue && lone)
                        {
                            double radius = Flat(circle.Center).DistanceTo(at.Value);

                            if (radius > c.Session.Tolerance.EqualPoint && Guard.IsFinite(radius))
                            {
                                ChangeApply(c, circle, "Radius", Length(circle.Radius), Length(radius), e =>
                                    ((DxfCircle)e).Radius = radius
                                );
                            }

                            break;
                        }

                        if (at.HasValue)
                        {
                            c.Write(CadTexts.Get("cmd.change.change-point-ignored"));
                        }

                        foreach (CadPrompt prompt in ChangeCircleRadius(c, circle))
                        {
                            yield return prompt;
                        }

                        break;
                    case DxfDBText text:
                        if (at.HasValue && !lone)
                        {
                            c.Write(CadTexts.Get("cmd.change.change-point-ignored"));
                        }

                        foreach (CadPrompt prompt in ChangeText(c, text, lone ? at : null))
                        {
                            yield return prompt;
                        }

                        break;
                    case DxfBlockReference block:
                        if (at.HasValue && !lone)
                        {
                            c.Write(CadTexts.Get("cmd.change.change-point-ignored"));
                        }

                        foreach (CadPrompt prompt in ChangeBlock(c, block, lone ? at : null))
                        {
                            yield return prompt;
                        }

                        break;
                }
            }

            ChangeApplyAll(c, lines);
        }

        /// <summary>A change of an entity CHANGE has worked out and not yet made: the record of it, and what writes it.</summary>
        private sealed class PendingChange
        {
            internal PendingChange(CadEditRecord record, Action<DxfEntity> write)
            {
                Record = record;
                Write = write;
            }

            internal CadEditRecord Record { get; }

            internal Action<DxfEntity> Write { get; }
        }

        private static PendingChange PendingOf(
            DxfEntity entity,
            string label,
            string old,
            string now,
            Action<DxfEntity> write
        ) =>
            new PendingChange(
                new CadEditRecord(CadEditRecordKind.PropertyChanged, entity.Handle, label, old, now),
                write
            );

        /// <summary>Applies one change to one entity, a record of it kept for the canvas, joining the command's undo step.</summary>
        private static void ChangeApply(
            CadCommandContext c,
            DxfEntity entity,
            string label,
            string old,
            string now,
            Action<DxfEntity> write
        ) => ChangeApplyAll(c, new List<PendingChange> { PendingOf(entity, label, old, now, write) });

        /// <summary>
        /// Applies the changes worked out as one edit, joining the command's undo step: a hundred lines moved are one change of the
        /// drawing, not a hundred (each took 16 ms to announce on a drawing of 309 000 entities). Where the edit would be refused
        /// (a line the gate does not let through), each change is applied on its own, so that the others are made and the refusal
        /// is written for that line alone. Leaves the list empty.
        /// </summary>
        private static void ChangeApplyAll(CadCommandContext c, List<PendingChange> pending)
        {
            if (pending.Count == 0)
            {
                return;
            }

            var changes = new List<PendingChange>(pending);
            pending.Clear();
            var planned = changes.ConvertAll(p => p.Record);

            if (changes.Count > 1 && c.Document.CheckEdit(planned) == null)
            {
                CadEditResult together = c.Apply(planned, s =>
                {
                    foreach (PendingChange change in changes)
                    {
                        if (!s.IsHandled(change.Record.Handle))
                        {
                            change.Write(s.Document.FindEntity(change.Record.Handle));
                        }
                    }
                });

                // An edit refused for any reason changes nothing: each line is then tried on its own, as it always was.
                if (together.Succeeded)
                {
                    return;
                }
            }

            foreach (PendingChange change in changes)
            {
                c.Apply(new[] { change.Record }, s =>
                {
                    if (!s.IsHandled(change.Record.Handle))
                    {
                        change.Write(s.Document.FindEntity(change.Record.Handle));
                    }
                });
            }
        }

        /// <summary>
        /// A line given a change point: its end nearest the point moves there, the point's own place, or with ORTHOMODE on the
        /// place that keeps the line level with the snap, where the point is further along its X axis than its Y axis from the
        /// other end, else upright to it: the snap is the UCS turned by SNAPANG, and with ORTHOMODE on and SNAPANG 20 a change
        /// point (9, -4) for the line (0, 0) to (10, 0) moves the end to (6.6616, 2.4246). With an isometric snap (SNAPSTYL 1) the
        /// line is held along the nearer axis of the isoplane (SNAPISOPAIR), <see cref="IsometricOrtho"/>.
        /// </summary>
        private static void ChangeLine(CadCommandContext c, DxfLine line, GeoPoint3 at, List<PendingChange> pending)
        {
            GeoPoint3 start = line.StartPoint;
            GeoPoint3 end = line.EndPoint;
            GeoPoint2 at2 = Flat(at);
            bool moveEnd = Flat(end).DistanceTo(at2) <= Flat(start).DistanceTo(at2) + c.Session.Tolerance.EqualPoint;
            GeoPoint3 other = moveEnd ? start : end;
            GeoPoint3 moved = moveEnd ? end : start;
            GeoPoint2 place = at2;
            double z = at.Z;

            if (c.Database.Orthomode)
            {
                // Ortho follows the axes of the snap, as AutoCAD's does: those of the UCS, turned by SNAPANG where the window keeps
                // one. In a UCS turned 30 degrees the line goes level in it; with SNAPANG 20 as well, along 50 degrees of the world.
                CadUcs ucs = c.Session.Ucs;
                GeoPoint2 held = ucs.ToUcs(Flat(other));
                GeoPoint2 pointed = ucs.ToUcs(at2);
                double[] snap = c.Session.Registry.FindVariable("SNAPANG")?.GetNumbers(c.Session);
                double turn = snap != null && snap.Length > 0 ? snap[0] : 0.0;

                double[] style = c.Session.Registry.FindVariable("SNAPSTYL")?.GetNumbers(c.Session);

                if (style != null && style.Length > 0 && style[0] >= 1.0)
                {
                    double[] pair = c.Session.Registry.FindVariable("SNAPISOPAIR")?.GetNumbers(c.Session);
                    place = ucs.ToWorld(
                        IsometricOrtho(held, pointed, turn, pair != null && pair.Length > 0 ? (int)pair[0] : 0)
                    );
                }
                else if (Math.Abs(Math.IEEERemainder(turn, 2.0 * Math.PI)) > AngleEpsilon)
                {
                    double cos = Math.Cos(turn);
                    double sin = Math.Sin(turn);
                    double along = (pointed.X - held.X) * cos + (pointed.Y - held.Y) * sin;
                    double across = (pointed.Y - held.Y) * cos - (pointed.X - held.X) * sin;
                    place = ucs.ToWorld(
                        Math.Abs(along) > Math.Abs(across)
                            ? new GeoPoint2(held.X + along * cos, held.Y + along * sin)
                            : new GeoPoint2(held.X - across * sin, held.Y + across * cos)
                    );
                }
                else
                {
                    place = ucs.ToWorld(
                        Math.Abs(pointed.X - held.X) > Math.Abs(pointed.Y - held.Y)
                            ? new GeoPoint2(pointed.X, held.Y)
                            : new GeoPoint2(held.X, pointed.Y)
                    );
                }

                z = other.Z;
            }

            var now = new GeoPoint3(place.X, place.Y, z);
            PendingChange change = PendingOf(
                line,
                moveEnd ? "End" : "Start",
                Values(moved.X, moved.Y, moved.Z),
                Values(now.X, now.Y, now.Z),
                e =>
                {
                    if (moveEnd)
                    {
                        ((DxfLine)e).EndPoint = now;
                    }
                    else
                    {
                        ((DxfLine)e).StartPoint = now;
                    }
                }
            );

            // What follows a line (a hatch, a dimension, a constraint, a viewport clip) follows each change in turn, so that a
            // line it follows is changed on its own, after the lines before it, as it always was.
            if (HasFollowers(c.Document, line))
            {
                ChangeApplyAll(c, pending);
                pending.Add(change);
                ChangeApplyAll(c, pending);
                return;
            }

            pending.Add(change);
        }

        /// <summary>
        /// Whether something follows the line when it changes: it holds a persistent reactor (an associative hatch, a dimension, a
        /// constraint, a centre mark, an array, a break), its owner takes its edits itself (a rule other than Free), or a viewport
        /// is clipped by it. Such a line is not changed
        /// together with others: the followers run after each change, and a hatch whose boundary is two lines that move one after
        /// the other loses its associativity where the two moved together keep it.
        /// </summary>
        private static bool HasFollowers(CadDocument document, DxfLine line) =>
            line.GetPersistentReactorIds().Count > 0
            || document.Owners.GetEditRule(line) != CadEditRule.Free
            || CadViewportClips.WithPartners(document, new[] { line.Handle }).Count > 1;

        /// <summary>
        /// Where ortho holds a point of an isometric snap, as AutoCAD 2021's CHANGE does: on one of the two axes of the isoplane
        /// (Left 90 and 150 degrees, Top 30 and 150, Right 30 and 90, turned by the snap angle) through the held point, at the
        /// place the line through the pointed point along the other axis meets it. The way to the pointed point is split into its
        /// parts along the two axes, and the axis whose part weighs more is the one held, an upright axis counting 1 and a slanted
        /// one the cosine of 30 degrees: on the Right plane the 30 degree axis is held from -23 to 57 degrees, the upright one
        /// from 57 to 157. With the Top plane and a line from (0, 0), the point (9, -4) is held at (7.9641, -4.5981), on the
        /// 150 degree axis.
        /// </summary>
        /// <param name="held">The point that stays, in the UCS.</param>
        /// <param name="pointed">The point given, in the UCS.</param>
        /// <param name="turn">The snap angle, in radians.</param>
        /// <param name="isoplane">SNAPISOPAIR: 0 Left, 1 Top, 2 Right.</param>
        private static GeoPoint2 IsometricOrtho(GeoPoint2 held, GeoPoint2 pointed, double turn, int isoplane)
        {
            double first = isoplane == 1 || isoplane == 2 ? Math.PI / 6.0 : Math.PI / 2.0;
            double second = isoplane == 2 ? Math.PI / 2.0 : 5.0 * Math.PI / 6.0;
            var u = new GeoVector2(Math.Cos(turn + first), Math.Sin(turn + first));
            var v = new GeoVector2(Math.Cos(turn + second), Math.Sin(turn + second));
            var way = new GeoVector2(pointed.X - held.X, pointed.Y - held.Y);
            double slanted = Math.Sqrt(3.0) / 2.0;
            double onU = Cross(way, v) / Cross(u, v);
            double onV = Cross(u, way) / Cross(u, v);

            // The first axis where both weigh the same.
            return Math.Abs(onU) * (isoplane == 0 ? 1.0 : slanted) >= Math.Abs(onV) * (isoplane == 2 ? 1.0 : slanted)
                ? new GeoPoint2(held.X + onU * u.X, held.Y + onU * u.Y)
                : new GeoPoint2(held.X + onV * v.X, held.Y + onV * v.Y);
        }

        private static IEnumerable<CadPrompt> ChangeCircleRadius(CadCommandContext c, DxfCircle circle)
        {
            while (true)
            {
                yield return CadPrompt.ForDistance(
                    CadTexts.Get("cmd.change.specify-new-circle-radius"),
                    Flat(circle.Center),
                    null,
                    "no change"
                );

                if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }

                double radius = c.Input.Number;

                if (!(radius > c.Session.Tolerance.EqualPoint) || !Guard.IsFinite(radius))
                {
                    c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                    continue;
                }

                ChangeApply(c, circle, "Radius", Length(circle.Radius), Length(radius), e =>
                    ((DxfCircle)e).Radius = radius
                );
                yield break;
            }
        }

        /// <summary>A text: its insertion point (given by a change point, else asked), style, height, rotation and words; attribute definitions go on to the tag, the prompt (unless constant) and the default/constant value.</summary>
        private static IEnumerable<CadPrompt> ChangeText(CadCommandContext c, DxfDBText text, GeoPoint2? given)
        {
            bool aligned = text.HorizontalMode == DxfTextHorizontalMode.TextAlign;
            bool fit = text.HorizontalMode == DxfTextHorizontalMode.TextFit;
            bool twoPoints = aligned || fit;
            GeoPoint3 held = text.IsDefaultAlignment ? text.Position : text.AlignmentPoint;
            GeoPoint2? place = given;
            var changes = new List<Action<DxfEntity>>();

            if (!place.HasValue)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.change.specify-new-text-insertion-point"),
                    null,
                    null,
                    "no change"
                );

                if (c.Input.Kind == CadInputKind.Point)
                {
                    place = c.Input.Point;
                }
            }

            if (place.HasValue)
            {
                GeoPoint2 target = place.Value;

                if (twoPoints)
                {
                    changes.Add(e =>
                    {
                        var t = (DxfDBText)e;
                        GeoPoint3 first = t.Position;
                        GeoPoint3 second = t.AlignmentPoint;

                        if (Flat(second).DistanceTo(target) < Flat(first).DistanceTo(target))
                        {
                            second = new GeoPoint3(target.X, target.Y, second.Z);
                            t.AlignmentPoint = second;
                        }
                        else
                        {
                            first = new GeoPoint3(target.X, target.Y, first.Z);
                            t.Position = first;
                        }

                        double dx = second.X - first.X;
                        double dy = second.Y - first.Y;

                        if (dx * dx + dy * dy > 1E-18)
                        {
                            double angle = Math.Atan2(dy, dx);
                            angle -= Math.Floor(angle / (2.0 * Math.PI)) * 2.0 * Math.PI;
                            t.Rotation = angle >= 2.0 * Math.PI ? 0.0 : angle;
                        }
                    });
                }
                else
                {
                    changes.Add(e =>
                        e.TransformBy(
                            GeoTransform3.Translation(new GeoVector3(target.X - held.X, target.Y - held.Y, 0.0))
                        )
                    );
                }
            }

            // CHANGE leaves a text plain or annotative as it was whatever style it gives; an annotative one's height is typed
            // as the model has it at the current scale.
            bool annotative = text.Annotative == DxfAnnotativeStates.True;
            string style = text.TextStyleName;
            string effectiveStyle = style;
            bool styled = false;
            yield return CadPrompt.ForString(CadTexts.Get("cmd.change.enter-new-text-style"), style);

            if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0)
            {
                string typed = c.Input.Text.Trim();

                if (c.Database.TextStyleTable.Has(typed))
                {
                    string chosen = c.Database.TextStyleTable[typed].Name;
                    effectiveStyle = chosen;
                    changes.Add(e => CadPropertyEditor.GiveStyleKeepingAnnotative(c.Document, (DxfDBText)e, chosen));
                    styled = true;
                }
                else
                {
                    c.Write(CadTexts.Format("cmd.change.style-not-defined-use-style-command", typed));
                }
            }

            DxfTextStyleTableRecord styleRecord =
                !string.IsNullOrEmpty(effectiveStyle) && c.Database.TextStyleTable.Has(effectiveStyle)
                    ? c.Database.TextStyleTable[effectiveStyle]
                    : null;
            double fixedHeight = styleRecord != null && styleRecord.TextSize > 0.0 ? styleRecord.TextSize : 0.0;
            GeoPoint2 anchor = place ?? Flat(held);

            if (!aligned)
            {
                if (fixedHeight > 0.0)
                {
                    // A style just given has set the height of a plain text. An annotative text keeps its
                    // heights unless the style is new, which then gives its height as the model's, as AutoCAD 2021 does.
                    if (annotative && styled)
                    {
                        double styleHeight = fixedHeight;
                        changes.Add(e => CadPropertyEditor.GiveModelHeight(c.Document, (DxfDBText)e, styleHeight));
                    }
                    else if (!annotative && !styled && Math.Abs(text.Height - fixedHeight) > 1E-12)
                    {
                        double styleHeight = fixedHeight;
                        changes.Add(e => ((DxfDBText)e).Height = styleHeight);
                    }
                }
                else
                {
                    double asked = text.Height;

                    if (
                        annotative
                        && CadProperties.TryAnnotativeTextHeights(
                            c.Database,
                            text,
                            out _,
                            out double model,
                            out _,
                            out _
                        )
                    )
                    {
                        asked = model;
                    }

                    // A new style keeps an annotative text's height on the model too.
                    if (annotative && styled)
                    {
                        double kept = asked;
                        changes.Add(e => CadPropertyEditor.GiveModelHeight(c.Document, (DxfDBText)e, kept));
                    }

                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.change.specify-new-height"),
                            anchor,
                            null,
                            Length(c, asked)
                        );

                        if (c.Input.Kind != CadInputKind.Number)
                        {
                            break;
                        }

                        double height = c.Input.Number;

                        if (!(height > c.Session.Tolerance.EqualPoint) || !Guard.IsFinite(height))
                        {
                            c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                            continue;
                        }

                        changes.Add(e =>
                        {
                            if (annotative)
                            {
                                CadPropertyEditor.GiveModelHeight(c.Document, (DxfDBText)e, height);
                            }
                            else
                            {
                                ((DxfDBText)e).Height = height;
                            }
                        });
                        break;
                    }
                }
            }

            if (!twoPoints)
            {
                yield return CadPrompt.ForAngle(
                    CadTexts.Get("cmd.change.specify-new-rotation-angle"),
                    anchor,
                    null,
                    Counted(c, c.Session.Ucs.AngleToUcs(text.Rotation))
                );

                if (c.Input.Kind == CadInputKind.Number)
                {
                    double angle = c.Session.Ucs.AngleToWorld(c.Input.Number);
                    angle -= Math.Floor(angle / (2.0 * Math.PI)) * 2.0 * Math.PI;
                    double turned = angle >= 2.0 * Math.PI ? 0.0 : angle;
                    changes.Add(e => ((DxfDBText)e).Rotation = turned);
                }
            }

            var definition = text as DxfAttributeDefinition;
            bool isConstant = definition != null && definition.Constant;

            if (definition != null)
            {
                // An attribute definition goes on to its tag, its prompt (unless constant) and its value, as AutoCAD asks them.
                yield return CadPrompt.ForString(CadTexts.Get("cmd.change.enter-new-tag"), definition.Tag);

                if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0)
                {
                    string tag = c.Input.Text.Trim();

                    if (CadBlocks.IsTag(tag))
                    {
                        changes.Add(e => ((DxfAttributeDefinition)e).Tag = tag);
                    }
                    else
                    {
                        c.Write(CadTexts.Get("cmd.change.invalid-tag"));
                    }
                }

                if (!isConstant)
                {
                    yield return CadPrompt
                        .ForString(CadTexts.Get("cmd.change.enter-new-prompt"), definition.Prompt)
                        .AllowingSpaces();

                    if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Length > 0)
                    {
                        string asked = c.Input.Text;
                        changes.Add(e => ((DxfAttributeDefinition)e).Prompt = asked);
                    }
                }
            }

            string valuePrompt =
                isConstant ? CadTexts.Get("cmd.change.new-value")
                : definition != null ? CadTexts.Get("cmd.change.enter-new-default-value")
                : CadTexts.Get("cmd.change.enter-new-text");
            yield return CadPrompt.ForString(valuePrompt, text.TextString).AllowingSpaces();

            if (c.Input.Kind == CadInputKind.Text && c.Input.Text.Length > 0)
            {
                string words = c.Input.Text;
                changes.Add(e => ((DxfDBText)e).TextString = words);
            }

            if (changes.Count > 0)
            {
                string handle = text.Handle;
                c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle) }, s =>
                {
                    DxfEntity entity = s.Document.FindEntity(handle);

                    string before = StartKey(entity);

                    foreach (Action<DxfEntity> change in changes)
                    {
                        change(entity);
                    }

                    if (entity is DxfDBText updated)
                    {
                        // A text held by another point than its baseline start moves it where its words, style, height or turn
                        // changed; a text only moved keeps its first point.
                        if (twoPoints)
                        {
                            RefitSpanned(s.Document, updated);
                        }
                        else
                        {
                            RealignIfDriven(s.Document, updated, before);
                        }
                    }
                });
            }
        }

        /// <summary>A block: its insertion point (given by a change point, else asked) and rotation.</summary>
        private static IEnumerable<CadPrompt> ChangeBlock(
            CadCommandContext c,
            DxfBlockReference block,
            GeoPoint2? given
        )
        {
            GeoPoint2? place = given;

            if (!place.HasValue)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.change.specify-new-block-insertion-point"),
                    null,
                    null,
                    "no change"
                );

                if (c.Input.Kind == CadInputKind.Point)
                {
                    place = c.Input.Point;
                }
            }

            yield return CadPrompt.ForAngle(
                CadTexts.Get("cmd.change.specify-new-block-rotation-angle"),
                place ?? Flat(block.Position),
                null,
                Counted(c, c.Session.Ucs.AngleToUcs(block.Rotation))
            );
            double? rotation = null;

            if (c.Input.Kind == CadInputKind.Number)
            {
                double angle = c.Session.Ucs.AngleToWorld(c.Input.Number);
                angle -= Math.Floor(angle / (2.0 * Math.PI)) * 2.0 * Math.PI;
                rotation = angle >= 2.0 * Math.PI ? 0.0 : angle;
            }

            if (!place.HasValue && !rotation.HasValue)
            {
                yield break;
            }

            GeoPoint2? target = place;
            double? turn = rotation;
            string handle = block.Handle;
            c.Apply(new[] { new CadEditRecord(CadEditRecordKind.Reshaped, handle) }, s =>
            {
                var entity = (DxfBlockReference)s.Document.FindEntity(handle);

                if (target.HasValue)
                {
                    entity.Position = new GeoPoint3(target.Value.X, target.Value.Y, entity.Position.Z);
                }

                if (turn.HasValue)
                {
                    entity.Rotation = turn.Value;
                }
            });
        }

        /// <summary>
        /// The Properties option: asks a property, then its value, until Enter. Each prompt offers the value shared by
        /// every selected object (or &lt;varies&gt; where they differ), and Enter leaves every object unchanged.
        /// </summary>
        private static IEnumerable<CadPrompt> ChangeProperty(CadCommandContext c, bool withElevation = true)
        {
            DxfDatabase db = c.Database;
            var keywords = new List<string>(ChangeProperties);

            // CHPROP has no Elev; a drawing of named plot styles has PLotstyle, before Annotative.
            if (!withElevation)
            {
                keywords.Remove("Elev");
            }

            if (!db.PlotStyleMode)
            {
                keywords.Insert(keywords.IndexOf("Annotative"), "PLotstyle");
            }

            while (true)
            {
                yield return CadPrompt
                    .ForKeyword(CadTexts.Get("cmd.change.enter-property-to-change"), keywords)
                    .Hiding("LTScale");

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                if (c.Input.Is("Color"))
                {
                    string offered = CommonEntityText(c, e => ColorOffered(e.Color));

                    while (true)
                    {
                        yield return CadPrompt.ForKeywordOrText(
                            CadTexts.Get("cmd.change.new-color"),
                            new[] { "Truecolor", "COlorbook" },
                            offered
                        );

                        if (c.Input.IsNone)
                        {
                            break;
                        }

                        if (c.Input.Is("COlorbook"))
                        {
                            c.Write(CadTexts.Get("cmd.change.color-books-are-not-available-here"));
                            break;
                        }

                        DxfColor parsed;

                        if (c.Input.Is("Truecolor"))
                        {
                            var rgb = new Ref<DxfColor>();

                            foreach (CadPrompt prompt in AskTrueColor(c, rgb))
                            {
                                yield return prompt;
                            }

                            if (rgb.Value == null)
                            {
                                break;
                            }

                            parsed = rgb.Value;
                        }
                        else
                        {
                            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : null;

                            if (typed == null || typed.Length == 0)
                            {
                                break;
                            }

                            string unprefixed = typed.TrimStart('_');

                            if (
                                int.TryParse(
                                    unprefixed,
                                    NumberStyles.Integer,
                                    CultureInfo.InvariantCulture,
                                    out int index
                                )
                            )
                            {
                                if (index < 1 || index > 255)
                                {
                                    c.Write(CadTexts.Get("cmd.change.invalid-color-number"));
                                    continue;
                                }

                                parsed = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)index);
                            }
                            else if (CadPropertyEditor.ParseColor(unprefixed, out parsed) != null)
                            {
                                c.Write(CadTexts.Get("cmd.common.color-number-required"));
                                continue;
                            }
                        }

                        DxfColor chosen = parsed;
                        ChangeEach(
                            c,
                            "Color",
                            e => CadPropertyEditor.ColorName(e.Color),
                            CadPropertyEditor.ColorName(chosen),
                            e => e.Color = chosen
                        );
                        break;
                    }
                }
                else if (c.Input.Is("Elev"))
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.change.specify-new-elevation"),
                        null,
                        null,
                        CommonElevation(c)
                    );

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        ApplyElevation(c, c.Input.Number);
                    }
                }
                else if (c.Input.Is("LAyer"))
                {
                    string offered = CommonEntityText(c, e => e.Layer, StringComparer.OrdinalIgnoreCase);

                    while (true)
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.change.enter-new-layer-name"), offered);

                        if (c.Input.IsNone)
                        {
                            break;
                        }

                        string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : null;

                        if (typed == null || typed.Length == 0)
                        {
                            break;
                        }

                        // A name with a | is typed at no prompt, the drawing's own neither (AutoCAD 2021).
                        if (IsOfReference(typed) && db.LayerTable.Has(typed))
                        {
                            c.Write(CadTexts.Get("cmd.common.invalid-layer-name"));
                            continue;
                        }

                        if (!db.LayerTable.Has(typed))
                        {
                            c.Write(CadTexts.Format("cmd.common.layer-not-found", typed));
                            continue;
                        }

                        DxfLayerTableRecord targetLayer = db.LayerTable[typed];

                        if (targetLayer.IsDependent)
                        {
                            c.Write(CadTexts.Get("cmd.common.invalid-layer-name"));
                            continue;
                        }

                        string name = targetLayer.Name;
                        ChangeEach(c, "Layer", e => e.Layer, name, e => e.Layer = name);
                        break;
                    }
                }
                else if (c.Input.Is("LType"))
                {
                    string offered = CommonEntityText(
                        c,
                        e => string.IsNullOrEmpty(e.Linetype) ? "ByLayer" : e.Linetype,
                        StringComparer.OrdinalIgnoreCase
                    );
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.change.enter-new-linetype-name"), offered);

                    if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                    {
                        continue;
                    }

                    string typed = c.Input.Text.Trim();

                    if (typed.Length == 0)
                    {
                        continue;
                    }

                    string name;

                    if (string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase))
                    {
                        name = "ByLayer";
                    }
                    else if (string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase))
                    {
                        name = "ByBlock";
                    }
                    else if (IsOfReference(typed))
                    {
                        c.Write(CadTexts.Get("cmd.common.invalid-linetype-name"));
                        continue;
                    }
                    else if (db.LinetypeTable.Has(typed))
                    {
                        name = db.LinetypeTable[typed].Name;
                    }
                    else
                    {
                        c.Write(CadTexts.Format("cmd.change.linetype-not-found-use-linetype-command", typed));
                        continue;
                    }

                    ChangeEach(c, "Linetype", e => e.Linetype, name, e => e.Linetype = name);
                }
                else if (c.Input.Is("ltScale"))
                {
                    string offered = CommonEntityReal(c, e => e.LinetypeScale);

                    while (true)
                    {
                        yield return CadPrompt.ForDistance(
                            CadTexts.Get("cmd.change.specify-new-linetype-scale"),
                            null,
                            null,
                            offered
                        );

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Number)
                        {
                            break;
                        }

                        if (c.Input.Number == 0.0 || !Guard.IsFinite(c.Input.Number))
                        {
                            c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                            continue;
                        }

                        double scale = Math.Abs(c.Input.Number);
                        ChangeEach(
                            c,
                            "Linetype scale", // not translated: the name of an edit, read by programs
                            e => Number(e.LinetypeScale),
                            Number(scale),
                            e => e.LinetypeScale = scale
                        );
                        break;
                    }
                }
                else if (c.Input.Is("LWeight"))
                {
                    bool inches = LineweightsInInches(c.Session);
                    string offered = CommonEntityText(c, e => LineweightShown(e.LineWeight, inches, titleBy: true));

                    while (true)
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.change.enter-new-lineweight"), offered);

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            break;
                        }

                        string typed = c.Input.Text.Trim().TrimStart('_');

                        if (typed.Length == 0)
                        {
                            break;
                        }

                        if (!ChangeWeight(c, typed, out DxfLineWeight parsed))
                        {
                            continue;
                        }

                        DxfLineWeight chosen = parsed;
                        ChangeEach(
                            c,
                            "Lineweight",
                            e => LineweightShown(e.LineWeight, inches),
                            LineweightShown(chosen, inches),
                            e => e.LineWeight = chosen
                        );
                        break;
                    }
                }
                else if (c.Input.Is("Thickness"))
                {
                    yield return CadPrompt.ForDistance(
                        CadTexts.Get("cmd.change.specify-new-thickness"),
                        null,
                        null,
                        CommonEntityReal(c, e => CadPropertyEditor.TryGetThickness(e, out double t) ? t : 0.0)
                    );

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        ApplyThickness(c, c.Input.Number);
                    }
                }
                else if (c.Input.Is("TRansparency"))
                {
                    string offered = CommonEntityText(c, e => ChangeTransparencyText(e.Transparency));

                    while (true)
                    {
                        yield return CadPrompt.ForString(
                            CadTexts.Get("cmd.change.specify-transparency-value"),
                            offered
                        );

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            break;
                        }

                        string typed = c.Input.Text.Trim();

                        if (typed.Length == 0)
                        {
                            break;
                        }

                        DxfTransparency chosen;

                        if (string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase))
                        {
                            chosen = DxfTransparency.ByLayer;
                        }
                        else if (string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase))
                        {
                            chosen = DxfTransparency.ByBlock;
                        }
                        else if (
                            int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent)
                            && percent >= 0
                            && percent <= 90
                        )
                        {
                            chosen = new DxfTransparency((byte)Math.Floor(255.0 * (100 - percent) / 100.0));
                        }
                        else
                        {
                            c.Write(CadTexts.Get("cmd.change.requires-an-integer-between-0-and"));
                            continue;
                        }

                        ChangeEach(
                            c,
                            "Transparency",
                            e => ChangeTransparencyText(e.Transparency),
                            ChangeTransparencyText(chosen),
                            e => e.Transparency = chosen
                        );
                        break;
                    }
                }
                else if (c.Input.Is("Material"))
                {
                    string offered = CommonEntityText(
                        c,
                        e => EntityMaterialName(db, e),
                        StringComparer.OrdinalIgnoreCase
                    );
                    List<MaterialEntry> entries = MaterialEntries(db);

                    while (true)
                    {
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.change.enter-new-material-name"), offered);

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            break;
                        }

                        string typed = c.Input.Text.Trim();

                        if (typed.Length == 0)
                        {
                            break;
                        }

                        string resolvedName = null;
                        string resolvedHandle = null;

                        if (string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase))
                        {
                            resolvedName = "ByLayer";
                        }
                        else if (string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase))
                        {
                            resolvedName = "ByBlock";
                            DxfDBDictionary dict = db.MaterialDictionary;
                            resolvedHandle =
                                dict != null && dict.Contains("ByBlock") ? dict.GetAt("ByBlock")?.Handle : null;
                        }
                        else
                        {
                            MaterialEntry found = entries.FirstOrDefault(m =>
                                string.Equals(m.Name, typed, StringComparison.OrdinalIgnoreCase)
                            );

                            if (found == null)
                            {
                                c.Write(CadTexts.Format("cmd.change.cannot-find-material", typed));
                                continue;
                            }

                            resolvedName = found.Name;
                            resolvedHandle = found.Handle;
                        }

                        if (string.Equals(resolvedName, "ByLayer", StringComparison.OrdinalIgnoreCase))
                        {
                            ChangeEach(
                                c,
                                "Material",
                                e => EntityMaterialName(db, e),
                                "ByLayer",
                                e => e.Item.File.SetCommon(e.Item, 347, null)
                            );
                        }
                        else
                        {
                            string targetName = resolvedName;
                            string targetHandle = resolvedHandle;
                            ChangeEach(
                                c,
                                "Material",
                                e => EntityMaterialName(db, e),
                                targetName,
                                e =>
                                {
                                    if (string.IsNullOrEmpty(targetHandle))
                                    {
                                        DxfDBDictionary materials = CadLayerEditor.EnsureMaterialDictionary(db);
                                        targetHandle =
                                            materials != null && materials.Contains(targetName)
                                                ? materials.GetAt(targetName)?.Handle
                                                : null;
                                    }

                                    if (!string.IsNullOrEmpty(targetHandle))
                                    {
                                        e.Item.File.SetCommon(e.Item, 347, targetHandle);
                                    }
                                }
                            );
                        }

                        break;
                    }
                }
                else if (c.Input.Is("PLotstyle"))
                {
                    string offered = CommonEntityText(
                        c,
                        e => CadProperties.EntityPlotStyleText(db, e),
                        StringComparer.OrdinalIgnoreCase
                    );

                    while (true)
                    {
                        yield return CadPrompt.ForString(
                            CadTexts.Prompt("cmd.change.enter-plot-style-or", "[?]", null),
                            offered
                        );

                        if (c.Input.IsNone || c.Input.Kind != CadInputKind.Text)
                        {
                            break;
                        }

                        string typed = c.Input.Text.Trim();

                        if (typed.Length == 0)
                        {
                            break;
                        }

                        if (typed == "?")
                        {
                            c.Write(CadTexts.Get("cmd.change.plot-styles"));
                            c.Write("-----------------");

                            foreach (string style in CadProperties.PlotStyleChoices(db))
                            {
                                c.Write(style);
                            }

                            continue;
                        }

                        string error = CadPropertyEditor.ResolvePlotStyle(
                            db,
                            typed,
                            out string shown,
                            out string styleType,
                            out string chosen
                        );

                        if (error != null)
                        {
                            c.Write(error);
                            continue;
                        }

                        ChangeEach(
                            c,
                            "Plot style", // not translated: the name of an edit, read by programs
                            e => CadProperties.EntityPlotStyleText(db, e),
                            shown,
                            e => CadPropertyEditor.WritePlotStyle(e, styleType, chosen)
                        );
                        break;
                    }
                }
                else
                {
                    bool anyAnnotative = false;

                    foreach (string handle in c.Selected)
                    {
                        DxfEntity entity = c.Document.FindEntity(handle);

                        if (entity != null && entity.Annotative == DxfAnnotativeStates.True)
                        {
                            anyAnnotative = true;
                            break;
                        }
                    }

                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.change.make-annotative"),
                        new[] { "Yes", "No" },
                        anyAnnotative ? "Yes" : "No"
                    );

                    if (c.Input.IsNone)
                    {
                        continue;
                    }

                    bool yes = c.Input.Is("Yes");
                    string target = yes ? "Yes" : "No";
                    var handles = new List<string>();
                    var records = new List<CadEditRecord>();
                    bool unsupportedAnnotative = false;

                    foreach (string handle in c.Selected)
                    {
                        DxfEntity entity = c.Document.FindEntity(handle);

                        if (entity is DxfTolerance)
                        {
                            unsupportedAnnotative = true;
                            continue;
                        }

                        if (entity == null || !CanMakeAnnotative(entity))
                        {
                            continue;
                        }

                        bool was = entity.Annotative == DxfAnnotativeStates.True;

                        if (was == yes)
                        {
                            continue;
                        }

                        handles.Add(handle);
                        records.Add(
                            new CadEditRecord(
                                CadEditRecordKind.PropertyChanged,
                                handle,
                                "Annotative",
                                was ? "Yes" : "No",
                                target
                            )
                        );
                    }

                    if (handles.Count > 0)
                    {
                        string refusal = null;
                        c.Apply(records, s =>
                        {
                            foreach (string handle in handles)
                            {
                                if (s.IsHandled(handle))
                                {
                                    continue;
                                }

                                DxfEntity entity = s.Document.FindEntity(handle);

                                if (entity != null)
                                {
                                    refusal = refusal ?? SetAnnotative(s.Database, entity, yes);
                                }
                            }
                        });

                        if (refusal != null)
                        {
                            c.Write(refusal);
                        }
                    }

                    if (unsupportedAnnotative)
                    {
                        c.Write(CadTexts.Get("cmd.change.annotative-leader-tolerance-are-not-supported"));
                    }
                }
            }
        }

        /// <summary>The shared text across selected entities, or "varies" when any two disagree.</summary>
        private static string CommonEntityText(
            CadCommandContext c,
            Func<DxfEntity, string> read,
            StringComparer comparer = null
        )
        {
            StringComparer eq = comparer ?? StringComparer.Ordinal;
            string shared = null;
            bool first = true;

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                string value = read(entity) ?? string.Empty;

                if (first)
                {
                    shared = value;
                    first = false;
                }
                else if (!eq.Equals(shared, value))
                {
                    return "varies";
                }
            }

            return shared ?? "varies";
        }

        /// <summary>The shared numeric value across selected entities formatted with <see cref="Length(double)"/>, or "varies".</summary>
        private static string CommonEntityReal(CadCommandContext c, Func<DxfEntity, double> read)
        {
            double shared = 0.0;
            bool first = true;

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                double value = read(entity);

                if (first)
                {
                    shared = value;
                    first = false;
                }
                else if (Math.Abs(shared - value) > 1E-9)
                {
                    return "varies";
                }
            }

            return first ? "varies" : Length(c, shared);
        }

        /// <summary>The shared elevation across selected entities formatted with <see cref="Length(double)"/>, or "varies".</summary>
        private static string CommonElevation(CadCommandContext c)
        {
            double shared = 0.0;
            bool first = true;

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                if (!TryGetElevation(entity, out double z))
                {
                    return "varies";
                }

                if (first)
                {
                    shared = z;
                    first = false;
                }
                else if (Math.Abs(shared - z) > 1E-9)
                {
                    return "varies";
                }
            }

            return first ? "varies" : Length(c, shared);
        }

        private static bool TryGetElevation(DxfEntity entity, out double z)
        {
            switch (entity)
            {
                case DxfLine line:
                    if (Math.Abs(line.StartPoint.Z - line.EndPoint.Z) > 1E-9)
                    {
                        z = 0.0;
                        return false;
                    }

                    z = line.StartPoint.Z;
                    return true;
                case DxfCircle circle:
                    z = circle.Center.Z;
                    return true;
                case DxfArc arc:
                    z = arc.Center.Z;
                    return true;
                case DxfDBText text:
                    z = text.Position.Z;
                    return true;
                case DxfMText mtext:
                    z = mtext.Location.Z;
                    return true;
                case DxfEllipse ellipse:
                    if (
                        Math.Abs(ellipse.MajorAxis.Z) > 1E-9
                        || Math.Abs(ellipse.Normal.X) > 1E-9
                        || Math.Abs(ellipse.Normal.Y) > 1E-9
                    )
                    {
                        z = 0.0;
                        return false;
                    }

                    z = ellipse.Center.Z;
                    return true;
                case DxfSpline spline:
                    return TryUniformSplineZ(spline, out z);
                case DxfBlockReference block:
                    z = block.Position.Z;
                    return true;
                case DxfDBPoint point:
                    z = point.Position.Z;
                    return true;
                case DxfPolyline polyline:
                    z = polyline.Elevation;
                    return true;
                case DxfPolyline2d polyline2d:
                    z = polyline2d.Elevation;
                    return true;
                case DxfHatch hatch:
                    z = hatch.Normal.Z < 0.0 ? -hatch.Elevation : hatch.Elevation;
                    return true;
                case DxfSolid solid:
                {
                    double first = solid.GetPointAt(0).Z;

                    for (short i = 1; i < 4; i++)
                    {
                        if (Math.Abs(solid.GetPointAt(i).Z - first) > 1E-9)
                        {
                            z = 0.0;
                            return false;
                        }
                    }

                    z = first;
                    return true;
                }
                case DxfFace face:
                {
                    double first = face.GetVertexAt(0).Z;

                    for (short i = 1; i < 4; i++)
                    {
                        if (Math.Abs(face.GetVertexAt(i).Z - first) > 1E-9)
                        {
                            z = 0.0;
                            return false;
                        }
                    }

                    z = first;
                    return true;
                }
                case DxfRay ray:
                    if (Math.Abs(ray.UnitDir.Z) > 1E-9)
                    {
                        z = 0.0;
                        return false;
                    }

                    z = ray.BasePoint.Z;
                    return true;
                case DxfXline xline:
                    if (Math.Abs(xline.UnitDir.Z) > 1E-9)
                    {
                        z = 0.0;
                        return false;
                    }

                    z = xline.BasePoint.Z;
                    return true;
                case DxfLeader leader when leader.NumVertices > 0:
                {
                    double first = leader.VertexAt(0).Z;

                    for (int i = 1; i < leader.NumVertices; i++)
                    {
                        if (Math.Abs(leader.VertexAt(i).Z - first) > 1E-9)
                        {
                            z = 0.0;
                            return false;
                        }
                    }

                    z = first;
                    return true;
                }
                case DxfDimension dimension:
                    if (Math.Abs(dimension.Normal.X) > 1E-9 || Math.Abs(dimension.Normal.Y) > 1E-9)
                    {
                        z = 0.0;
                        return false;
                    }

                    z = dimension.Normal.Z < 0.0 ? -dimension.Elevation : dimension.Elevation;
                    return true;
                case DxfTolerance tolerance:
                    z = tolerance.Location.Z;
                    return true;
                case DxfWipeout wipeout:
                    wipeout.GetOrientation(out GeoPoint3 origin, out GeoVector3 u, out GeoVector3 v);

                    if (Math.Abs(u.Z) > 1E-9 || Math.Abs(v.Z) > 1E-9)
                    {
                        z = 0.0;
                        return false;
                    }

                    z = origin.Z;
                    return true;
                default:
                    z = 0.0;
                    return false;
            }
        }

        private static bool TryUniformSplineZ(DxfSpline spline, out double z)
        {
            int count = spline.NumControlPoints;

            if (count > 0)
            {
                double first = spline.GetControlPointAt(0).Z;

                for (int i = 1; i < count; i++)
                {
                    if (Math.Abs(spline.GetControlPointAt(i).Z - first) > 1E-9)
                    {
                        z = 0.0;
                        return false;
                    }
                }

                z = first;
                return true;
            }

            count = spline.NumFitPoints;

            if (count > 0)
            {
                double first = spline.GetFitPointAt(0).Z;

                for (int i = 1; i < count; i++)
                {
                    if (Math.Abs(spline.GetFitPointAt(i).Z - first) > 1E-9)
                    {
                        z = 0.0;
                        return false;
                    }
                }

                z = first;
                return true;
            }

            z = 0.0;
            return false;
        }

        /// <summary>A transparency as the prompt offers it: ByLayer, ByBlock, or a per cent from 0 to 90.</summary>
        private static string ChangeTransparencyText(DxfTransparency transparency)
        {
            if (transparency.IsByBlock)
            {
                return "ByBlock";
            }

            if (!transparency.IsByAlpha)
            {
                return "ByLayer";
            }

            return (
                (int)Math.Round((255 - transparency.Alpha) * 100.0 / 255.0, MidpointRounding.AwayFromZero)
            ).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// A lineweight typed at -LWEIGHT, -LAYER, VPLAYER, CHPROP or CHANGE: ByLayer, ByBlock, Default or a width in
        /// millimetres (LWUNITS = 1) or inches (LWUNITS = 0), rounded to AutoCAD's nearest with a word where it is not
        /// one; false, with the line AutoCAD writes, where it is not a lineweight.
        /// </summary>
        private static bool ChangeWeight(CadCommandContext c, string typed, out DxfLineWeight weight)
        {
            weight = DxfLineWeight.ByLayer;

            if (string.Equals(typed, "ByLayer", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(typed, "ByBlock", StringComparison.OrdinalIgnoreCase))
            {
                weight = DxfLineWeight.ByBlock;
                return true;
            }

            if (string.Equals(typed, "Default", StringComparison.OrdinalIgnoreCase))
            {
                weight = DxfLineWeight.ByLineWeightDefault;
                return true;
            }

            if (
                !double.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out double width)
                || double.IsNaN(width)
                || double.IsInfinity(width)
            )
            {
                c.Write(CadTexts.Get("cmd.change.a-weight-in-lineweight-units-is"));
                return false;
            }

            if (width < 0.0)
            {
                c.Write(CadTexts.Get("cmd.change.invalid-lweight-number"));
                return false;
            }

            bool inches = LineweightsInInches(c.Session);
            double hundredths = inches ? width * 2540.0 : width * 100.0;
            int nearest = NearestLineweight(hundredths);
            bool rounded = inches
                ? Math.Abs(LineweightInches(nearest) - width) > 1E-9
                : Math.Abs(nearest - hundredths) > 1E-9;

            if (rounded)
            {
                c.Write(
                    CadTexts.Format(
                        "cmd.change.lineweight-rounded-to-nearest-valid-value",
                        LineweightRoundedText((DxfLineWeight)nearest, inches)
                    )
                );
            }

            weight = (DxfLineWeight)nearest;
            return true;
        }

        /// <summary>Sets a property of each selected entity, as one edit of the command: the records of those that have it changed.</summary>
        private static void ChangeEach(
            CadCommandContext c,
            string label,
            Func<DxfEntity, string> was,
            string now,
            Action<DxfEntity> write
        ) => ChangeEach(c, c.Selected, label, was, now, write);

        /// <summary>Sets a property of each entity in <paramref name="selected"/>, as one edit of the command.</summary>
        private static void ChangeEach(
            CadCommandContext c,
            IReadOnlyList<string> selected,
            string label,
            Func<DxfEntity, string> was,
            string now,
            Action<DxfEntity> write,
            IReadOnlyList<CadEditRecord> extraRecords = null
        )
        {
            var handles = new List<string>();
            var records = new List<CadEditRecord>();
            // Esc stops it at any object: the one edit takes itself back.
            using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.change.changing-objects"));

            foreach (string handle in selected)
            {
                meter.ThrowIfCancelled();
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                handles.Add(handle);
                records.Add(new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, label, was(entity), now));
            }

            if (extraRecords != null && extraRecords.Count > 0)
            {
                records.AddRange(extraRecords);
            }

            if (handles.Count == 0)
            {
                return;
            }

            CadEditResult result = c.Apply(records, s =>
            {
                foreach (string handle in handles)
                {
                    meter.ThrowIfCancelled();

                    if (s.IsHandled(handle))
                    {
                        continue;
                    }

                    DxfEntity entity = s.Document.FindEntity(handle);

                    if (entity != null)
                    {
                        write(entity);
                    }
                }
            });

            if (!result.Succeeded)
            {
                meter.Token.ThrowIfCancellationRequested();
            }
        }

        private static bool IsNonPlanarSpline(DxfEntity entity) =>
            entity is DxfSpline spline && !TryUniformSplineZ(spline, out _);

        private static List<string> FilterUcsParallelForChange(CadCommandContext c, List<string> found)
        {
            var kept = new List<string>(found.Count);

            foreach (string handle in found)
            {
                if (!IsNonPlanarSpline(c.Document.FindEntity(handle)))
                {
                    kept.Add(handle);
                }
            }

            return kept;
        }

        private static void ReportNotParallelToUcs(CadCommandContext c, IReadOnlyList<string> found)
        {
            int nonParallel = 0;

            foreach (string handle in found)
            {
                if (IsNonPlanarSpline(c.Document.FindEntity(handle)))
                {
                    nonParallel++;
                }
            }

            if (nonParallel > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.change.were-not-parallel-to-the-ucs",
                        nonParallel,
                        nonParallel.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }
        }

        private enum ElevationAction
        {
            Move,
            DifferingZ,
            Unsupported,
        }

        private static ElevationAction ClassifyElevation(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfLine line:
                    return Math.Abs(line.StartPoint.Z - line.EndPoint.Z) > 1E-9
                        ? ElevationAction.DifferingZ
                        : ElevationAction.Move;
                case DxfCircle _:
                case DxfArc _:
                case DxfDBText _:
                case DxfMText _:
                case DxfBlockReference _:
                case DxfDBPoint _:
                case DxfPolyline _:
                case DxfPolyline2d _:
                case DxfHatch _:
                    return ElevationAction.Move;
                case DxfEllipse ellipse:
                    return TryGetElevation(ellipse, out _) ? ElevationAction.Move : ElevationAction.DifferingZ;
                case DxfSolid solid:
                    return TryGetElevation(solid, out _) ? ElevationAction.Move : ElevationAction.DifferingZ;
                case DxfFace face:
                    return TryGetElevation(face, out _) ? ElevationAction.Move : ElevationAction.DifferingZ;
                case DxfSpline spline:
                    return TryUniformSplineZ(spline, out _) ? ElevationAction.Move : ElevationAction.DifferingZ;
                case DxfLeader leader when leader.NumVertices > 0:
                    return ElevationAction.Move;
                case DxfRay ray:
                    return Math.Abs(ray.UnitDir.Z) > 1E-9 ? ElevationAction.Unsupported : ElevationAction.Move;
                case DxfXline xline:
                    return Math.Abs(xline.UnitDir.Z) > 1E-9 ? ElevationAction.Unsupported : ElevationAction.Move;
                case DxfDimension dimension:
                    return Math.Abs(dimension.Normal.X) > 1E-9 || Math.Abs(dimension.Normal.Y) > 1E-9
                        ? ElevationAction.Unsupported
                        : ElevationAction.Move;
                case DxfPolyline3d _:
                    return ElevationAction.DifferingZ;
                default:
                    return ElevationAction.Unsupported;
            }
        }

        private static void ApplyElevation(CadCommandContext c, double level)
        {
            var handles = new List<string>();
            var extraRecords = new List<CadEditRecord>();
            var unsupportedKinds = new List<string>();
            bool hasDifferingZ = false;
            bool disassociatedHatch = false;

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                switch (ClassifyElevation(entity))
                {
                    case ElevationAction.Move:
                        handles.Add(handle);

                        if (entity is DxfHatch hatch && hatch.Associative)
                        {
                            disassociatedHatch = true;
                            extraRecords.Add(
                                new CadEditRecord(
                                    CadEditRecordKind.PropertyChanged,
                                    handle,
                                    "Associative",
                                    "True",
                                    "False"
                                )
                            );
                        }

                        break;
                    case ElevationAction.DifferingZ:
                        hasDifferingZ = true;
                        break;
                    case ElevationAction.Unsupported:
                        unsupportedKinds.Add(ChangeKindName(entity));
                        break;
                }
            }

            ChangeEach(c, handles, "Elevation", e => null, Length(level), e => SetElevation(e, level), extraRecords);

            if (hasDifferingZ)
            {
                c.Write(CadTexts.Get("cmd.change.cannot-change-elevation-of-objects-with"));
            }

            foreach (string kind in unsupportedKinds)
            {
                c.Write(CadTexts.Format("cmd.change.cannot-change-elevation-of", kind));
            }

            if (disassociatedHatch)
            {
                c.Write(CadHatchAssociation.DisassociatedNotice);
            }
        }

        private static void ApplyThickness(CadCommandContext c, double depth)
        {
            var handles = new List<string>();
            var unsupportedKinds = new List<string>();
            var seenKinds = new HashSet<string>(StringComparer.Ordinal);

            foreach (string handle in c.Selected)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity == null)
                {
                    continue;
                }

                if (CadPropertyEditor.TryGetThickness(entity, out _))
                {
                    handles.Add(handle);
                }
                else
                {
                    string kind = ChangeKindName(entity);

                    if (seenKinds.Add(kind))
                    {
                        unsupportedKinds.Add(kind);
                    }
                }
            }

            ChangeEach(
                c,
                handles,
                "Thickness",
                e => null,
                Length(depth),
                e => CadPropertyEditor.TrySetThickness(e, depth)
            );

            foreach (string kind in unsupportedKinds)
            {
                c.Write(CadTexts.Format("cmd.change.cannot-change-thickness-for", kind));
            }
        }

        /// <summary>The entity type label AutoCAD 2021 writes in CHANGE/CHPROP elevation and thickness refusal lines.</summary>
        private static string ChangeKindName(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfMText _:
                    return "MTEXT";
                case DxfEllipse _:
                    return "ELLIPSE";
                case DxfSpline _:
                    return "SPLINE";
                case DxfLeader _:
                    return "LEADER";
                case DxfHatch _:
                    return "HATCH";
                case DxfTable _:
                    return "ACAD_TABLE";
                case DxfBlockReference _:
                    return "BLOCKs";
                case DxfDimension _:
                    return "DIMENSION";
                case DxfTolerance _:
                    return "TOLERANCE";
                case DxfRay _:
                    return "RAY";
                case DxfXline _:
                    return "XLINE";
                case DxfMLeader _:
                    return "MULTILEADER";
                case DxfWipeout _:
                    return "WIPEOUT";
                case DxfFace _:
                    return "3DFACEs";
                case DxfPolyline3d _:
                    return "3D Polylines";
                case DxfViewport _:
                    return "Viewports";
                case DxfRasterImage _:
                    return "IMAGE";
                default:
                    return entity.DxfName;
            }
        }

        private static string EntityMaterialName(DxfDatabase db, DxfEntity entity)
        {
            string handle = entity.Item.File.CommonValueOf(entity.Item, 347)?.Trim();

            if (string.IsNullOrEmpty(handle))
            {
                return "ByLayer";
            }

            DxfDBDictionary dict = db.MaterialDictionary;

            if (dict != null)
            {
                foreach (DxfDBDictionaryEntry entry in dict)
                {
                    if (
                        entry.Value != null
                        && string.Equals(entry.Value.Handle, handle, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        return entry.Key;
                    }
                }
            }

            return "ByLayer";
        }

        /// <summary>Gives a supported entity the elevation, as AutoCAD's Elev does, keeping INSERT attributes at their original Z and dropping HATCH associativity.</summary>
        private static void SetElevation(DxfEntity entity, double level)
        {
            switch (entity)
            {
                case DxfLine line:
                    line.StartPoint = new GeoPoint3(line.StartPoint.X, line.StartPoint.Y, level);
                    line.EndPoint = new GeoPoint3(line.EndPoint.X, line.EndPoint.Y, level);
                    break;
                case DxfCircle circle:
                    circle.Center = new GeoPoint3(circle.Center.X, circle.Center.Y, level);
                    break;
                case DxfArc arc:
                    arc.Center = new GeoPoint3(arc.Center.X, arc.Center.Y, level);
                    break;
                case DxfDBText text:
                    text.TransformBy(GeoTransform3.Translation(new GeoVector3(0.0, 0.0, level - text.Position.Z)));
                    break;
                case DxfMText mtext:
                    mtext.Location = new GeoPoint3(mtext.Location.X, mtext.Location.Y, level);
                    break;
                case DxfEllipse ellipse:
                    ellipse.Center = new GeoPoint3(ellipse.Center.X, ellipse.Center.Y, level);
                    break;
                case DxfBlockReference block:
                {
                    double dz = level - block.Position.Z;

                    if (Math.Abs(dz) > 1E-12)
                    {
                        block.Position = new GeoPoint3(block.Position.X, block.Position.Y, level);

                        if (block.AttributeCollection.Count > 0)
                        {
                            GeoTransform3 undoAttributes = GeoTransform3.Translation(new GeoVector3(0.0, 0.0, -dz));

                            foreach (DxfAttributeReference attribute in block.AttributeCollection)
                            {
                                attribute.TransformBy(undoAttributes);
                            }
                        }
                    }

                    break;
                }
                case DxfDBPoint point:
                    point.Position = new GeoPoint3(point.Position.X, point.Position.Y, level);
                    break;
                case DxfPolyline polyline:
                    polyline.Elevation = level;
                    break;
                case DxfPolyline2d polyline2d:
                    polyline2d.Elevation = level;
                    break;
                case DxfHatch hatch:
                    hatch.Elevation = hatch.Normal.Z < 0.0 ? -level : level;

                    if (hatch.Associative)
                    {
                        hatch.Associative = false;
                    }

                    break;
                case DxfSolid solid:
                    solid.TransformBy(
                        GeoTransform3.Translation(new GeoVector3(0.0, 0.0, level - solid.GetPointAt(0).Z))
                    );
                    break;
                case DxfFace face:
                    face.TransformBy(
                        GeoTransform3.Translation(new GeoVector3(0.0, 0.0, level - face.GetVertexAt(0).Z))
                    );
                    break;
                case DxfRay ray:
                    ray.BasePoint = new GeoPoint3(ray.BasePoint.X, ray.BasePoint.Y, level);
                    break;
                case DxfXline xline:
                    xline.BasePoint = new GeoPoint3(xline.BasePoint.X, xline.BasePoint.Y, level);
                    break;
                case DxfSpline spline:
                    if (TryUniformSplineZ(spline, out double splineZ))
                    {
                        spline.TransformBy(GeoTransform3.Translation(new GeoVector3(0.0, 0.0, level - splineZ)));
                    }

                    break;
                case DxfLeader leader when leader.NumVertices > 0:
                    leader.TransformBy(
                        GeoTransform3.Translation(new GeoVector3(0.0, 0.0, level - leader.VertexAt(0).Z))
                    );
                    break;
                case DxfDimension dimension:
                {
                    double oldZ = dimension.Normal.Z < 0.0 ? -dimension.Elevation : dimension.Elevation;
                    dimension.TransformBy(GeoTransform3.Translation(new GeoVector3(0.0, 0.0, level - oldZ)));
                    break;
                }
            }
        }
    }
}
