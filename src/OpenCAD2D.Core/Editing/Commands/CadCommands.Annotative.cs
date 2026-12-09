using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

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

        private const string ModelSpaceOnly = "** Command only valid in Model space **";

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

        private static void SetPaperOrientation(DxfDBObject target, bool match) =>
            target.XData = match ? PaperOrientationOnXData : PaperOrientationOffXData;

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
                return null;
            }
            catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException)
            {
                return e.Message;
            }
        }

        /// <summary>
        /// Sets or clears whether an entity is annotative, as the Properties palette and CHPROP/CHANGE Annotative do: null on
        /// success, else the refusal. Turning Annotative off keeps AcadAnnotative xdata with its flag at 0 (for non-MLEADER
        /// kinds) and, on a dimension, keeps the active scale's picture block (current scale if supported, else default) and
        /// sets DSTYLE DIMSCALE (40) to 1 / scale, matching AutoCAD 2021.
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

                double dimscale = 1.0;

                if (entity is DxfDimension dimensionBefore)
                {
                    dimscale = PrepareDimensionAnnotativeOff(database, dimensionBefore);
                }

                entity.Annotative = DxfAnnotativeStates.False;

                if (!(entity is DxfMLeader))
                {
                    entity.XData = AnnotativeOffXData;
                }

                if (entity is DxfDimension dimension)
                {
                    dimension.WriteOverride(DxfDimVariable.Named("Dimscale"), dimscale);
                }

                return null;
            }

            return entity.Annotative == DxfAnnotativeStates.True ? null : MakeAnnotative(database, entity);
        }

        /// <summary>
        /// Selects the picture block of the active annotation scale (current space scale if supported, else default context)
        /// before turning Annotative off on a dimension, returning the reciprocal scale (1 / scale) to write as DSTYLE DIMSCALE.
        /// </summary>
        private static double PrepareDimensionAnnotativeOff(DxfDatabase database, DxfDimension dimension)
        {
            bool isModel = !(dimension.BlockName ?? string.Empty).StartsWith(
                "*Paper_Space",
                StringComparison.OrdinalIgnoreCase
            );
            DxfAnnotationScale current = CurrentScale(database, isModel);
            List<DxfDBObject.DimensionPicture> pictures = dimension.DimensionPictures();
            DxfDBObject.DimensionPicture? kept = null;

            if (current != null)
            {
                foreach (DxfDBObject.DimensionPicture picture in pictures)
                {
                    if (string.Equals(picture.Scale.Handle, current.Handle, StringComparison.OrdinalIgnoreCase))
                    {
                        kept = picture;
                        break;
                    }
                }
            }

            if (!kept.HasValue)
            {
                foreach (DxfDBObject.DimensionPicture picture in pictures)
                {
                    if (picture.IsDefault)
                    {
                        kept = picture;
                        break;
                    }
                }
            }

            if (!kept.HasValue && pictures.Count > 0)
            {
                kept = pictures[0];
            }

            if (kept.HasValue && kept.Value.Block != null && kept.Value.Block != dimension.DimBlock)
            {
                bool wasDefaultPosition = dimension.UsingDefaultTextPosition;
                GeoPoint3? recorded = RecordedPoint(kept.Value.Block.Where(e => !e.IsErased).ToList());

                if (recorded.HasValue)
                {
                    dimension.TextPosition = recorded.Value;
                    dimension.UsingDefaultTextPosition = wasDefaultPosition;
                }

                dimension.DimBlock = kept.Value.Block;
            }

            if (kept.HasValue && TryScaleRatio(kept.Value.Scale, out double keptRatio))
            {
                return keptRatio;
            }

            return TryScaleRatio(current, out double currentRatio) ? currentRatio : 1.0;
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
            if (!c.Space.IsModel)
            {
                c.Write(ModelSpaceOnly);
                yield break;
            }

            var picked = new List<string>();
            var handles = new List<string>();

            foreach (CadPrompt prompt in AnnotativeSelection(c, picked, handles))
            {
                yield return prompt;
            }

            if (picked.Count == 0)
            {
                yield break;
            }

            foreach (CadPrompt prompt in ObjectScaleOptions(c, handles))
            {
                yield return prompt;
            }
        }

        /// <summary>"Select annotative objects:" unless objects were selected first; the annotative among them added to the list.</summary>
        private static IEnumerable<CadPrompt> AnnotativeSelection(
            CadCommandContext c,
            List<string> pickedAll,
            List<string> handles
        )
        {
            IReadOnlyList<string> picked = c.TakePreSelection(null, false);

            if (picked.Count == 0)
            {
                yield return CadPrompt.ForSelection("Select annotative objects");
                picked = c.Input.Handles ?? Array.Empty<string>();
            }

            pickedAll.AddRange(picked);
            handles.AddRange(AnnotativeAmong(c, c.Unlocked(picked)));
        }

        /// <summary>
        /// OBJECTSCALE: the window's Annotation Object Scale dialog over the annotative objects selected; OK gives each the
        /// scales added and takes from each the scales deleted but for its last, as one undo step. With no window, -OBJECTSCALE's
        /// option and named scales.
        /// </summary>
        private static IEnumerable<CadPrompt> ObjectScaleDialog(CadCommandContext c)
        {
            if (!c.Space.IsModel)
            {
                c.Write(ModelSpaceOnly);
                yield break;
            }

            var picked = new List<string>();
            var handles = new List<string>();

            foreach (CadPrompt prompt in AnnotativeSelection(c, picked, handles))
            {
                yield return prompt;
            }

            if (handles.Count == 0)
            {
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
                    ListScales(c);
                    continue;
                }

                DxfAnnotationScale scale = ScaleNamed(c.Database, typed);

                if (scale == null)
                {
                    if (add && typed.Length > MaxScaleNameLength)
                    {
                        c.Write("Scale name too long.");
                    }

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
            if (add && !c.Space.IsModel)
            {
                c.Write(ModelSpaceOnly);
                yield break;
            }

            var picked = new List<string>();
            var handles = new List<string>();

            foreach (CadPrompt prompt in AnnotativeSelection(c, picked, handles))
            {
                yield return prompt;
            }

            if (picked.Count == 0)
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

            if (handles.Count == 0)
            {
                c.Write(
                    add
                        ? Objects(0, "updated to support annotation scale <" + name + ">.")
                        : Objects(0, "scale removed.")
                );
                return;
            }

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

            if (refused > 0)
            {
                c.Write(Objects(refused, "doesn't support annotation scale <" + name + ">."));
                c.Write(refused.ToString(CultureInfo.InvariantCulture) + " objects cannot remove scale.");
            }
        }

        /// <summary>
        /// ANNORESET: resets alternate scale representations of selected annotative objects to match the current scale
        /// representation's position and orientation, matching AutoCAD 2021.
        /// </summary>
        private static IEnumerable<CadPrompt> AnnoReset(CadCommandContext c)
        {
            if (!c.Space.IsModel)
            {
                c.Write(ModelSpaceOnly);
                yield break;
            }

            c.Write("Reset alternate scale representations to current position");
            IReadOnlyList<string> picked = c.TakePreSelection(null, false);

            if (picked.Count == 0)
            {
                yield return CadPrompt.ForSelection("Select objects");
                picked = c.Input.Handles ?? Array.Empty<string>();
            }

            if (picked.Count == 0)
            {
                yield break;
            }

            DxfAnnotationScale current = CurrentScale(c.Database, true);
            var resettable = new List<string>();

            foreach (string handle in c.Unlocked(picked))
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (
                    entity != null
                    && entity.Annotative == DxfAnnotativeStates.True
                    && current != null
                    && entity.HasContext(current)
                )
                {
                    resettable.Add(handle);
                }
            }

            if (resettable.Count > 0)
            {
                string scaleName = current.Name;
                var planned = resettable
                    .Select(h => new CadEditRecord(CadEditRecordKind.PropertyChanged, h, "ANNORESET", null, scaleName))
                    .ToList();
                CadEditResult result = c.Apply(planned, s =>
                {
                    DxfAnnotationScale ownScale = ScaleNamed(s.Database, scaleName);

                    foreach (string handle in resettable)
                    {
                        DxfEntity entity = s.Document.FindEntity(handle);

                        if (entity != null && ownScale != null)
                        {
                            ResetAlternateScales(s.Database, entity, ownScale);
                        }
                    }
                });

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                    yield break;
                }
            }

            int total = picked.Count;
            int skipped = total - resettable.Count;

            if (skipped == 0)
            {
                c.Write(total.ToString(CultureInfo.InvariantCulture) + " found");
            }
            else
            {
                c.Write(
                    total.ToString(CultureInfo.InvariantCulture)
                        + " found, "
                        + skipped.ToString(CultureInfo.InvariantCulture)
                        + (skipped == 1 ? " was not annotative" : " were not annotative")
                );
            }
        }

        private static void ResetAlternateScales(DxfDatabase database, DxfEntity entity, DxfAnnotationScale current)
        {
            if (entity is DxfDimension dimension)
            {
                RedrawAnnotative(dimension, database);
                return;
            }

            ResetEntityContexts(entity, current);

            if (entity is DxfBlockReference)
            {
                DxfItem item = entity.Item;

                if (item != null)
                {
                    int count = item.File.RecordCount(item);

                    for (int r = 1; r < count; r++)
                    {
                        if (item.File.RecordType(item, r) == "ATTRIB")
                        {
                            DxfEntity attribute = DxfEntity.Of(item.File.FollowerOf(item, r));
                            ResetEntityContexts(attribute, current);
                        }
                    }
                }
            }
        }

        private static DxfDBDictionary AnnotationScaleDictionaryOf(DxfEntity entity)
        {
            DxfDBDictionary extension = entity?.ExtensionDictionary;

            if (extension == null || !extension.Contains("AcDbContextDataManager"))
            {
                return null;
            }

            if (!(extension.GetAt("AcDbContextDataManager") is DxfDBDictionary manager))
            {
                return null;
            }

            return manager.Contains("ACDB_ANNOTATIONSCALES")
                ? manager.GetAt("ACDB_ANNOTATIONSCALES") as DxfDBDictionary
                : null;
        }

        private static void ResetEntityContexts(DxfEntity entity, DxfAnnotationScale current)
        {
            DxfDBDictionary dict = AnnotationScaleDictionaryOf(entity);

            if (dict == null)
            {
                return;
            }

            var items = new List<KeyValuePair<DxfItem, bool>>();
            DxfItem source = null;

            foreach (DxfDBDictionaryEntry entry in dict)
            {
                DxfItem ctx = entry.Value?.Item;

                if (ctx == null)
                {
                    continue;
                }

                string marker = null;
                bool isDefault = false;
                string scaleHandle = null;

                foreach (DxfTypedValue group in ctx.File.ObjectGroupsOf(ctx))
                {
                    if (group.TypeCode == 100)
                    {
                        marker = group.Value.Trim();
                    }
                    else if (marker == "AcDbObjectContextData" && group.TypeCode == 290)
                    {
                        isDefault = group.Value.Trim() == "1";
                    }
                    else if (
                        marker == "AcDbAnnotScaleObjectContextData"
                        && group.TypeCode == 340
                        && scaleHandle == null
                    )
                    {
                        scaleHandle = group.Value.Trim();
                    }
                }

                items.Add(new KeyValuePair<DxfItem, bool>(ctx, isDefault));

                if (
                    source == null
                    && scaleHandle != null
                    && string.Equals(scaleHandle, current.Handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    source = ctx;
                }
            }

            if (items.Count <= 1)
            {
                return;
            }

            if (source == null)
            {
                source = items.FirstOrDefault(p => p.Value).Key ?? items[0].Key;
            }

            int[] codesToCopy = ContextResetCodes(source.Type);

            if (codesToCopy == null)
            {
                return;
            }

            var sourceValues = ReadContextValues(source, "AcDbAnnotScaleObjectContextData", codesToCopy);

            foreach (KeyValuePair<DxfItem, bool> entry in items)
            {
                if (entry.Key == source)
                {
                    continue;
                }

                WriteContextValues(entry.Key, "AcDbAnnotScaleObjectContextData", sourceValues);

                if (entry.Value)
                {
                    SyncRecordFromContext(entity, source.Type, sourceValues);
                }
            }
        }

        private static int[] ContextResetCodes(string contextType)
        {
            switch (contextType)
            {
                case "ACDB_TEXTOBJECTCONTEXTDATA_CLASS":
                case "ACDB_MTEXTATTRIBUTEOBJECTCONTEXTDATA_CLASS":
                    return new[] { 70, 50, 10, 20, 30, 11, 21, 31 };
                case "ACDB_MTEXTOBJECTCONTEXTDATA_CLASS":
                    return new[] { 70, 10, 20, 30, 11, 21, 31, 71 };
                case "ACDB_BLKREFOBJECTCONTEXTDATA_CLASS":
                    return new[] { 50, 10, 20, 30 };
                default:
                    return null;
            }
        }

        private static Dictionary<int, string> ReadContextValues(DxfItem context, string targetMarker, int[] codes)
        {
            var wanted = new HashSet<int>(codes);
            var values = new Dictionary<int, string>();
            string marker = null;

            foreach (DxfTypedValue group in context.File.ObjectGroupsOf(context))
            {
                if (group.TypeCode == 100)
                {
                    marker = group.Value.Trim();
                }
                else if (
                    marker == targetMarker
                    && wanted.Contains(group.TypeCode)
                    && !values.ContainsKey(group.TypeCode)
                )
                {
                    values[group.TypeCode] = group.Value;
                }
            }

            return values;
        }

        private static void WriteContextValues(DxfItem context, string targetMarker, Dictionary<int, string> values)
        {
            IReadOnlyList<DxfTypedValue> groups = context.File.GroupsOf(context);
            var written = new HashSet<int>();
            string marker = null;

            for (int i = 0; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (code == 100)
                {
                    marker = groups[i].Value.Trim();
                }
                else if (
                    marker == targetMarker
                    && values.TryGetValue(code, out string replacement)
                    && written.Add(code)
                )
                {
                    context.File.SetValueAt(context, i, replacement);
                }
            }
        }

        private static void SyncRecordFromContext(
            DxfEntity entity,
            string contextType,
            Dictionary<int, string> sourceValues
        )
        {
            DxfItem item = entity?.Item;

            if (item == null)
            {
                return;
            }

            IReadOnlyList<DxfTypedValue> groups = item.File.GroupsOf(item);
            var map = new Dictionary<int, string>();

            if (contextType == "ACDB_MTEXTOBJECTCONTEXTDATA_CLASS")
            {
                if (sourceValues.TryGetValue(11, out string x))
                    map[10] = x;
                if (sourceValues.TryGetValue(21, out string y))
                    map[20] = y;
                if (sourceValues.TryGetValue(31, out string z))
                    map[30] = z;
                if (sourceValues.TryGetValue(10, out string dx))
                    map[11] = dx;
                if (sourceValues.TryGetValue(20, out string dy))
                    map[21] = dy;
                if (sourceValues.TryGetValue(30, out string dz))
                    map[31] = dz;
            }
            else
            {
                foreach (int code in new[] { 10, 20, 30, 50 })
                {
                    if (sourceValues.TryGetValue(code, out string value))
                    {
                        map[code] = value;
                    }
                }
            }

            var written = new HashSet<int>();

            for (int i = 0; i < groups.Count; i++)
            {
                int code = groups[i].TypeCode;

                if (map.TryGetValue(code, out string replacement) && written.Add(code))
                {
                    item.File.SetValueAt(item, i, replacement);
                }
            }
        }

        /// <summary>
        /// ANNOUPDATE: updates existing annotative objects to match the current properties of their styles (annotative state,
        /// fixed paper height, and match orientation to layout), matching AutoCAD 2021.
        /// </summary>
        private static IEnumerable<CadPrompt> AnnoUpdate(CadCommandContext c)
        {
            if (!c.Space.IsModel)
            {
                c.Write(ModelSpaceOnly);
                yield break;
            }

            IReadOnlyList<string> picked = c.TakePreSelection(null, false);

            if (picked.Count == 0)
            {
                yield return CadPrompt.ForSelection("Select objects");
                picked = c.Input.Handles ?? Array.Empty<string>();
            }

            if (picked.Count == 0)
            {
                yield break;
            }

            var toUpdate = new List<string>();

            foreach (string handle in c.Unlocked(picked))
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && TryUpdateFromStyle(c.Database, entity, false))
                {
                    toUpdate.Add(handle);
                }
            }

            int updated = 0;

            if (toUpdate.Count > 0)
            {
                var planned = toUpdate
                    .Select(h => new CadEditRecord(CadEditRecordKind.PropertyChanged, h, "ANNOUPDATE", null, null))
                    .ToList();
                CadEditResult result = c.Apply(planned, s =>
                {
                    foreach (string handle in toUpdate)
                    {
                        DxfEntity entity = s.Document.FindEntity(handle);

                        if (entity != null && TryUpdateFromStyle(s.Database, entity, true))
                        {
                            updated++;
                        }
                    }
                });

                if (!result.Succeeded)
                {
                    c.Write(result.Message);
                    yield break;
                }
            }

            c.Write(
                picked.Count.ToString(CultureInfo.InvariantCulture)
                    + " found "
                    + updated.ToString(CultureInfo.InvariantCulture)
                    + (updated == 1 ? " was updated" : " were updated")
            );
        }

        private static bool TryUpdateFromStyle(DxfDatabase database, DxfEntity entity, bool apply)
        {
            if (entity is DxfMText || (entity is DxfDBText && !(entity is DxfAttributeReference)))
            {
                string styleName = entity is DxfMText mt ? mt.TextStyleName : ((DxfDBText)entity).TextStyleName;

                if (string.IsNullOrEmpty(styleName) || !database.TextStyleTable.Has(styleName))
                {
                    return false;
                }

                DxfTextStyleTableRecord style = database.TextStyleTable[styleName];
                bool styleAnno = style.Annotative == DxfAnnotativeStates.True;
                bool entityAnno = entity.Annotative == DxfAnnotativeStates.True;

                if (!styleAnno && !entityAnno)
                {
                    return false;
                }

                if (styleAnno && !entityAnno)
                {
                    if (apply)
                    {
                        if (MakeAnnotative(database, entity) != null)
                        {
                            return false;
                        }

                        if (
                            style.TextSize > 0.0
                            && CadProperties.TryAnnotativeTextHeights(
                                database,
                                entity,
                                out _,
                                out _,
                                out _,
                                out double shownRatio
                            )
                            && shownRatio > 0.0
                        )
                        {
                            WriteTextHeight(entity, style.TextSize / shownRatio);
                        }

                        if (style.PaperOrientation == DxfPaperOrientationStates.True)
                        {
                            SetPaperOrientation(entity, true);
                        }
                    }

                    return true;
                }

                if (!styleAnno)
                {
                    if (apply)
                    {
                        SetAnnotative(database, entity, false);

                        if (style.TextSize > 0.0)
                        {
                            WriteTextHeight(entity, style.TextSize);
                        }
                    }

                    return true;
                }

                bool heightDiffers =
                    style.TextSize > 0.0
                    && CadProperties.TryAnnotativeTextHeights(
                        database,
                        entity,
                        out double paperHeight,
                        out _,
                        out _,
                        out double ratio
                    )
                    && ratio > 0.0
                    && Math.Abs(paperHeight - style.TextSize) > 1E-9;
                bool stylePo = style.PaperOrientation == DxfPaperOrientationStates.True;
                bool entityPo = entity.PaperOrientation == DxfPaperOrientationStates.True;
                bool poDiffers = stylePo != entityPo;

                if (!heightDiffers && !poDiffers)
                {
                    return false;
                }

                if (apply)
                {
                    if (
                        heightDiffers
                        && CadProperties.TryAnnotativeTextHeights(
                            database,
                            entity,
                            out _,
                            out _,
                            out _,
                            out double shownRatio
                        )
                        && shownRatio > 0.0
                    )
                    {
                        WriteTextHeight(entity, style.TextSize / shownRatio);
                    }

                    if (poDiffers)
                    {
                        SetPaperOrientation(entity, stylePo);
                    }
                }

                return true;
            }

            if (entity is DxfDimension dimension)
            {
                string styleName = dimension.DimensionStyleName;

                if (string.IsNullOrEmpty(styleName) || !database.DimStyleTable.Has(styleName))
                {
                    return false;
                }

                DxfDimStyleTableRecord style = database.DimStyleTable[styleName];
                bool styleAnno = style.Annotative == DxfAnnotativeStates.True;
                bool entityAnno = dimension.Annotative == DxfAnnotativeStates.True;

                if (styleAnno == entityAnno)
                {
                    return false;
                }

                if (apply)
                {
                    return SetAnnotative(database, dimension, styleAnno) == null;
                }

                return true;
            }

            if (entity is DxfMLeader mleader)
            {
                string styleName = mleader.MLeaderStyle;

                if (
                    string.IsNullOrEmpty(styleName)
                    || !database.NamedObjectsDictionary.Contains("ACAD_MLEADERSTYLE")
                    || !(database.NamedObjectsDictionary.GetAt("ACAD_MLEADERSTYLE") is DxfDBDictionary styles)
                    || !styles.Contains(styleName)
                )
                {
                    return false;
                }

                if (!(styles.GetAt(styleName) is DxfMLeaderStyle style))
                {
                    return false;
                }

                bool styleAnno = style.Annotative == DxfAnnotativeStates.True;
                bool entityAnno = mleader.Annotative == DxfAnnotativeStates.True;

                if (styleAnno == entityAnno)
                {
                    return false;
                }

                if (apply)
                {
                    return SetAnnotative(database, mleader, styleAnno) == null;
                }

                return true;
            }

            return false;
        }

        private static void WriteTextHeight(DxfEntity entity, double height)
        {
            if (entity is DxfMText mtext)
            {
                mtext.TextHeight = height;
            }
            else if (entity is DxfDBText text)
            {
                text.Height = height;
            }
        }
    }
}
