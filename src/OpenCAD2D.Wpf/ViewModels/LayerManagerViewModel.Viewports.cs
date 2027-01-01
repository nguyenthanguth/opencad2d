using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Layer manager in a layout, as AutoCAD 2021's: the VP columns (VP Freeze, New VP Freeze, VP Color, VP Linetype, VP
    /// Lineweight, VP Transparency, VP Plot Style), shown only while a layout is current and acting on the viewport worked
    /// through or the one selected on the paper; the right-click items that freeze and thaw a layer in all viewports, add one
    /// frozen in them all and take overrides out; and the rows chosen together, as the list's own selection.
    /// </summary>
    public sealed partial class LayerManagerViewModel
    {
        /// <summary>The transparencies the VP Transparency cell offers, in per cent as AutoCAD's: 0 to 90 by tens.</summary>
        public static readonly IReadOnlyList<string> TransparencyNames = new[]
        {
            "0",
            "10",
            "20",
            "30",
            "40",
            "50",
            "60",
            "70",
            "80",
            "90",
        };

        private DxfViewport _target;
        private bool _hasViewportColumns;
        private bool _watchingSelection;
        private ICommand _newLayerVpFrozen,
            _vpFreezeAll,
            _vpThawAll,
            _removeOverrides,
            _selectAll,
            _clearAll,
            _allButCurrent,
            _invert,
            _isolate;

        /// <summary>Gets whether the VP columns are shown: a layout is current, as AutoCAD shows them only there.</summary>
        public bool HasViewportColumns
        {
            get => _hasViewportColumns;
            private set => Set(ref _hasViewportColumns, value);
        }

        /// <summary>Gets the width of the dialog: the filter tree and the columns to Description make 1 380, 1 700 with the VP columns (the table scrolls sideways where they do not fit).</summary>
        public double WindowWidth => HasViewportColumns ? 1700 : 1380;

        /// <summary>Gets the height of the dialog: 660 with the VP columns, else 600.</summary>
        public double WindowHeight => HasViewportColumns ? 660 : 600;

        /// <summary>The narrowest the Name column is dragged to.</summary>
        public const double MinNameWidth = 80;

        /// <summary>The widest the Name column is dragged to.</summary>
        public const double MaxNameWidth = 600;

        private double _nameWidth = 140;

        /// <summary>
        /// Gets or sets the width of the Name column, 140 at first and kept between <see cref="MinNameWidth"/> and
        /// <see cref="MaxNameWidth"/>. It is one fixed width for the header and every row, so scrolling the list never moves a
        /// column; a name longer than it is cut with an ellipsis, and the header's right edge drags it.
        /// </summary>
        public double NameWidth
        {
            get => _nameWidth;
            set
            {
                if (Set(ref _nameWidth, Math.Max(MinNameWidth, Math.Min(MaxNameWidth, value))))
                {
                    Raise(nameof(TableMinWidth));
                }
            }
        }

        /// <summary>
        /// Gets the narrowest the table is drawn: the Name column and the 934 of the others, 728 more with the VP columns, and 20
        /// for the list's border and scroll bar (1 094 with Name at its 140, where the dialog's 1 380 holds 1 102 beside the
        /// filter tree); in a window narrower than that the table scrolls sideways.
        /// </summary>
        public double TableMinWidth => NameWidth + 934 + 20 + (HasViewportColumns ? 728 : 0);

        /// <summary>Gets whether a viewport is there for the VP columns to act on: one worked through, or one alone selected on the paper.</summary>
        public bool HasTargetViewport => _target != null;

        /// <summary>Gets whether the drawing has named plot styles (an STB table), so that VP Plot Style is set; grey where it plots by colour.</summary>
        public bool HasNamedPlotStyles => !Document.Database.PlotStyleMode;

        /// <summary>Gets the plot styles of the drawing the VP Plot Style cell offers, in the order of their dictionary; empty where it plots by colour.</summary>
        public IReadOnlyList<string> PlotStyleNames { get; private set; } = Array.Empty<string>();

        /// <summary>Gets the command of "New layer VP frozen in all viewports": a layer named Layer1, or the first LayerN the drawing has not, frozen in every viewport.</summary>
        public ICommand NewLayerVpFrozenCommand =>
            _newLayerVpFrozen ?? (_newLayerVpFrozen = new DelegateCommand(_ => NewLayerVpFrozen()));

        /// <summary>Gets the command of "VP Freeze Layer in All Viewports", on the rows chosen.</summary>
        public ICommand VpFreezeAllCommand =>
            _vpFreezeAll
            ?? (
                _vpFreezeAll = new DelegateCommand(
                    _ =>
                        RunLayerEdit(() =>
                            CadViewportLayerEditor.SetFrozenInAllViewports(Document, ChosenNames(), true)
                        ),
                    _ => HasChosen()
                )
            );

        /// <summary>
        /// Gets the command of "Isolate Selected Layers", as AutoCAD 2021's shortcut menu of the Layer Properties Manager: every
        /// layer but the rows chosen turned off, one undo step; the current layer too where it is not chosen, as AutoCAD lets the
        /// current layer be off. With layers A, B and C on and B chosen, A and C go off.
        /// </summary>
        public ICommand IsolateCommand =>
            _isolate ?? (_isolate = new DelegateCommand(_ => Isolate(), _ => HasChosen()));

        /// <summary>Gets the command of "VP Thaw Layer in All Viewports", on the rows chosen.</summary>
        public ICommand VpThawAllCommand =>
            _vpThawAll
            ?? (
                _vpThawAll = new DelegateCommand(
                    _ =>
                        RunLayerEdit(() =>
                            CadViewportLayerEditor.SetFrozenInAllViewports(Document, ChosenNames(), false)
                        ),
                    _ => HasChosen()
                )
            );

        /// <summary>
        /// Gets the command of "Remove Viewport Overrides for": its parameter "Selected,Current", "Selected,All", "All,Current" or
        /// "All,All", the layers (those chosen or every one) and the viewports (the one the columns act on, or all).
        /// </summary>
        public ICommand RemoveOverridesCommand =>
            _removeOverrides
            ?? (
                _removeOverrides = new DelegateCommand(
                    p => RemoveOverrides(p as string),
                    p => CanRemoveOverrides(p as string)
                )
            );

        /// <summary>Gets the command of Select All: every row chosen.</summary>
        public ICommand SelectAllCommand => _selectAll ?? (_selectAll = new DelegateCommand(_ => Choose(r => true)));

        /// <summary>Gets the command of Clear All: no row chosen.</summary>
        public ICommand ClearAllCommand => _clearAll ?? (_clearAll = new DelegateCommand(_ => Choose(r => false)));

        /// <summary>Gets the command of Select All but Current: every row but the current layer's chosen.</summary>
        public ICommand SelectAllButCurrentCommand =>
            _allButCurrent ?? (_allButCurrent = new DelegateCommand(_ => Choose(r => !r.IsCurrent)));

        /// <summary>Gets the command of Invert Selection: the rows chosen let go, the others chosen.</summary>
        public ICommand InvertSelectionCommand =>
            _invert ?? (_invert = new DelegateCommand(_ => Choose(r => !r.IsChosen)));

        /// <summary>Adds a layer named Layer1, or the first LayerN the drawing has not, frozen in every viewport of every layout, and chooses it.</summary>
        /// <returns>The name added, or null where it was refused.</returns>
        public string NewLayerVpFrozen()
        {
            int n = 1;

            while (Document.Database.LayerTable.Has("Layer" + n.ToString(CultureInfo.InvariantCulture)))
            {
                n++;
            }

            string name = "Layer" + n.ToString(CultureInfo.InvariantCulture);

            if (!RunLayerEdit(() => CadViewportLayerEditor.AddFrozenInAllViewports(Document, name)))
            {
                return null;
            }

            SelectedRow = Rows.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase));
            return name;
        }

        /// <summary>The names of the rows chosen, in the order of the rows; the row of <see cref="SelectedRow"/> where none is.</summary>
        private void Isolate()
        {
            var kept = new HashSet<string>(ChosenNames(), StringComparer.OrdinalIgnoreCase);

            if (kept.Count == 0)
            {
                return;
            }

            string current = CurrentKeptOn(
                Document.Database.LayerTable.Select(l => l.Name).Where(n => !kept.Contains(n)).ToList()
            );

            if (current != null)
            {
                kept.Add(current);
            }

            JoinRunningCommand();
            Document.BeginLayerSet();

            try
            {
                Document.BeginGroup("LAYER");

                try
                {
                    foreach (string name in Document.Database.LayerTable.Select(l => l.Name).ToList())
                    {
                        if (
                            !kept.Contains(name)
                            && !Document.Database.LayerTable[name].IsOff
                            && !Done(CadLayerEditor.SetOn(Document, name, false))
                        )
                        {
                            break;
                        }
                    }
                }
                finally
                {
                    Document.EndGroup();
                }
            }
            finally
            {
                Document.EndLayerSet();
            }
        }

        internal List<string> ChosenNames()
        {
            var names = Rows.Where(r => r.IsChosen).Select(r => r.Name).ToList();

            if (names.Count == 0 && SelectedRow != null)
            {
                names.Add(SelectedRow.Name);
            }

            return names;
        }

        /// <summary>The viewport the VP columns act on; null for none.</summary>
        internal DxfViewport Target => _target;

        /// <summary>Reads which viewport the VP columns act on, and the plot styles the drawing has.</summary>
        private void ReadViewport()
        {
            if (!_watchingSelection)
            {
                _watchingSelection = true;
                PropertyChanged += OnSelectionChanged;
            }

            HasViewportColumns = Document.CurrentSpace != null && !Document.CurrentSpace.IsModel;
            _target = CadViewportLayerEditor.LayerViewport(Document);
            Raise(nameof(WindowWidth));
            Raise(nameof(WindowHeight));
            Raise(nameof(TableMinWidth));
            Raise(nameof(HasTargetViewport));
            Raise(nameof(HasNamedPlotStyles));
            Raise(nameof(Title));
            DxfDBDictionary names = HasNamedPlotStyles ? Document.Database.PlotStyleNameDictionary : null;
            PlotStyleNames = names == null ? Array.Empty<string>() : names.Select(e => e.Key).ToList();
        }

        /// <summary>The part of the title naming the layout and the viewport the VP columns act on: " · Layout1, viewport 2 1:20 current".</summary>
        private string ViewportTitle()
        {
            if (!HasViewportColumns)
            {
                return string.Empty;
            }

            string layout = Document.CurrentSpace.Name;
            return _target == null ? CadTexts.Format("ui.layer-manager.title.no-viewport-current", layout)
                : _target.Number == 1 ? CadTexts.Format("ui.layer-manager.title.paper-space", layout)
                : CadTexts.Format(
                    "ui.layer-manager.title.viewport-current",
                    layout,
                    _target.Number.ToString(CultureInfo.InvariantCulture),
                    CadViewports.ScaleName(_target.CustomScale)
                );
        }

        /// <summary>The line under the table while a viewport is acted on: "8 layers · 1 frozen in this viewport · 2 overrides".</summary>
        private string ViewportSummary(int layers)
        {
            int frozen = Rows.Count(r => r.IsVpFrozen);
            int overrides = Rows.Sum(r => r.OverrideCount);
            return CadTexts.Format(
                "ui.layer-manager.viewport-summary",
                CadTexts.Plural("ui.layer-manager.layers", layers, MainViewModel.Count(layers)),
                MainViewModel.Count(frozen),
                CadTexts.Plural("ui.layer-manager.overrides", overrides, MainViewModel.Count(overrides))
            );
        }

        private void RemoveOverrides(string which)
        {
            string[] parts = (which ?? string.Empty).Split(',');
            bool selected = parts.Length == 2 && parts[0] == "Selected";
            bool current = parts.Length == 2 && parts[1] == "Current";

            if (current && _target == null)
            {
                Say(CadTexts.Get("ui.layer-manager.there-is-no-current-viewport-enter"));
                return;
            }

            List<string> layers = selected ? ChosenNames() : Rows.Select(r => r.Name).ToList();
            RunLayerEdit(() =>
                CadViewportLayerEditor.RemoveOverrides(Document, layers, current ? _target.Handle : null)
            );
        }

        private void Choose(Func<LayerRowViewModel, bool> chosen)
        {
            foreach (LayerRowViewModel row in Rows)
            {
                row.IsChosen = chosen(row);
            }
        }

        private bool HasChosen() => SelectedRow != null || Rows.Any(r => r.IsChosen);

        private bool CanRemoveOverrides(string which)
        {
            string[] parts = (which ?? string.Empty).Split(',');

            if (parts.Length != 2)
            {
                return HasChosen();
            }

            bool selected = parts[0] == "Selected";
            bool current = parts[1] == "Current";
            return (!current || _target != null) && (selected ? HasChosen() : Rows.Count > 0);
        }

        internal void RaiseViewportCommands() =>
            DelegateCommand.RaiseCanExecuteChanged(_vpFreezeAll, _vpThawAll, _isolate, _removeOverrides);

        internal void RaiseViewportEditCommands() =>
            DelegateCommand.RaiseCanExecuteChanged(
                _newLayerVpFrozen,
                _vpFreezeAll,
                _vpThawAll,
                _isolate,
                _removeOverrides
            );

        private void OnSelectionChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SelectedRow))
            {
                RaiseViewportCommands();
            }
        }

        /// <summary>Shows Select Color for a row's VP Color and overrides the layer's colour in the viewport with the one chosen, one undo step.</summary>
        internal void ChooseVpColor(LayerRowViewModel row)
        {
            var dialog = new SelectColorViewModel(row.VpColor, false);

            if (
                _target != null
                && PickColor != null
                && PickColor(dialog)
                && HasChange(row, r => !dialog.Color.Equals(r.VpColor))
            )
            {
                string viewport = _target.Handle;
                Each(
                    row,
                    name => CadViewportLayerEditor.SetColor(Document, viewport, name, dialog.Color),
                    names => CadViewportLayerEditor.SetColor(Document, new[] { viewport }, names, dialog.Color)
                );
            }
        }

        /// <summary>Shows Select Linetype for a row's VP Linetype and overrides the layer's linetype in the viewport, one undo step.</summary>
        internal void ChooseVpLinetype(LayerRowViewModel row)
        {
            var dialog = new SelectLinetypeViewModel(Document, row.VpLinetype);

            if (
                _target != null
                && PickLinetype != null
                && PickLinetype(dialog)
                && HasChange(row, r =>
                    !string.Equals(dialog.Linetype, r.VpLinetype, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                string viewport = _target.Handle;
                Each(
                    row,
                    name => CadViewportLayerEditor.SetLinetype(Document, viewport, name, dialog.Linetype),
                    names => CadViewportLayerEditor.SetLinetype(Document, new[] { viewport }, names, dialog.Linetype)
                );
            }
        }
    }

    /// <summary>One layer of the Layer manager, as the viewport the VP columns act on shows it.</summary>
    public sealed partial class LayerRowViewModel
    {
        private DxfLayerViewportProperties _look;
        private bool _vpFrozen;
        private bool _newVpFrozen;
        private bool _chosen;
        private string _colorIndexName;
        private DxfTransparency _ownTransparency = new DxfTransparency(255);
        private DelegateCommand _chooseVpColor;
        private DelegateCommand _chooseVpLinetype;

        /// <summary>Gets or sets whether the row is among those chosen, which the right-click items act on.</summary>
        public bool IsChosen
        {
            get => _chosen;
            set
            {
                if (Set(ref _chosen, value))
                {
                    _owner.RaiseViewportCommands();
                }
            }
        }

        /// <summary>Gets or sets whether the layer is frozen in the viewport the VP columns act on (VP Freeze).</summary>
        public bool IsVpFrozen
        {
            get => _vpFrozen;
            set
            {
                DxfViewport target = _owner.Target;
                Change(
                    target != null
                        && _owner.HasChange(this, r => value != r._vpFrozen)
                        && _owner.Each(
                            this,
                            name =>
                                CadViewportLayerEditor.SetFrozen(
                                    _owner.Document,
                                    new[] { target.Handle },
                                    new[] { name },
                                    value,
                                    "LAYER",
                                    allowPaperViewport: true
                                ),
                            names =>
                                CadViewportLayerEditor.SetFrozen(
                                    _owner.Document,
                                    new[] { target.Handle },
                                    names,
                                    value,
                                    "LAYER",
                                    allowPaperViewport: true
                                )
                        ),
                    nameof(IsVpFrozen)
                );
            }
        }

        /// <summary>Gets or sets whether the layer is frozen in each viewport made from now on (New VP Freeze).</summary>
        public bool IsNewVpFrozen
        {
            get => _newVpFrozen;
            set =>
                Change(
                    _owner.HasChange(this, r => value != r._newVpFrozen)
                        && _owner.Each(
                            this,
                            name => CadViewportLayerEditor.SetFrozenInNewViewports(_owner.Document, name, value),
                            names => CadViewportLayerEditor.SetFrozenInNewViewports(_owner.Document, names, value)
                        ),
                    nameof(IsNewVpFrozen)
                );
        }

        /// <summary>Gets the colour of the layer in the viewport: its override, else its own.</summary>
        public DxfColor VpColor => _look?.Color ?? Color;

        /// <summary>Gets the VP colour as 0xRRGGBB, the swatch.</summary>
        public int VpRgb => VpColor.ColorValue & 0xFFFFFF;

        /// <summary>Gets the VP colour by name, as the colour cell names it.</summary>
        public string VpColorName =>
            VpColor.IsByColor
                ? SelectColorViewModel.Text(VpColor)
                : LayerManagerViewModel.ColorName(VpColor.ColorIndex);

        /// <summary>Gets whether the colour is overridden in the viewport, the cell marked.</summary>
        public bool IsVpColorOverridden => _look != null && _look.IsColorOverridden;

        /// <summary>Gets the command of the VP Color cell: Select Color, the colour chosen overriding the layer's in the viewport.</summary>
        public ICommand ChooseVpColorCommand =>
            _chooseVpColor ?? (_chooseVpColor = new DelegateCommand(_ => _owner.ChooseVpColor(this)));

        /// <summary>Gets the linetype of the layer in the viewport.</summary>
        public string VpLinetype => _look?.Linetype ?? Linetype;

        /// <summary>Gets whether the linetype is overridden in the viewport.</summary>
        public bool IsVpLinetypeOverridden => _look != null && _look.IsLinetypeOverridden;

        /// <summary>Gets the command of the VP Linetype cell: Select Linetype, the linetype chosen overriding the layer's in the viewport.</summary>
        public ICommand ChooseVpLinetypeCommand =>
            _chooseVpLinetype ?? (_chooseVpLinetype = new DelegateCommand(_ => _owner.ChooseVpLinetype(this)));

        /// <summary>Gets or sets the lineweight of the layer in the viewport: Default, or one of AutoCAD's widths as 0.35.</summary>
        public string VpWeight
        {
            get => WeightText(_look?.LineWeight ?? _weight);
            set
            {
                DxfViewport target = _owner.Target;

                if (target == null || !TryWeight(value, out DxfLineWeight weight))
                {
                    Raise(nameof(VpWeight));
                    return;
                }

                string viewport = target.Handle;
                Change(
                    _owner.HasChange(this, r => weight != (r._look?.LineWeight ?? r._weight))
                        && _owner.Each(
                            this,
                            name => CadViewportLayerEditor.SetLineWeight(_owner.Document, viewport, name, weight),
                            names =>
                                CadViewportLayerEditor.SetLineWeight(_owner.Document, new[] { viewport }, names, weight)
                        ),
                    nameof(VpWeight)
                );
            }
        }

        /// <summary>Gets whether the lineweight is overridden in the viewport.</summary>
        public bool IsVpWeightOverridden => _look != null && _look.IsLineWeightOverridden;

        /// <summary>Gets or sets the transparency of the layer in the viewport in per cent, 0 to 90, as AutoCAD's column.</summary>
        public string VpTransparency
        {
            get => Percent(_look?.Transparency ?? _ownTransparency).ToString(CultureInfo.InvariantCulture);
            set
            {
                DxfViewport target = _owner.Target;

                if (
                    target == null
                    || !int.TryParse(
                        (value ?? string.Empty).Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int percent
                    )
                    || percent < 0
                    || percent > 90
                )
                {
                    if (target != null)
                    {
                        _owner.Done(
                            CadEditResult.Refuse(
                                CadTexts.Format("ui.layer-manager.invalid-transparency-give-0-to-90", value)
                            )
                        );
                    }

                    Raise(nameof(VpTransparency));
                    return;
                }

                var alpha = new DxfTransparency((byte)Math.Floor(255.0 * (100 - percent) / 100.0));
                string viewport = target.Handle;
                Change(
                    _owner.HasChange(this, r => percent.ToString(CultureInfo.InvariantCulture) != r.VpTransparency)
                        && _owner.Each(
                            this,
                            name => CadViewportLayerEditor.SetTransparency(_owner.Document, viewport, name, alpha),
                            names =>
                                CadViewportLayerEditor.SetTransparency(
                                    _owner.Document,
                                    new[] { viewport },
                                    names,
                                    alpha
                                )
                        ),
                    nameof(VpTransparency)
                );
            }
        }

        /// <summary>Gets whether the transparency is overridden in the viewport.</summary>
        public bool IsVpTransparencyOverridden => _look != null && _look.IsTransparencyOverridden;

        /// <summary>Gets the transparencies the VP Transparency cell offers: 0 to 90 by tens, and the layer's own where it is another.</summary>
        public IReadOnlyList<string> TransparencyOptions
        {
            get
            {
                var options = new List<string>(LayerManagerViewModel.TransparencyNames);

                if (!options.Contains(VpTransparency))
                {
                    options.Add(VpTransparency);
                }

                return options;
            }
        }

        /// <summary>
        /// Gets or sets the plot style of the layer in the viewport: in a drawing plotted by colour Color_7 after the layer's
        /// colour, grey and not set; in one of named plot styles the name, set from the drawing's plot styles.
        /// </summary>
        public string VpPlotStyle
        {
            get => _owner.HasNamedPlotStyles ? (_look?.PlotStyleName ?? string.Empty) : "Color_" + _colorIndexName;
            set
            {
                DxfViewport target = _owner.Target;
                string wanted = (value ?? string.Empty).Trim();
                Change(
                    target != null
                        && _owner.HasNamedPlotStyles
                        && _owner.HasChange(this, r => !string.Equals(wanted, r.VpPlotStyle, StringComparison.Ordinal))
                        && _owner.Each(
                            this,
                            name => CadViewportLayerEditor.SetPlotStyle(_owner.Document, target.Handle, name, wanted),
                            names =>
                                CadViewportLayerEditor.SetPlotStyle(
                                    _owner.Document,
                                    new[] { target.Handle },
                                    names,
                                    wanted
                                )
                        ),
                    nameof(VpPlotStyle)
                );
            }
        }

        /// <summary>Gets whether the plot style is overridden in the viewport.</summary>
        public bool IsVpPlotStyleOverridden => _look != null && _look.IsPlotStyleOverridden;

        /// <summary>Gets the plot styles the VP Plot Style cell offers.</summary>
        public IReadOnlyList<string> PlotStyleOptions => _owner.PlotStyleNames;

        /// <summary>Gets how many properties of the layer are overridden in the viewport.</summary>
        public int OverrideCount =>
            (IsVpColorOverridden ? 1 : 0)
            + (IsVpLinetypeOverridden ? 1 : 0)
            + (IsVpWeightOverridden ? 1 : 0)
            + (IsVpTransparencyOverridden ? 1 : 0)
            + (IsVpPlotStyleOverridden ? 1 : 0);

        /// <summary>Reads the layer as a viewport shows it; null for none, the VP cells then showing the layer's own.</summary>
        internal void ReadViewport(DxfLayerTableRecord record, DxfViewport viewport)
        {
            _look = viewport == null ? null : record.GetViewportOverrides(viewport);
            _vpFrozen = viewport != null && viewport.IsLayerFrozenInViewport(record);
            _newVpFrozen = record.ViewportVisibilityDefault;
            _colorIndexName = Math.Abs(record.ColorIndex).ToString(CultureInfo.InvariantCulture);
            _ownTransparency = record.Transparency;
        }

        private static string WeightText(DxfLineWeight weight) =>
            weight == DxfLineWeight.ByLineWeightDefault
                ? CadTexts.Get("ui.layer-manager.default")
                : ((int)weight / 100.0).ToString("0.00", CultureInfo.InvariantCulture);

        private static int Percent(DxfTransparency transparency) =>
            transparency.IsByAlpha
                ? (int)Math.Round((255 - transparency.Alpha) * 100.0 / 255.0, MidpointRounding.AwayFromZero)
                : 0;
    }
}
