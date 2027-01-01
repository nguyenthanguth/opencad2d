using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The history LAYERP reads (Layer Previous): before each change or set of changes to the settings of layers, the settings
    /// the layers had are kept, so that LAYERP puts them back without touching any other edit. A set is what one command does
    /// (LAYISO turning off nine layers and moving the current one is one), what one Layer manager session does
    /// (<see cref="BeginLayerSet"/>), or one change made on its own, as the layer box makes one. Only the layers the set
    /// changed are kept, with the settings they had.
    /// </summary>
    public sealed partial class CadDocument
    {
        // The most sets kept; the oldest is forgotten past it.
        private const int LayerSetsKept = 100;

        private readonly List<CadLayerChange> _layerChanges = new List<CadLayerChange>();
        private readonly List<KeyValuePair<CadLayerChange, int>> _layerUsed =
            new List<KeyValuePair<CadLayerChange, int>>();
        private int _layerSetDepth;
        private int _layerSequence;
        private bool _layerRestoring;
        private CadLayerSnapshot _layerBefore;
        private CadLayerChange _layerMade;

        /// <summary>
        /// Gets or sets whether changes to layers are kept for LAYERP: on by default, as AutoCAD's LAYERPMODE 1. Turned off,
        /// what is changed is not kept and LAYERP says it is disabled; what was kept stays until LAYERP takes it.
        /// </summary>
        public bool LayerPreviousMode { get; set; } = true;

        /// <summary>
        /// The handle of the one viewport whose freezes are kept for LAYERP while VPLAYER writes, the viewport current then; null
        /// for every viewport written in.
        /// </summary>
        internal string LayerFreezesKeptIn { get; set; }

        /// <summary>
        /// The handle of the one viewport whose overrides are kept for LAYERP while VPLAYER writes, the floating viewport
        /// current then; null, as from paper space, for every viewport written in.
        /// </summary>
        internal string LayerOverridesKeptIn { get; set; }

        /// <summary>
        /// Opens a set of layer changes that LAYERP takes back together, as the Layer manager does for the length of its
        /// dialog: the changes made until <see cref="EndLayerSet"/> are one set, each still its own undo step. Sets nest; the
        /// outermost counts.
        /// </summary>
        public void BeginLayerSet()
        {
            ThrowIfInObjectHandler(nameof(BeginLayerSet));
            _layerSetDepth++;
        }

        /// <summary>Closes the set <see cref="BeginLayerSet"/> opened; the outermost keeps what it changed, if it changed any layer's settings.</summary>
        /// <exception cref="InvalidOperationException">Thrown when no set is open.</exception>
        public void EndLayerSet()
        {
            ThrowIfInObjectHandler(nameof(EndLayerSet));

            if (_layerSetDepth == 0)
            {
                throw new InvalidOperationException(CadTexts.Get("cmd.document.no-set-of-layer-changes-is"));
            }

            if (--_layerSetDepth == 0 && _groupDepth == 0)
            {
                KeepLayerSet(false);
            }
        }

        /// <summary>
        /// Takes the settings of the layers before an edit that may change them, unless a group or a set already holds them.
        /// Called before the edit is written; the result is given to <see cref="EndLayerCapture"/>.
        /// </summary>
        private CadLayerSnapshot BeginLayerCapture(IReadOnlyList<CadEditRecord> planned)
        {
            if (
                !LayerPreviousMode
                || _layerRestoring
                || !planned.Any(r =>
                    r.Kind == CadEditRecordKind.TableChanged
                    || r.Kind == CadEditRecordKind.SettingChanged
                    || CadLayerSnapshot.IsViewportFreeze(r)
                )
            )
            {
                return null;
            }

            if (_groupDepth > 0 || _layerSetDepth > 0)
            {
                if (_layerBefore == null)
                {
                    _layerBefore = CadLayerSnapshot.Take(Database);
                }

                _layerBefore.Watch(this, planned);
                return null;
            }

            CadLayerSnapshot taken = CadLayerSnapshot.Take(Database);
            taken.Watch(this, planned);
            return taken;
        }

        /// <summary>Keeps what an edit changed in the layers' settings as a set of its own, where it was not part of a group or a set.</summary>
        private void EndLayerCapture(CadLayerSnapshot before)
        {
            if (before != null)
            {
                KeepLayers(before, true);
            }
        }

        /// <summary>Keeps the set a group or a Layer manager session made, once its last edit is written.</summary>
        private void KeepLayerSet(bool joinsStep)
        {
            CadLayerSnapshot before = _layerBefore;
            _layerBefore = null;

            if (before != null)
            {
                KeepLayers(before, joinsStep);
            }
        }

        private void KeepLayers(CadLayerSnapshot before, bool joinsStep)
        {
            CadLayerChange change = before.ChangeTo(this, ++_layerSequence);

            if (change == null)
            {
                return;
            }

            _layerChanges.Add(change);

            if (_layerChanges.Count > LayerSetsKept)
            {
                _layerChanges.RemoveAt(0);
            }

            if (joinsStep)
            {
                _layerMade = change;
            }
        }

        /// <summary>
        /// Puts the layers back as the last set kept found them (LAYERP): the layers it changed given their settings again, the
        /// current layer too, one undo step. A layer renamed since is not found by its old name and a layer deleted is gone, so
        /// those are left; a layer added is not a change to settings and stays. Undoing the step brings the set back for the
        /// next LAYERP, as it brings the settings.
        /// </summary>
        /// <param name="notes">Filled with what AutoCAD says besides: the current layer left off, a layer or linetype that no longer exists.</param>
        /// <returns>Done, with no record where the settings are as the set had them; refused, with the words AutoCAD says, when the mode is off or nothing was kept.</returns>
        internal CadEditResult RestorePreviousLayers(List<string> notes)
        {
            if (!LayerPreviousMode)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.layer-previous-is-disabled-use-layerpmode"));
            }

            CadLayerChange change = _layerChanges.Count == 0 ? null : _layerChanges[_layerChanges.Count - 1];

            if (change == null)
            {
                return CadEditResult.Refuse(CadTexts.Get("error.document.no-previous-layer-status"));
            }

            List<CadEditRecord> planned = change.Plan(this, notes);
            _layerChanges.Remove(change);

            if (planned.Count == 0)
            {
                return CadEditResult.Done(planned);
            }

            _layerRestoring = true;
            var usedEntry = new KeyValuePair<CadLayerChange, int>(change, _groupRecords?.Count ?? 0);
            _layerUsed.Add(usedEntry);

            try
            {
                CadEditResult result = ApplyEdit("LAYERP", planned, change.Apply);

                if (!result.Succeeded)
                {
                    _layerUsed.Remove(usedEntry);
                    SetKept(change, true);
                }
                else if (
                    Database.Clayer != null
                    && Database.LayerTable.Has(Database.Clayer)
                    && Database.LayerTable[Database.Clayer].IsOff
                )
                {
                    notes.Add(CadTexts.Get("cmd.document.warning-the-current-layer-is-turned"));
                }

                return result;
            }
            catch
            {
                _layerUsed.Remove(usedEntry);
                SetKept(change, true);
                throw;
            }
            finally
            {
                _layerRestoring = false;

                if (_groupDepth == 0)
                {
                    _layerUsed.Clear();
                }
            }
        }

        /// <summary>Returns layer-previous sets taken at or after <paramref name="kept"/> inside a group that was rolled back.</summary>
        private void RestoreRolledBackLayerUsed(int kept = 0)
        {
            for (int i = _layerUsed.Count - 1; i >= 0; i--)
            {
                if (_layerUsed[i].Value >= kept)
                {
                    SetKept(_layerUsed[i].Key, true);
                    _layerUsed.RemoveAt(i);
                }
            }
        }

        /// <summary>Clears kept layer-previous history when resetting the drawing from raw bytes.</summary>
        private void ClearLayerHistory()
        {
            _layerChanges.Clear();
            _layerMade = null;
            _layerUsed.Clear();
            _layerBefore = null;
        }

        /// <summary>Hands the step being made the sets it kept or took, so that undo and redo of the step move them with it.</summary>
        private void TieLayerSets(CadUndoStep step)
        {
            if (_layerMade != null || _layerUsed.Count > 0)
            {
                var entries = new List<KeyValuePair<CadLayerChange, bool>>(1 + _layerUsed.Count);

                if (_layerMade != null)
                {
                    entries.Add(new KeyValuePair<CadLayerChange, bool>(_layerMade, true));
                }

                foreach (KeyValuePair<CadLayerChange, int> used in _layerUsed)
                {
                    entries.Add(new KeyValuePair<CadLayerChange, bool>(used.Key, false));
                }

                step.LayerSets = entries;
            }

            _layerMade = null;
            _layerUsed.Clear();
        }

        /// <summary>Carries the layer-set transitions of merged steps onto the combined step.</summary>
        private void MergeLayerSets(CadUndoStep merged, IReadOnlyList<CadUndoStep> fromSteps)
        {
            List<KeyValuePair<CadLayerChange, bool>> combined = null;

            foreach (CadUndoStep step in fromSteps)
            {
                if (step.LayerSets != null && step.LayerSets.Count > 0)
                {
                    if (combined == null)
                    {
                        combined = new List<KeyValuePair<CadLayerChange, bool>>();
                    }

                    combined.AddRange(step.LayerSets);
                }
            }

            merged.LayerSets = combined;
        }

        /// <summary>Moves the sets of the steps undone or redone: an edit that kept a set takes it with it, LAYERP that took one gives it back.</summary>
        private void MoveLayerSets(CadUndoStep step, bool undo)
        {
            List<KeyValuePair<CadLayerChange, bool>> entries = step.LayerSets;

            if (entries == null || entries.Count == 0)
            {
                return;
            }

            for (int k = 0; k < entries.Count; k++)
            {
                KeyValuePair<CadLayerChange, bool> entry = entries[undo ? entries.Count - 1 - k : k];
                SetKept(entry.Key, undo ? !entry.Value : entry.Value);
            }
        }

        private void SetKept(CadLayerChange change, bool kept)
        {
            _layerChanges.Remove(change);

            if (kept)
            {
                _layerChanges.Add(change);
                _layerChanges.Sort((a, b) => a.Sequence.CompareTo(b.Sequence));
            }
        }
    }

    /// <summary>The settings of one layer that LAYERP puts back.</summary>
    internal sealed class CadLayerLook
    {
        private CadLayerLook() { }

        public string Name { get; private set; }

        public bool IsOff { get; private set; }

        public bool IsFrozen { get; private set; }

        public bool IsLocked { get; private set; }

        public bool IsPlottable { get; private set; }

        public DxfColor Color { get; private set; }

        public string LinetypeName { get; private set; }

        public DxfLineWeight LineWeight { get; private set; }

        public DxfTransparency Transparency { get; private set; }

        /// <summary>Whether new viewports freeze the layer: VPLAYER Vpvisdflt.</summary>
        public bool FrozenInNewViewports { get; private set; }

        public static CadLayerLook Of(DxfLayerTableRecord layer) =>
            new CadLayerLook
            {
                Name = layer.Name,
                IsOff = layer.IsOff,
                IsFrozen = layer.IsFrozen,
                IsLocked = layer.IsLocked,
                IsPlottable = layer.IsPlottable,
                Color = layer.Color,
                LinetypeName = layer.LinetypeName,
                LineWeight = layer.LineWeight,
                Transparency = layer.Transparency,
                FrozenInNewViewports = layer.ViewportVisibilityDefault,
            };

        /// <summary>Whether the layer has other settings than these.</summary>
        public bool Differs(DxfDatabase database, DxfLayerTableRecord layer) =>
            layer.IsOff != IsOff
            || layer.IsFrozen != IsFrozen
            || layer.IsLocked != IsLocked
            || layer.IsPlottable != IsPlottable
            || layer.Color.ToString() != Color.ToString()
            || (
                !string.Equals(layer.LinetypeName, LinetypeName, StringComparison.OrdinalIgnoreCase)
                && database.LinetypeTable.Has(LinetypeName ?? string.Empty)
            )
            || layer.LineWeight != LineWeight
            || layer.Transparency.ToString() != Transparency.ToString()
            || layer.ViewportVisibilityDefault != FrozenInNewViewports;
    }

    /// <summary>The layers a viewport had frozen at one moment, and what an edit froze and thawed in it since.</summary>
    internal sealed class CadViewportFreezes
    {
        private readonly List<string> _before;

        public CadViewportFreezes(DxfViewport viewport)
        {
            Viewport = viewport.Handle;
            _before = Frozen(viewport);
        }

        private CadViewportFreezes(string viewport, List<string> froze, List<string> thawed)
        {
            Viewport = viewport;
            Froze = froze;
            Thawed = thawed;
        }

        public string Viewport { get; }

        /// <summary>The names frozen since, in ordinal order.</summary>
        public List<string> Froze { get; }

        /// <summary>The names thawed since, in ordinal order.</summary>
        public List<string> Thawed { get; }

        /// <summary>What the viewport has frozen and thawed since, or null where nothing.</summary>
        public CadViewportFreezes ChangeTo(DxfViewport viewport)
        {
            List<string> now = Frozen(viewport);
            List<string> froze = now.Except(_before).ToList();
            List<string> thawed = _before.Except(now).ToList();
            return froze.Count == 0 && thawed.Count == 0 ? null : new CadViewportFreezes(Viewport, froze, thawed);
        }

        /// <summary>
        /// The frozen layers of the viewport with the change taken back: a layer renamed or erased since is left as it is.
        /// </summary>
        public List<string> TakenBack(DxfViewport viewport, DxfLayerTable layers) =>
            Frozen(viewport)
                .Except(Froze)
                .Union(Thawed.Where(layers.Has))
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();

        public static List<string> Frozen(DxfViewport viewport) =>
            viewport.GetFrozenLayers().Select(l => l.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
    }

    /// <summary>The viewport overrides a layer had in one viewport; a value that is null was not overridden.</summary>
    internal sealed class CadOverrideLook
    {
        private DxfColor _color;
        private string _linetype;
        private DxfLineWeight? _lineWeight;
        private DxfTransparency? _transparency;
        private string _plotStyle;

        public string Viewport { get; private set; }

        public string Layer { get; private set; }

        public static CadOverrideLook Of(DxfLayerTableRecord layer, DxfViewport viewport)
        {
            DxfLayerViewportProperties set = layer.GetViewportOverrides(viewport);
            return new CadOverrideLook
            {
                Viewport = viewport.Handle,
                Layer = layer.Name,
                _color = set.IsColorOverridden ? set.Color : null,
                _linetype = set.IsLinetypeOverridden ? set.Linetype : null,
                _lineWeight = set.IsLineWeightOverridden ? set.LineWeight : (DxfLineWeight?)null,
                _transparency = set.IsTransparencyOverridden ? set.Transparency : (DxfTransparency?)null,
                _plotStyle = set.IsPlotStyleOverridden ? set.PlotStyleName : null,
            };
        }

        public bool Differs(CadOverrideLook now) =>
            now._color?.ToString() != _color?.ToString()
            || !string.Equals(now._linetype, _linetype, StringComparison.OrdinalIgnoreCase)
            || now._lineWeight != _lineWeight
            || now._transparency?.ToString() != _transparency?.ToString()
            || !string.Equals(now._plotStyle, _plotStyle, StringComparison.OrdinalIgnoreCase);

        /// <summary>Writes the overrides back, taking out those the layer had not.</summary>
        public void Apply(DxfLayerTableRecord layer, DxfViewport viewport)
        {
            DxfLayerViewportProperties set = layer.GetViewportOverrides(viewport);

            if (_color != null)
            {
                set.Color = _color;
            }
            else if (set.IsColorOverridden)
            {
                set.RemoveColorOverride();
            }

            if (_linetype != null)
            {
                set.Linetype = _linetype;
            }
            else if (set.IsLinetypeOverridden)
            {
                set.RemoveLinetypeOverride();
            }

            if (_lineWeight.HasValue)
            {
                set.LineWeight = _lineWeight.Value;
            }
            else if (set.IsLineWeightOverridden)
            {
                set.RemoveLineWeightOverride();
            }

            if (_transparency.HasValue)
            {
                set.Transparency = _transparency.Value;
            }
            else if (set.IsTransparencyOverridden)
            {
                set.RemoveTransparencyOverride();
            }

            if (_plotStyle != null)
            {
                set.PlotStyleName = _plotStyle;
            }
            else if (set.IsPlotStyleOverridden)
            {
                set.RemovePlotStyleOverride();
            }
        }
    }

    /// <summary>
    /// The settings of every layer and the current layer at one moment, and of the viewports an edit is about to write in:
    /// their frozen layers and the layers' overrides in them.
    /// </summary>
    internal sealed class CadLayerSnapshot
    {
        private readonly List<CadLayerLook> _looks = new List<CadLayerLook>();
        private readonly List<CadViewportFreezes> _freezes = new List<CadViewportFreezes>();
        private readonly List<CadOverrideLook> _overrides = new List<CadOverrideLook>();
        private readonly HashSet<string> _watched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _current;

        public static bool IsViewportFreeze(CadEditRecord record) =>
            record.Kind == CadEditRecordKind.PropertyChanged && record.Property == "VP Freeze";

        /// <summary>Keeps what the viewports and overrides the records name have now, where not kept already.</summary>
        public void Watch(CadDocument document, IReadOnlyList<CadEditRecord> planned)
        {
            IReadOnlyList<DxfViewport> all = null;

            foreach (CadEditRecord record in planned)
            {
                if (
                    IsViewportFreeze(record)
                    && (
                        document.LayerFreezesKeptIn == null
                        || string.Equals(record.Handle, document.LayerFreezesKeptIn, StringComparison.OrdinalIgnoreCase)
                    )
                    && _watched.Add(record.Handle)
                    && document.FindEntity(record.Handle) is DxfViewport frozen
                )
                {
                    _freezes.Add(new CadViewportFreezes(frozen));
                }

                if (record.OverrideLayer == null || !document.Database.LayerTable.Has(record.OverrideLayer))
                {
                    continue;
                }

                DxfLayerTableRecord layer = document.Database.LayerTable[record.OverrideLayer];
                IEnumerable<DxfViewport> viewports;

                if (record.OverrideViewport != null)
                {
                    viewports = document.FindEntity(record.OverrideViewport) is DxfViewport one
                        ? new[] { one }
                        : Array.Empty<DxfViewport>();
                }
                else
                {
                    viewports = (all ?? (all = CadViewportLayerEditor.AllLayoutViewports(document))).Where(
                        layer.HasViewportOverrides
                    );
                }

                foreach (DxfViewport viewport in viewports)
                {
                    if (
                        document.LayerOverridesKeptIn != null
                        && !string.Equals(
                            viewport.Handle,
                            document.LayerOverridesKeptIn,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        continue;
                    }

                    if (_watched.Add(viewport.Handle + "|" + layer.Name))
                    {
                        _overrides.Add(CadOverrideLook.Of(layer, viewport));
                    }
                }
            }
        }

        public static CadLayerSnapshot Take(DxfDatabase database)
        {
            var snapshot = new CadLayerSnapshot { _current = database.Clayer };

            foreach (DxfLayerTableRecord layer in database.LayerTable)
            {
                snapshot._looks.Add(CadLayerLook.Of(layer));
            }

            return snapshot;
        }

        /// <summary>What the layers of the drawing have changed since this snapshot: the looks of those that differ, and the current layer if it moved; null where nothing did.</summary>
        public CadLayerChange ChangeTo(CadDocument document, int sequence)
        {
            DxfDatabase database = document.Database;
            var looks = new List<CadLayerLook>();

            // The layers are found by one walk of the table: a name looked up in it each time walks it each time, which took
            // 90 ms for every edit on a drawing of 355 layers.
            Dictionary<string, DxfLayerTableRecord> byName = CadLayerEditor.LayersByName(database);

            foreach (CadLayerLook look in _looks)
            {
                if (
                    byName.TryGetValue(look.Name, out DxfLayerTableRecord layer)
                    && string.Equals(layer.Name, look.Name, StringComparison.Ordinal)
                    && look.Differs(database, layer)
                )
                {
                    looks.Add(look);
                }
            }

            bool moved = !string.Equals(_current, database.Clayer, StringComparison.OrdinalIgnoreCase);
            var freezes = new List<CadViewportFreezes>();

            foreach (CadViewportFreezes before in _freezes)
            {
                if (
                    document.FindEntity(before.Viewport) is DxfViewport viewport
                    && before.ChangeTo(viewport) is CadViewportFreezes changed
                )
                {
                    freezes.Add(changed);
                }
            }

            List<CadOverrideLook> overrides = _overrides
                .Where(o =>
                    database.LayerTable.Has(o.Layer)
                    && document.FindEntity(o.Viewport) is DxfViewport viewport
                    && o.Differs(CadOverrideLook.Of(database.LayerTable[o.Layer], viewport))
                )
                .ToList();

            return looks.Count == 0 && !moved && freezes.Count == 0 && overrides.Count == 0
                ? null
                : new CadLayerChange(sequence, looks, moved ? _current : null, freezes, overrides);
        }
    }

    /// <summary>One set LAYERP takes back: the settings the layers it changed had, and the current layer it left, if it moved.</summary>
    internal sealed class CadLayerChange
    {
        private readonly List<CadLayerLook> _looks;
        private readonly string _current;
        private readonly List<CadViewportFreezes> _freezes;
        private readonly List<CadOverrideLook> _overrides;

        public CadLayerChange(
            int sequence,
            List<CadLayerLook> looks,
            string current,
            List<CadViewportFreezes> freezes,
            List<CadOverrideLook> overrides
        )
        {
            _freezes = freezes;
            _overrides = overrides;
            Sequence = sequence;
            _looks = looks;
            _current = current;
        }

        /// <summary>Gets the order the set was made in.</summary>
        public int Sequence { get; }

        /// <summary>
        /// The records of putting the set back into the drawing as it stands: one for each layer that still differs, the layer
        /// told by its name as the set kept it, and one for the current layer where it can be set. Says what is left out.
        /// </summary>
        public List<CadEditRecord> Plan(CadDocument document, List<string> notes)
        {
            DxfDatabase database = document.Database;
            var records = new List<CadEditRecord>();

            foreach (CadViewportFreezes freeze in _freezes)
            {
                if (!(document.FindEntity(freeze.Viewport) is DxfViewport viewport))
                {
                    continue;
                }

                List<string> now = CadViewportFreezes.Frozen(viewport);
                List<string> back = freeze.TakenBack(viewport, database.LayerTable);

                if (!back.SequenceEqual(now))
                {
                    records.Add(
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            freeze.Viewport,
                            "VP Freeze", // not translated: the name of an edit, read by programs
                            string.Join(",", now),
                            string.Join(",", back)
                        )
                    );
                }
            }

            foreach (CadOverrideLook look in _overrides)
            {
                if (database.LayerTable.Has(look.Layer) && document.FindEntity(look.Viewport) is DxfViewport)
                {
                    records.Add(
                        new CadEditRecord(
                            CadEditRecordKind.TableChanged,
                            null,
                            "Viewport overrides of " + look.Layer + " in " + look.Viewport, // not translated: the name of an edit, read by programs
                            "changed",
                            "restored"
                        )
                    );
                }
            }

            if (_current != null)
            {
                if (!database.LayerTable.Has(_current))
                {
                    notes.Add(CadTexts.Get("cmd.document.note-the-previously-current-layer-was"));
                }
                else
                {
                    DxfLayerTableRecord target = database.LayerTable[_current];
                    CadLayerLook targetLook = _looks.Find(l =>
                        string.Equals(l.Name, target.Name, StringComparison.OrdinalIgnoreCase)
                    );

                    // AutoCAD 2021 (measured in accoreconsole: CLAYER 0, LAYERPMODE OFF, -LAYER F L1, LAYERPMODE ON,
                    // LAYERP) thaws a previously current layer that was frozen while LAYERPMODE was off (leaving its
                    // other properties untouched) and restores it as current with no extra note.
                    if (target.IsFrozen && targetLook == null)
                    {
                        records.Add(
                            new CadEditRecord(
                                CadEditRecordKind.TableChanged,
                                null,
                                "Layer " + target.Name, // not translated: the name of an edit, read by programs
                                "frozen",
                                "thawed"
                            )
                            {
                                IsLayerLook = true,
                            }
                        );
                    }

                    if (!string.Equals(database.Clayer, target.Name, StringComparison.Ordinal))
                    {
                        records.Add(
                            new CadEditRecord(
                                CadEditRecordKind.SettingChanged,
                                null,
                                "Current layer", // not translated: the name of an edit, read by programs
                                database.Clayer,
                                target.Name
                            )
                        );
                    }
                }
            }

            bool linetype = false;

            // By one walk of the table, as ChangeTo: a name looked up in it walks it, 290 ms for a LAYERP of 366 layers.
            Dictionary<string, DxfLayerTableRecord> byName = CadLayerEditor.LayersByName(database);

            foreach (CadLayerLook look in _looks)
            {
                if (!byName.TryGetValue(look.Name, out DxfLayerTableRecord layer))
                {
                    continue;
                }

                if (
                    !string.Equals(layer.LinetypeName, look.LinetypeName, StringComparison.OrdinalIgnoreCase)
                    && !database.LinetypeTable.Has(look.LinetypeName ?? string.Empty)
                )
                {
                    linetype = true;
                }

                if (look.Differs(database, layer))
                {
                    records.Add(
                        new CadEditRecord(
                            CadEditRecordKind.TableChanged,
                            null,
                            "Layer " + look.Name, // not translated: the name of an edit, read by programs
                            "changed",
                            "restored"
                        )
                        {
                            IsLayerLook = !(
                                layer.IsPlottable != look.IsPlottable
                                || layer.Transparency.ToString() != look.Transparency.ToString()
                            ),
                        }
                    );
                }
            }

            if (linetype)
            {
                notes.Add(CadTexts.Get("cmd.document.note-the-linetype-of-one-or"));
            }

            return records;
        }

        /// <summary>Writes the set into the drawing: thawing the target current layer first when needed, then setting current layer before freezing others.</summary>
        public void Apply(CadEditScope scope)
        {
            DxfDatabase database = scope.Database;
            CadLayerLook thawedCurrent = null;

            foreach (CadViewportFreezes freeze in _freezes)
            {
                if (scope.Document.FindEntity(freeze.Viewport) is DxfViewport viewport)
                {
                    List<string> back = freeze.TakenBack(viewport, database.LayerTable);
                    List<DxfLayerTableRecord> thaw = viewport
                        .GetFrozenLayers()
                        .Where(l => !back.Contains(l.Name))
                        .ToList();

                    if (thaw.Count > 0)
                    {
                        viewport.ThawLayersInViewport(thaw);
                    }

                    List<DxfLayerTableRecord> again = back.Select(n => database.LayerTable[n]).ToList();

                    if (again.Count > 0)
                    {
                        viewport.FreezeLayersInViewport(again);
                    }
                }
            }

            Dictionary<string, DxfLayerTableRecord> byName = CadLayerEditor.LayersByName(database);

            foreach (CadOverrideLook look in _overrides)
            {
                if (
                    byName.TryGetValue(look.Layer, out DxfLayerTableRecord layer)
                    && scope.Document.FindEntity(look.Viewport) is DxfViewport viewport
                )
                {
                    look.Apply(layer, viewport);
                }
            }

            if (_current != null && byName.TryGetValue(_current, out DxfLayerTableRecord target))
            {
                CadLayerLook targetLook = _looks.Find(l =>
                    string.Equals(l.Name, target.Name, StringComparison.OrdinalIgnoreCase)
                );

                if (targetLook != null)
                {
                    CadLayerEditor.Restore(database, target, targetLook);
                    thawedCurrent = targetLook;
                }

                if (target.IsFrozen)
                {
                    target.IsFrozen = false;
                }

                if (!target.IsDependent)
                {
                    database.Clayer = target.Name;
                }
            }

            foreach (CadLayerLook look in _looks)
            {
                if (
                    !ReferenceEquals(look, thawedCurrent)
                    && byName.TryGetValue(look.Name, out DxfLayerTableRecord restored)
                )
                {
                    CadLayerEditor.Restore(database, restored, look);
                }
            }
        }
    }
}
