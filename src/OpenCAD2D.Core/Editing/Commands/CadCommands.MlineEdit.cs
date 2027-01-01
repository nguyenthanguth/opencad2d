using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// MLEDIT typed, as AutoCAD 2021's console asks it ("Enter mline editing option [CC/OC/MC/CT/OT/MT/CJ/AV/DV/CS/CA/WA]:"; its
    /// window shows a dialog of the same twelve tools): the closed, open and merged crosses and tees, the corner joint, the
    /// vertex added and deleted, a cut of one element or of all, and the weld that closes the cuts between two picks.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] MlineEditOptions =
        {
            "CC",
            "OC",
            "MC",
            "CT",
            "OT",
            "MT",
            "CJ",
            "AV",
            "DV",
            "CS",
            "CA",
            "WA",
        };

        /// <summary>
        /// MLEDIT: an option, then "Select first mline:" and "Select second mline:" (the crosses, tees and corner joint) or
        /// "Select mline:" (the others, with "Select second point:" for the cuts and the weld), asked again as "Select first
        /// mline or [Undo]:" once one pair was tried. A pick that is not a multiline is "Please pick mlines only."; two that do
        /// not meet "These multilines do not intersect."; the second point of a cut on another multiline "Please pick the same
        /// mline.". Undo takes back the last edit of the command. Enter ends it.
        /// </summary>
        private static IEnumerable<CadPrompt> MlineEdit(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.mline-edit.enter-mline-editing-option"),
                MlineEditOptions
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            foreach (CadPrompt prompt in MlineEditWith(c, c.Input.Text))
            {
                yield return prompt;
            }
        }

        /// <summary>The picks of an MLEDIT option, as <see cref="MlineEdit"/> asks them once the option is chosen.</summary>
        private static IEnumerable<CadPrompt> MlineEditWith(CadCommandContext c, string option)
        {
            bool joins = Array.IndexOf(MlineEditOptions, option) < 7;
            bool cuts = option == "CS" || option == "CA" || option == "WA";
            var steps = new List<List<KeyValuePair<string, DxfMlineBuilder>>>();
            bool tried = false;

            while (true)
            {
                DxfUnknownEntity first = null;
                GeoPoint2 firstAt = default;
                bool undone = false;

                while (first == null && !undone)
                {
                    yield return CadPrompt
                        .ForEntity(
                            joins
                                ? CadTexts.Get("cmd.mline-edit.select-first-mline")
                                : CadTexts.Get("cmd.mline-edit.select-mline"),
                            tried ? new[] { "Undo" } : null
                        )
                        .MissingQuietly();

                    if (c.Input.Is("Undo"))
                    {
                        MlineUndo(c, steps);
                        tried = false;

                        if (steps.Count == 0)
                        {
                            c.Write(CadTexts.Get("cmd.common.completely-undone"));
                        }

                        undone = true;
                    }
                    else if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }
                    else if (MlinePicked(c) is DxfUnknownEntity picked)
                    {
                        if (MlineLocked(c, picked))
                        {
                            c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                            continue;
                        }

                        first = picked;
                        firstAt = c.Input.Point;
                    }
                    else
                    {
                        c.Write(CadTexts.Get("cmd.mline-edit.please-pick-mlines-only"));
                    }
                }

                if (undone)
                {
                    continue;
                }

                DxfUnknownEntity second = null;
                GeoPoint2 secondAt = default;

                while ((joins || cuts) && second == null)
                {
                    yield return CadPrompt
                        .ForEntity(
                            joins
                                ? CadTexts.Get("cmd.mline-edit.select-second-mline")
                                : CadTexts.Get("cmd.mline-edit.select-second-point")
                        )
                        .MissingQuietly();

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    if (MlinePicked(c) is DxfUnknownEntity picked)
                    {
                        if (MlineLocked(c, picked))
                        {
                            c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                            continue;
                        }

                        if (cuts && !string.Equals(picked.Handle, first.Handle, StringComparison.OrdinalIgnoreCase))
                        {
                            c.Write(CadTexts.Get("cmd.mline-edit.please-pick-the-same-mline"));
                            continue;
                        }

                        second = picked;
                        secondAt = c.Input.Point;
                    }
                    else
                    {
                        c.Write(
                            cuts
                                ? CadTexts.Get("cmd.mline-edit.please-pick-the-same-mline")
                                : CadTexts.Get("cmd.mline-edit.please-pick-mlines-only")
                        );
                    }
                }

                tried = true;

                bool tee = option == "CT" || option == "OT" || option == "MT";

                if (
                    (option == "CJ" && (IsClosedMline(first) || IsClosedMline(second))) || (tee && IsClosedMline(first))
                )
                {
                    // AutoCAD 2021 refuses a corner joint of a closed multiline, and a tee whose stem is closed.
                    c.Write(CadTexts.Get("cmd.mline-edit.invalid-operation-on-a-closed-multiline"));
                }
                else if (joins)
                {
                    if (string.Equals(first.Handle, second.Handle, StringComparison.OrdinalIgnoreCase))
                    {
                        // The same multiline twice: AutoCAD 2021 says nothing and asks for the first again, but for a corner joint.
                        if (option == "CJ")
                        {
                            c.Write(CadTexts.Get("cmd.mline-edit.these-multilines-do-not-intersect"));
                        }
                    }
                    else if (!MlineJoin(c, option, first, firstAt, second, secondAt, steps))
                    {
                        c.Write(CadTexts.Get("cmd.mline-edit.these-multilines-do-not-intersect"));
                    }
                }
                else
                {
                    MlineEditOne(c, option, first, firstAt, secondAt, steps);
                }
            }
        }

        /// <summary>Whether a multiline is closed.</summary>
        private static bool IsClosedMline(DxfUnknownEntity mline) => new DxfMlineBuilder(mline).IsClosed;

        /// <summary>The multiline the answer to an Entity prompt picked; null where it is another entity.</summary>
        private static DxfEntity MlinePicked(CadCommandContext c)
        {
            DxfEntity entity = c.Input.Handles.Count > 0 ? c.Document.FindEntity(c.Input.Handles[0]) : null;
            return entity != null && CadMlineEdit.IsMline(entity) ? entity : null;
        }

        /// <summary>Whether a multiline sits on a locked layer or outside the REFEDIT working set.</summary>
        private static bool MlineLocked(CadCommandContext c, DxfEntity entity)
        {
            if (CadLayerEditor.IsLocked(c.Database, entity.Layer))
            {
                return true;
            }

            Func<string, bool> held = c.Document.RefEditLockTest();
            return held != null && held(entity.Handle);
        }

        /// <summary>The crossing, tee or corner of two multilines picked, written into their records; false where the two do not meet as the option needs.</summary>
        private static bool MlineJoin(
            CadCommandContext c,
            string option,
            DxfUnknownEntity first,
            GeoPoint2 firstAt,
            DxfUnknownEntity second,
            GeoPoint2 secondAt,
            List<List<KeyValuePair<string, DxfMlineBuilder>>> steps
        )
        {
            var before = new List<KeyValuePair<string, DxfMlineBuilder>>
            {
                new KeyValuePair<string, DxfMlineBuilder>(first.Handle, new DxfMlineBuilder(first)),
                new KeyValuePair<string, DxfMlineBuilder>(second.Handle, new DxfMlineBuilder(second)),
            };
            var a = new DxfMlineBuilder(first);
            var b = new DxfMlineBuilder(second);
            GeoPoint3 pickFirst = P3(firstAt, a.Points.Count > 0 ? a.Points[0].Z : 0.0);
            GeoPoint3 pickSecond = P3(secondAt, b.Points.Count > 0 ? b.Points[0].Z : 0.0);
            CadMlineEdit.Joint joint =
                option[0] == 'C' ? CadMlineEdit.Joint.Closed
                : option[0] == 'O' ? CadMlineEdit.Joint.Open
                : CadMlineEdit.Joint.Merged;
            bool changesSecond = joint != CadMlineEdit.Joint.Closed || option == "CJ";
            bool selfIntersecting = false;
            bool ok;

            if (option == "CC" || option == "OC" || option == "MC" || option == "CJ")
            {
                // The crosses and the corner joint work on the pair of segments nearest the picks, not on the ones picked.
                CadMlineEdit.PairKind pair = CadMlineEdit.FindPair(
                    a,
                    pickFirst,
                    b,
                    pickSecond,
                    out int pairA,
                    out int pairB
                );

                if (pair == CadMlineEdit.PairKind.NoMeeting)
                {
                    return false;
                }

                if (pair == CadMlineEdit.PairKind.Refused && option != "CJ")
                {
                    c.Write(CadTexts.Get("cmd.mline-edit.invalid-operation-on-a-self-intersecting"));
                    return true;
                }

                if (pair == CadMlineEdit.PairKind.Refused)
                {
                    // AutoCAD 2021 says nothing of a corner it cannot make and leaves the first multiline's start caps off.
                    a.SuppressStartCaps = true;
                    ok = true;
                    changesSecond = false;
                }
                else if (option == "CJ")
                {
                    ok = CadMlineEdit.Corner(a, pairA, pickFirst, b, pairB, pickSecond);
                }
                else
                {
                    CadMlineEdit.Cross(a, pairA, pickFirst, b, pairB, pickSecond, joint, out selfIntersecting);
                    ok = true;
                    changesSecond = joint != CadMlineEdit.Joint.Closed;
                }
            }
            else
            {
                // A tee works on the pair of segments nearest the picks, as the crosses do, and not on the ones picked.
                CadMlineEdit.PairKind pair = CadMlineEdit.FindTeePair(
                    a,
                    pickFirst,
                    b,
                    pickSecond,
                    out int pairA,
                    out int pairB
                );

                if (pair == CadMlineEdit.PairKind.NoMeeting)
                {
                    return false;
                }

                if (pair == CadMlineEdit.PairKind.Refused)
                {
                    // AutoCAD 2021 says the stem would run through itself and puts its start caps off, changing nothing else.
                    a.SuppressStartCaps = true;
                    c.Write(CadTexts.Get("cmd.mline-edit.invalid-operation-on-a-self-intersecting"));

                    if (
                        MlineWrite(
                            c,
                            new List<KeyValuePair<string, DxfMlineBuilder>>
                            {
                                new KeyValuePair<string, DxfMlineBuilder>(first.Handle, a),
                            }
                        )
                    )
                    {
                        steps.Add(before.GetRange(0, 1));
                    }

                    return true;
                }

                ok = CadMlineEdit.Tee(a, pairA, pickFirst, b, pairB, joint, out selfIntersecting);
                changesSecond &= !selfIntersecting;
            }

            if (!ok)
            {
                return false;
            }

            if (selfIntersecting && option != "CT" && option != "OT" && option != "MT")
            {
                // AutoCAD 2021 breaks the elements one by one and stops with this at the one whose break runs past a corner,
                // the elements before it left broken.
                var broken = new List<KeyValuePair<string, DxfMlineBuilder>>();
                var wasBroken = new List<KeyValuePair<string, DxfMlineBuilder>>();

                for (int i = 0; i < 2; i++)
                {
                    DxfMlineBuilder now = i == 0 ? a : b;

                    if (!SameRecord(now, before[i].Value))
                    {
                        broken.Add(new KeyValuePair<string, DxfMlineBuilder>(before[i].Key, now));
                        wasBroken.Add(before[i]);
                    }
                }

                if (broken.Count > 0 && MlineWrite(c, broken))
                {
                    steps.Add(wasBroken);
                }

                c.Write(CadTexts.Get("cmd.mline-edit.invalid-operation-on-a-self-intersecting"));
                return true;
            }

            var after = new List<KeyValuePair<string, DxfMlineBuilder>>
            {
                new KeyValuePair<string, DxfMlineBuilder>(first.Handle, a),
            };

            if (changesSecond)
            {
                after.Add(new KeyValuePair<string, DxfMlineBuilder>(second.Handle, b));
            }

            if (MlineWrite(c, after))
            {
                steps.Add(before.GetRange(0, changesSecond ? 2 : 1));
            }

            if (selfIntersecting)
            {
                // AutoCAD 2021 stops the elements that meet in front of a corner and says so, leaving the other multiline whole.
                c.Write(CadTexts.Get("cmd.mline-edit.invalid-operation-on-a-self-intersecting"));
            }

            return true;
        }

        /// <summary>Whether two builders write the same record.</summary>
        private static bool SameRecord(DxfMlineBuilder one, DxfMlineBuilder other)
        {
            IReadOnlyList<DxfTypedValue> x = one.Build().Groups;
            IReadOnlyList<DxfTypedValue> y = other.Build().Groups;

            if (x.Count != y.Count)
            {
                return false;
            }

            for (int i = 0; i < x.Count; i++)
            {
                if (x[i].TypeCode != y[i].TypeCode || x[i].Value != y[i].Value)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The vertex, cut or weld of an option that works on one multiline, written into its record.</summary>
        private static void MlineEditOne(
            CadCommandContext c,
            string option,
            DxfUnknownEntity entity,
            GeoPoint2 firstAt,
            GeoPoint2 secondAt,
            List<List<KeyValuePair<string, DxfMlineBuilder>>> steps
        )
        {
            var before = new KeyValuePair<string, DxfMlineBuilder>(entity.Handle, new DxfMlineBuilder(entity));
            var builder = new DxfMlineBuilder(entity);
            double z = builder.Points.Count > 0 ? builder.Points[0].Z : 0.0;
            GeoPoint3 pick = P3(firstAt, z);

            if (option == "AV")
            {
                if (!CadMlineEdit.AddVertex(builder, pick))
                {
                    return;
                }
            }
            else if (option == "DV")
            {
                if (!CadMlineEdit.DeleteVertex(builder, pick))
                {
                    return;
                }
            }
            else
            {
                GeoPoint3 secondPick = P3(secondAt, z);
                CadMlineEdit.Nearest(builder, pick, out int segment, out int element);
                CadMlineEdit.Nearest(builder, secondPick, out int secondSegment, out int _);
                CadMlineEdit.Cut(
                    builder,
                    segment,
                    element,
                    option != "CS",
                    pick,
                    secondSegment,
                    secondPick,
                    option == "WA"
                );
            }

            try
            {
                if (SameRecord(builder, before.Value))
                {
                    return;
                }
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
            {
                return;
            }

            if (
                MlineWrite(
                    c,
                    new List<KeyValuePair<string, DxfMlineBuilder>>
                    {
                        new KeyValuePair<string, DxfMlineBuilder>(entity.Handle, builder),
                    }
                )
            )
            {
                steps.Add(new List<KeyValuePair<string, DxfMlineBuilder>> { before });
            }
        }

        /// <summary>Writes the records of some multilines from their builders, one edit; false when a builder is degenerate or refused.</summary>
        private static bool MlineWrite(CadCommandContext c, List<KeyValuePair<string, DxfMlineBuilder>> builders)
        {
            foreach (KeyValuePair<string, DxfMlineBuilder> each in builders)
            {
                try
                {
                    each.Value.Build();
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
                {
                    return false;
                }
            }

            var planned = new List<CadEditRecord>();

            foreach (KeyValuePair<string, DxfMlineBuilder> each in builders)
            {
                planned.Add(new CadEditRecord(CadEditRecordKind.Reshaped, each.Key));
            }

            return c.Apply(planned, s =>
            {
                foreach (KeyValuePair<string, DxfMlineBuilder> each in builders)
                {
                    each.Value.Rebuild((DxfUnknownEntity)s.Document.FindEntity(each.Key));
                }
            }).Succeeded;
        }

        /// <summary>Takes back the last edit of the command: the multilines it changed written again from what they were.</summary>
        private static void MlineUndo(CadCommandContext c, List<List<KeyValuePair<string, DxfMlineBuilder>>> steps)
        {
            if (steps.Count == 0)
            {
                return;
            }

            List<KeyValuePair<string, DxfMlineBuilder>> last = steps[steps.Count - 1];
            steps.RemoveAt(steps.Count - 1);
            MlineWrite(c, last);
        }
    }
}
