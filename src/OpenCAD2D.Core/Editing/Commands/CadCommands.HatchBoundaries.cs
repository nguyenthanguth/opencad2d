using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The commands that work on the boundaries of a hatch already made, as AutoCAD 2021 runs them and as the Hatch Editor tab
    /// starts them: HATCHGENERATEBOUNDARY, HATCHSETBOUNDARY and the typed -HATCHEDIT with its Disassociate, Style, Properties,
    /// DRaw order, ADd boundaries, Remove boundaries, recreate Boundary, ASsociate, separate Hatches, Origin, ANnotative, hatch
    /// COlor, LAyer and Transparency.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static void AddHatchBoundariesTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("HATCHGENERATEBOUNDARY", HatchGenerateBoundary, true));
            registry.Add(new CadCommand("HATCHSETBOUNDARY", HatchSetBoundary));
            registry.Add(new CadCommand("-HATCHEDIT", HatchEditTyped, true));
        }

        private static readonly string[] HatchEditOptions =
        {
            "DIsassociate",
            "Style",
            "Properties",
            "DRaw order", // not translated: keywords
            "ADd boundaries", // not translated: keywords
            "Remove boundaries", // not translated: keywords
            "recreate Boundary", // not translated: keywords
            "ASsociate",
            "separate Hatches", // not translated: keywords
            "Origin",
            "ANnotative",
            "hatch COlor", // not translated: keywords
            "LAyer",
            "Transparency",
        };

        /// <summary>
        /// HATCHGENERATEBOUNDARY: "Select hatch objects:" (the hatches selected before it are taken instead), then a closed
        /// polyline on the current layer round each loop of each hatch, a circle for a loop that is one whole circle, as AutoCAD
        /// 2021 makes them (probed: a square hatched round a circle gave a polyline and a CIRCLE, on the current layer, nothing
        /// said); the objects follow nothing and the hatch is left as it is. A loop with an ellipse or a spline edge is passed
        /// over and said. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchGenerateBoundary(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(
                    CadPrompt.ForSelection(CadTexts.Get("cmd.hatch-boundaries.select-hatch-objects")),
                    e => e is DxfHatch
                )
            )
            {
                yield return prompt;
            }

            c.ClearsSelection = true;
            var made = new List<DxfEntity>();
            int passed = 0;

            foreach (string handle in c.Input.Handles)
            {
                if (!(c.Document.FindEntity(handle) is DxfHatch hatch))
                {
                    continue;
                }

                for (int i = 0; i < hatch.NumberOfLoops; i++)
                {
                    List<DxfEntity> entities = CadHatchBoundaries.BoundaryEntitiesOf(
                        hatch,
                        i,
                        true,
                        c.Session.Tolerance
                    );

                    if (entities == null || entities.Count == 0)
                    {
                        passed++;
                    }
                    else
                    {
                        foreach (DxfEntity entity in entities)
                        {
                            made.Add(Current(c, entity));
                        }
                    }
                }
            }

            if (made.Count > 0)
            {
                CadEditResult result = c.Apply(null, s =>
                {
                    foreach (DxfEntity entity in made)
                    {
                        s.Append(c.Space, entity);
                    }
                });

                if (!result.Succeeded && result.Message != null)
                {
                    c.Write(result.Message);
                }
            }

            SayPassedLoops(c, passed);
        }

        /// <summary>The words for the loops of a hatch that are no shape here: an ellipse or a spline in them, or a hatch not flat to the plan.</summary>
        private static void SayPassedLoops(CadCommandContext c, int passed)
        {
            if (passed > 0)
            {
                c.Write(CadTexts.Plural("cmd.hatch-boundaries.loops-cannot-be-made-a-boundary", passed));
            }
        }

        /// <summary>
        /// HATCHSETBOUNDARY: "Select hatch object:", "Select objects to be used for the new boundary:" and "Erase selected
        /// linework? [Yes/No] &lt;N&gt;:" (probed in AutoCAD 2021's console): accepts a single closed boundary loop (multiple
        /// nested or disjoint loops answer "Unable to hatch the boundary." and leave the hatch unchanged), replaces the
        /// hatch's loops and seed points, follows the new boundary where associative, and erases the selected objects when
        /// answered Yes (the hatch then follows nothing). One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchSetBoundary(CadCommandContext c)
        {
            yield return CadPrompt
                .ForEntity(CadTexts.Get("cmd.hatch-boundaries.select-hatch-object"))
                .Expecting("Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon");
            string handle = c.Input.Handles.FirstOrDefault();

            if (handle == null)
            {
                yield break;
            }

            if (!(c.Document.FindEntity(handle) is DxfHatch hatch))
            {
                c.Write(CadTexts.Get("cmd.hatch-boundaries.selected-object-is-not-a-hatch"));
                yield break;
            }

            if (CadLayerEditor.IsLocked(c.Database, hatch.Layer))
            {
                c.Write(CadCommandContext.LockedLine(1));
                yield break;
            }

            var planned = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Hatch"),
            };

            if (!c.Document.EditGate.Allows(c.Document, hatch, planned[0], out string reason))
            {
                c.Write(reason ?? CadTexts.Format("cmd.hatch-boundaries.the-hatch-may-not-be-changed", handle));
                yield break;
            }

            yield return CadPrompt.ForSelection(CadTexts.Get("cmd.hatch-boundaries.select-objects-to-be-used-for"));
            // One closed loop is what it takes, so the loose lines of a block are joined into the area they close.
            IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.LoopsOfObjects(
                c.Document,
                AsSelected(c.Input).Where(h => !string.Equals(h, handle, StringComparison.OrdinalIgnoreCase)),
                c.Session.Tolerance,
                true,
                out int passed,
                plan: true
            );

            if (passed > 0)
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.hatch-boundaries.objects-are-not-closed-and-cannot",
                        passed,
                        passed.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    )
                );
            }

            if (loops.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.hatch-boundaries.valid-hatch-boundary-not-found"));
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.hatch-boundaries.erase-selected-linework"),
                new[] { "Yes", "No" },
                "N"
            );
            bool erase = c.Input.Is("Yes");

            if (loops.Count > 1)
            {
                c.Write(CadTexts.Get("cmd.hatch-boundaries.unable-to-hatch-the-boundary"));
                yield break;
            }

            var sources = loops
                .SelectMany(l => l.Sources)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(h => h, StringComparer.OrdinalIgnoreCase)
                .ToList();

            IReadOnlyList<string> erasable = erase ? c.Unlocked(sources) : Array.Empty<string>();

            if (erasable.Count > 0)
            {
                planned.AddRange(erasable.Select(h => new CadEditRecord(CadEditRecordKind.Erased, h)));
            }

            CadEditResult result = c.Apply(planned, s =>
            {
                var edited = (DxfHatch)s.Document.FindEntity(handle);
                bool follow = edited.Associative && !erase;
                List<CadBoundaryLoop> allLoops = loops.ToList();

                for (int i = edited.NumberOfLoops - 1; i >= 0; i--)
                {
                    edited.RemoveLoopAt(i);
                }

                for (int i = edited.NumSeedPoints - 1; i >= 0; i--)
                {
                    edited.RemoveSeedPointAt(i);
                }

                AppendLoops(edited, allLoops);
                AppendSeeds(edited, allLoops);

                if (follow)
                {
                    edited.SetAssociatedObjects(FollowedBy(s.Document, allLoops));
                }

                if (erasable.Count > 0)
                {
                    foreach (string source in erasable)
                    {
                        s.Document.FindEntity(source)?.Erase();
                    }
                }
            });

            if (!result.Succeeded && result.Message != null)
            {
                c.Write(result.Message);
            }
        }

        /// <summary>The objects each of the loops is made of, a list for each in order, for a hatch to follow.</summary>
        private static List<IReadOnlyList<DxfEntity>> FollowedBy(
            CadDocument document,
            IEnumerable<CadBoundaryLoop> loops
        ) =>
            loops
                .Select(l =>
                    (IReadOnlyList<DxfEntity>)
                        l.Sources.Select(h => document.FindEntity(h)).Where(e => e != null).ToList()
                )
                .ToList();

        /// <summary>The settings of a hatch as the Hatch Editor shows them: as <see cref="CadHatchSettings.Of"/> reads them, with the origin its pattern is laid from.</summary>
        internal static CadHatchSettings HatchSettingsOf(DxfHatch hatch, CadDocument document)
        {
            CadHatchSettings settings = CadHatchSettings.Of(hatch);
            GeoPoint2 origin = CadHatchOrigin.Of(hatch, document);
            settings.OriginX = origin.X;
            settings.OriginY = origin.Y;
            return settings;
        }

        /// <summary>
        /// -HATCHEDIT: "Select hatch object:" (a single hatch selected before it is taken instead), then "Enter hatch option
        /// [DIsassociate/Style/Properties/DRaw order/ADd boundaries/Remove boundaries/recreate Boundary/ASsociate/separate
        /// Hatches/Origin/ANnotative/hatch COlor/LAyer/Transparency] &lt;Properties&gt;:" (the words AutoCAD 2021 asks), and the
        /// option's own questions, each one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchEditTyped(CadCommandContext c)
        {
            var hatches = new List<DxfHatch>();
            IReadOnlyList<string> batch = c.Session.BatchHatchHandles;
            c.Session.BatchHatchHandles = null;

            if (batch != null && batch.Count > 0)
            {
                c.ClearsSelection = true;
                int locked = 0;

                foreach (string h in batch)
                {
                    if (!(c.Document.FindEntity(h) is DxfHatch candidate))
                    {
                        continue;
                    }

                    if (CadLayerEditor.IsLocked(c.Database, candidate.Layer))
                    {
                        locked++;
                        continue;
                    }

                    var candidateRecord = new CadEditRecord(CadEditRecordKind.PropertyChanged, h, "Hatch");

                    if (!c.Document.EditGate.Allows(c.Document, candidate, candidateRecord, out string gateReason))
                    {
                        c.Write(gateReason ?? CadTexts.Format("cmd.hatch-boundaries.the-hatch-may-not-be-changed", h));
                        continue;
                    }

                    hatches.Add(candidate);
                }

                if (locked > 0)
                {
                    c.Write(CadCommandContext.LockedLine(locked));
                }

                if (hatches.Count == 0)
                {
                    yield break;
                }
            }
            else
            {
                foreach (
                    CadPrompt first in c.SelectOneFirst(
                        CadPrompt
                            .ForEntity(CadTexts.Get("cmd.hatch-boundaries.select-hatch-object"))
                            .Expecting("Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon"),
                        e => e is DxfHatch
                    )
                )
                {
                    yield return first;
                }

                string handle = c.Input.Handles.FirstOrDefault();

                if (handle == null)
                {
                    yield break;
                }

                if (!(c.Document.FindEntity(handle) is DxfHatch hatch))
                {
                    c.Write(CadTexts.Get("cmd.hatch-boundaries.selected-object-is-not-a-hatch"));
                    yield break;
                }

                if (CadLayerEditor.IsLocked(c.Database, hatch.Layer))
                {
                    c.Write(CadCommandContext.LockedLine(1));
                    yield break;
                }

                var record = new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Hatch");

                if (!c.Document.EditGate.Allows(c.Document, hatch, record, out string reason))
                {
                    c.Write(reason ?? CadTexts.Format("cmd.hatch-boundaries.the-hatch-may-not-be-changed", handle));
                    yield break;
                }

                hatches.Add(hatch);
            }

            yield return CadPrompt
                .ForKeyword(CadTexts.Get("cmd.hatch-boundaries.enter-hatch-option"), HatchEditOptions, "Properties")
                .Hiding("Inherit properties"); // not translated: keywords
            IEnumerable<CadPrompt> option;

            if (c.Input.Is("DIsassociate"))
            {
                option = HatchDisassociate(c, hatches);
            }
            else if (c.Input.Is("Style"))
            {
                option = HatchStyleAsked(c, hatches);
            }
            else if (c.Input.Is("DRaw order"))
            {
                option = HatchEditOrder(c, hatches);
            }
            else if (c.Input.Is("ADd boundaries"))
            {
                option = HatchAddBoundaries(c, hatches[0]);
            }
            else if (c.Input.Is("Remove boundaries"))
            {
                option = HatchTakeBoundaries(c, hatches[0]);
            }
            else if (c.Input.Is("recreate Boundary"))
            {
                option = HatchRecreate(c, hatches);
            }
            else if (c.Input.Is("ASsociate"))
            {
                option = HatchAssociate(c, hatches);
            }
            else if (c.Input.Is("separate Hatches"))
            {
                option = HatchSeparate(c, hatches);
            }
            else if (c.Input.Is("Origin"))
            {
                option = HatchEditOrigin(c, hatches);
            }
            else if (c.Input.Is("ANnotative"))
            {
                option = HatchEditAnnotative(c, hatches);
            }
            else if (c.Input.Is("hatch COlor"))
            {
                option = HatchEditColors(c, hatches);
            }
            else if (c.Input.Is("LAyer"))
            {
                option = HatchEditLayer(c, hatches);
            }
            else if (c.Input.Is("Transparency"))
            {
                option = HatchEditTransparency(c, hatches);
            }
            else if (c.Input.Is("Inherit properties"))
            {
                option = HatchEditInherit(c, hatches, batch != null && batch.Count > 0);
            }
            else if (c.Input.Kind == CadInputKind.None || c.Input.Is("Properties"))
            {
                option = HatchEditProperties(c, hatches);
            }
            else
            {
                yield break;
            }

            foreach (CadPrompt prompt in option)
            {
                yield return prompt;
            }
        }

        /// <summary>One edit of hatches by an option of -HATCHEDIT, one undo step: the change given each, found again in the drawing.</summary>
        private static bool HatchEditApply(
            CadCommandContext c,
            List<DxfHatch> hatches,
            Action<CadEditScope, DxfHatch> change
        )
        {
            var planned = hatches
                .Select(h => new CadEditRecord(CadEditRecordKind.PropertyChanged, h.Handle, "Hatch"))
                .ToList();
            CadEditResult result = c.Apply(planned, s =>
            {
                foreach (DxfHatch hatch in hatches)
                {
                    change(s, (DxfHatch)s.Document.FindEntity(hatch.Handle));
                }
            });

            if (!result.Succeeded && result.Message != null)
            {
                c.Write(result.Message);
            }

            return result.Succeeded;
        }

        private static IEnumerable<CadPrompt> HatchDisassociate(CadCommandContext c, List<DxfHatch> hatches)
        {
            HatchEditApply(c, hatches, (s, h) => h.Associative = false);
            c.Write(CadTexts.Get("cmd.hatch-boundaries.hatch-boundary-associativity-removed"));
            yield break;
        }

        private static IEnumerable<CadPrompt> HatchStyleAsked(CadCommandContext c, List<DxfHatch> hatches)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.hatch-boundaries.enter-hatching-style"),
                new[] { "Ignore", "Outer", "Normal" },
                hatches[0].HatchStyle.ToString()
            );

            DxfHatchStyle? style =
                c.Input.Is("Ignore") ? DxfHatchStyle.Ignore
                : c.Input.Is("Outer") ? DxfHatchStyle.Outer
                : c.Input.Is("Normal") ? DxfHatchStyle.Normal
                : (DxfHatchStyle?)null;

            if (style.HasValue)
            {
                HatchEditApply(c, hatches, (s, h) => h.HatchStyle = style.Value);
            }
        }

        /// <summary>Properties: the pattern, its scale and angle, spacing, double or gradient asked as -HATCH asks them, laid on every hatch selected, each keeping its own origin and the rest it has.</summary>
        private static IEnumerable<CadPrompt> HatchEditProperties(CadCommandContext c, List<DxfHatch> hatches)
        {
            CadHatchSettings settings = HatchSettingsOf(hatches[0], c.Document);

            foreach (CadPrompt prompt in HatchPropertiesTyped(c, settings))
            {
                yield return prompt;
            }

            ApplyHatchSettingsTo(c, hatches, settings);
        }

        /// <summary>Gives hatches the pattern of settings, each hatch keeping its own origin, association, island style and annotation.</summary>
        private static void ApplyHatchSettingsTo(CadCommandContext c, List<DxfHatch> hatches, CadHatchSettings settings)
        {
            string fault = null;
            HatchEditApply(c, hatches, (s, h) =>
            {
                CadHatchSettings own = settings.Clone();
                GeoPoint2 origin = CadHatchOrigin.Of(h, s.Document);
                own.OriginX = origin.X;
                own.OriginY = origin.Y;
                own.Associative = h.Associative;
                own.IslandStyle = h.HatchStyle;
                own.Annotative = h.Annotative == DxfAnnotativeStates.True;
                fault = ApplyEditedSettings(s, h.Handle, own) ?? fault;

                // AutoCAD 2021 lays the lines anew here though nothing of the pattern changed.
                CadHatchOrigin.TurnToUcs((DxfHatch)s.Document.FindEntity(h.Handle), s.Document);
            });

            if (fault != null)
            {
                c.Write(fault);
            }
        }

        /// <summary>
        /// Inherit properties (the Match Properties of the Hatch Editor tab; AutoCAD's Inherit Properties button of its Hatch Edit
        /// dialog, which has no option of -HATCHEDIT): "Select hatch object:", then what the hatch picked is filled with, laid on
        /// each hatch edited as HATCH's Inherit Properties takes it (<see cref="InheritedBy"/>: a pattern's name, scale and angle,
        /// the lines the user made, a gradient, or the solid fill, whatever kind the edited hatch was), one undo step. Each hatch
        /// keeps its boundaries, its association, its island style and its annotation, and its own origin where HPINHERIT is 0; where
        /// it is 1 the origin of the hatch picked is laid on each. An object that is no hatch is refused, and the hatch asked
        /// again; Esc or Enter leaves every hatch as it was.
        /// </summary>
        /// <param name="c">The command's context.</param>
        /// <param name="hatches">The hatches edited.</param>
        /// <param name="fromTab">Whether the hatches are the tab's, selected before the command and none of them the source asked here.</param>
        private static IEnumerable<CadPrompt> HatchEditInherit(
            CadCommandContext c,
            List<DxfHatch> hatches,
            bool fromTab
        )
        {
            if (fromTab)
            {
                // The hatches selected are the ones to edit: a single one must not be taken for the source.
                c.TakePreSelection(null, false);
            }

            DxfHatch source = null;

            while (source == null)
            {
                foreach (CadPrompt prompt in PickHatch(c, NotAHatch, picked => source = picked))
                {
                    yield return prompt;
                }

                if (source == null && !c.Input.Handles.Any())
                {
                    yield break;
                }
            }

            CadHatchSettings read = HatchSettingsOf(source, c.Document);
            CarriedPattern carried = CarriedOf(source, read, c.Document);

            if (carried != null && carried.IsEmpty)
            {
                c.Write(NoLinesToCarry(read.PatternName));
                yield break;
            }

            bool sourceOrigin = c.Remembered(HatchInheritKey, 0.0) != 0.0;
            string fault = null;
            bool applied = HatchEditApply(c, hatches, (s, h) =>
            {
                CadHatchSettings own = InheritedBy(HatchSettingsOf(h, s.Document), read);

                if (sourceOrigin)
                {
                    own.OriginX = read.OriginX;
                    own.OriginY = read.OriginY;
                }

                fault = ApplyEditedSettings(
                    s,
                    h.Handle,
                    own,
                    carried == null
                        ? (Action<DxfHatch>)null
                        : lines => carried.LayOn(lines, own.OriginX, own.OriginY, c.Document)
                ) ?? fault;
            });

            if (applied)
            {
                InheritedTold(c, read);
            }

            if (fault != null)
            {
                c.Write(fault);
            }
        }

        private static IEnumerable<CadPrompt> HatchEditAnnotative(CadCommandContext c, List<DxfHatch> hatches)
        {
            CadHatchSettings settings = HatchSettingsOf(hatches[0], c.Document);

            foreach (CadPrompt prompt in HatchAnnotative(c, settings))
            {
                yield return prompt;
            }

            bool annotative = settings.Annotative;
            string fault = null;
            HatchEditApply(c, hatches, (s, h) =>
            {
                CadHatchSettings own = HatchSettingsOf(h, s.Document);

                // A pattern in no file is laid from the hatch's own lines, taken before the change and scaled with it.
                CarriedPattern carried = own.Annotative == annotative ? null : CarriedOf(h, own, c.Document);
                own.Annotative = annotative;
                fault = ApplyEditedSettings(
                    s,
                    h.Handle,
                    own,
                    carried == null || carried.IsEmpty
                        ? (Action<DxfHatch>)null
                        : lines => carried.LayOn(lines, own.OriginX, own.OriginY, c.Document)
                ) ?? fault;
            });

            if (fault != null)
            {
                c.Write(fault);
            }
        }

        private static IEnumerable<CadPrompt> HatchEditOrder(CadCommandContext c, List<DxfHatch> hatches)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.hatch-boundaries.enter-draw-order"),
                HatchOrders,
                HatchOrders[3]
            );
            int order = Array.FindIndex(HatchOrders, o => c.Input.Is(o));

            if (order > 0)
            {
                HatchEditApply(c, hatches, (s, h) => CadHatchEditor.Place(s.Document, h, order));
            }
        }

        /// <summary>
        /// ADd boundaries: "Specify internal point or [Select objects]:" until Enter, each area found round a point (with its
        /// islands as the hatch's island style keeps them) or taken from closed objects selected, added to the hatch, which
        /// follows their objects as well where it followed those it had.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchAddBoundaries(CadCommandContext c, DxfHatch hatch)
        {
            var picks = new List<IReadOnlyList<CadBoundaryLoop>>();

            foreach (CadPrompt prompt in HatchPicked(c, hatch, picks))
            {
                yield return prompt;
            }

            if (picks.Count == 0)
            {
                yield break;
            }

            HatchEditApply(c, new List<DxfHatch> { hatch }, (s, h) =>
            {
                bool follow = h.Associative;
                var objects = new List<IReadOnlyList<DxfEntity>>();

                for (int i = 0; i < h.NumberOfLoops; i++)
                {
                    objects.Add(h.GetAssociatedObjectsAt(i));
                }

                List<CadBoundaryLoop> added = KeptLoops(picks);
                var existingSeeds = new List<GeoPoint2>(h.NumSeedPoints);

                for (int i = 0; i < h.NumSeedPoints; i++)
                {
                    existingSeeds.Add(h.GetSeedPointAt(i));
                }

                for (int i = h.NumSeedPoints - 1; i >= 0; i--)
                {
                    h.RemoveSeedPointAt(i);
                }

                int first = h.NumberOfLoops;
                AppendLoops(h, added);
                CadHatchAssociation.FlagAddedLoops(h, first, c.Session.Tolerance);
                AppendSeeds(h, added);

                foreach (GeoPoint2 seed in existingSeeds)
                {
                    h.AppendSeedPoint(seed);
                }

                if (follow)
                {
                    objects.AddRange(FollowedBy(s.Document, added));
                    h.SetAssociatedObjects(objects);
                }

                CadHatchOrigin.TurnToUcs(h, s.Document);
            });
        }

        /// <summary>"Specify internal point or [Select objects]:" until Enter: the areas found and the loops of the objects selected, in <paramref name="picks"/>.</summary>
        private static IEnumerable<CadPrompt> HatchPicked(
            CadCommandContext c,
            DxfHatch hatch,
            List<IReadOnlyList<CadBoundaryLoop>> picks
        ) => HatchPicked(c, new[] { hatch.Handle }, picks);

        private static IEnumerable<CadPrompt> HatchPicked(
            CadCommandContext c,
            IEnumerable<string> excludedHandles,
            List<IReadOnlyList<CadBoundaryLoop>> picks
        )
        {
            var excluded = new HashSet<string>(excludedHandles, StringComparer.OrdinalIgnoreCase);
            double gap = c.Document.HatchSettings.GapTolerance;

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.hatch-boundaries.specify-internal-point"),
                    null,
                    new[] { "Select objects" }
                );

                if (c.Input.IsPoint)
                {
                    IReadOnlyList<CadBoundaryLoop> loops;

                    using (c.LongWork(CadTexts.Get("cmd.hatch-boundaries.hatching")))
                    {
                        loops = CadBoundaryFinder.Find(
                            c.Document,
                            c.Space,
                            c.Input.Point,
                            c.Session.Tolerance,
                            c.Session.WorkView?.VisibleBox,
                            null,
                            gap,
                            GapPixel(c),
                            climb: ClimbAllowed(c.Session)
                        );
                    }

                    if (loops == null)
                    {
                        c.Write(CadTexts.Get("cmd.hatch-boundaries.valid-hatch-boundary-not-found"));
                    }
                    else
                    {
                        picks.Add(loops);
                    }
                }
                else if (c.Input.Is("Select objects"))
                {
                    yield return CadPrompt.ForSelection();
                    IReadOnlyList<CadBoundaryLoop> loops = CadBoundaryFinder.FromObjects(
                        c.Document,
                        AsSelected(c.Input).Where(h => !excluded.Contains(h)),
                        c.Session.Tolerance,
                        out int passed
                    );

                    if (passed > 0)
                    {
                        c.Write(
                            CadTexts.Plural(
                                "cmd.hatch-boundaries.objects-are-not-closed-and-cannot",
                                passed,
                                passed.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            )
                        );
                    }

                    if (loops.Count > 0)
                    {
                        picks.Add(loops);
                    }
                }
                else
                {
                    yield break;
                }
            }
        }

        /// <summary>
        /// Remove boundaries: "Select objects:", the loops of the hatch made of the objects selected taken out, and, for a loop
        /// of a hatch that follows no object, the loop of a shape the object makes; an outer loop takes its islands with it.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchTakeBoundaries(CadCommandContext c, DxfHatch hatch)
        {
            yield return CadPrompt.ForSelection();

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            var wanted = new HashSet<string>(c.Input.Handles, StringComparer.OrdinalIgnoreCase);
            IReadOnlyList<CadBoundaryLoop> made = CadBoundaryFinder.FromObjects(
                c.Document,
                AsSelected(c.Input),
                c.Session.Tolerance,
                out _
            );
            Tolerance tolerance = c.Session.Tolerance;
            CadGrips.HatchBoundary[] preShapes = CadHatchBoundaries.Shapes(hatch);
            int[] preOwners = HatchLoopOwners(hatch, preShapes, Math.Max(tolerance.EqualPoint, 1E-9));
            var preHit = new bool[hatch.NumberOfLoops];

            for (int i = 0; i < hatch.NumberOfLoops; i++)
            {
                IReadOnlyList<DxfEntity> followed = hatch.GetAssociatedObjectsAt(i);
                preHit[i] =
                    followed.Any(e => wanted.Contains(e.Handle))
                    || (followed.Count == 0 && made.Any(l => CadHatchBoundaries.Same(preShapes[i], l, tolerance)));
            }

            bool any = false;

            for (int i = 0; i < hatch.NumberOfLoops; i++)
            {
                int owner = preOwners[i];

                if (preHit[i] || (owner >= 0 && preHit[owner]))
                {
                    any = true;
                    break;
                }
            }

            if (!any)
            {
                c.Write(CadTexts.Get("cmd.hatch-boundaries.no-boundary-of-the-hatch-is"));
                yield break;
            }

            HatchEditApply(c, new List<DxfHatch> { hatch }, (s, h) =>
            {
                bool follow = h.Associative;
                CadGrips.HatchBoundary[] shapes = CadHatchBoundaries.Shapes(h);
                int[] owners = HatchLoopOwners(h, shapes, Math.Max(tolerance.EqualPoint, 1E-9));
                var objects = new List<IReadOnlyList<DxfEntity>>();
                var hit = new bool[h.NumberOfLoops];

                for (int i = 0; i < h.NumberOfLoops; i++)
                {
                    IReadOnlyList<DxfEntity> followed = h.GetAssociatedObjectsAt(i);
                    objects.Add(followed);
                    hit[i] =
                        followed.Any(e => wanted.Contains(e.Handle))
                        || (followed.Count == 0 && made.Any(l => CadHatchBoundaries.Same(shapes[i], l, tolerance)));
                }

                var drop = new List<bool>(h.NumberOfLoops);

                for (int i = 0; i < h.NumberOfLoops; i++)
                {
                    int owner = owners[i];
                    drop.Add(hit[i] || (owner >= 0 && hit[owner]));
                }

                bool dropped = drop.Contains(true);

                for (int i = drop.Count - 1; i >= 0; i--)
                {
                    if (drop[i])
                    {
                        h.RemoveLoopAt(i);
                    }
                }

                if (follow && dropped)
                {
                    h.SetAssociatedObjects(objects.Where((o, i) => !drop[i]).ToList());
                }

                if (dropped)
                {
                    CadHatchOrigin.TurnToUcs(h, s.Document);
                }
            });
        }

        /// <summary>
        /// recreate Boundary: "Enter type of boundary object [Region/Polyline] &lt;Polyline&gt;:" and "Reassociate hatch with
        /// new boundary? [Yes/No] &lt;N&gt;:" (as AutoCAD 2021 asks them): a closed polyline, or a region, on the current layer
        /// round each loop of each hatch, the hatch following the polylines where the answer is Yes. A loop that is no shape
        /// here is passed over and said.
        /// </summary>
        private const string HatchRecreateRegionKey = "hatchedit.recreate.region";

        private static IEnumerable<CadPrompt> HatchRecreate(CadCommandContext c, List<DxfHatch> hatches)
        {
            bool region = c.Remembered(HatchRecreateRegionKey, 0.0) != 0.0;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.hatch-boundaries.enter-type-of-boundary-object"),
                new[] { "Region", "Polyline" },
                region ? "Region" : "Polyline"
            );

            if (c.Input.Is("Region") || c.Input.Is("Polyline"))
            {
                region = c.Input.Is("Region");
                c.Remember(HatchRecreateRegionKey, region ? 1.0 : 0.0);
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.hatch-boundaries.reassociate-hatch-with-new-boundary"),
                new[] { "Yes", "No" },
                "N"
            );
            bool follow = c.Input.Is("Yes") && !region;
            int passed = 0;

            if (region)
            {
                var curves = new List<KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>>>();

                foreach (DxfHatch hatch in hatches)
                {
                    for (int i = 0; i < hatch.NumberOfLoops; i++)
                    {
                        List<DxfCurve> loopCurves = CadHatchBoundaries.RegionCurvesOf(hatch, i, c.Session.Tolerance);

                        if (loopCurves == null || loopCurves.Count == 0)
                        {
                            passed++;
                        }
                        else
                        {
                            curves.Add(new KeyValuePair<List<DxfCurve>, List<List<DxfCurve>>>(loopCurves, null));
                        }
                    }
                }

                int made = MakeRegions(c, curves);
                c.Write(
                    made > 0
                        ? CadTexts.Plural("cmd.hatch-boundaries.created-regions", made)
                        : CadTexts.Get("cmd.hatch-boundaries.no-region-was-made")
                );
                SayPassedLoops(c, passed);
                yield break;
            }

            HatchEditApply(c, hatches, (s, h) =>
            {
                var objects = new List<IReadOnlyList<DxfEntity>>();

                for (int i = 0; i < h.NumberOfLoops; i++)
                {
                    List<DxfEntity> entities = CadHatchBoundaries.BoundaryEntitiesOf(h, i, false, c.Session.Tolerance);

                    if (entities == null || entities.Count == 0)
                    {
                        passed++;
                        objects.Add(new List<DxfEntity>());
                    }
                    else
                    {
                        var appended = new List<DxfEntity>(entities.Count);

                        foreach (DxfEntity entity in entities)
                        {
                            appended.Add(s.Append(c.Space, Current(c, entity)));
                        }

                        objects.Add(appended);
                    }
                }

                if (follow && h.NumberOfLoops > 0)
                {
                    h.SetAssociatedObjects(objects);
                }
            });
            SayPassedLoops(c, passed);
        }

        /// <summary>
        /// ASsociate: "Specify internal point or [Select objects]:", the hatch made to follow the objects that make the areas
        /// found, each of its loops the objects of the loop of the same corners; "Valid hatch boundary not found." where none
        /// of its loops is one of them.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchAssociate(CadCommandContext c, List<DxfHatch> hatches)
        {
            var picks = new List<IReadOnlyList<CadBoundaryLoop>>();

            foreach (CadPrompt prompt in HatchPicked(c, hatches.Select(h => h.Handle), picks))
            {
                yield return prompt;
            }

            List<CadBoundaryLoop> found = picks.SelectMany(p => p).ToList();
            Tolerance tolerance = c.Session.Tolerance;
            var matched = hatches
                .Where(h =>
                    CadHatchBoundaries
                        .Shapes(h)
                        .Any(shape => found.Any(l => CadHatchBoundaries.Same(shape, l, tolerance)))
                )
                .ToList();

            if (matched.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.hatch-boundaries.valid-hatch-boundary-not-found"));
                yield break;
            }

            HatchEditApply(c, matched, (s, h) =>
            {
                CadGrips.HatchBoundary[] shapes = CadHatchBoundaries.Shapes(h);
                var objects = new List<IReadOnlyList<DxfEntity>>();

                foreach (CadGrips.HatchBoundary shape in shapes)
                {
                    CadBoundaryLoop loop = found.FirstOrDefault(l => CadHatchBoundaries.Same(shape, l, tolerance));
                    objects.Add(loop == null ? new List<DxfEntity>() : FollowedBy(s.Document, new[] { loop })[0]);
                }

                h.SetAssociatedObjects(objects);
            });
        }

        /// <summary>
        /// separate Hatches: a hatch of several areas made into one hatch of each, an area being an outer loop with the islands
        /// nested inside it; each keeps the pattern and what the hatch follows. Nothing is done to a hatch of one area.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchSeparate(CadCommandContext c, List<DxfHatch> hatches)
        {
            double tolerance = Math.Max(c.Session.Tolerance.EqualPoint, 1E-9);
            var separable = new List<DxfHatch>();

            foreach (DxfHatch h in hatches)
            {
                CadGrips.HatchBoundary[] shapes = CadHatchBoundaries.Shapes(h);
                int[] owners = HatchLoopOwners(h, shapes, tolerance);

                if (owners.Distinct().Count() >= 2)
                {
                    separable.Add(h);
                }
            }

            if (separable.Count == 0)
            {
                yield break;
            }

            HatchEditApply(c, separable, (s, h) =>
            {
                CadGrips.HatchBoundary[] shapes = CadHatchBoundaries.Shapes(h);
                int[] owners = HatchLoopOwners(h, shapes, tolerance);
                var areas = new List<List<int>>();
                var byOwner = new Dictionary<int, List<int>>();

                for (int i = 0; i < h.NumberOfLoops; i++)
                {
                    int owner = owners[i];

                    if (!byOwner.TryGetValue(owner, out List<int> group))
                    {
                        group = new List<int>();
                        byOwner[owner] = group;
                        areas.Add(group);
                    }

                    group.Add(i);
                }

                if (areas.Count < 2)
                {
                    return;
                }

                bool follow = h.Associative;
                var objects = new List<IReadOnlyList<DxfEntity>>();

                for (int i = 0; i < h.NumberOfLoops; i++)
                {
                    objects.Add(h.GetAssociatedObjectsAt(i));
                }

                for (int area = areas.Count - 1; area >= 0; area--)
                {
                    var kept = new HashSet<int>(areas[area]);
                    DxfHatch own = h;

                    if (area > 0)
                    {
                        own = (DxfHatch)h.Clone();
                        s.Append(c.Space, own);
                    }

                    // Every loop but this area's is taken out of the copy, and the area's alone of the hatch left last.
                    for (int i = own.NumberOfLoops - 1; i >= 0; i--)
                    {
                        if (!kept.Contains(i))
                        {
                            own.RemoveLoopAt(i);
                        }
                    }

                    if (follow)
                    {
                        own.SetAssociatedObjects(areas[area].Select(idx => objects[idx]).ToList());
                    }
                }
            });
            yield break;
        }

        /// <summary>
        /// Maps each loop index of <paramref name="hatch"/> to its enclosing external loop index (itself for an external loop),
        /// using geometric nesting so islands selected before their outer loop still stay paired with their enclosing outer loop.
        /// </summary>
        private static int[] HatchLoopOwners(DxfHatch hatch, CadGrips.HatchBoundary[] shapes, double tolerance)
        {
            int count = hatch.NumberOfLoops;
            var owners = new int[count];
            var outers = new List<int>();

            for (int i = 0; i < count; i++)
            {
                if ((hatch.LoopTypeAt(i) & DxfHatchLoopTypes.External) != 0)
                {
                    outers.Add(i);
                }
            }

            if (outers.Count == 0)
            {
                for (int i = 0; i < count; i++)
                {
                    owners[i] = i;
                }

                return owners;
            }

            CadBoundaryLoop[] loops = outers.Count > 1 ? new CadBoundaryLoop[count] : null;

            if (loops != null)
            {
                for (int i = 0; i < count; i++)
                {
                    loops[i] = BoundaryLoopOf(shapes[i]);
                }
            }

            for (int i = 0; i < count; i++)
            {
                if ((hatch.LoopTypeAt(i) & DxfHatchLoopTypes.External) != 0)
                {
                    owners[i] = i;
                    continue;
                }

                if (outers.Count == 1)
                {
                    owners[i] = outers[0];
                    continue;
                }

                int best = -1;
                double bestArea = double.PositiveInfinity;

                if (loops[i] != null)
                {
                    foreach (int outer in outers)
                    {
                        if (
                            loops[outer] != null
                            && Nested(loops[i], loops[outer], tolerance)
                            && loops[outer].Area < bestArea - tolerance * tolerance
                        )
                        {
                            best = outer;
                            bestArea = loops[outer].Area;
                        }
                    }
                }

                if (best < 0)
                {
                    best = outers[0];

                    foreach (int outer in outers)
                    {
                        if (outer < i)
                        {
                            best = outer;
                        }
                    }
                }

                owners[i] = best;
            }

            return owners;
        }

        private static CadBoundaryLoop BoundaryLoopOf(CadGrips.HatchBoundary shape)
        {
            if (shape == null)
            {
                return null;
            }

            if (shape.IsCircle)
            {
                return CadBoundaryFinder.Corners(
                    new[]
                    {
                        new GeoPoint2(shape.Center.X + shape.Radius, shape.Center.Y),
                        new GeoPoint2(shape.Center.X - shape.Radius, shape.Center.Y),
                    },
                    new[] { 1.0, 1.0 },
                    Array.Empty<string>()
                );
            }

            return shape.Points.Count >= 2
                ? CadBoundaryFinder.Corners(shape.Points, shape.Bulges, Array.Empty<string>())
                : null;
        }

        /// <summary>
        /// Origin: "[Use current origin/Set new origin/Default to boundary extents] &lt;Use current origin&gt;:": Set new origin
        /// asks "Select point:" and "Store as default origin? [Yes/No] &lt;N&gt;:", Default to boundary extents asks the corner or
        /// middle of the box round the hatch's outer loops and "Store as default origin? [Yes/No] &lt;N&gt;:"; Yes stores the
        /// resulting origin in HPORIGIN.
        /// </summary>
        private static IEnumerable<CadPrompt> HatchEditOrigin(CadCommandContext c, List<DxfHatch> hatches)
        {
            string[] choices = { "Use current origin", "Set new origin", "Default to boundary extents" };
            string chosen = null;

            foreach (CadPrompt prompt in AskHatchChoice(c, choices, choices[0], pick => chosen = pick))
            {
                yield return prompt;
            }

            if (chosen == null || chosen == choices[0])
            {
                yield break;
            }

            GeoPoint2? point = null;
            CadHatchOriginMode mode = CadHatchOriginMode.Current;

            if (chosen == choices[1])
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.hatch-boundaries.select-point"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                point = c.Input.Point;
            }
            else if (chosen == choices[2])
            {
                string corner = null;

                foreach (CadPrompt prompt in AskHatchChoice(c, HatchCorners, HatchCorners[0], pick => corner = pick))
                {
                    yield return prompt;
                }

                if (corner == null)
                {
                    yield break;
                }

                mode = (CadHatchOriginMode)(Array.IndexOf(HatchCorners, corner) + 1);
            }

            foreach (
                CadPrompt prompt in YesNoKept(
                    c,
                    CadTexts.Get("cmd.hatch-boundaries.store-as-default-origin"),
                    HatchOriginStoreKey,
                    0.0
                )
            )
            {
                yield return prompt;
            }

            GeoPoint2? storedOrigin = null;
            HatchEditApply(c, hatches, (s, h) =>
            {
                GeoPoint2? origin = point;

                if (
                    origin == null
                    && CadHatchBoundaries.Box(
                        CadHatchBoundaries.Shapes(h),
                        out double x0,
                        out double y0,
                        out double x1,
                        out double y1
                    )
                )
                {
                    origin =
                        mode == CadHatchOriginMode.BottomLeft ? new GeoPoint2(x0, y0)
                        : mode == CadHatchOriginMode.BottomRight ? new GeoPoint2(x1, y0)
                        : mode == CadHatchOriginMode.TopRight ? new GeoPoint2(x1, y1)
                        : mode == CadHatchOriginMode.TopLeft ? new GeoPoint2(x0, y1)
                        : new GeoPoint2((x0 + x1) / 2.0, (y0 + y1) / 2.0);
                }

                if (origin.HasValue)
                {
                    storedOrigin = origin.Value;
                    CadHatchOrigin.MoveTo(h, origin.Value, c.Document);
                }
            });

            if (storedOrigin.HasValue && c.Remembered(HatchOriginStoreKey, 0.0) != 0.0)
            {
                CadHatchSettings settings = c.Document.HatchSettings.Clone();
                // HPORIGIN is kept in the UCS.
                GeoPoint2 kept = c.Session.Ucs.ToUcs(storedOrigin.Value);
                settings.OriginX = kept.X;
                settings.OriginY = kept.Y;
                c.Document.HatchSettings = settings;
            }
        }

        /// <summary>The colour and background colour of the hatches, asked as -HATCH asks them; the drawing's current colour where a dot is typed, no background for none.</summary>
        private static IEnumerable<CadPrompt> HatchEditColors(CadCommandContext c, List<DxfHatch> hatches)
        {
            DxfColor background = hatches[0].BackgroundColor;
            var settings = new CadHatchSettings
            {
                Color = hatches[0].Color,
                BackgroundColor = background.IsNone ? null : background,
            };
            CadHatchSettings kept = c.Document.HatchSettings;

            try
            {
                foreach (CadPrompt prompt in HatchColors(c, settings))
                {
                    yield return prompt;
                }
            }
            finally
            {
                // -HATCHEDIT's colours are the hatches', not the next hatch's (HPCOLOR).
                c.Document.HatchSettings = kept;
            }

            DxfColor current = Current(c, new DxfHatch()).Color;
            HatchEditApply(c, hatches, (s, h) =>
            {
                h.Color = settings.Color ?? current;
                h.BackgroundColor = settings.BackgroundColor ?? DxfColor.FromColorIndex(DxfColorMethod.None, 0);
            });
        }

        /// <summary>The layer of the hatches, asked as -HATCH asks it; the drawing's current layer where a dot is typed.</summary>
        private static IEnumerable<CadPrompt> HatchEditLayer(CadCommandContext c, List<DxfHatch> hatches)
        {
            var settings = new CadHatchSettings { Layer = hatches[0].Layer };

            foreach (CadPrompt prompt in HatchLayer(c, settings, persistToDocument: false))
            {
                yield return prompt;
            }

            string layer = settings.Layer ?? Current(c, new DxfHatch()).Layer;
            HatchEditApply(c, hatches, (s, h) => h.Layer = layer);
        }

        /// <summary>The transparency of the hatches, asked as -HATCH asks it; the drawing's current one where a dot is typed.</summary>
        private static IEnumerable<CadPrompt> HatchEditTransparency(CadCommandContext c, List<DxfHatch> hatches)
        {
            var settings = new CadHatchSettings { Transparency = hatches[0].Transparency };
            CadHatchSettings kept = c.Document.HatchSettings;

            try
            {
                foreach (CadPrompt prompt in HatchTransparency(c, settings))
                {
                    yield return prompt;
                }
            }
            finally
            {
                c.Document.HatchSettings = kept;
            }

            DxfTransparency transparency = settings.Transparency ?? Current(c, new DxfHatch()).Transparency;
            HatchEditApply(c, hatches, (s, h) => h.Transparency = transparency);
        }
    }
}
