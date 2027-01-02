using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The edits of layers in the viewports of the layouts, as the VP columns of AutoCAD's Layer manager, VPLAYER and LAYVPI
    /// make them: a layer frozen or thawed in one viewport or in all, frozen in the viewports made from now on, and its
    /// colour, linetype, lineweight, transparency and plot style overridden in one viewport. Each is one undo step through
    /// <see cref="CadDocument.ApplyEdit"/>, refused before anything is written where AutoCAD would not do it.
    /// </summary>
    public static class CadViewportLayerEditor
    {
        /// <summary>
        /// Gets the viewport the VP columns act on, as AutoCAD's Layer manager does in a layout: the one worked through
        /// (<see cref="CadDocument.ActiveViewport"/>), else the one viewport selected on the paper of the layout shown (a clipped
        /// viewport selected with its clip boundary is one viewport); null on the Model tab, on the paper with no viewport
        /// alone selected, and for the sheet's own viewport.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <returns>The viewport, or null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static DxfViewport TargetViewport(CadDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (document.CurrentSpace == null || document.CurrentSpace.IsModel)
            {
                return null;
            }

            if (document.ActiveViewport != null)
            {
                return document.ActiveViewport;
            }

            // A clipped viewport is selected with its boundary: the two are one object, as AutoCAD takes them.
            IReadOnlyList<string> handles = CadViewportClips.WithoutPartners(
                document,
                document.Selection.Handles.ToList()
            );

            foreach (string handle in handles)
            {
                return
                    handles.Count == 1
                    && CadViewportClips.ViewportOf(document, handle) is DxfViewport viewport
                    && viewport.Number != 1
                    && ReferenceEquals(document.FindSpace(viewport.Handle), document.CurrentSpace)
                    ? viewport
                    : null;
            }

            return null;
        }

        /// <summary>
        /// The viewport the VP columns of the Layer manager act on: <see cref="TargetViewport"/>, else on a layout the sheet's
        /// own, AutoCAD's current viewport in paper space; null on the Model tab.
        /// </summary>
        internal static DxfViewport LayerViewport(CadDocument document) =>
            TargetViewport(document) ?? SheetViewport(document.CurrentSpace);

        /// <summary>The sheet's own viewport of a layout; null for model space and where the layout has none.</summary>
        internal static DxfViewport SheetViewport(CadSpace space) =>
            space == null || space.IsModel
                ? null
                : space.Block?.OfType<DxfViewport>().FirstOrDefault(v => !v.IsErased && v.Number == 1);

        /// <summary>
        /// Gets the viewports of every layout, the sheets' own left out, in the order of the layout tabs and of each layout's
        /// block: those "in all viewports" acts on.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <returns>The viewports, a new list.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static IReadOnlyList<DxfViewport> LayoutViewports(CadDocument document) =>
            CollectLayoutViewports(document, includePaperViewport: false);

        /// <summary>
        /// Gets every non-erased viewport of every layout including each layout's id-1 paper viewport, as AutoCAD 2021's
        /// <c>VPLAYER</c> <c>All</c> and <c>eXcept current</c> write group 331 on them too.
        /// </summary>
        internal static IReadOnlyList<DxfViewport> AllLayoutViewports(CadDocument document) =>
            CollectLayoutViewports(document, includePaperViewport: true);

        private static IReadOnlyList<DxfViewport> CollectLayoutViewports(
            CadDocument document,
            bool includePaperViewport
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            var found = new List<DxfViewport>();

            foreach (CadSpace space in document.Spaces)
            {
                if (space.IsModel || space.Block == null)
                {
                    continue;
                }

                foreach (DxfEntity entity in space.Block)
                {
                    if (
                        entity is DxfViewport viewport
                        && !viewport.IsErased
                        && (includePaperViewport || viewport.Number != 1)
                    )
                    {
                        found.Add(viewport);
                    }
                }
            }

            return found;
        }

        /// <summary>
        /// Freezes or thaws layers in viewports, as the VP Freeze column and VPLAYER Freeze and Thaw do: each viewport whose
        /// frozen layers change has one record, the layers it freezes before and after; nothing changed is no edit. A layer is
        /// frozen in a viewport even where it is the current one, as AutoCAD allows.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="viewports">The handles of the viewports.</param>
        /// <param name="layers">The names of the layers.</param>
        /// <param name="frozen">Whether they are to be frozen there.</param>
        /// <param name="name">The name of the undo step, as LAYER or VPLAYER.</param>
        /// <returns>What came of it; refused for a viewport or a layer the drawing has not.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the handles, the names or the step's name are null.</exception>
        public static CadEditResult SetFrozen(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> layers,
            bool frozen,
            string name = "LAYER"
        ) => SetFrozen(document, viewports, layers, frozen, name, allowPaperViewport: false);

        internal static CadEditResult SetFrozen(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> layers,
            bool frozen,
            string name,
            bool allowPaperViewport
        ) =>
            SetFrozen(
                document,
                viewports,
                frozen ? layers : Array.Empty<string>(),
                frozen ? Array.Empty<string>() : layers,
                name,
                allowPaperViewport
            );

        /// <summary>
        /// Freezes some layers and thaws others in viewports in one edit, as VPLAYER Reset does with each layer going back to
        /// what new viewports do with it: each viewport whose frozen layers change has one record. A layer is in one list only.
        /// </summary>
        internal static CadEditResult SetFrozen(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> freeze,
            IEnumerable<string> thaw,
            string name,
            bool allowPaperViewport
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (viewports == null)
            {
                throw new ArgumentNullException(nameof(viewports));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            List<string> frozenNames = Layers(document, freeze, out CadEditResult refused);

            if (frozenNames == null)
            {
                return refused;
            }

            List<string> thawedNames = Layers(document, thaw, out refused);

            if (thawedNames == null)
            {
                return refused;
            }

            var records = new List<CadEditRecord>();
            var targets = new List<string>();

            foreach (string handle in viewports)
            {
                if (
                    !(document.FindEntity(handle) is DxfViewport viewport)
                    || viewport.IsErased
                    || (!allowPaperViewport && viewport.Number == 1)
                )
                {
                    return CadEditResult.Refuse(
                        CadTexts.Format("error.viewport-layer-editor.the-drawing-has-no-viewport", handle)
                    );
                }

                string was = Frozen(viewport);
                bool changes = false;

                foreach (string layer in frozenNames)
                {
                    changes |= !viewport.IsLayerFrozenInViewport(document.Database.LayerTable[layer]);
                }

                foreach (string layer in thawedNames)
                {
                    changes |= viewport.IsLayerFrozenInViewport(document.Database.LayerTable[layer]);
                }

                if (changes && !targets.Contains(viewport.Handle))
                {
                    targets.Add(viewport.Handle);
                    records.Add(
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            viewport.Handle,
                            "VP Freeze", // not translated: the name of an edit, read by programs
                            was,
                            Joined(Planned(viewport, frozenNames, thawedNames))
                        )
                    );
                }
            }

            if (records.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return document.ApplyEdit(name, records, s =>
            {
                var pickedFrozen = new List<DxfLayerTableRecord>();
                var pickedThawed = new List<DxfLayerTableRecord>();

                foreach (string layer in frozenNames)
                {
                    pickedFrozen.Add(s.Database.LayerTable[layer]);
                }

                foreach (string layer in thawedNames)
                {
                    pickedThawed.Add(s.Database.LayerTable[layer]);
                }

                foreach (string handle in targets)
                {
                    if (s.IsHandled(handle))
                    {
                        continue;
                    }

                    var viewport = (DxfViewport)s.Document.FindEntity(handle);

                    if (pickedThawed.Count > 0)
                    {
                        viewport.ThawLayersInViewport(pickedThawed);
                    }

                    if (pickedFrozen.Count > 0)
                    {
                        viewport.FreezeLayersInViewport(pickedFrozen);
                    }
                }
            });
        }

        /// <summary>Freezes or thaws layers in every viewport of every layout, as the Layer manager's "VP Freeze Layer in All Viewports" and "VP Thaw Layer in All Viewports".</summary>
        /// <param name="document">The document.</param>
        /// <param name="layers">The names of the layers.</param>
        /// <param name="frozen">Whether they are to be frozen.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the names are null.</exception>
        public static CadEditResult SetFrozenInAllViewports(
            CadDocument document,
            IEnumerable<string> layers,
            bool frozen
        )
        {
            var handles = new List<string>();

            foreach (DxfViewport viewport in LayoutViewports(document))
            {
                handles.Add(viewport.Handle);
            }

            return SetFrozen(document, handles, layers, frozen);
        }

        /// <summary>
        /// Sets whether a layer is frozen in each viewport made from now on, as the New VP Freeze column and VPLAYER Vpvisdflt
        /// do (flag 2 of the layer's group 70); the viewports there are now keep their own.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="layer">The name of the layer.</param>
        /// <param name="frozen">Whether new viewports freeze it.</param>
        /// <param name="name">The name of the undo step.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult SetFrozenInNewViewports(
            CadDocument document,
            string layer,
            bool frozen,
            string name = "LAYER"
        ) => SetFrozenInNewViewports(document, new[] { layer }, frozen, name);

        /// <summary>The same for several layers, in one edit with a record for each: VPLAYER Vpvisdflt over layers.</summary>
        internal static CadEditResult SetFrozenInNewViewports(
            CadDocument document,
            IEnumerable<string> layers,
            bool frozen,
            string name = "LAYER"
        )
        {
            List<string> names = Layers(document, layers, out CadEditResult refused);

            if (names == null)
            {
                return refused;
            }

            var records = new List<CadEditRecord>();

            foreach (string layer in names)
            {
                records.Add(
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "New VP Freeze " + layer, // not translated: the name of an edit, read by programs
                        document.Database.LayerTable[layer].ViewportVisibilityDefault ? "Yes" : "No",
                        frozen ? "Yes" : "No"
                    )
                    {
                        IsLayerLook = true,
                    }
                );
            }

            if (records.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return document.ApplyEdit(name ?? "LAYER", records, s =>
            {
                foreach (string layer in names)
                {
                    s.Database.LayerTable[layer].ViewportVisibilityDefault = frozen;
                }
            });
        }

        /// <summary>
        /// Adds a layer frozen in every viewport of every layout there is, as the Layer manager's "New Layer VP Frozen in All
        /// Viewports" and VPLAYER Newfrz: of the colour White and the linetype Continuous, as a new layer is, one undo step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="layer">The name.</param>
        /// <param name="name">The name of the undo step.</param>
        /// <returns>What came of it; refused where the name holds a character a layer's cannot (<c>Invalid layer name.</c>) and where the drawing has a layer of the name, either case.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult AddFrozenInAllViewports(CadDocument document, string layer, string name = "LAYER")
        {
            var refusals = new List<string>();
            CadEditResult made = AddFrozenInAllViewports(document, new[] { layer }, name, refusals);
            return refusals.Count > 0 ? CadEditResult.Refuse(refusals[0]) : made;
        }

        /// <summary>
        /// The same for several names, as VPLAYER Newfrz takes them, the layers that can be added added in one edit and one undo
        /// step; each name that cannot be (a name that is not one, one the drawing has, or one given twice) is not added and its
        /// words are put in <paramref name="refusals"/>, in the order of the names, as the others are added.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="layers">The names.</param>
        /// <param name="name">The name of the undo step.</param>
        /// <param name="refusals">Receives the words of each name refused.</param>
        /// <returns>What came of the edit; done with no record where no name could be added.</returns>
        internal static CadEditResult AddFrozenInAllViewports(
            CadDocument document,
            IEnumerable<string> layers,
            string name,
            List<string> refusals
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (layers == null)
            {
                throw new ArgumentNullException(nameof(layers));
            }

            var added = new List<string>();

            foreach (string layer in layers)
            {
                if (string.IsNullOrWhiteSpace(layer))
                {
                    refusals.Add(CadTexts.Get("cmd.viewport-layer-editor.a-layer-needs-a-name"));
                    continue;
                }

                string trimmed = layer.Trim();

                if (!CadLayerEditor.IsLayerName(trimmed))
                {
                    refusals.Add(CadTexts.Get("cmd.common.invalid-layer-name"));
                }
                else if (
                    document.Database.LayerTable.Has(trimmed)
                    || added.Exists(n => string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase))
                )
                {
                    refusals.Add(CadTexts.Format("cmd.viewport-layer-editor.layer-already-exists", trimmed));
                }
                else
                {
                    added.Add(trimmed);
                }
            }

            if (added.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            var records = new List<CadEditRecord>();

            foreach (string layer in added)
            {
                records.Add(
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layer", null, layer) // not translated: the name of an edit, read by programs
                    {
                        AddsLayer = true,
                    }
                );
            }

            var handles = new List<string>();

            foreach (DxfViewport viewport in LayoutViewports(document))
            {
                handles.Add(viewport.Handle);
                records.Add(
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        viewport.Handle,
                        "VP Freeze", // not translated: the name of an edit, read by programs
                        Frozen(viewport),
                        Joined(Planned(viewport, added, true))
                    )
                );
            }

            return document.ApplyEdit(name ?? "LAYER", records, s =>
            {
                var made = new List<DxfLayerTableRecord>();

                foreach (string layer in added)
                {
                    s.Database.LayerTable.Add(new DxfLayerTableRecord { Name = layer, ColorIndex = 7 });
                    DxfLayerTableRecord record = s.Database.LayerTable[layer];
                    record.ViewportVisibilityDefault = true;
                    made.Add(record);
                }

                foreach (string handle in handles)
                {
                    if (!s.IsHandled(handle))
                    {
                        ((DxfViewport)s.Document.FindEntity(handle)).FreezeLayersInViewport(made);
                    }
                }
            });
        }

        /// <summary>Overrides a layer's colour in a viewport, as the VP Color column: one of the index or a true colour; ByLayer and ByBlock refused.</summary>
        /// <param name="document">The document.</param>
        /// <param name="viewport">The handle of the viewport.</param>
        /// <param name="layer">The name of the layer.</param>
        /// <param name="color">The colour.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult SetColor(CadDocument document, string viewport, string layer, DxfColor color) =>
            SetColor(document, new[] { viewport }, new[] { layer }, color);

        /// <summary>The same for each of the layers in each of the viewports, in one edit and one change announced; refused as a whole where one viewport or layer is not the drawing's.</summary>
        internal static CadEditResult SetColor(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> layers,
            DxfColor color
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (color == null || (!color.IsByAci && !color.IsByColor))
            {
                return CadEditResult.Refuse(CadTexts.Get("error.viewport-layer-editor.a-layers-colour-in-a-viewport"));
            }

            if (color.IsByColor && !document.Database.File.TakesTrueColours)
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.viewport-layer-editor.a-drawing-older-than-autocad-2004")
                );
            }

            return Override(
                document,
                viewports,
                layers,
                "VP Color", // not translated: the name of an edit, read by programs
                l => l.Color.ToString(),
                color.ToString(),
                l => l.Color = color
            );
        }

        /// <summary>Overrides a layer's linetype in a viewport, as the VP Linetype column: one the drawing has.</summary>
        /// <param name="document">The document.</param>
        /// <param name="viewport">The handle of the viewport.</param>
        /// <param name="layer">The name of the layer.</param>
        /// <param name="linetype">The name of the linetype.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult SetLinetype(CadDocument document, string viewport, string layer, string linetype) =>
            SetLinetype(document, new[] { viewport }, new[] { layer }, linetype);

        /// <summary>The same for each of the layers in each of the viewports, in one edit and one change announced; refused as a whole where one viewport or layer is not the drawing's.</summary>
        internal static CadEditResult SetLinetype(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> layers,
            string linetype
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string wanted = (linetype ?? string.Empty).Trim();

            if (
                wanted.Length == 0
                || string.Equals(wanted, "ByLayer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(wanted, "ByBlock", StringComparison.OrdinalIgnoreCase)
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.viewport-layer-editor.a-layers-linetype-in-a-viewport")
                );
            }

            if (!CadLinetypes.CanBeGiven(document.Database, wanted))
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.viewport-layer-editor.the-drawing-has-no-linetype-load", wanted)
                );
            }

            return Override(
                document,
                viewports,
                layers,
                "VP Linetype", // not translated: the name of an edit, read by programs
                l => l.Linetype,
                wanted,
                l => l.Linetype = wanted
            );
        }

        /// <summary>Overrides a layer's lineweight in a viewport, as the VP Lineweight column: Default or one of AutoCAD's widths.</summary>
        /// <param name="document">The document.</param>
        /// <param name="viewport">The handle of the viewport.</param>
        /// <param name="layer">The name of the layer.</param>
        /// <param name="lineWeight">The lineweight.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult SetLineWeight(
            CadDocument document,
            string viewport,
            string layer,
            DxfLineWeight lineWeight
        ) => SetLineWeight(document, new[] { viewport }, new[] { layer }, lineWeight);

        /// <summary>The same for each of the layers in each of the viewports, in one edit and one change announced; refused as a whole where one viewport or layer is not the drawing's.</summary>
        internal static CadEditResult SetLineWeight(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> layers,
            DxfLineWeight lineWeight
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (
                lineWeight == DxfLineWeight.ByLayer
                || lineWeight == DxfLineWeight.ByBlock
                || lineWeight == DxfLineWeight.ByDIPs
                || !Enum.IsDefined(typeof(DxfLineWeight), lineWeight)
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.viewport-layer-editor.a-layers-lineweight-in-a-viewport")
                );
            }

            return Override(
                document,
                viewports,
                layers,
                "VP Lineweight", // not translated: the name of an edit, read by programs
                l => l.LineWeight.ToString(),
                lineWeight.ToString(),
                l => l.LineWeight = lineWeight
            );
        }

        /// <summary>Overrides a layer's transparency in a viewport, as the VP Transparency column: by alpha, in a drawing of AutoCAD 2004 on.</summary>
        /// <param name="document">The document.</param>
        /// <param name="viewport">The handle of the viewport.</param>
        /// <param name="layer">The name of the layer.</param>
        /// <param name="transparency">The transparency.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult SetTransparency(
            CadDocument document,
            string viewport,
            string layer,
            DxfTransparency transparency
        ) => SetTransparency(document, new[] { viewport }, new[] { layer }, transparency);

        /// <summary>The same for each of the layers in each of the viewports, in one edit and one change announced; refused as a whole where one viewport or layer is not the drawing's.</summary>
        internal static CadEditResult SetTransparency(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> layers,
            DxfTransparency transparency
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (!transparency.IsByAlpha || CadLayerEditor.TransparencyPercent(transparency) > 90)
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.viewport-layer-editor.a-layers-transparency-in-a-viewport")
                );
            }

            if (string.CompareOrdinal(document.Database.Version, "AC1018") < 0)
            {
                return CadEditResult.Refuse(
                    CadTexts.Get("error.viewport-layer-editor.a-drawing-older-than-autocad-2004-2")
                );
            }

            return Override(
                document,
                viewports,
                layers,
                "VP Transparency", // not translated: the name of an edit, read by programs
                l => l.Transparency.ToString(),
                transparency.ToString(),
                l => l.Transparency = transparency
            );
        }

        /// <summary>
        /// Overrides a layer's plot style in a viewport, as the VP Plot Style column: a name of the drawing's plot styles, in a
        /// drawing of named plot styles; refused in one plotted by colour, where the column is grey, as AutoCAD refuses it.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="viewport">The handle of the viewport.</param>
        /// <param name="layer">The name of the layer.</param>
        /// <param name="plotStyle">The name of the plot style.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult SetPlotStyle(
            CadDocument document,
            string viewport,
            string layer,
            string plotStyle
        ) => SetPlotStyle(document, new[] { viewport }, new[] { layer }, plotStyle);

        /// <summary>The same for each of the layers in each of the viewports, in one edit and one change announced; refused as a whole where one viewport or layer is not the drawing's.</summary>
        internal static CadEditResult SetPlotStyle(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> layers,
            string plotStyle
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (document.Database.PlotStyleMode)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.viewport-layer-editor.the-drawing-plots-by-colour-a"));
            }

            string wanted = (plotStyle ?? string.Empty).Trim();
            string set = CadLayerEditor.FindPlotStyle(document.Database, wanted);

            if (set == null)
            {
                return CadEditResult.Refuse(
                    CadTexts.Format("error.viewport-layer-editor.the-drawing-has-no-plot-style", wanted)
                );
            }

            return Override(
                document,
                viewports,
                layers,
                "VP Plot Style", // not translated: the name of an edit, read by programs
                l => l.PlotStyleName,
                set,
                l => l.PlotStyleName = set
            );
        }

        /// <summary>
        /// Takes out every override of layers, in one viewport or in all, as the Layer manager's "Remove Viewport Overrides for":
        /// nothing where they have none.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="layers">The names of the layers.</param>
        /// <param name="viewport">The handle of the viewport; null for every viewport.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the names are null.</exception>
        public static CadEditResult RemoveOverrides(
            CadDocument document,
            IEnumerable<string> layers,
            string viewport
        ) => RemoveOverrides(document, layers, viewport, "LAYER");

        internal static CadEditResult RemoveOverrides(
            CadDocument document,
            IEnumerable<string> layers,
            string viewport,
            string stepName
        ) => RemoveOverrides(document, layers, viewport == null ? null : new[] { viewport }, stepName);

        /// <summary>
        /// The same for layers in several viewports, in one edit with a record for each viewport and layer that holds an
        /// override there; null for every viewport, one record for each layer that holds any. Refused as a whole where one
        /// viewport is not one of a layout.
        /// </summary>
        internal static CadEditResult RemoveOverrides(
            CadDocument document,
            IEnumerable<string> layers,
            IEnumerable<string> viewports,
            string stepName
        )
        {
            List<string> names = Layers(document, layers, out CadEditResult refused);

            if (names == null)
            {
                return refused;
            }

            List<DxfViewport> only = null;

            if (viewports != null)
            {
                only = LayoutViewportsOf(document, viewports, ".", out refused);

                if (only == null)
                {
                    return refused;
                }
            }

            var records = new List<CadEditRecord>();

            if (only == null)
            {
                foreach (string layer in names)
                {
                    DxfLayerTableRecord record = document.Database.LayerTable[layer];

                    if (record.HasOverrides)
                    {
                        records.Add(RemoveRecord(record, null));
                    }
                }
            }
            else
            {
                foreach (DxfViewport viewport in only)
                {
                    foreach (string layer in names)
                    {
                        DxfLayerTableRecord record = document.Database.LayerTable[layer];

                        if (record.HasViewportOverrides(viewport))
                        {
                            records.Add(RemoveRecord(record, viewport.Handle));
                        }
                    }
                }
            }

            if (records.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            List<string> handles = only?.ConvertAll(v => v.Handle);
            return document.ApplyEdit(stepName ?? "LAYER", records, s =>
            {
                if (handles == null)
                {
                    foreach (string layer in names)
                    {
                        s.Database.LayerTable[layer].RemoveAllOverrides();
                    }

                    return;
                }

                foreach (string handle in handles)
                {
                    var target = (DxfViewport)s.Document.FindEntity(handle);

                    foreach (string layer in names)
                    {
                        s.Database.LayerTable[layer].RemoveViewportOverrides(target);
                    }
                }
            });
        }

        private static CadEditRecord RemoveRecord(DxfLayerTableRecord record, string viewport) =>
            new CadEditRecord(
                CadEditRecordKind.TableChanged,
                null,
                "Remove viewport overrides of " + record.Name, // not translated: the name of an edit, read by programs
                viewport ?? "All viewports", // not translated: the name of an edit, read by programs
                null
            )
            {
                OverrideLayer = record.Name,
                OverrideViewport = viewport,
            };

        /// <summary>
        /// Takes out one override property (Color, Ltype, LWeight, TRansparency or PStyle) or all overrides of layers in one
        /// viewport, as VPLAYER reMoveoverrides does: nothing where none of the layers holds that override in the viewport.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="layers">The names of the layers.</param>
        /// <param name="viewport">The handle of the viewport.</param>
        /// <param name="property">The override keyword: Color, Ltype, LWeight, TRansparency, PStyle or All.</param>
        /// <param name="name">The name of the undo step.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document or the names are null.</exception>
        internal static CadEditResult RemovePropertyOverride(
            CadDocument document,
            IEnumerable<string> layers,
            string viewport,
            string property,
            string name = "VPLAYER"
        ) => RemovePropertyOverride(document, layers, viewport == null ? null : new[] { viewport }, property, name);

        /// <summary>
        /// The same in several viewports, in one edit with a record for each viewport and layer that holds the override
        /// there; refused as a whole where one viewport is not one of a layout. With the property All and no viewports (null),
        /// the overrides are taken out in every viewport, as <see cref="RemoveOverrides(CadDocument, IEnumerable{string}, string, string)"/> does.
        /// </summary>
        internal static CadEditResult RemovePropertyOverride(
            CadDocument document,
            IEnumerable<string> layers,
            IEnumerable<string> viewports,
            string property,
            string name = "VPLAYER"
        )
        {
            if (string.Equals(property, "All", StringComparison.OrdinalIgnoreCase))
            {
                return RemoveOverrides(document, layers, viewports, name ?? "VPLAYER");
            }

            List<string> names = Layers(document, layers, out CadEditResult refused);

            if (names == null)
            {
                return refused;
            }

            // No viewport, for one property, is a viewport the drawing has not, as a handle that finds none.
            List<DxfViewport> targets = LayoutViewportsOf(
                document,
                viewports ?? new string[] { null },
                ".",
                out refused
            );

            if (targets == null)
            {
                return refused;
            }

            var records = new List<CadEditRecord>();
            var matching = new List<KeyValuePair<string, string>>();

            foreach (DxfViewport target in targets)
            {
                foreach (string layer in names)
                {
                    DxfLayerTableRecord record = document.Database.LayerTable[layer];

                    if (HasPropertyOverride(record.GetViewportOverrides(target), property))
                    {
                        matching.Add(new KeyValuePair<string, string>(target.Handle, record.Name));
                        records.Add(
                            new CadEditRecord(
                                CadEditRecordKind.TableChanged,
                                null,
                                "Remove VP " + property + " override of " + record.Name, // not translated: the name of an edit, read by programs
                                target.Handle,
                                null
                            )
                            {
                                OverrideLayer = record.Name,
                                OverrideViewport = target.Handle,
                            }
                        );
                    }
                }
            }

            if (records.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            return document.ApplyEdit(name ?? "VPLAYER", records, s =>
            {
                foreach (KeyValuePair<string, string> pair in matching)
                {
                    var vp = (DxfViewport)s.Document.FindEntity(pair.Key);
                    ClearPropertyOverride(s.Database.LayerTable[pair.Value].GetViewportOverrides(vp), property);
                }
            });
        }

        private static bool HasPropertyOverride(DxfLayerViewportProperties properties, string property)
        {
            switch (property?.ToUpperInvariant())
            {
                case "COLOR":
                    return properties.IsColorOverridden;
                case "LTYPE":
                    return properties.IsLinetypeOverridden;
                case "LWEIGHT":
                    return properties.IsLineWeightOverridden;
                case "TRANSPARENCY":
                    return properties.IsTransparencyOverridden;
                case "PSTYLE":
                    return properties.IsPlotStyleOverridden;
                default:
                    return false;
            }
        }

        private static void ClearPropertyOverride(DxfLayerViewportProperties properties, string property)
        {
            switch (property?.ToUpperInvariant())
            {
                case "COLOR":
                    properties.RemoveColorOverride();
                    break;
                case "LTYPE":
                    properties.RemoveLinetypeOverride();
                    break;
                case "LWEIGHT":
                    properties.RemoveLineWeightOverride();
                    break;
                case "TRANSPARENCY":
                    properties.RemoveTransparencyOverride();
                    break;
                case "PSTYLE":
                    properties.RemovePlotStyleOverride();
                    break;
            }
        }

        /// <summary>
        /// The records of thawing layers in every viewport that freezes any of them, so that the layers can be erased: a layer a
        /// viewport freezes is pointed at by it and the library refuses to erase it. One record for each such viewport, in the
        /// order of the layout tabs and of each layout's block, its list of frozen layers before and after; none where no
        /// viewport freezes any of them. The edit that erases the layers puts the thaw in its own step with
        /// <see cref="ThawIn(CadEditScope, IEnumerable{string}, IEnumerable{string})"/>, so that one undo brings the freeze back.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="layers">The names of the layers, as the table has them.</param>
        /// <param name="handles">The handles of the viewports that freeze any of them, in the order of the records.</param>
        /// <returns>The records, a new list.</returns>
        internal static List<CadEditRecord> ThawRecords(
            CadDocument document,
            IReadOnlyCollection<string> layers,
            out List<string> handles
        )
        {
            var found = new List<DxfLayerTableRecord>();

            foreach (string layer in layers)
            {
                found.Add(document.Database.LayerTable[layer]);
            }

            return ThawRecords(document, found, out handles);
        }

        /// <summary>
        /// The same for the layer records themselves, for layers that differ in the case of their names only, where a name finds
        /// the first of them for both.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="layers">The layers, of the document's table.</param>
        /// <param name="handles">The handles of the viewports that freeze any of them, in the order of the records.</param>
        /// <returns>The records, a new list.</returns>
        internal static List<CadEditRecord> ThawRecords(
            CadDocument document,
            IReadOnlyCollection<DxfLayerTableRecord> layers,
            out List<string> handles
        )
        {
            var names = new List<string>();

            foreach (DxfLayerTableRecord layer in layers)
            {
                names.Add(layer.Name);
            }

            var records = new List<CadEditRecord>();
            handles = new List<string>();

            foreach (CadSpace space in document.Spaces)
            {
                if (space.IsModel || space.Block == null)
                {
                    continue;
                }

                foreach (DxfEntity entity in space.Block)
                {
                    if (!(entity is DxfViewport viewport) || viewport.IsErased)
                    {
                        continue;
                    }

                    bool frozen = false;

                    foreach (DxfLayerTableRecord layer in layers)
                    {
                        frozen |= viewport.IsLayerFrozenInViewport(layer);
                    }

                    if (frozen)
                    {
                        handles.Add(viewport.Handle);
                        records.Add(
                            new CadEditRecord(
                                CadEditRecordKind.PropertyChanged,
                                viewport.Handle,
                                "VP Freeze", // not translated: the name of an edit, read by programs
                                Frozen(viewport),
                                Joined(Planned(viewport, names, false))
                            )
                        );
                    }
                }
            }

            return records;
        }

        /// <summary>Thaws layers in the viewports <see cref="ThawRecords(CadDocument, IReadOnlyCollection{string}, out List{string})"/> found, inside the edit that erases the layers.</summary>
        /// <param name="scope">The edit's scope.</param>
        /// <param name="handles">The handles of the viewports.</param>
        /// <param name="layers">The names of the layers.</param>
        internal static void ThawIn(CadEditScope scope, IEnumerable<string> handles, IEnumerable<string> layers)
        {
            var picked = new List<DxfLayerTableRecord>();

            foreach (string layer in layers)
            {
                picked.Add(scope.Database.LayerTable[layer]);
            }

            ThawIn(scope, handles, picked);
        }

        /// <summary>The same for the layer records themselves, for layers that differ in the case of their names only.</summary>
        /// <param name="scope">The edit's scope.</param>
        /// <param name="handles">The handles of the viewports.</param>
        /// <param name="picked">The layers, of the scope's drawing.</param>
        internal static void ThawIn(
            CadEditScope scope,
            IEnumerable<string> handles,
            IReadOnlyCollection<DxfLayerTableRecord> picked
        )
        {
            foreach (string handle in handles)
            {
                if (!scope.IsHandled(handle))
                {
                    ((DxfViewport)scope.Document.FindEntity(handle)).ThawLayersInViewport(picked);
                }
            }
        }

        /// <summary>The names of a viewport's frozen layers, joined by commas in its order.</summary>
        private static string Frozen(DxfViewport viewport)
        {
            var names = new List<string>();

            foreach (DxfLayerTableRecord layer in viewport.GetFrozenLayers())
            {
                names.Add(layer.Name);
            }

            return Joined(names);
        }

        /// <summary>The layers a viewport will freeze once layers are frozen in it or thawed.</summary>
        private static List<string> Planned(DxfViewport viewport, List<string> layers, bool frozen) =>
            frozen ? Planned(viewport, layers, new List<string>()) : Planned(viewport, new List<string>(), layers);

        /// <summary>The layers a viewport will freeze once some layers are frozen in it and others thawed: those it freezes, but the thawed, then the frozen ones it did not freeze.</summary>
        private static List<string> Planned(DxfViewport viewport, List<string> freeze, List<string> thaw)
        {
            var planned = new List<string>();

            foreach (DxfLayerTableRecord layer in viewport.GetFrozenLayers())
            {
                if (!thaw.Exists(n => string.Equals(n, layer.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    planned.Add(layer.Name);
                }
            }

            foreach (string layer in freeze)
            {
                if (!planned.Exists(n => string.Equals(n, layer, StringComparison.OrdinalIgnoreCase)))
                {
                    planned.Add(layer);
                }
            }

            return planned;
        }

        private static string Joined(IEnumerable<string> names) => string.Join(",", names);

        /// <summary>
        /// An override of layers in viewports, one edit with a record for each viewport and layer, in the order of the
        /// viewports and then of the layers, each viewport once and each layer once.
        /// </summary>
        private static CadEditResult Override(
            CadDocument document,
            IEnumerable<string> viewports,
            IEnumerable<string> layers,
            string what,
            Func<DxfLayerViewportProperties, string> old,
            string value,
            Action<DxfLayerViewportProperties> write
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (viewports == null)
            {
                throw new ArgumentNullException(nameof(viewports));
            }

            List<string> names = Layers(document, layers, out CadEditResult refused);

            if (names == null)
            {
                return refused;
            }

            List<DxfViewport> targets = LayoutViewportsOf(
                document,
                viewports,
                CadTexts.Get("error.viewport-layer-editor.of-a-layout-to-override-a"),
                out refused
            );

            if (targets == null)
            {
                return refused;
            }

            var records = new List<CadEditRecord>();

            foreach (DxfViewport target in targets)
            {
                foreach (string layer in names)
                {
                    records.Add(
                        new CadEditRecord(
                            CadEditRecordKind.TableChanged,
                            null,
                            what + " of " + layer + " in " + target.Handle, // not translated: the name of an edit, read by programs
                            old(document.Database.LayerTable[layer].GetViewportOverrides(target)),
                            value
                        )
                        {
                            OverrideLayer = layer,
                            OverrideViewport = target.Handle,
                        }
                    );
                }
            }

            if (records.Count == 0)
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            var handles = targets.ConvertAll(t => t.Handle);
            return document.ApplyEdit("LAYER", records, s =>
            {
                foreach (string handle in handles)
                {
                    var target = (DxfViewport)s.Document.FindEntity(handle);

                    foreach (string layer in names)
                    {
                        write(s.Database.LayerTable[layer].GetViewportOverrides(target));
                    }
                }
            });
        }

        /// <summary>
        /// The viewports of the handles, each once, in the order given; null with the refusal ("The drawing has no viewport
        /// handle" and <paramref name="ending"/>) where a handle is no viewport or an erased one. The sheet's own viewport
        /// takes overrides too, as AutoCAD 2021's VPLAYER writes them on it in paper space.
        /// </summary>
        private static List<DxfViewport> LayoutViewportsOf(
            CadDocument document,
            IEnumerable<string> handles,
            string ending,
            out CadEditResult refused
        )
        {
            var found = new List<DxfViewport>();
            refused = null;

            foreach (string handle in handles)
            {
                if (!(document.FindEntity(handle) is DxfViewport viewport) || viewport.IsErased)
                {
                    refused = CadEditResult.Refuse(
                        CadTexts.Format("error.viewport-layer-editor.the-drawing-has-no-viewport-2", handle, ending)
                    );
                    return null;
                }

                if (!found.Exists(v => ReferenceEquals(v, viewport)))
                {
                    found.Add(viewport);
                }
            }

            return found;
        }

        /// <summary>The names of layers as the table has them, each once, in the order given; null with the refusal where one is missing.</summary>
        private static List<string> Layers(CadDocument document, IEnumerable<string> layers, out CadEditResult refused)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (layers == null)
            {
                throw new ArgumentNullException(nameof(layers));
            }

            var names = new List<string>();
            refused = null;

            foreach (string layer in layers)
            {
                DxfLayerTableRecord record = Layer(document, layer, out refused);

                if (record == null)
                {
                    return null;
                }

                if (!names.Exists(n => string.Equals(n, record.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    names.Add(record.Name);
                }
            }

            return names;
        }

        private static DxfLayerTableRecord Layer(CadDocument document, string name, out CadEditResult refused)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            DxfLayerTableRecord layer =
                string.IsNullOrWhiteSpace(name) || !document.Database.LayerTable.Has(name.Trim())
                    ? null
                    : document.Database.LayerTable[name.Trim()];
            refused = layer == null ? CadEditResult.Refuse(CadTexts.Format("cmd.common.layer-not-found", name)) : null;
            return layer;
        }
    }
}
