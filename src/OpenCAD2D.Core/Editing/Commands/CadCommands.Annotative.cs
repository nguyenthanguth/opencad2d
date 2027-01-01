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

        private static readonly string ModelSpaceOnly = CadTexts.Get("cmd.common.model-space-only");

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

        /// <summary>One scale context entry under <c>AcDbContextDataManager</c> / <c>ACDB_ANNOTATIONSCALES</c>.</summary>
        internal readonly struct AnnotationScaleContextInfo
        {
            internal AnnotationScaleContextInfo(DxfItem item, string scaleHandle, bool isDefault)
            {
                Item = item;
                ScaleHandle = scaleHandle;
                IsDefault = isDefault;
            }

            internal DxfItem Item { get; }

            internal string ScaleHandle { get; }

            internal bool IsDefault { get; }
        }

        /// <summary>
        /// Walks an entity's extension dictionary (<c>AcDbContextDataManager</c> / <c>ACDB_ANNOTATIONSCALES</c>, or the
        /// <paramref name="collection"/> named, a hatch's view contexts among them) and returns
        /// each context item with its default flag (group 290 under <c>AcDbObjectContextData</c>) and scale handle (first
        /// group 340 under <c>AcDbAnnotScaleObjectContextData</c>).
        /// </summary>
        internal static List<AnnotationScaleContextInfo> ReadAnnotationScaleContexts(
            DxfEntity entity,
            string collection = "ACDB_ANNOTATIONSCALES"
        )
        {
            var result = new List<AnnotationScaleContextInfo>();
            DxfDBDictionary extension = entity?.ExtensionDictionary;

            if (extension == null || !extension.Contains("AcDbContextDataManager"))
            {
                return result;
            }

            if (!(extension.GetAt("AcDbContextDataManager") is DxfDBDictionary manager))
            {
                return result;
            }

            if (!manager.Contains(collection) || !(manager.GetAt(collection) is DxfDBDictionary dict))
            {
                return result;
            }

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

                result.Add(new AnnotationScaleContextInfo(ctx, scaleHandle, isDefault));
            }

            return result;
        }

        /// <summary>Whether the presenter makes an entity annotative: a TEXT, an MTEXT, an attribute definition, a hatch, a multileader, a leader or a dimension.</summary>
        internal static bool CanMakeAnnotative(DxfEntity entity) =>
            entity is DxfDBText && !(entity is DxfAttributeReference)
            || entity is DxfMText
            || entity is DxfHatch
            || entity is DxfMLeader
            || entity is DxfLeader
            || entity is DxfDimension;

        /// <summary>
        /// Makes an entity annotative at the scale of its space, as the palette's Annotative row, CHPROP/CHANGE Annotative
        /// and -HATCH ANnotative do: the drawing's list given the scale where it has none. The reason it cannot be made, null
        /// where it was, and for a text justified Aligned or Fit, which AutoCAD 2021 leaves plain without a word.
        /// </summary>
        internal static string MakeAnnotative(DxfDatabase database, DxfEntity entity)
        {
            try
            {
                if (!CanMakeAnnotative(entity))
                {
                    return CadTexts.Format(
                        "cmd.annotative.a-is-not-made-annotative-here",
                        CadDocument.KindName(entity)
                    );
                }

                if (entity is DxfDBText words && IsSpanned(words))
                {
                    return null;
                }

                bool isModel = !(entity.BlockName ?? string.Empty).StartsWith(
                    "*Paper_Space",
                    StringComparison.OrdinalIgnoreCase
                );

                if (CurrentScale(database, isModel) == null)
                {
                    return CadTexts.Get("cmd.annotative.the-drawing-has-no-annotation-scale");
                }

                if (entity is DxfDimension dimension)
                {
                    return MakeDimensionAnnotative(database, dimension, isModel);
                }

                // A leader of DIMSCALE 0 has its sizes on the sheet already, as those of an annotative style: the library would
                // take them for sizes in the model and make them the scale's share.
                if (entity is DxfLeader sheet && sheet.Dimscale == 0.0)
                {
                    sheet.Dimscale = DisplayBuilder.ScaleRatioOf(CurrentScale(database, isModel));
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

        // A leader given a style or another leader's properties is made annotative or not as they are, as AutoCAD 2021 makes it:
        // taken out before the new sizes are written, so that they stand over the DIMSCALE of the scale, made so after them.
        internal static void GiveLeader(DxfDatabase database, DxfLeader leader, bool annotative, Action give)
        {
            if (!annotative)
            {
                SetAnnotative(database, leader, false);
                give();
                return;
            }

            give();
            SetAnnotative(database, leader, true);
        }

        // AutoCAD 2021 gives a LEADER taken out of annotation at 1:100 the points it shows there and a DIMSCALE of 100, its
        // sizes on the sheet kept.
        private static void PrepareLeaderAnnotativeOff(DxfLeader leader)
        {
            DxfAnnotationScale scale = CadAnnotativeLeaders.ShownScale(leader);

            if (scale == null || leader.Dimscale != 0.0 || !leader.HasContext(scale))
            {
                return;
            }

            DxfLeader shown = CadAnnotativeLeaders.At(leader, scale, allVisible: true);

            for (int i = 0; i < leader.NumVertices && i < shown.NumVertices; i++)
            {
                leader.SetVertexAt(i, shown.VertexAt(i));
            }

            leader.Dimscale = shown.Dimscale;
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
                return CadTexts.Format("cmd.annotative.a-is-not-made-annotative-here", CadDocument.KindName(entity));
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
                else if (entity is DxfLeader leader)
                {
                    PrepareLeaderAnnotativeOff(leader);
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
            // The words and the line of the scale shown, read while the contexts are the dimension's.
            CadDocument document = CadDocument.Showing(database);
            Action shown = document == null ? null : TakeShownDimension(document, dimension, false);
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

            shown?.Invoke();

            if (kept.HasValue && TryScaleRatio(kept.Value.Scale, out double keptRatio))
            {
                return keptRatio;
            }

            return TryScaleRatio(current, out double currentRatio) ? currentRatio : 1.0;
        }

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
                yield return CadPrompt.ForSelection(CadTexts.Get("cmd.annotative.select-annotative-objects"));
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
                .Select(h => new CadEditRecord(CadEditRecordKind.PropertyChanged, h, "Annotation scale", null, null)) // not translated: the name of an edit, read by programs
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
                            if (scale != null && !entity.HasContext(scale) && !GiveLostScale(s.Database, entity, scale))
                            {
                                AddScaleTo(s.Database, entity, scale);
                            }
                        }

                        foreach (DxfAnnotationScale scale in deleting.Select(n => ScaleNamed(s.Database, n)))
                        {
                            if (scale != null && entity.HasContext(scale) && entity.GetContexts().Count > 1)
                            {
                                RemoveScaleFrom(entity, scale);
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
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.common.enter-an-option"),
                    new[] { "Add", "Delete", "?" },
                    "Add"
                );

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
                        add
                            ? CadTexts.Get("cmd.annotative.scale-to-add")
                            : CadTexts.Get("cmd.annotative.scale-to-delete"),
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
                        c.Write(CadTexts.Get("cmd.annotative.scale-name-too-long"));
                    }

                    c.Write(CadTexts.Line("cmd.annotative.scale-not-found", typed));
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
                c.Write(CadTexts.Get("cmd.annotative.the-drawing-has-no-annotation-scale-2"));
                yield break;
            }

            ChangeScale(c, handles, scale, add);
        }

        // An annotative object that lost its scales (C68: it is drawn nowhere) is given the one asked for as AutoCAD 2021's
        // OBJECTSCALE Add gives it, its record taken for that of 1:1 whatever CANNOSCALE says: a TEXT 200 high is 400 high at
        // 1:2 and 10000 at 1:50, a hatch keeps its pattern. False for any other object, and for a dimension, a leader and a
        // tolerance, which are not put right this way: Annotative No shows them.
        private static bool GiveLostScale(DxfDatabase database, DxfEntity entity, DxfAnnotationScale scale)
        {
            DxfAnnotationScale one = ScaleNamed(database, "1:1");

            if (
                one == null
                || !(entity is DxfDBText || entity is DxfMText || entity is DxfHatch || entity is DxfMLeader)
                || !DisplayBuilder.HasNoAnnotationScale(entity)
            )
            {
                return false;
            }

            string current = database.Cannoscale;

            try
            {
                database.Cannoscale = one.Name;
                SetAnnotative(database, entity, false);
                MakeAnnotative(database, entity);
            }
            finally
            {
                database.Cannoscale = current;
            }

            if (scale.Handle != one.Handle && entity.HasContext(one))
            {
                AddScaleTo(database, entity, scale);
                RemoveScaleFrom(entity, one);
            }

            return true;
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
                bool had = entity.HasContext(scale);
                entity.AddContext(scale);

                if (!had && entity is DxfDBText text && !text.IsDefaultAlignment)
                {
                    PlaceFirstPoint(text, scale);
                }
            }
        }

        // The library gives a new scale of a TEXT the first point of the default's; AutoCAD 2021 places the words of the new
        // height about the alignment point: HELLO 2.5 high in the middle of (100, 100) starts at (94.17, 98.75) at 1:1 and at
        // (88.33, 97.5) at 1:2.
        private static void PlaceFirstPoint(DxfDBText text, DxfAnnotationScale scale)
        {
            const string Marker = "AcDbAnnotScaleObjectContextData";
            List<AnnotationScaleContextInfo> contexts = ReadAnnotationScaleContexts(text);
            int added = contexts.FindIndex(c =>
                string.Equals(c.ScaleHandle, scale.Handle, StringComparison.OrdinalIgnoreCase)
            );
            DxfAnnotationScale first = CadProperties.DefaultContextScale(text);

            if (first == null || added < 0)
            {
                return;
            }

            double factor = first.Scale / scale.Scale;
            Dictionary<int, string> values = ReadContextValues(contexts[added].Item, Marker, new[] { 10, 20, 11, 21 });

            if (!values.ContainsKey(10) || !values.ContainsKey(11))
            {
                return;
            }

            for (int code = 10; code <= 20; code += 10)
            {
                double about = ContextNumber(values, code + 1, 0.0);
                double moved = about + ((ContextNumber(values, code, 0.0) - about) * factor);
                values[code] = moved.ToString("R", CultureInfo.InvariantCulture);
            }

            values.Remove(11);
            values.Remove(21);
            WriteContextValues(contexts[added].Item, Marker, values);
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
                    "Annotation scale", // not translated: the name of an edit, read by programs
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
                        ? CadTexts.Plural("cmd.annotative.updated-to-support-scale", 0, name)
                        : CadTexts.Plural("cmd.annotative.scale-removed", 0)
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
                            if (!GiveLostScale(s.Database, entity, own))
                            {
                                AddScaleTo(s.Database, entity, own);
                            }

                            done++;
                        }
                        else if (entity.HasContext(own) && entity.GetContexts().Count > 1)
                        {
                            RemoveScaleFrom(entity, own);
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
                c.Write(CadTexts.Plural("cmd.annotative.updated-to-support-scale", done, name));

                if (refused > 0)
                {
                    c.Write(CadTexts.Plural("cmd.annotative.cannot-be-updated", refused, reason));
                }

                return;
            }

            c.Write(CadTexts.Plural("cmd.annotative.scale-removed", done));

            if (refused > 0)
            {
                c.Write(CadTexts.Plural("cmd.annotative.does-not-support-scale", refused, name));
                c.Write(
                    CadTexts.Format(
                        "cmd.annotative.objects-cannot-remove-scale",
                        refused.ToString(CultureInfo.InvariantCulture)
                    )
                );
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

            c.Write(CadTexts.Get("cmd.annotative.reset-alternate-scale-representations-to-current"));
            IReadOnlyList<string> picked = c.TakePreSelection(null, false);

            if (picked.Count == 0)
            {
                yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects"));
                picked = c.Input.Handles ?? Array.Empty<string>();
            }

            if (picked.Count == 0)
            {
                yield break;
            }

            DxfAnnotationScale current = CurrentScale(c.Database, true);
            var resettable = new List<string>();

            foreach (string handle in c.Unlocked(picked, out _, true))
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (
                    entity != null
                    && CanAnnoReset(entity)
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
                // Measure justified TEXT/ATTDEF frames at the current annotation scale before mutating contexts so
                // alternate-scale 10/20 origins can be recomputed from 11/21 and the scaled box.
                var textFrames = new Dictionary<string, TextFrame>(StringComparer.OrdinalIgnoreCase);

                foreach (string handle in resettable)
                {
                    DxfEntity entity = c.Document.FindEntity(handle);

                    if (entity is DxfDBText && !(entity is DxfAttributeReference))
                    {
                        TextFrame frame = FrameOf(c.Document, entity);

                        if (frame != null)
                        {
                            textFrames[handle] = frame;
                        }
                    }
                }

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
                            textFrames.TryGetValue(handle, out TextFrame frame);
                            ResetAlternateScales(s.Database, entity, ownScale, frame);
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
                c.Write(CadTexts.Format("cmd.annotative.found", total.ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                c.Write(
                    CadTexts.Plural(
                        "cmd.annotative.found-were-not-annotative",
                        skipped,
                        total.ToString(CultureInfo.InvariantCulture),
                        skipped.ToString(CultureInfo.InvariantCulture)
                    )
                );
            }
        }

        /// <summary>
        /// Whether ANNORESET acts on an entity kind: TEXT, ATTDEF, MTEXT, INSERT, DIMENSION and MULTILEADER;
        /// HATCH is excluded (AutoCAD 2021 counts annotative hatches as not annotative and leaves them unchanged).
        /// </summary>
        private static bool CanAnnoReset(DxfEntity entity) =>
            (entity is DxfDBText && !(entity is DxfAttributeReference))
            || entity is DxfMText
            || entity is DxfBlockReference
            || entity is DxfDimension
            || entity is DxfMLeader;

        private static void ResetAlternateScales(
            DxfDatabase database,
            DxfEntity entity,
            DxfAnnotationScale current,
            TextFrame currentFrame
        )
        {
            if (entity is DxfDimension dimension)
            {
                ResetDimensionScales(dimension, database, current);
                return;
            }

            if (entity is DxfMLeader mleader)
            {
                ResetMLeaderAlternateScales(database, mleader, current);
                return;
            }

            ResetEntityContexts(database, entity, current, currentFrame);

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
                            ResetEntityContexts(database, attribute, current, null);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Resets alternate scale contexts of an annotative MULTILEADER in place from the current scale representation
        /// using <see cref="DxfDBObject.MLeaderLaidOut"/>, preserving every context's handle and default (290) flag and
        /// syncing the entity record when the default context is rewritten (matching AutoCAD 2021).
        /// </summary>
        private static void ResetMLeaderAlternateScales(
            DxfDatabase database,
            DxfMLeader mleader,
            DxfAnnotationScale current
        )
        {
            List<AnnotationScaleContextInfo> items = ReadAnnotationScaleContexts(mleader);

            if (items.Count <= 1)
            {
                return;
            }

            AnnotationScaleContextInfo sourceInfo = default;
            bool foundSource = false;

            foreach (AnnotationScaleContextInfo info in items)
            {
                if (
                    info.ScaleHandle != null
                    && string.Equals(info.ScaleHandle, current.Handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    sourceInfo = info;
                    foundSource = true;
                    break;
                }
            }

            if (!foundSource)
            {
                sourceInfo = items.FirstOrDefault(p => p.IsDefault);

                if (sourceInfo.Item == null)
                {
                    sourceInfo = items[0];
                }
            }

            DxfAnnotationScale sourceScale = ScaleByHandle(database, sourceInfo.ScaleHandle) ?? current;

            if (sourceScale == null || sourceScale.Scale <= 0.0)
            {
                return;
            }

            List<KeyValuePair<int, string>> sourceData = ReadMLeaderContextData(sourceInfo.Item);

            if (sourceData.Count == 0)
            {
                return;
            }

            foreach (AnnotationScaleContextInfo entry in items)
            {
                if (entry.Item == sourceInfo.Item || entry.ScaleHandle == null)
                {
                    continue;
                }

                DxfAnnotationScale targetScale = ScaleByHandle(database, entry.ScaleHandle);

                if (targetScale == null || targetScale.Scale <= 0.0)
                {
                    continue;
                }

                double factor = sourceScale.Scale / targetScale.Scale;
                List<KeyValuePair<int, string>> laid = DxfDBObject.MLeaderLaidOut(sourceData, targetScale, factor);
                ReplaceMLeaderContextData(entry.Item, laid);

                if (entry.IsDefault)
                {
                    mleader.SetContextData(laid);
                }
            }
        }

        private static DxfAnnotationScale ScaleByHandle(DxfDatabase database, string handle)
        {
            if (string.IsNullOrEmpty(handle))
            {
                return null;
            }

            foreach (DxfAnnotationScale scale in Scales(database))
            {
                if (string.Equals(scale.Handle, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return scale;
                }
            }

            return null;
        }

        internal static List<KeyValuePair<int, string>> ReadMLeaderContextData(DxfItem context)
        {
            var groups = new List<KeyValuePair<int, string>>();
            string marker = null;
            bool after = false;

            foreach (DxfTypedValue group in context.File.ObjectGroupsOf(context))
            {
                if (after)
                {
                    groups.Add(new KeyValuePair<int, string>(group.TypeCode, group.Value));
                }
                else if (group.TypeCode == 100)
                {
                    marker = group.Value.Trim();
                }
                else if (group.TypeCode == 340 && marker == "AcDbAnnotScaleObjectContextData")
                {
                    after = true;
                }
            }

            return groups;
        }

        internal static void ReplaceMLeaderContextData(DxfItem context, List<KeyValuePair<int, string>> groups)
        {
            List<DxfTypedValue> tail = context.File.TailOf(context, 0);
            string marker = null;
            int from = tail.Count;

            for (int i = 0; i < tail.Count; i++)
            {
                if (tail[i].TypeCode == 100)
                {
                    marker = tail[i].Value.Trim();
                }
                else if (tail[i].TypeCode == 340 && marker == "AcDbAnnotScaleObjectContextData")
                {
                    from = i + 1;
                    break;
                }
            }

            context.File.ReplaceTail(context, from, groups);
        }

        private static void ResetEntityContexts(
            DxfDatabase database,
            DxfEntity entity,
            DxfAnnotationScale current,
            TextFrame currentFrame
        )
        {
            List<AnnotationScaleContextInfo> items = ReadAnnotationScaleContexts(entity);

            if (items.Count <= 1)
            {
                return;
            }

            AnnotationScaleContextInfo sourceInfo = default;
            bool foundSource = false;

            foreach (AnnotationScaleContextInfo info in items)
            {
                if (
                    info.ScaleHandle != null
                    && string.Equals(info.ScaleHandle, current.Handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    sourceInfo = info;
                    foundSource = true;
                    break;
                }
            }

            if (!foundSource)
            {
                sourceInfo = items.FirstOrDefault(p => p.IsDefault);

                if (sourceInfo.Item == null)
                {
                    sourceInfo = items[0];
                }
            }

            DxfItem source = sourceInfo.Item;
            int[] codesToCopy = ContextResetCodes(source.Type);

            if (codesToCopy == null)
            {
                return;
            }

            Dictionary<int, string> sourceValues = ReadContextValues(
                source,
                "AcDbAnnotScaleObjectContextData",
                codesToCopy
            );
            DxfAnnotationScale sourceScale = ScaleByHandle(database, sourceInfo.ScaleHandle) ?? current;
            DxfDBText justifiedText = entity is DxfDBText dbText && !(entity is DxfAttributeReference) ? dbText : null;

            foreach (AnnotationScaleContextInfo entry in items)
            {
                if (entry.Item == source)
                {
                    continue;
                }

                Dictionary<int, string> targetValues = sourceValues;

                if (justifiedText != null && currentFrame != null && sourceScale != null && sourceScale.Scale > 0.0)
                {
                    DxfAnnotationScale targetScale = ScaleByHandle(database, entry.ScaleHandle);

                    if (
                        targetScale != null
                        && targetScale.Scale > 0.0
                        && TryRecomputeJustifiedTextOrigin(
                            justifiedText,
                            currentFrame,
                            sourceValues,
                            sourceScale.Scale / targetScale.Scale,
                            out double startX,
                            out double startY
                        )
                    )
                    {
                        targetValues = new Dictionary<int, string>(sourceValues);
                        targetValues[10] = (startX + 0.0).ToString("G17", CultureInfo.InvariantCulture);
                        targetValues[20] = (startY + 0.0).ToString("G17", CultureInfo.InvariantCulture);
                    }
                }

                WriteContextValues(entry.Item, "AcDbAnnotScaleObjectContextData", targetValues);

                if (entry.IsDefault)
                {
                    SyncRecordFromContext(entity, source.Type, targetValues);
                }
            }
        }

        /// <summary>
        /// Recomputes a justified TEXT/ATTDEF context's baseline origin (10, 20) from its alignment point (11, 21),
        /// rotation (50, in degrees), and text extents scaled from the current representation to the target scale.
        /// Returns false for Left/Base, Align, and Fit (whose 10/20 are primary anchors copied directly).
        /// </summary>
        private static bool TryRecomputeJustifiedTextOrigin(
            DxfDBText text,
            TextFrame currentFrame,
            Dictionary<int, string> sourceValues,
            double scaleFactor,
            out double startX,
            out double startY
        )
        {
            startX = 0.0;
            startY = 0.0;

            if (text == null || currentFrame == null || scaleFactor <= 0.0)
            {
                return false;
            }

            DxfTextHorizontalMode hMode = text.HorizontalMode;

            if (
                sourceValues.TryGetValue(70, out string hRaw)
                && int.TryParse(hRaw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedH)
            )
            {
                hMode = (DxfTextHorizontalMode)parsedH;
            }

            if (
                hMode == DxfTextHorizontalMode.TextAlign
                || hMode == DxfTextHorizontalMode.TextFit
                || (hMode == DxfTextHorizontalMode.TextLeft && text.VerticalMode == DxfTextVerticalMode.TextBase)
            )
            {
                return false;
            }

            if (
                !sourceValues.TryGetValue(11, out string xRaw)
                || !sourceValues.TryGetValue(21, out string yRaw)
                || !double.TryParse(xRaw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double alignX)
                || !double.TryParse(yRaw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double alignY)
            )
            {
                return false;
            }

            double angleDeg = 0.0;

            if (sourceValues.TryGetValue(50, out string aRaw))
            {
                double.TryParse(aRaw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out angleDeg);
            }

            int across =
                hMode == DxfTextHorizontalMode.TextCenter || hMode == DxfTextHorizontalMode.TextMid ? 1
                : hMode == DxfTextHorizontalMode.TextRight ? 2
                : 0;
            int level =
                text.VerticalMode == DxfTextVerticalMode.TextBottom ? 1
                : text.VerticalMode == DxfTextVerticalMode.TextVerticalMid ? 2
                : text.VerticalMode == DxfTextVerticalMode.TextTop ? 3
                : hMode == DxfTextHorizontalMode.TextMid ? 2
                : 0;

            double w = currentFrame.Width * scaleFactor;
            double h = currentFrame.Height * scaleFactor;
            double d = currentFrame.Descent * scaleFactor;
            double localX = w * across / 2.0;
            double localY =
                level == 0 ? 0.0
                : level == 1 ? -d
                : level == 2 ? h / 2.0
                : h;
            double angle = angleDeg * Math.PI / 180.0;
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);
            startX = alignX - (cos * localX - sin * localY);
            startY = alignY - (sin * localX + cos * localY);
            return true;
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

        internal static Dictionary<int, string> ReadContextValues(DxfItem context, string targetMarker, int[] codes)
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

        internal static void WriteContextValues(DxfItem context, string targetMarker, Dictionary<int, string> values)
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
            else if (
                contextType == "ACDB_TEXTOBJECTCONTEXTDATA_CLASS"
                || contextType == "ACDB_MTEXTATTRIBUTEOBJECTCONTEXTDATA_CLASS"
            )
            {
                foreach (int code in new[] { 10, 20, 30, 11, 21, 31, 50 })
                {
                    if (sourceValues.TryGetValue(code, out string value))
                    {
                        map[code] = value;
                    }
                }

                if (sourceValues.TryGetValue(70, out string hMode))
                {
                    map[72] = hMode;
                }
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
                yield return CadPrompt.ForSelection(CadTexts.Get("cmd.common.select-objects"));
                picked = c.Input.Handles ?? Array.Empty<string>();
            }

            if (picked.Count == 0)
            {
                yield break;
            }

            Tolerance tolerance = c.Session.Tolerance;
            var toUpdate = new List<string>();

            foreach (string handle in c.Unlocked(picked, out _, true))
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && TryUpdateFromStyle(c.Database, entity, tolerance, false))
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

                        if (entity != null && TryUpdateFromStyle(s.Database, entity, tolerance, true))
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
                CadTexts.Plural(
                    "cmd.annotative.found-were-updated",
                    updated,
                    picked.Count.ToString(CultureInfo.InvariantCulture),
                    updated.ToString(CultureInfo.InvariantCulture)
                )
            );
        }

        internal static bool TryUpdateFromStyle(DxfDatabase database, DxfEntity entity, Tolerance tolerance, bool apply)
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
                    && Math.Abs(paperHeight - style.TextSize) > tolerance.EqualPoint;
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
