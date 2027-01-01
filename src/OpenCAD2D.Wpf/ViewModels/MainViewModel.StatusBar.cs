using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The status bar controls and menus (U7 M3 and M4, D-D6..D-D13): toggle menus (GRID, SNAP, POLAR, ISODRAFT, OTRACK,
    /// DYN, LWT, SC), annotation visibility and AutoScale toggles, the workspace gear, Isolate Objects menu and indicator, Clean Screen button,
    /// Customization menu (≡) backed by <see cref="GlobalSettings.StatusBarItems"/>, and narrow-width hiding order.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>AutoCAD 2021's eight polar increment angles on the POLAR status menu, in order.</summary>
        private static readonly double[] PolarMenuAngles = { 90.0, 45.0, 30.0, 22.5, 18.0, 15.0, 10.0, 5.0 };

        /// <summary>
        /// The 21 checkable rows of the status bar Customization (≡) menu in spec order (D-D11).
        /// </summary>
        public static readonly IReadOnlyList<string> StatusBarCustomizationItems = new[]
        {
            CadTexts.Get("ui.main.coordinates"),
            CadTexts.Get("ui.main.model-space"),
            CadTexts.Get("ui.main.grid"),
            CadTexts.Get("ui.main.snap-mode"),
            CadTexts.Get("ui.main.dynamic-input"),
            CadTexts.Get("ui.main.ortho-mode"),
            CadTexts.Get("ui.main.polar-tracking"),
            CadTexts.Get("ui.main.isometric-drafting"),
            CadTexts.Get("ui.main.object-snap-tracking"),
            CadTexts.Get("ui.main.2d-object-snap"),
            "LineWeight",
            CadTexts.Get("ui.main.transparency-2"),
            CadTexts.Get("ui.main.selection-cycling"),
            CadTexts.Get("ui.main.annotation-visibility"),
            "AutoScale",
            CadTexts.Get("ui.main.annotation-scale"),
            CadTexts.Get("ui.main.workspace-switching"),
            CadTexts.Get("ui.main.quick-properties"),
            CadTexts.Get("ui.main.lock"),
            CadTexts.Get("ui.main.isolate-objects"),
            CadTexts.Get("ui.main.clean-screen"),
        };

        /// <summary>
        /// Hide order when the status bar is too narrow for UI-04's least tab set (D-D13), right to left. Never hides the
        /// drafting toggles.
        /// </summary>
        internal static readonly IReadOnlyList<string> StatusBarAutoHideOrder = new[]
        {
            CadTexts.Get("ui.main.transparency-2"),
            CadTexts.Get("ui.main.clean-screen"),
            "AutoScale",
            CadTexts.Get("ui.main.annotation-visibility"),
            CadTexts.Get("ui.main.isolate-objects"),
            CadTexts.Get("ui.main.workspace-switching"),
            "LineWeight",
        };

        private readonly HashSet<string> _autoHiddenStatusItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private ICommand _toggleCleanScreenCommand;

        /// <summary>
        /// Gets or sets whether all annotative objects are shown regardless of CANNOSCALE (ANNOALLVISIBLE 1/0). Setting it
        /// writes ANNOALLVISIBLE in the current drawing as an undoable edit and regenerates the view.
        /// </summary>
        public bool IsAnnotationVisibilityOn
        {
            get => _current != null && CadLayouts.AnnoAllVisibleOf(_current.Document, _current.Document.CurrentSpace);
            set
            {
                if (_current?.Document == null)
                {
                    return;
                }

                CadDocument document = _current.Document;
                CadSpace space = document.CurrentSpace;
                bool current = CadLayouts.AnnoAllVisibleOf(document, space);

                if (current == value)
                {
                    return;
                }

                string before = current ? "1" : "0";
                string after = value ? "1" : "0";
                document.TellingVariables(() =>
                    document.ApplyEdit(
                        "ANNOALLVISIBLE",
                        new[]
                        {
                            new CadEditRecord(CadEditRecordKind.SettingChanged, null, "ANNOALLVISIBLE", before, after),
                        },
                        s => CadLayouts.SetAnnoAllVisible(s.Document, space, value)
                    )
                );
                Raise(nameof(IsAnnotationVisibilityOn));
            }
        }

        /// <summary>
        /// Gets or sets whether AutoScale automatically adds the new CANNOSCALE to annotative objects (ANNOAUTOSCALE sign:
        /// positive is on, negative is off; 0 flips to 4).
        /// </summary>
        public bool IsAutoScaleOn
        {
            get => (_current?.Document.AnnoAutoScale ?? -4) > 0;
            set
            {
                if (_current?.Document == null)
                {
                    return;
                }

                CadDocument document = _current.Document;
                int current = document.AnnoAutoScale;

                if ((current > 0) == value)
                {
                    return;
                }

                int magnitude = current == 0 ? 4 : Math.Abs(current);
                document.TellingVariables(() =>
                {
                    document.AnnoAutoScale = value ? magnitude : -magnitude;
                });
                Raise(nameof(IsAutoScaleOn));
            }
        }

        /// <summary>Gets whether any objects are currently isolated or hidden by ISOLATEOBJECTS or HIDEOBJECTS (red bulb on the status bar).</summary>
        public bool IsObjectsIsolated => _current != null && _current.Document.IsolationHidden.Count > 0;

        /// <summary>Gets the command for the status bar's Clean Screen button (CLEANSCREENON / CLEANSCREENOFF, Ctrl+0).</summary>
        public ICommand ToggleCleanScreenCommand =>
            _toggleCleanScreenCommand ?? (_toggleCleanScreenCommand = new DelegateCommand(_ => ToggleCleanScreen()));

        /// <summary>Gets whether Coordinates is shown on the status bar.</summary>
        public bool IsCoordinatesStatusShown =>
            HasDocument && IsStatusBarItemVisible(CadTexts.Get("ui.main.coordinates"));

        /// <summary>Gets whether MODEL/PAPER is shown on the status bar.</summary>
        public bool IsSpaceButtonStatusShown =>
            HasDocument && IsStatusBarItemVisible(CadTexts.Get("ui.main.model-space"));

        /// <summary>Gets whether the Annotation Visibility icon button is shown on the status bar (only where the scale is).</summary>
        public bool IsAnnotationVisibilityStatusShown =>
            HasStatusScale && IsStatusBarItemVisible(CadTexts.Get("ui.main.annotation-visibility"));

        /// <summary>Gets whether the AutoScale icon button is shown on the status bar (only where the scale is).</summary>
        public bool IsAutoScaleStatusShown => HasStatusScale && IsStatusBarItemVisible("AutoScale");

        /// <summary>Gets whether the annotation/viewport scale button is shown on the status bar.</summary>
        public bool IsScaleStatusShown =>
            HasStatusScale && IsStatusBarItemVisible(CadTexts.Get("ui.main.annotation-scale"));

        /// <summary>Gets whether the vertical divider before the annotation controls is shown.</summary>
        public bool IsAnnotationDividerShown =>
            IsAnnotationVisibilityStatusShown || IsAutoScaleStatusShown || IsScaleStatusShown;

        /// <summary>Gets whether the Isolate Objects icon button is shown on the status bar.</summary>
        public bool IsIsolateStatusShown =>
            HasDocument && IsStatusBarItemVisible(CadTexts.Get("ui.main.isolate-objects"));

        /// <summary>Gets whether the viewport Lock padlock button is shown on the status bar.</summary>
        public bool IsLockStatusShown => HasViewportScale && IsStatusBarItemVisible(CadTexts.Get("ui.main.lock"));

        /// <summary>Gets whether the Clean Screen icon button is shown on the status bar.</summary>
        public bool IsCleanScreenStatusShown =>
            HasDocument && IsStatusBarItemVisible(CadTexts.Get("ui.main.clean-screen"));

        /// <summary>Gets whether the vertical divider before Isolate/Lock/Clean Screen is shown.</summary>
        public bool IsRightDividerShown =>
            IsWorkspaceStatusShown || IsIsolateStatusShown || IsLockStatusShown || IsCleanScreenStatusShown;

        /// <summary>Gets the right-click menu of GRID: Grid Settings… opening Drafting Settings on Snap and Grid transparently.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> GridMenu() =>
            new[]
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.main.grid-settings"), () =>
                    RequestDraftingSettings(DraftingSettingsViewModel.SnapAndGridTab)
                ),
            };

        /// <summary>
        /// Gets the arrow and right-click menu of SNAP: Polar Snap / Grid Snap radio on SNAPTYPE (1/0), separator, and
        /// Snap Settings… opening Drafting Settings on Snap and Grid transparently.
        /// </summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> SnapMenu() =>
            new[]
            {
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.polar-snap"),
                    () => PickSnapType(true),
                    isChecked: _settings.PolarSnap
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.grid-snap"),
                    () => PickSnapType(false),
                    isChecked: !_settings.PolarSnap
                ),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.snap-settings"), () =>
                    RequestDraftingSettings(DraftingSettingsViewModel.SnapAndGridTab)
                ),
            };

        /// <summary>
        /// Gets the arrow and right-click menu of POLAR: AutoCAD's eight increment angles (90 down to 5) with the current
        /// POLARANG ticked (or POLARANG added as a ninth ticked item before the separator when custom), separator, and
        /// Tracking Settings… opening Drafting Settings on Polar Tracking transparently.
        /// </summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> PolarMenu()
        {
            double current = _settings.PolarAngle;
            var items = new List<CadMenuItemViewModel>(PolarMenuAngles.Length + 3);
            bool matched = false;

            foreach (double angle in PolarMenuAngles)
            {
                bool ticked = Math.Abs(current - angle) < 1e-6;

                if (ticked)
                {
                    matched = true;
                }

                string label = FormatPolarAngle(angle);
                double chosen = angle;
                items.Add(new CadMenuItemViewModel(label, () => PickPolarAngle(chosen, label), isChecked: ticked));
            }

            if (!matched)
            {
                string customLabel = FormatPolarAngle(current);
                double chosen = current;
                items.Add(
                    new CadMenuItemViewModel(customLabel, () => PickPolarAngle(chosen, customLabel), isChecked: true)
                );
            }

            items.Add(CadMenuItemViewModel.Separator());
            items.Add(
                new CadMenuItemViewModel(CadTexts.Get("ui.main.tracking-settings"), () =>
                    RequestDraftingSettings(DraftingSettingsViewModel.PolarTrackingTab)
                )
            );
            return items;
        }

        /// <summary>
        /// Gets the arrow and right-click menu of ISODRAFT: Isoplane Left (0), Isoplane Top (1), Isoplane Right (2) ticked
        /// by SNAPISOPAIR; picking one sets SNAPISOPAIR and turns SNAPSTYL on (1).
        /// </summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> IsoDraftMenu()
        {
            int pair = Layout.Isoplane;
            return new[]
            {
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.isoplane-left"),
                    () => PickIsoplane(0),
                    isChecked: pair == 0
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.isoplane-top"),
                    () => PickIsoplane(1),
                    isChecked: pair == 1
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.isoplane-right"),
                    () => PickIsoplane(2),
                    isChecked: pair == 2
                ),
            };
        }

        /// <summary>Gets the right-click menu of OTRACK: Object Snap Tracking Settings… opening Drafting Settings on Polar Tracking transparently.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> OtrackMenu() =>
            new[]
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.main.object-snap-tracking-settings"), () =>
                    RequestDraftingSettings(DraftingSettingsViewModel.PolarTrackingTab)
                ),
            };

        /// <summary>Gets the right-click menu of DYN: Dynamic Input Settings… opening Drafting Settings on Dynamic Input transparently.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> DynMenu() =>
            new[]
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.main.dynamic-input-settings"), () =>
                    RequestDraftingSettings(DraftingSettingsViewModel.DynamicInputTab)
                ),
            };

        /// <summary>Gets the right-click menu of LWT: Lineweight Settings… opening LWEIGHT.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> LineWeightMenu() =>
            new[] { new CadMenuItemViewModel(CadTexts.Get("ui.main.lineweight-settings"), () =>
                {
                    if (_current != null && ShowLineweightSettings != null)
                    {
                        ShowLineweights();
                    }
                    else
                    {
                        StartCommand("LWEIGHT");
                    }
                }) };

        /// <summary>Gets the right-click menu of SC: Selection Cycling Settings… opening Drafting Settings on Selection Cycling transparently.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> SelectionCyclingMenu() =>
            new[]
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.main.selection-cycling-settings"), () =>
                    RequestDraftingSettings(DraftingSettingsViewModel.SelectionCyclingTab)
                ),
            };

        /// <summary>Gets the menu of the status bar's Isolate Objects button: Isolate Objects, Hide Objects, End Object Isolation.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> IsolateObjectsMenu() =>
            new[]
            {
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.isolate-objects"),
                    () => StartCommand("ISOLATEOBJECTS"),
                    HasCommand("ISOLATEOBJECTS")
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.hide-objects"),
                    () => StartCommand("HIDEOBJECTS"),
                    HasCommand("HIDEOBJECTS")
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.end-object-isolation"),
                    () => StartCommand("UNISOLATEOBJECTS"),
                    HasCommand("UNISOLATEOBJECTS")
                ),
            };

        /// <summary>
        /// Gets the checkable Customization (≡) menu of the status bar (D-D11): every item stays open on click, toggles its
        /// presence in <see cref="GlobalSettings.StatusBarItems"/>, and marks items temporarily hidden by narrow width as
        /// "no room" (D-D13).
        /// </summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> StatusBarCustomizationMenu()
        {
            var items = new List<CadMenuItemViewModel>(StatusBarCustomizationItems.Count);

            foreach (string name in StatusBarCustomizationItems)
            {
                string chosen = name;
                bool shown = IsStatusBarItemUserShown(chosen);
                string note = _autoHiddenStatusItems.Contains(chosen) ? CadTexts.Get("ui.main.no-room") : string.Empty;
                items.Add(
                    new CadMenuItemViewModel(
                        chosen,
                        () => ToggleStatusBarItem(chosen),
                        true,
                        null,
                        shown,
                        shortcut: note
                    )
                    {
                        StaysOpenOnClick = true,
                    }
                );
            }

            return items;
        }

        /// <summary>Gets the menu of a named status bar toggle, or null when that toggle has no menu (such as ORTHO or QP).</summary>
        /// <param name="name">The toggle's name, as GRID, SNAP, POLAR, ISODRAFT, OTRACK, OSNAP, DYN, LWT or SC.</param>
        /// <returns>The menu items, or null.</returns>
        public IReadOnlyList<CadMenuItemViewModel> StatusToggleMenu(string name)
        {
            switch (name)
            {
                case "GRID":
                    return GridMenu();
                case "SNAP":
                    return SnapMenu();
                case "POLAR":
                    return PolarMenu();
                case "ISODRAFT":
                    return IsoDraftMenu();
                case "OTRACK":
                    return OtrackMenu();
                case "OSNAP":
                    return OsnapMenu();
                case "DYN":
                    return DynMenu();
                case "LWT":
                    return LineWeightMenu();
                case "SC":
                    return SelectionCyclingMenu();
                default:
                    return null;
            }
        }

        /// <summary>Whether the user has not hidden <paramref name="customizationName"/> in Customization.</summary>
        internal bool IsStatusBarItemUserShown(string customizationName)
        {
            string listed = ListedAs(customizationName);
            bool isListed = _settings.StatusBarItems.Any(s =>
                string.Equals(s, listed, StringComparison.OrdinalIgnoreCase)
            );

            // Listed with a plus, it is shown; listed by its name, hidden.
            return isListed == (listed != customizationName);
        }

        // Transparency came to the bar hidden: a list saved before it names nothing, so it is listed once it is asked for.
        private static string ListedAs(string customizationName) =>
            customizationName == "Transparency" ? "+Transparency" : customizationName;

        /// <summary>Whether <paramref name="customizationName"/> is currently shown (enabled by Customization and not auto-hidden for room).</summary>
        internal bool IsStatusBarItemVisible(string customizationName) =>
            IsStatusBarItemUserShown(customizationName) && !_autoHiddenStatusItems.Contains(customizationName);

        /// <summary>Whether <paramref name="customizationName"/> is temporarily hidden because the status bar is too narrow (D-D13).</summary>
        internal bool IsStatusBarItemAutoHidden(string customizationName) =>
            _autoHiddenStatusItems.Contains(customizationName);

        /// <summary>Updates the set of status bar items hidden for lack of horizontal room without altering saved settings (D-D13).</summary>
        internal bool SetAutoHiddenStatusItems(IEnumerable<string> names)
        {
            var next = new HashSet<string>(names ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            if (next.SetEquals(_autoHiddenStatusItems))
            {
                return false;
            }

            _autoHiddenStatusItems.Clear();

            foreach (string name in next)
            {
                _autoHiddenStatusItems.Add(name);
            }

            SyncStatusBarVisibility();
            return true;
        }

        /// <summary>Toggles a status bar item in <see cref="GlobalSettings.StatusBarItems"/> and persists the change.</summary>
        private void ToggleStatusBarItem(string customizationName)
        {
            string listed = ListedAs(customizationName);
            ChangeSettings(
                s =>
                {
                    var hidden = new List<string>(s.StatusBarItems);
                    int index = hidden.FindIndex(n => string.Equals(n, listed, StringComparison.OrdinalIgnoreCase));

                    if (index >= 0)
                    {
                        hidden.RemoveAt(index);
                    }
                    else
                    {
                        hidden.Add(listed);
                    }

                    s.StatusBarItems = hidden;
                },
                // not translated: the reason a log of the settings gives
                "status bar customization changed"
            );
            SyncStatusBarVisibility();
            Raise(nameof(Settings));
            NoteArrangementChanged();
        }

        /// <summary>Applies Customization and auto-hide visibility to every status toggle and icon control.</summary>
        internal void SyncStatusBarVisibility()
        {
            foreach (StatusToggleViewModel toggle in Toggles)
            {
                string key = CustomizationNameOfToggle(toggle.Name);

                if (key != null)
                {
                    toggle.IsShown = IsStatusBarItemVisible(key);
                }
            }

            RaiseStatusBarVisibility();
        }

        /// <summary>Raises visibility properties for all non-toggle status bar controls.</summary>
        internal void RaiseStatusBarVisibility()
        {
            Raise(nameof(IsCoordinatesStatusShown));
            Raise(nameof(IsSpaceButtonStatusShown));
            Raise(nameof(IsAnnotationVisibilityStatusShown));
            Raise(nameof(IsAutoScaleStatusShown));
            Raise(nameof(IsScaleStatusShown));
            Raise(nameof(IsWorkspaceStatusShown));
            Raise(nameof(IsAnnotationDividerShown));
            Raise(nameof(IsIsolateStatusShown));
            Raise(nameof(IsLockStatusShown));
            Raise(nameof(IsCleanScreenStatusShown));
            Raise(nameof(IsRightDividerShown));
        }

        /// <summary>Synchronises status bar toggle states and icon indicators from the current drawing and session variables.</summary>
        internal void SyncStatusBarControls()
        {
            StatusToggleViewModel iso = FindToggle("ISODRAFT");

            if (iso != null)
            {
                SetToggle(iso, Layout.Isometric);
            }

            StatusToggleViewModel lwt = FindToggle("LWT");

            if (lwt != null)
            {
                SetToggle(lwt, ShowLineWeights);
            }

            StatusToggleViewModel qp = FindToggle("QP");

            if (qp != null)
            {
                SetToggle(qp, _quickPropertiesMode > 0);
            }

            StatusToggleViewModel tpy = FindToggle("TPY");

            if (tpy != null)
            {
                SetToggle(tpy, _settings.TransparencyDisplay);
            }

            StatusToggleViewModel sc = FindToggle("SC");

            if (sc != null)
            {
                SetToggle(sc, (_current?.Document.SelectionCycling ?? 2) > 0);
            }

            Raise(nameof(IsAnnotationVisibilityOn));
            Raise(nameof(IsAutoScaleOn));
            Raise(nameof(IsObjectsIsolated));
        }

        /// <summary>Maps a <see cref="StatusToggleViewModel.Name"/> to its row name in <see cref="StatusBarCustomizationItems"/>.</summary>
        internal static string CustomizationNameOfToggle(string toggleName)
        {
            switch (toggleName)
            {
                case "GRID":
                    return CadTexts.Get("ui.main.grid");
                case "SNAP":
                    return CadTexts.Get("ui.main.snap-mode");
                case "ORTHO":
                    return CadTexts.Get("ui.main.ortho-mode");
                case "POLAR":
                    return CadTexts.Get("ui.main.polar-tracking");
                case "ISODRAFT":
                    return CadTexts.Get("ui.main.isometric-drafting");
                case "OTRACK":
                    return CadTexts.Get("ui.main.object-snap-tracking");
                case "OSNAP":
                    return CadTexts.Get("ui.main.2d-object-snap");
                case "DYN":
                    return CadTexts.Get("ui.main.dynamic-input");
                case "LWT":
                    return "LineWeight";
                case "TPY":
                    return CadTexts.Get("ui.main.transparency-2");
                case "QP":
                    return CadTexts.Get("ui.main.quick-properties");
                case "SC":
                    return CadTexts.Get("ui.main.selection-cycling");
                default:
                    return null;
            }
        }

        /// <summary>Applies a user click on the new text status toggles (ISODRAFT, LWT, QP, SC) to their backing variables.</summary>
        private void HandleExtraStatusToggle(StatusToggleViewModel toggle)
        {
            switch (toggle.Name)
            {
                case "ISODRAFT":
                    SetIsometricSnap(toggle.IsOn);
                    break;
                case "LWT":
                    SetLineWeightDisplay(toggle.IsOn);
                    break;
                case "TPY":
                    if (_settings.TransparencyDisplay != toggle.IsOn)
                    {
                        ChangeSettings(s => s.TransparencyDisplay = toggle.IsOn);
                    }

                    break;
                case "QP":
                    int mag = _quickPropertiesMode == 0 ? 1 : Math.Abs(_quickPropertiesMode);
                    QuickPropertiesMode = toggle.IsOn ? mag : -mag;
                    KeepQuickPropertiesMode();
                    Say(toggle.IsOn ? "<Quick Properties panel on>" : "<Quick Properties panel off>");
                    break;
                case "SC":
                    if (_current != null && (_current.Document.SelectionCycling > 0) != toggle.IsOn)
                    {
                        _current.Session.ToggleSelectionCycling();
                        SyncHistory();
                    }

                    break;
            }
        }

        private void PickSnapType(bool polar)
        {
            SetPolarSnap(polar);
            Say("SNAPTYPE " + (polar ? "1" : "0"));
        }

        private void PickPolarAngle(double degrees, string label)
        {
            SetPolarAngle(degrees);
            Say("POLARANG " + label);
            StatusToggleViewModel polar = FindToggle("POLAR");

            if (polar != null)
            {
                if (!polar.IsOn)
                {
                    polar.IsOn = true;
                }
                else
                {
                    TurnOffOtherOfOrthoAndPolar(polar);
                }
            }
        }

        private void PickIsoplane(int pair)
        {
            bool wasIsometric = Layout.Isometric;
            RunAsOneStep("SNAPISOPAIR", () =>
            {
                ChangeDrafting(
                    "SNAPISOPAIR",
                    s => s.Isoplane = pair,
                    a => a.SnapPair = pair,
                    v => v.SnapIsoPair = pair
                );
                Say("SNAPISOPAIR " + pair.ToString(CultureInfo.InvariantCulture));

                if (!wasIsometric)
                {
                    SetIsometricSnap(true);
                    Say("SNAPSTYL 1");
                }
            });
        }

        private static string FormatPolarAngle(double degrees) =>
            degrees.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
