using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// One choice of the Lineweight box of Home › Properties: its name as the Properties palette writes it (ByLayer, ByBlock,
    /// Default, 0.25 mm) and the thickness in pixels of the line the box draws beside it.
    /// </summary>
    public sealed class LineweightItemViewModel
    {
        internal LineweightItemViewModel(string name, double thickness)
        {
            Name = name;
            Thickness = thickness;
        }

        /// <summary>Gets the name: "ByLayer", "ByBlock", "Default" or "0.25 mm".</summary>
        public string Name { get; }

        /// <summary>Gets the thickness of the sample line, in pixels: the width at 96 to the inch, at least 1 and at most 8.</summary>
        public double Thickness { get; }
    }

    /// <summary>
    /// The boxes of the ribbon that read and set what new objects take: Lineweight (CELWEIGHT) and Transparency
    /// (CETRANSPARENCY) of Home › Properties, the Text Layer (TEXTLAYER) of Annotate › Text and the Dim Layer (DIMLAYER) of
    /// Annotate › Dimensions, the Find Text box of Annotate › Text, and the settings the frames and the snap of underlays of
    /// Insert › Reference show.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>The first item of the Text Layer and Dim Layer boxes: new text or dimensions go on the current layer.</summary>
        public static string UseCurrentLayer => CadTexts.Get("ui.main.use-current");

        // The widths the LWEIGHT dialog lists, in hundredths of a millimetre.
        private static readonly int[] LineweightWidths =
        {
            0,
            5,
            9,
            13,
            15,
            18,
            20,
            25,
            30,
            35,
            40,
            50,
            53,
            60,
            70,
            80,
            90,
            100,
            106,
            120,
            140,
            158,
            200,
            211,
        };

        private static readonly IReadOnlyList<LineweightItemViewModel> LineweightChoices = new[]
        {
            new LineweightItemViewModel("ByLayer", 1.0),
            new LineweightItemViewModel("ByBlock", 1.0),
            new LineweightItemViewModel(CadTexts.Get("ui.main.default"), 1.0),
        }
            .Concat(LineweightWidths.Select(w => new LineweightItemViewModel(WidthName(w), WidthThickness(w))))
            .ToList();

        private static readonly IReadOnlyList<string> TransparencyChoices = new[] { "ByLayer", "ByBlock" }
            .Concat(Enumerable.Range(0, 10).Select(i => (i * 10).ToString(CultureInfo.InvariantCulture)))
            .ToList();

        /// <summary>What the boxes show for a selection of more objects than PROPOBJLIMIT: nothing shared, the style boxes too, as the Properties palette shows none. The objects of each style box are read when a style is picked.</summary>
        private static readonly CadSharedGeneral OverTheObjectLimit = new CadSharedGeneral(
            CadPropertyRow.VariesText,
            CadPropertyRow.VariesText,
            CadPropertyRow.VariesText,
            CadPropertyRow.VariesText,
            CadPropertyRow.VariesText,
            CadPropertyRow.VariesText,
            CadPropertyRow.VariesText,
            Array.Empty<string>(),
            CadPropertyRow.VariesText,
            Array.Empty<string>(),
            CadPropertyRow.VariesText,
            Array.Empty<string>(),
            CadPropertyRow.VariesText,
            Array.Empty<string>()
        );

        private CadSharedGeneral _selectedGeneral;
        private bool _selectedGeneralKnown;
        private DelegateCommand _findTextCommand;
        private string _findWhatNext;
        private string _findText = string.Empty;

        /// <summary>Gets the choices of the Lineweight box: ByLayer, ByBlock, Default, then 0.00 mm to 2.11 mm as the LWEIGHT dialog lists them.</summary>
        public IReadOnlyList<LineweightItemViewModel> LineweightItems => LineweightChoices;

        /// <summary>
        /// Gets or sets the lineweight the Lineweight box of Properties shows, as ByLayer, ByBlock, Default or a width as
        /// "0.25 mm": with nothing selected the lineweight of new objects, the drawing's CELWEIGHT; with objects selected theirs,
        /// blank (null) where they differ. Empty with no drawing open. Setting one sets CELWEIGHT, or sets the selected objects', as one
        /// undo step, and a name that is none of these is refused on the command line.
        /// </summary>
        public string CurrentLineweight
        {
            get
            {
                if (_current == null)
                {
                    return string.Empty;
                }

                if (SelectedGeneral() is CadSharedGeneral shared)
                {
                    return Shown(shared.Lineweight);
                }

                DxfLineWeight weight = _current.Document.Database.Celweight;
                return weight == DxfLineWeight.ByLayer ? "ByLayer"
                    : weight == DxfLineWeight.ByBlock ? "ByBlock"
                    : weight == DxfLineWeight.ByLineWeightDefault ? CadTexts.Get("ui.main.default")
                    : WidthName((int)weight);
            }
            set
            {
                if (_current == null || value == null || value == CurrentLineweight)
                {
                    return;
                }

                SayRefused(SetOnOpenLayers(SelectedHandles(), CadTexts.Get("ui.main.lineweight"), value));
                RaiseRibbonBoxes();
            }
        }

        /// <summary>
        /// Gets the choices of the Transparency box: ByLayer, ByBlock, then 0, 10 to 90 per cent, and the transparency shown
        /// where it is another (a value of 35 is listed after 90).
        /// </summary>
        public IReadOnlyList<string> CurrentTransparencyOptions
        {
            get
            {
                string current = CurrentTransparency;
                return string.IsNullOrEmpty(current) || TransparencyChoices.Contains(current)
                    ? TransparencyChoices
                    : TransparencyChoices.Concat(new[] { current }).ToList();
            }
        }

        /// <summary>
        /// Gets or sets the transparency the Transparency box of Properties shows, as ByLayer, ByBlock or the per cent "30":
        /// with nothing selected the transparency of new objects, the drawing's CETRANSPARENCY; with objects selected theirs,
        /// blank (null) where they differ. Empty with no drawing open. Setting one sets CETRANSPARENCY, or sets the selected
        /// objects', as one undo step, and a value refused (as an object on a locked layer) is said on the command line.
        /// </summary>
        public string CurrentTransparency
        {
            get
            {
                if (_current == null)
                {
                    return string.Empty;
                }

                if (SelectedGeneral() is CadSharedGeneral shared)
                {
                    return Shown(shared.Transparency);
                }

                return CadProperties.TransparencyText(_current.Document.Database.Cetransparency);
            }
            set
            {
                if (_current == null || value == null || value == CurrentTransparency)
                {
                    return;
                }

                SayRefused(SetOnOpenLayers(SelectedHandles(), CadTexts.Get("ui.main.transparency-2"), value));
                RaiseRibbonBoxes();
            }
        }

        /// <summary>Gets the choices of the Plot Style box: ByLayer, ByBlock, Normal, the styles of the plot style table of the current layout and "Select Plot Style..."; just ByColor in a drawing plotted by colour.</summary>
        public IReadOnlyList<string> CurrentPlotStyleOptions =>
            _current == null ? Array.Empty<string>()
            : _current.Document.Database.PlotStyleMode ? new[] { CadCurrentPlotStyle.ByColor }
            : CadCurrentPlotStyle.Names(_current.Document).Append(SelectPlotStyleItem).ToList();

        /// <summary>The last entry of the Plot Style box, which opens PLOTSTYLE's dialog.</summary>
        internal static string SelectPlotStyleItem => CadTexts.Get("ui.main.select-plot-style");

        /// <summary>Gets whether the Plot Style box can be used: a drawing of named plot styles is open. In a drawing plotted by colour the box stays greyed and reads ByColor.</summary>
        public bool CanChoosePlotStyle => _current != null && !_current.Document.Database.PlotStyleMode;

        /// <summary>
        /// Gets or sets the plot style the Plot Style box of Properties shows, as ByLayer, ByBlock, Normal or a style's name: with
        /// nothing selected the plot style of new objects, the drawing's CPLOTSTYLE; with objects selected theirs, blank (null)
        /// where they differ. ByColor in a drawing plotted by colour, and empty with no drawing open. Setting one sets CPLOTSTYLE, or
        /// sets the selected objects', as one undo step, and a name refused is said on the command line.
        /// </summary>
        public string CurrentPlotStyle
        {
            get
            {
                if (_current == null)
                {
                    return string.Empty;
                }

                if (EntryShown(nameof(CurrentPlotStyle)) is string entry)
                {
                    return entry;
                }

                // A colour drawing reads ByColor even for a selection over PROPOBJLIMIT, which shares nothing.
                return SelectedGeneral() is CadSharedGeneral shared
                    ? (_current.Document.Database.PlotStyleMode ? CadCurrentPlotStyle.ByColor : Shown(shared.PlotStyle))
                    : CadCurrentPlotStyle.Text(_current.Document.Database);
            }
            set
            {
                if (_current == null || value == null)
                {
                    return;
                }

                if (value != SelectPlotStyleItem)
                {
                    CancelBoxPick(nameof(CurrentPlotStyle));
                }

                if (value == CurrentPlotStyle)
                {
                    return;
                }

                if (value == SelectPlotStyleItem && !_current.Document.Database.PlotStyleMode)
                {
                    PickBoxEntry(nameof(CurrentPlotStyle), value, () => StartCommand("PLOTSTYLE"));
                    return;
                }

                SayRefused(SetOnOpenLayers(SelectedHandles(), CadTexts.Get("ui.main.plot-style"), value));
                RaiseRibbonBoxes();
            }
        }

        /// <summary>
        /// Opens what an entry of a ribbon box opens (More colors..., Other..., Select Plot Style..., New Layer State...), once
        /// the box has finished its pick, and one at a time: shown from inside the pick, the list read again after it had the box
        /// pick the entry once more, and the dialog shown again without end. The box is moved off the entry first: left on it,
        /// it pushed the entry again the next time the list was read, as at a selection, a LINE or an undo.
        /// </summary>
        /// <param name="property">The property the box's selection is bound to.</param>
        /// <param name="entry">The entry picked.</param>
        /// <param name="open">What the entry opens.</param>
        private void PickBoxEntry(string property, string entry, Action open)
        {
            // The box can pick it again while it is opened.
            if (_boxOpening == property)
            {
                return;
            }

            CancelBoxPick(property);
            _boxPicks.Add((property, entry, open));

            if (!_boxPicksQueued)
            {
                _boxPicksQueued = true;
                (System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher).BeginInvoke(
                    new Action(OpenBoxPicks)
                );
            }
        }

        /// <summary>A value picked in a box after one of its entries, before that opened: the last pick wins.</summary>
        private void CancelBoxPick(string property) => _boxPicks.RemoveAll(p => p.Property == property);

        /// <summary>Opens the entries picked, each after the one before it is closed, in the order they were picked.</summary>
        private void OpenBoxPicks()
        {
            _boxPicksQueued = false;

            // Run from inside a dialog opened here, the loop that opened it takes what was added.
            if (_boxOpening != null)
            {
                return;
            }

            while (_boxPicks.Count > 0)
            {
                (string property, string entry, Action open) = _boxPicks[0];
                _boxPicks.RemoveAt(0);
                _boxOpening = property;

                try
                {
                    // A box does not move for a value that reads as it did before its pick: the value is read as the entry
                    // once, then as it is, which moves the box back to it.
                    _boxProperty = property;
                    _boxEntry = entry;

                    try
                    {
                        Raise(property);
                    }
                    finally
                    {
                        _boxProperty = null;
                    }

                    Raise(property);
                    open();
                    Raise(property);
                }
                finally
                {
                    _boxOpening = null;
                }
            }
        }

        /// <summary>The entry a box's property reads while <see cref="PickBoxEntry"/> moves the box off it; null otherwise.</summary>
        private string EntryShown(string property) => _boxProperty == property ? _boxEntry : null;

        private readonly List<(string Property, string Entry, Action Open)> _boxPicks =
            new List<(string Property, string Entry, Action Open)>();
        private bool _boxPicksQueued;
        private string _boxOpening;
        private string _boxProperty;
        private string _boxEntry;

        /// <summary>Gets the choices of the Text Layer box: <see cref="UseCurrentLayer"/>, then the layers of the drawing in the order of their names.</summary>
        public IReadOnlyList<string> TextLayerOptions => LayerChoices();

        /// <summary>Gets the choices of the Dim Layer box: <see cref="UseCurrentLayer"/>, then the layers of the drawing in the order of their names.</summary>
        public IReadOnlyList<string> DimLayerOptions => LayerChoices();

        /// <summary>
        /// Gets or sets the layer new text goes on, the session's TEXTLAYER, as the Text Layer box shows it: a layer of the
        /// drawing, or <see cref="UseCurrentLayer"/> where TEXT and MTEXT use the current layer. Setting it records one undo
        /// step through SETVAR (or joins a running command's step), matching typing TEXTLAYER.
        /// </summary>
        public string CurrentTextLayer
        {
            get => _current == null ? null : LayerChoice(_current.Session.TextLayer);
            set
            {
                if (_current == null || value == null || value == CurrentTextLayer)
                {
                    return;
                }

                SetRibbonVariable("TEXTLAYER", ChosenLayer(value) ?? ".");
                RaiseRibbonSettings();
            }
        }

        /// <summary>
        /// Gets or sets the layer new dimensions go on, the session's DIMLAYER, as the Dim Layer box shows it: a layer of the
        /// drawing, or <see cref="UseCurrentLayer"/> where dimensions use the current layer. Setting it records one undo step
        /// through SETVAR (or joins a running command's step), matching typing DIMLAYER.
        /// </summary>
        public string CurrentDimLayer
        {
            get => _current == null ? null : LayerChoice(_current.Session.DimLayer);
            set
            {
                if (_current == null || value == null || value == CurrentDimLayer)
                {
                    return;
                }

                SetRibbonVariable("DIMLAYER", ChosenLayer(value) ?? ".");
                RaiseRibbonSettings();
            }
        }

        /// <summary>
        /// Sets a system variable from a ribbon control through <see cref="CadEditor.SetVariable"/> so it records the same
        /// undo step as SETVAR / <c>'SETVAR</c> (joining a running command's step when one runs) and updates Undo/Redo command state.
        /// </summary>
        internal void SetRibbonVariable(string name, object value)
        {
            if (_current == null)
            {
                return;
            }

            _current.Session.Editor.SetVariable(name, value);
            RaiseUndoRedoCommands();
        }

        /// <summary>Gets or sets the words typed in the Find Text box of Annotate › Text; they stay there after Enter.</summary>
        public string FindText
        {
            get => _findText;
            set => Set(ref _findText, value ?? string.Empty);
        }

        /// <summary>
        /// Gets the command of Enter in the Find Text box: FIND started, its Find and Replace dialog opened with
        /// <see cref="FindText"/> in Find what, as AutoCAD's Find Text box starts FIND with the words typed.
        /// </summary>
        public ICommand FindTextCommand =>
            _findTextCommand
            ?? (
                _findTextCommand = new DelegateCommand(_ =>
                {
                    _findWhatNext = FindText.Trim();
                    StartCommand("FIND");
                    _findWhatNext = null;
                })
            );

        /// <summary>Gets the label of the snap button of Insert › Reference: "Snap to Underlays ON" or "Snap to Underlays OFF", as PDFOSNAP is.</summary>
        public string SnapToUnderlaysLabel =>
            IsSnapToUnderlaysOn
                ? CadTexts.Get("ui.workspace.snap-to-underlays-on")
                : CadTexts.Get("ui.workspace.snap-to-underlays-off");

        /// <summary>Gets the line PDFOSNAP with the setting the drawing has, "PDFOSNAP 1": what the snap button runs, which sets it as it is.</summary>
        public string SnapToUnderlaysOption => "PDFOSNAP " + (IsSnapToUnderlaysOn ? "1" : "0");

        /// <summary>
        /// Gets the label of the Attribute Display split of Insert › Block, which reads the drawing's ATTMODE as AutoCAD's does:
        /// Hide All Attributes (0), Retain Attribute Display (1) or Display All Attributes (2); null with no drawing.
        /// </summary>
        public string CurrentAttributeDisplay => _current == null ? null : AttributeDisplayNames[AttributeMode];

        /// <summary>Gets the line ATTDISP with the setting the drawing has, "ATTDISP Normal", "ATTDISP ON" or "ATTDISP OFF": what the split's button runs.</summary>
        public string AttributeDisplayOption =>
            _current == null
                ? null
                : "ATTDISP " // not translated: a command and its keyword
                    + (
                        AttributeMode == 0 ? "OFF"
                        : AttributeMode == 2 ? "ON"
                        : "Normal"
                    );

        // The words of the Attribute Display split for ATTMODE 0, 1 and 2.
        private static readonly string[] AttributeDisplayNames =
        {
            CadTexts.Get("ui.main.hide-all-attributes"),
            CadTexts.Get("ui.main.retain-attribute-display"),
            CadTexts.Get("ui.main.display-all-attributes"),
        };

        private int AttributeMode =>
            Math.Max(0, Math.Min(2, Convert.ToInt32(_current.Session.Editor.GetVariable("ATTMODE"))));

        private bool IsSnapToUnderlaysOn => _current != null && _current.Document.PdfOsnap;

        /// <summary>The words FIND's dialog is to open with, set while the Find Text box starts FIND; null for the dialog's own.</summary>
        private string FindWhatNext => string.IsNullOrEmpty(_findWhatNext) ? null : _findWhatNext;

        /// <summary>The boxes that read the drawing's settings, and the lists of layers, read again: the drawing changed or another is shown.</summary>
        private void RaiseRibbonBoxes()
        {
            Raise(nameof(CurrentLineweight));
            Raise(nameof(CurrentTransparencyOptions));
            Raise(nameof(CurrentPlotStyleOptions));
            Raise(nameof(CanChoosePlotStyle));
            Raise(nameof(CurrentPlotStyle));
            Raise(nameof(CurrentTransparency));
            Raise(nameof(TextLayerOptions));
            Raise(nameof(DimLayerOptions));
            RaiseRibbonSettings();
        }

        /// <summary>The boxes of settings that no change of the drawing announces (TEXTLAYER, DIMLAYER, PDFOSNAP, IMAGEFRAME), read again after a command.</summary>
        private void RaiseRibbonSettings()
        {
            Raise(nameof(CurrentTextLayer));
            Raise(nameof(CurrentDimLayer));
            Raise(nameof(CurrentFrame));
            Raise(nameof(FrameOption));
            Raise(nameof(CurrentAttributeDisplay));
            Raise(nameof(AttributeDisplayOption));
            Raise(nameof(SnapToUnderlaysLabel));
            Raise(nameof(SnapToUnderlaysOption));
        }

        /// <summary>
        /// What the selected objects share of layer, colour, linetype, lineweight, transparency and the four annotation styles,
        /// which the combos of Home and Annotate show in place of the drawing's current settings; null with none selected. It is
        /// read once and kept until the selection or the drawing changes, as the combos and swatch read it in turn. A selection
        /// of more objects than PROPOBJLIMIT shares nothing the combos and the four style boxes show (they are blank, as the Properties palette shows no
        /// row) and its objects are not looked over as it changes, but when a style is picked: reading 309,000 of them froze the window for 3.7 s.
        /// </summary>
        private CadSharedGeneral SelectedGeneral()
        {
            if (!_selectedGeneralKnown)
            {
                int limit = _settings.SavedWhole("PROPOBJLIMIT", 25000);

                if (_current != null && limit > 0 && _current.Document.Selection.Count > limit)
                {
                    _selectedGeneral = OverTheObjectLimit;
                }
                else
                {
                    List<string> handles = SelectedHandles();
                    _selectedGeneral = handles == null ? null : CadProperties.SharedGeneral(_current.Document, handles);
                }

                _selectedGeneralKnown = true;
            }

            return _selectedGeneral;
        }

        /// <summary>The handles of the objects selected in the drawing shown, in order of their names; null with none, which the editor reads as the drawing's current settings.</summary>
        private List<string> SelectedHandles()
        {
            if (_current == null)
            {
                return null;
            }

            List<string> handles = _current
                .Document.Selection.Handles.Where(h => _current.Document.FindEntity(h) != null)
                .ToList();
            handles.Sort(StringComparer.OrdinalIgnoreCase);
            return handles.Count == 0 ? null : handles;
        }

        /// <summary>What a combo shows of a value the selected objects share: the value, null (a blank box) where they differ.</summary>
        private static string Shown(string shared) => shared == CadPropertyRow.VariesText ? null : shared;

        /// <summary>The selection or the drawing changed: the combos of Home read what the selected objects share again.</summary>
        private void ForgetSelectedGeneral() => _selectedGeneralKnown = false;

        /// <summary>The selection changed: the general property combos and the four style boxes show the selected objects' values, or the current settings with none selected.</summary>
        private void RaiseSelectedGeneral()
        {
            ForgetSelectedGeneral();
            Raise(nameof(CurrentLayer));
            RaiseCurrentColor();
            RaiseCurrentLinetype();
            Raise(nameof(CurrentLineweight));
            Raise(nameof(CurrentTransparencyOptions));
            Raise(nameof(CurrentPlotStyleOptions));
            Raise(nameof(CurrentPlotStyle));
            Raise(nameof(CurrentTransparency));
            RaiseSelectedStyles();
        }

        private IReadOnlyList<string> LayerChoices() =>
            _current == null
                ? Array.Empty<string>()
                : new[] { UseCurrentLayer }
                    .Concat(
                        _current
                            .Document.Database.LayerTable.Select(l => l.Name)
                            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                            .ThenBy(n => n, StringComparer.Ordinal)
                    )
                    .ToList();

        /// <summary>What a box shows of the layer a setting names: the layer's own name where the drawing has it, else <see cref="UseCurrentLayer"/>.</summary>
        private string LayerChoice(string stored) =>
            !string.IsNullOrEmpty(stored) && _current.Document.Database.LayerTable.Has(stored)
                ? _current.Document.Database.LayerTable[stored].Name
                : UseCurrentLayer;

        /// <summary>What a setting keeps of the layer a box chose: null for the current layer, else the layer's name.</summary>
        private string ChosenLayer(string choice) =>
            choice == UseCurrentLayer || !_current.Document.Database.LayerTable.Has(choice)
                ? null
                : _current.Document.Database.LayerTable[choice].Name;

        private static string WidthName(int hundredths) =>
            CadTexts.Format("ui.main.mm", (hundredths / 100.0).ToString("0.00", CultureInfo.InvariantCulture));

        private static double WidthThickness(int hundredths) =>
            Math.Min(8.0, Math.Max(1.0, Math.Round(hundredths / 100.0 * 96.0 / 25.4)));
    }
}
