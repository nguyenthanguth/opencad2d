using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The menus of the status bar toggles (U7 M3, D-D6..D-D9): GRID, SNAP, POLAR, ISODRAFT, OTRACK and DYN alongside
    /// <see cref="OsnapMenu"/>. Settings items open Drafting Settings transparently (leaving any running command intact);
    /// every pick writes its system variable line on the command line as typing does.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>The tab name of Drafting Settings' Dynamic Input tab (added in uic2f; opens on the first tab until merged).</summary>
        internal const string DynamicInputDraftingTab = "Dynamic Input";

        /// <summary>AutoCAD 2021's eight polar increment angles on the POLAR status menu, in order.</summary>
        private static readonly double[] PolarMenuAngles = { 90.0, 45.0, 30.0, 22.5, 18.0, 15.0, 10.0, 5.0 };

        /// <summary>Gets the right-click menu of GRID: Grid Settings… opening Drafting Settings on Snap and Grid transparently.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> GridMenu() =>
            new[]
            {
                new CadMenuItemViewModel("Grid Settings\u2026", () =>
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
                new CadMenuItemViewModel("Polar Snap", () => PickSnapType(true), isChecked: _settings.PolarSnap),
                new CadMenuItemViewModel("Grid Snap", () => PickSnapType(false), isChecked: !_settings.PolarSnap),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel("Snap Settings\u2026", () =>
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
                new CadMenuItemViewModel("Tracking Settings\u2026", () =>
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
                new CadMenuItemViewModel("Isoplane Left", () => PickIsoplane(0), isChecked: pair == 0),
                new CadMenuItemViewModel("Isoplane Top", () => PickIsoplane(1), isChecked: pair == 1),
                new CadMenuItemViewModel("Isoplane Right", () => PickIsoplane(2), isChecked: pair == 2),
            };
        }

        /// <summary>Gets the right-click menu of OTRACK: Object Snap Tracking Settings… opening Drafting Settings on Polar Tracking transparently.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> OtrackMenu() =>
            new[]
            {
                new CadMenuItemViewModel("Object Snap Tracking Settings\u2026", () =>
                    RequestDraftingSettings(DraftingSettingsViewModel.PolarTrackingTab)
                ),
            };

        /// <summary>Gets the right-click menu of DYN: Dynamic Input Settings… opening Drafting Settings on Dynamic Input transparently.</summary>
        /// <returns>The menu items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> DynMenu() =>
            new[]
            {
                new CadMenuItemViewModel("Dynamic Input Settings\u2026", () =>
                    RequestDraftingSettings(DynamicInputDraftingTab)
                ),
            };

        /// <summary>Gets the menu of a named status bar toggle, or null when that toggle has no menu (such as ORTHO).</summary>
        /// <param name="name">The toggle's name, as GRID, SNAP, POLAR, ISODRAFT, OTRACK, OSNAP or DYN.</param>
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
                default:
                    return null;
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
            ChangeDrafting("SNAPISOPAIR", s => s.Isoplane = pair, a => a.SnapPair = pair, v => v.SnapIsoPair = pair);
            Say("SNAPISOPAIR " + pair.ToString(CultureInfo.InvariantCulture));

            if (!wasIsometric)
            {
                SetIsometricSnap(true);
                Say("SNAPSTYL 1");
            }
        }

        private static string FormatPolarAngle(double degrees) =>
            degrees.ToString("0.####", CultureInfo.InvariantCulture);
    }
}
