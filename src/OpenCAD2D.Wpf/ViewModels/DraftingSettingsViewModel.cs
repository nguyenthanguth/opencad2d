using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>A check box of the Object Snap tab: an object snap of AutoCAD's with its marker, off and greyed where it is not built yet.</summary>
    public sealed class SnapModeRowViewModel : ObservableObject
    {
        private bool _isChecked;

        internal SnapModeRowViewModel(CadSnapKind kind, CadSnapModes mode, bool isChecked)
        {
            Kind = kind;
            Mode = mode;
            _isChecked = isChecked && mode != CadSnapModes.None;
        }

        /// <summary>Gets the name, as "Geometric Center".</summary>
        public string Name => CadSnapMarker.NameOf(Kind);

        /// <summary>Gets the snap kind, whose marker is drawn beside the name.</summary>
        public CadSnapKind Kind { get; }

        /// <summary>Gets the flag of the snap; <see cref="CadSnapModes.None"/> for one not built yet.</summary>
        public CadSnapModes Mode { get; }

        /// <summary>Gets whether the snap is built, so that its box can be ticked.</summary>
        public bool IsAvailable => Mode != CadSnapModes.None;

        /// <summary>Gets the tooltip: "Not built yet." for a snap not built; null for one built.</summary>
        public string ToolTip => IsAvailable ? null : MainViewModel.NotBuiltYet;

        /// <summary>Gets or sets whether the snap is ticked; a snap not built stays off.</summary>
        public bool IsChecked
        {
            get => _isChecked;
            set => Set(ref _isChecked, value && IsAvailable);
        }

        /// <inheritdoc/>
        public override string ToString() => Name + (IsChecked ? " on" : " off");
    }

    /// <summary>
    /// A check box of the "Plugin snaps" group of the Object Snap tab: an object snap a plugin adds, with its glyph, name,
    /// keyword and the name of the plugin; ticked as the snap is on.
    /// </summary>
    public sealed class PluginSnapRowViewModel : ObservableObject
    {
        private bool _isChecked;
        private ImageSource _glyph;

        internal PluginSnapRowViewModel(CadCustomSnap snap, string pluginName, bool isChecked)
        {
            Snap = snap;
            PluginName = pluginName;
            _isChecked = isChecked;
        }

        /// <summary>Gets the snap.</summary>
        public CadCustomSnap Snap { get; }

        /// <summary>Gets the name, as "Circle top".</summary>
        public string Name => Snap.Name;

        /// <summary>Gets the keyword typed as an override, as "CTOP".</summary>
        public string Keyword => Snap.Keyword;

        /// <summary>Gets the name of the plugin that added the snap, as "Circle tools".</summary>
        public string PluginName { get; }

        /// <summary>Gets the glyph as a picture 16 pixels across, drawn as the canvas draws a marker; the default glyph where the snap has none.</summary>
        public ImageSource Glyph => _glyph ?? (_glyph = CadMenus.MarkerImage(CadSnapMarker.StrokesOf(Snap)));

        /// <summary>Gets or sets whether the snap is ticked.</summary>
        public bool IsChecked
        {
            get => _isChecked;
            set => Set(ref _isChecked, value);
        }

        /// <inheritdoc/>
        public override string ToString() => Name + (IsChecked ? " on" : " off");
    }

    /// <summary>
    /// AutoCAD's Drafting Settings (DSETTINGS, DS, OS): Snap and Grid, Polar Tracking, Object Snap, Dynamic Input, Quick
    /// Properties, and Selection Cycling. Apply gives them to the window at once, OK applies and closes, Cancel drops them;
    /// Options… opens Options on the Drafting tab while Drafting Settings stays open under it.
    /// </summary>
    public sealed partial class DraftingSettingsViewModel : ObservableObject
    {
        /// <summary>The tab of the snap grid.</summary>
        // not translated: the tab's identity, compared by its English
        public const string SnapAndGridTab = "Snap and Grid";

        /// <summary>The tab of polar tracking.</summary>
        // not translated: the tab's identity, compared by its English
        public const string PolarTrackingTab = "Polar Tracking";

        /// <summary>The tab of the object snaps.</summary>
        // not translated: the tab's identity, compared by its English
        public const string ObjectSnapTab = "Object Snap";

        /// <summary>The tab of dynamic input.</summary>
        // not translated: the tab's identity, compared by its English
        public const string DynamicInputTab = "Dynamic Input";

        /// <summary>The tab of quick properties.</summary>
        // not translated: the tab's identity, compared by its English
        public const string QuickPropertiesTab = "Quick Properties";

        /// <summary>The tab of selection cycling.</summary>
        // not translated: the tab's identity, compared by its English
        public const string SelectionCyclingTab = "Selection Cycling";

        private static readonly string[] Increments = { "90", "45", "30", "22.5", "18", "15", "10", "5" };

        private readonly MainViewModel _model;
        private string _tab;
        private bool _isSnapOn;
        private bool _isGridSnapOn;
        private bool _isGridOn;
        private bool _isPolarOn;
        private bool _isTrackingOn;
        private string _snapX;
        private string _snapY;
        private string _increment;
        private readonly string _shownIncrement;
        private readonly double _shownDegrees;
        private string _notice = string.Empty;

        internal DraftingSettingsViewModel(MainViewModel model, string tab)
        {
            _model = model;
            _tab = Tabs.FirstOrDefault(t => string.Equals(t, tab, StringComparison.OrdinalIgnoreCase)) ?? ObjectSnapTab;
            model.LastDraftingTab = _tab;
            Modes = MainViewModel
                .SnapModeTable.Select(i => new SnapModeRowViewModel(i.Kind, i.Mode, (model.SnapModes & i.Mode) != 0))
                .ToList();
            PluginSnaps = model
                .PluginSnapList.Select(i => new PluginSnapRowViewModel(
                    i.Snap,
                    i.PluginName,
                    model.IsPluginSnapOn(i.Snap)
                ))
                .ToList();
            _isSnapOn = model.Toggles.First(t => t.Name == "OSNAP").IsOn;
            _isGridSnapOn = model.Toggles.First(t => t.Name == "SNAP").IsOn;
            _isGridOn = model.Toggles.First(t => t.Name == "GRID").IsOn;
            _isPolarOn = model.Toggles.First(t => t.Name == "POLAR").IsOn;
            _isTrackingOn = model.Toggles.First(t => t.Name == "OTRACK").IsOn;
            _shownDegrees = model.Settings.PolarAngle;
            _increment = _shownIncrement = Text(_shownDegrees);
            SelectAllCommand = new DelegateCommand(_ => SetAll(true));
            ClearAllCommand = new DelegateCommand(_ => SetAll(false));
            OptionsCommand = new DelegateCommand(_ => OpenOptions());
            ApplyCommand = new DelegateCommand(_ => Apply());
            OkCommand = new DelegateCommand(_ => Ok());
            CancelCommand = new DelegateCommand(_ => CloseRequested?.Invoke(this, false));
            LoadPolar();
            LoadSnap();
            LoadDynamic();
            LoadQuickProperties();
            LoadCycling();
        }

        /// <summary>Raised when the dialog is to close: true after OK, false after Cancel.</summary>
        public event EventHandler<bool> CloseRequested;

        /// <summary>Raised when Options… is pressed; the dialog window opens Options over itself while staying open.</summary>
        public event EventHandler OptionsRequested;

        /// <summary>Gets the names of the tabs, in AutoCAD's order.</summary>
        public IReadOnlyList<string> Tabs { get; } =
            new[]
            {
                SnapAndGridTab,
                PolarTrackingTab,
                ObjectSnapTab,
                DynamicInputTab,
                QuickPropertiesTab,
                SelectionCyclingTab,
            };

        /// <summary>Gets the cursor-relative quadrants offered by the Quick Properties and Selection Cycling tabs.</summary>
        public IReadOnlyList<string> CursorQuadrants => Quadrants;

        // The settings' own names, each from a key so that the list shows it in the language; what is kept stays the name.
        private static readonly IReadOnlyList<string> Quadrants = GlobalSettings
            .CursorQuadrants.Select(Quadrant)
            .ToArray();

        private static string Quadrant(string name) =>
            name switch
            {
                "Top-Right" => CadTexts.Get("ui.drafting-settings.quadrant-top-right"),
                "Top-Left" => CadTexts.Get("ui.drafting-settings.quadrant-top-left"),
                "Bottom-Right" => CadTexts.Get("ui.drafting-settings.quadrant-bottom-right"),
                "Bottom-Left" => CadTexts.Get("ui.drafting-settings.quadrant-bottom-left"),
                _ => name,
            };

        /// <summary>Gets or sets the tab shown.</summary>
        public string Tab
        {
            get => _tab;
            set
            {
                if (Tabs.Contains(value) && Set(ref _tab, value))
                {
                    _model.LastDraftingTab = value;
                    Raise(nameof(IsSnapAndGridTab));
                    Raise(nameof(IsPolarTrackingTab));
                    Raise(nameof(IsObjectSnapTab));
                    Raise(nameof(IsDynamicInputTab));
                    Raise(nameof(IsQuickPropertiesTab));
                    Raise(nameof(IsSelectionCyclingTab));
                }
            }
        }

        /// <summary>Gets or sets whether Snap and Grid is shown; set true, it is.</summary>
        public bool IsSnapAndGridTab
        {
            get => _tab == SnapAndGridTab;
            set => Tab = value ? SnapAndGridTab : _tab;
        }

        /// <summary>Gets or sets whether Polar Tracking is shown; set true, it is.</summary>
        public bool IsPolarTrackingTab
        {
            get => _tab == PolarTrackingTab;
            set => Tab = value ? PolarTrackingTab : _tab;
        }

        /// <summary>Gets or sets whether Object Snap is shown; set true, it is.</summary>
        public bool IsObjectSnapTab
        {
            get => _tab == ObjectSnapTab;
            set => Tab = value ? ObjectSnapTab : _tab;
        }

        /// <summary>Gets or sets whether Dynamic Input is shown; set true, it is.</summary>
        public bool IsDynamicInputTab
        {
            get => _tab == DynamicInputTab;
            set => Tab = value ? DynamicInputTab : _tab;
        }

        /// <summary>Gets or sets whether Quick Properties is shown; set true, it is.</summary>
        public bool IsQuickPropertiesTab
        {
            get => _tab == QuickPropertiesTab;
            set => Tab = value ? QuickPropertiesTab : _tab;
        }

        /// <summary>Gets or sets whether Selection Cycling is shown; set true, it is.</summary>
        public bool IsSelectionCyclingTab
        {
            get => _tab == SelectionCyclingTab;
            set => Tab = value ? SelectionCyclingTab : _tab;
        }

        /// <summary>Gets the fourteen object snaps, in the order of AutoCAD's tab: Endpoint to Extension, then Insertion to Parallel.</summary>
        public IReadOnlyList<SnapModeRowViewModel> Modes { get; }

        /// <summary>Gets the snaps the plugins loaded add, in the order they were loaded, shown under the fourteen as the "Plugin snaps" group.</summary>
        public IReadOnlyList<PluginSnapRowViewModel> PluginSnaps { get; }

        /// <summary>Gets whether a plugin loaded adds a snap: the "Plugin snaps" group is shown only then.</summary>
        public bool HasPluginSnaps => PluginSnaps.Count > 0;

        /// <summary>Gets or sets "Object Snap On (F3)": the status bar's OSNAP.</summary>
        public bool IsSnapOn
        {
            get => _isSnapOn;
            set => Set(ref _isSnapOn, value);
        }

        /// <summary>Gets or sets "Snap On (F9)": the status bar's SNAP.</summary>
        public bool IsGridSnapOn
        {
            get => _isGridSnapOn;
            set => Set(ref _isGridSnapOn, value);
        }

        /// <summary>Gets or sets "Grid On (F7)": the status bar's GRID.</summary>
        public bool IsGridOn
        {
            get => _isGridOn;
            set => Set(ref _isGridOn, value);
        }

        /// <summary>Gets or sets "Polar Tracking On (F10)": the status bar's POLAR.</summary>
        public bool IsPolarOn
        {
            get => _isPolarOn;
            set => Set(ref _isPolarOn, value);
        }

        /// <summary>Gets or sets "Object Snap Tracking On (F11)": the status bar's OTRACK.</summary>
        public bool IsTrackingOn
        {
            get => _isTrackingOn;
            set => Set(ref _isTrackingOn, value);
        }

        /// <summary>Gets or sets the snap X spacing, as typed; while Equal X and Y spacing is ticked, the Y spacing follows it.</summary>
        public string SnapX
        {
            get => _snapX;
            set
            {
                if (Set(ref _snapX, value ?? string.Empty))
                {
                    ClearFault(SnapXBox);

                    if (_isEqualSpacing && CanEqualSpacing)
                    {
                        SnapY = _snapX;
                    }
                }
            }
        }

        /// <summary>
        /// Gets or sets the snap Y spacing, as typed; while Equal X and Y spacing is ticked, the X spacing follows it. With the
        /// isometric snap it is the full vertical spacing, twice what the drawing holds.
        /// </summary>
        public string SnapY
        {
            get => _snapY;
            set
            {
                if (Set(ref _snapY, value ?? string.Empty))
                {
                    ClearFault(SnapYBox);

                    if (_isEqualSpacing && CanEqualSpacing)
                    {
                        SnapX = _snapY;
                    }
                }
            }
        }

        /// <summary>Gets the increment angles offered, in degrees, as AutoCAD's list: 90, 45, 30, 22.5, 18, 15, 10, 5.</summary>
        public IReadOnlyList<string> IncrementAngles => Increments;

        /// <summary>Gets or sets the polar increment angle in degrees, as typed or chosen.</summary>
        public string IncrementAngle
        {
            get => _increment;
            set => Set(ref _increment, value ?? string.Empty);
        }

        /// <summary>Gets a line at the foot: why Apply or OK did not take the settings; empty when they did.</summary>
        public string Notice
        {
            get => _notice;
            private set => Set(ref _notice, value ?? string.Empty);
        }

        /// <summary>Gets the command of Select All: every snap built ticked.</summary>
        public ICommand SelectAllCommand { get; }

        /// <summary>Gets the command of Clear All: every snap off.</summary>
        public ICommand ClearAllCommand { get; }

        /// <summary>Gets the command of Options…: opens Options on the Drafting tab while Drafting Settings stays open.</summary>
        public ICommand OptionsCommand { get; }

        /// <summary>Gets the command of Apply.</summary>
        public ICommand ApplyCommand { get; }

        /// <summary>Gets the command of OK.</summary>
        public ICommand OkCommand { get; }

        /// <summary>Gets the command of Cancel.</summary>
        public ICommand CancelCommand { get; }

        /// <summary>
        /// Gives the window the settings at once: the snaps ticked (<see cref="MainViewModel.SnapModes"/>), OSNAP, SNAP, GRID,
        /// POLAR and OTRACK, the values of Snap and Grid changed and the polar increment.
        /// </summary>
        /// <returns>Whether they were taken: false where a box of Snap and Grid or the increment is refused, said in <see cref="Notice"/>.</returns>
        public bool Apply()
        {
            if (!CheckSnap(out SnapValues snap))
            {
                return false;
            }

            // The box still as it was shown stands for the angle itself, which the box shows to four places only.
            double degrees = _shownDegrees;

            bool untouched = _increment == _shownIncrement && degrees > 0.0 && degrees <= 360.0;

            if (!untouched && (!Positive(_increment, out degrees) || degrees > 360.0))
            {
                Notice = CadTexts.Get("ui.drafting-settings.the-increment-angle-must-be-a");
                return false;
            }

            if (!CheckPolar())
            {
                return false;
            }

            if (!CheckQuickProperties(out QuickPropertiesValues quickProperties))
            {
                return false;
            }

            if (!CheckCycling(out CyclingValues cycling))
            {
                return false;
            }

            FaultyBox = string.Empty;
            CadSnapModes modes = Modes.Where(r => r.IsChecked).Aggregate(CadSnapModes.None, (all, r) => all | r.Mode);

            // The snap and grid it changes are one undo step, DSETTINGS, as one command's are.
            _model.RunAsOneStep("DSETTINGS", () =>
            {
                _model.SnapModes = modes;
                _model.SetPluginSnaps(
                    PluginSnaps.Select(r => new KeyValuePair<CadCustomSnap, bool>(r.Snap, r.IsChecked))
                );
                _model.SetToggle(_model.Toggles.First(t => t.Name == "OSNAP"), _isSnapOn);
                _model.SetToggle(_model.Toggles.First(t => t.Name == "SNAP"), _isGridSnapOn);
                _model.SetToggle(_model.Toggles.First(t => t.Name == "GRID"), _isGridOn);
                _model.SetToggle(_model.Toggles.First(t => t.Name == "POLAR"), _isPolarOn);
                _model.SetToggle(_model.Toggles.First(t => t.Name == "OTRACK"), _isTrackingOn);
                _model.KeepAutosnap(_model.Toggles.First(t => t.Name == "OTRACK"));
                ApplySnap(snap);
                _model.SetPolarAngle(degrees);
                ApplyPolar();
                ApplyDynamic();
                ApplyQuickProperties(quickProperties);
                ApplyCycling(cycling);
            });
            Notice = string.Empty;
            return true;
        }

        /// <summary>Creates an Options view model opened on Canvas and cursor, which is the Drafting tab, used by Options… in the dialog window.</summary>
        // not translated: the name of Options' group, found by its English
        internal GlobalSettingsViewModel CreateOptions() => _model.CreateGlobalSettings("Canvas and cursor");

        private void OpenOptions()
        {
            if (OptionsRequested != null)
            {
                OptionsRequested(this, EventArgs.Empty);
            }
            else
            {
                // not translated: the name of Options' group, found by its English
                _model.RequestSettings("Canvas and cursor");
            }
        }

        /// <summary>Applies the settings and closes.</summary>
        /// <returns>Whether they were applied.</returns>
        public bool Ok()
        {
            if (!Apply())
            {
                return false;
            }

            CloseRequested?.Invoke(this, true);
            return true;
        }

        private void SetAll(bool on)
        {
            foreach (SnapModeRowViewModel row in Modes)
            {
                row.IsChecked = on;
            }

            foreach (PluginSnapRowViewModel row in PluginSnaps)
            {
                row.IsChecked = on;
            }
        }

        private static bool Positive(string text, out double value) =>
            double.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && value > 0.0
            && !double.IsInfinity(value);

        private static bool WholeInRange(string text, int min, int max, out int value) =>
            int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
            && value >= min
            && value <= max;

        private static string Text(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
