using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// -OBJECTSCALE, AIOBJECTSCALEADD and AIOBJECTSCALEREMOVE: the scales an annotative object is shown at, added and taken
    /// away, in the words AutoCAD 2021's console answers them (probed).
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// The scale of the drawing's list of a name, letters of either case the same; null where the list has none of it.
        /// </summary>
        internal static DxfAnnotationScale ScaleNamed(DxfDatabase database, string name)
        {
            DxfObjectContextCollection list = ScaleList(database);
            string typed = (name ?? string.Empty).Trim();

            if (list == null || typed.Length == 0)
            {
                return null;
            }

            if (list.GetContext(typed) is DxfAnnotationScale found)
            {
                return found;
            }

            return null;
        }

        /// <summary>
        /// The scale annotative objects of a space are made at: the annotation scale of model space (CANNOSCALE), 1:1 in a
        /// layout; added to the drawing's list where the list has none of its name and its name is a ratio. Null where there is
        /// none.
        /// </summary>
        internal static DxfAnnotationScale CurrentScale(DxfDatabase database, bool isModel)
        {
            string name = isModel ? database.Cannoscale : "1:1";
            DxfAnnotationScale found = ScaleNamed(database, name);

            if (found != null || !TryReadRatio(name, out double paper, out double drawing))
            {
                return found;
            }

            try
            {
                ScaleList(database)
                    .AddContext(
                        new DxfAnnotationScale
                        {
                            Name = name,
                            PaperUnits = paper,
                            DrawingUnits = drawing,
                        }
                    );
                return ScaleNamed(database, name);
            }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
            {
                return null;
            }
        }

        private static readonly DxfTypedValue[] AnnotativeOffXData =
        {
            new DxfTypedValue(1001, "AcadAnnotative"),
            new DxfTypedValue(1000, "AnnotativeData"),
            new DxfTypedValue(1002, "{"),
            new DxfTypedValue(1070, "1"),
            new DxfTypedValue(1070, "0"),
            new DxfTypedValue(1002, "}"),
        };

        private static readonly DxfTypedValue[] PaperOrientationOnXData =
        {
            new DxfTypedValue(1001, "AcadAnnoPO"),
            new DxfTypedValue(1070, "1"),
        };

        private static readonly DxfTypedValue[] PaperOrientationOffXData = { new DxfTypedValue(1001, "AcadAnnoPO") };

        /// <summary>
        /// Sets or clears the "Match orientation to layout" extended data (<c>AcadAnnoPO (1070 . 1)</c>) on
        /// <paramref name="target"/>.
        /// </summary>
        internal static void SetPaperOrientation(DxfDBObject target, bool match)
        {
            if (target == null)
            {
                return;
            }

            if (match)
            {
                target.XData = PaperOrientationOnXData;
            }
            else if (target.GetXDataForApplication("AcadAnnoPO") != null)
            {
                target.XData = PaperOrientationOffXData;
            }
        }

        /// <summary>Whether the presenter makes an entity annotative: a TEXT, an MTEXT, an attribute definition, a hatch, a multileader or a dimension.</summary>
        internal static bool CanMakeAnnotative(DxfEntity entity) =>
            entity is DxfDBText && !(entity is DxfAttributeReference)
            || entity is DxfMText
            || entity is DxfHatch
            || entity is DxfMLeader
            || entity is DxfDimension;

        /// <summary>
        /// Makes an entity annotative at the scale of its space, as the palette's Annotative row, CHPROP/CHANGE Annotative
        /// and -HATCH ANnotative do: the drawing's list given the scale where it has none. The reason it cannot be made, null
        /// where it was.
        /// </summary>
        internal static string MakeAnnotative(DxfDatabase database, DxfEntity entity)
        {
            try
            {
                if (!CanMakeAnnotative(entity))
                {
                    return "A " + CadDocument.KindName(entity) + " is not made annotative here.";
                }

                bool isModel = !(entity.BlockName ?? string.Empty).StartsWith(
                    "*Paper_Space",
                    StringComparison.OrdinalIgnoreCase
                );

                if (CurrentScale(database, isModel) == null)
                {
                    return "The drawing has no annotation scale to make it annotative at.";
                }

                if (entity is DxfDimension dimension)
                {
                    return MakeDimensionAnnotative(database, dimension, isModel);
                }

                entity.Annotative = DxfAnnotativeStates.True;
                ApplyStylePaperOrientation(database, entity);
                return null;
            }
            catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException)
            {
                return e.Message;
            }
        }

        /// <summary>
        /// Copies the text style's "Match text orientation to layout" flag (<c>AcadAnnoPO (1070 . 1)</c>) onto an annotative
        /// TEXT, MTEXT or ATTDEF, matching AutoCAD 2021 when creating entities or making them annotative via CHPROP.
        /// </summary>
        private static void ApplyStylePaperOrientation(DxfDatabase database, DxfEntity entity)
        {
            string styleName =
                entity is DxfDBText dbText ? dbText.TextStyleName
                : entity is DxfMText mtext ? mtext.TextStyleName
                : null;

            if (
                !string.IsNullOrEmpty(styleName)
                && database.TextStyleTable.Has(styleName)
                && database.TextStyleTable[styleName].PaperOrientation == DxfPaperOrientationStates.True
            )
            {
                SetPaperOrientation(entity, true);
            }
        }

        /// <summary>
        /// Sets or clears whether an entity is annotative, as the Properties palette and CHPROP/CHANGE Annotative do: null on
        /// success, else the refusal. Turning Annotative off keeps AcadAnnotative xdata with its flag at 0 (for non-MLEADER
        /// kinds) and sets DSTYLE DIMSCALE (40) to 1.0 on a dimension, matching AutoCAD 2021.
        /// </summary>
        internal static string SetAnnotative(DxfDatabase database, DxfEntity entity, bool annotative)
        {
            if (!CanMakeAnnotative(entity))
            {
                return "A " + CadDocument.KindName(entity) + " is not made annotative here.";
            }

            if (!annotative)
            {
                if (entity.Annotative != DxfAnnotativeStates.True)
                {
                    return null;
                }

                entity.Annotative = DxfAnnotativeStates.False;

                if (!(entity is DxfMLeader))
                {
                    entity.XData = AnnotativeOffXData;
                }

                if (entity is DxfDimension dimension)
                {
                    dimension.WriteOverride(DxfDimVariable.Named("Dimscale"), 1.0);
                }

                return null;
            }

            return entity.Annotative == DxfAnnotativeStates.True ? null : MakeAnnotative(database, entity);
        }

        private static string Objects(int count, string rest) =>
            count.ToString(CultureInfo.InvariantCulture) + (count == 1 ? " object " : " objects ") + rest;

        /// <summary>The annotative objects among the handles, as AutoCAD's "Select annotative objects" takes them.</summary>
        private static List<string> AnnotativeAmong(CadCommandContext c, IReadOnlyList<string> handles)
        {
            var annotative = new List<string>();

            foreach (string handle in handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && entity.Annotative == DxfAnnotativeStates.True)
                {
                    annotative.Add(handle);
                }
            }

            return annotative;
        }

        /// <summary>
        /// -OBJECTSCALE: "Select annotative objects:", then "Enter an option [Add/Delete/?] &lt;Add&gt;:" and the named scale to
        /// add or delete, asked again until Enter, each answered as AutoCAD says it ("1 object updated to support annotation
        /// scale &lt;1:100&gt;.", "1 object scale removed."). Delete answers a scale the object is not shown at, and the last
        /// scale it is, as AutoCAD does: "0 objects scale removed." with the objects that do not support it. Each answer is one
        /// undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> ObjectScale(CadCommandContext c)
        {
            var handles = new List<string>();

            foreach (CadPrompt prompt in AnnotativeSelection(c, handles))
            {
                yield return prompt;
            }

            if (handles.Count == 0)
            {
                c.Write("No annotative objects found.");
                yield break;
            }

            foreach (CadPrompt prompt in ObjectScaleOptions(c, handles))
            {
                yield return prompt;
            }
        }

        /// <summary>"Select annotative objects:" unless objects were selected first; the annotative among them added to the list.</summary>
        private static IEnumerable<CadPrompt> AnnotativeSelection(CadCommandContext c, List<string> handles)
        {
            IReadOnlyList<string> picked = c.TakePreSelection(null, false);

            if (picked.Count == 0)
            {
                yield return CadPrompt.ForSelection("Select annotative objects");
                picked = c.Input.Handles ?? Array.Empty<string>();
            }

            handles.AddRange(AnnotativeAmong(c, c.Unlocked(picked)));
        }

        /// <summary>
        /// OBJECTSCALE: the window's Annotation Object Scale dialog over the annotative objects selected; OK gives each the
        /// scales added and takes from each the scales deleted but for its last, as one undo step. With no window, -OBJECTSCALE's
        /// option and named scales.
        /// </summary>
        private static IEnumerable<CadPrompt> ObjectScaleDialog(CadCommandContext c)
        {
            var handles = new List<string>();

            foreach (CadPrompt prompt in AnnotativeSelection(c, handles))
            {
                yield return prompt;
            }

            if (handles.Count == 0)
            {
                c.Write("No annotative objects found.");
                yield break;
            }

            var request = new CadObjectScaleRequest(
                Scales(c.Database).Select(s => new CadScaleListRow(s.Name, s.PaperUnits, s.DrawingUnits)).ToList(),
                handles
                    .Select(h =>
                        (IReadOnlyList<string>)c.Document.FindEntity(h).GetContexts().Select(s => s.Name).ToList()
                    )
                    .ToList()
            );

            if (!c.Session.Request("OBJECTSCALE", c.Document, request))
            {
                foreach (CadPrompt prompt in ObjectScaleOptions(c, handles))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (!request.IsAccepted || request.ToAdd.Count + request.ToDelete.Count == 0)
            {
                yield break;
            }

            var adding = request.ToAdd.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var deleting = request.ToDelete.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var planned = handles
                .Select(h => new CadEditRecord(CadEditRecordKind.PropertyChanged, h, "Annotation scale", null, null))
                .ToList();
            string reason = null;

            CadEditResult result = c.Apply(planned, s =>
            {
                foreach (string handle in handles)
                {
                    DxfEntity entity = s.Document.FindEntity(handle);

                    try
                    {
                        foreach (DxfAnnotationScale scale in adding.Select(n => ScaleNamed(s.Database, n)))
                        {
                            if (scale != null && !entity.HasContext(scale))
                            {
                                AddScaleTo(s.Database, entity, scale);
                            }
                        }

                        foreach (DxfAnnotationScale scale in deleting.Select(n => ScaleNamed(s.Database, n)))
                        {
                            if (scale != null && entity.HasContext(scale) && entity.GetContexts().Count > 1)
                            {
                                entity.RemoveContext(scale);
                            }
                        }
                    }
                    catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException)
                    {
                        reason = e.Message;
                    }
                }
            });

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }
            else if (reason != null)
            {
                c.Write(reason);
            }
        }

        /// <summary>-OBJECTSCALE once the objects are picked: "Enter an option [Add/Delete/?] &lt;Add&gt;:" and the named scales.</summary>
        private static IEnumerable<CadPrompt> ObjectScaleOptions(CadCommandContext c, List<string> handles)
        {
            bool add;

            while (true)
            {
                yield return CadPrompt.ForKeyword("Enter an option", new[] { "Add", "Delete", "?" }, "Add");

                if (c.Input.Is("?"))
                {
                    ListScales(c);
                    continue;
                }

                if (c.Input.IsNone || c.Input.Is("Add"))
                {
                    add = true;
                    break;
                }

                if (c.Input.Is("Delete"))
                {
                    add = false;
                    break;
                }

                yield break;
            }

            bool first = true;

            while (true)
            {
                string offered = first ? ScaleOffered(c) : null;
                yield return CadPrompt
                    .ForKeywordOrText(
                        "Enter named scale to " + (add ? "add" : "delete") + " or",
                        new[] { "?" },
                        offered
                    )
                    .KeepingSpacesWhenTyped();
                first = false;
                string typed = c.Input.IsNone ? offered : (c.Input.Text ?? string.Empty).Trim();

                if (string.IsNullOrEmpty(typed))
                {
                    yield break;
                }

                if (typed == "?")
                {
                    c.Write("Annotation scales: " + string.Join(", ", Scales(c.Database).Select(s => s.Name)));
                    continue;
                }

                DxfAnnotationScale scale = ScaleNamed(c.Database, typed);

                if (scale == null)
                {
                    c.Write("Scale " + typed + " not found.");
                    c.Write(string.Empty);
                    continue;
                }

                ChangeScale(c, handles, scale, add);
            }
        }

        /// <summary>The scale -OBJECTSCALE offers first: the annotation scale of the space.</summary>
        private static string ScaleOffered(CadCommandContext c) => c.Space.IsModel ? c.Database.Cannoscale : "1:1";

        /// <summary>AIOBJECTSCALEADD: "Select annotative objects:", each made to support the current annotation scale.</summary>
        private static IEnumerable<CadPrompt> AnnotationScaleAdd(CadCommandContext c) => CurrentScaleChange(c, true);

        /// <summary>AIOBJECTSCALEREMOVE: "Select annotative objects:", the current annotation scale taken from each.</summary>
        private static IEnumerable<CadPrompt> AnnotationScaleRemove(CadCommandContext c) =>
            CurrentScaleChange(c, false);

        private static IEnumerable<CadPrompt> CurrentScaleChange(CadCommandContext c, bool add)
        {
            IReadOnlyList<string> picked = c.TakePreSelection(null, false);

            if (picked.Count == 0)
            {
                yield return CadPrompt.ForSelection("Select annotative objects");
                picked = c.Input.Handles ?? Array.Empty<string>();
            }

            List<string> handles = AnnotativeAmong(c, c.Unlocked(picked));

            if (handles.Count == 0)
            {
                yield break;
            }

            DxfAnnotationScale scale = CurrentScale(c.Database, c.Space.IsModel);

            if (scale == null)
            {
                c.Write("The drawing has no annotation scale.");
                yield break;
            }

            ChangeScale(c, handles, scale, add);
        }

        /// <summary>
        /// Adds a scale to the objects, or takes it from them, in one undo step, and says what came of it in AutoCAD's words:
        /// the number updated or removed and, for Delete, those that do not support the scale and so cannot remove it.
        /// </summary>
        /// <summary>Shows an annotative object at a scale, as OBJECTSCALE Add does: a dimension by a picture laid out at the scale, any other by its context.</summary>
        internal static void AddScaleTo(DxfDatabase database, DxfEntity entity, DxfAnnotationScale scale)
        {
            if (entity is DxfDimension dimension)
            {
                AddDimensionScale(database, dimension, scale);
            }
            else
            {
                entity.AddContext(scale);
            }
        }

        private static void ChangeScale(
            CadCommandContext c,
            IReadOnlyList<string> handles,
            DxfAnnotationScale scale,
            bool add
        )
        {
            var planned = handles
                .Select(h => new CadEditRecord(
                    CadEditRecordKind.PropertyChanged,
                    h,
                    "Annotation scale",
                    null,
                    scale.Name
                ))
                .ToList();
            int done = 0;
            int refused = 0;
            string reason = null;
            string name = scale.Name;

            CadEditResult result = c.Apply(planned, s =>
            {
                foreach (string handle in handles)
                {
                    DxfEntity entity = s.Document.FindEntity(handle);
                    DxfAnnotationScale own = ScaleNamed(s.Database, name);

                    try
                    {
                        if (add)
                        {
                            AddScaleTo(s.Database, entity, own);

                            done++;
                        }
                        else if (entity.HasContext(own) && entity.GetContexts().Count > 1)
                        {
                            entity.RemoveContext(own);
                            done++;
                        }
                        else
                        {
                            refused++;
                        }
                    }
                    catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException)
                    {
                        refused++;
                        reason = e.Message;
                    }
                }
            });

            if (!result.Succeeded)
            {
                return;
            }

            if (add)
            {
                c.Write(Objects(done, "updated to support annotation scale <" + name + ">."));

                if (refused > 0)
                {
                    c.Write(Objects(refused, "cannot be updated: " + reason));
                }

                return;
            }

            c.Write(Objects(done, "scale removed."));

            if (done == 0 && refused > 0)
            {
                c.Write(Objects(refused, "doesn't support annotation scale <" + name + ">."));
                c.Write(refused.ToString(CultureInfo.InvariantCulture) + " objects cannot remove scale.");
            }
        }
    }
}
