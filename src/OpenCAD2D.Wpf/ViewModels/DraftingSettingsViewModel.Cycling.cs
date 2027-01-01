using System;
using System.Globalization;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Selection Cycling tab of Drafting Settings: Allow selection cycling (SELECTIONCYCLING sign), Display selection
    /// cycling list box (SELECTIONCYCLING ±2 vs ±1), Cursor-dependent (quadrant and 0–400 px distance) or Static, and Show
    /// title bar.
    /// </summary>
    public sealed partial class DraftingSettingsViewModel
    {
        /// <summary>The name <see cref="FaultyBox"/> gives Selection Cycling Distance in pixels.</summary>
        public const string SelectionCyclingDistanceBox = "SelectionCyclingDistance";

        private bool _isSelectionCyclingOn;
        private bool _isSelectionCyclingListBox;
        private bool _isSelectionCyclingStatic;
        private string _selectionCyclingQuadrant;
        private string _selectionCyclingDistance;
        private bool _isSelectionCyclingTitleBar;

        private bool _loadedScOn;
        private bool _loadedScListBox;
        private bool _loadedScStatic;
        private string _loadedScQuadrant;
        private int _loadedScDistance;
        private bool _loadedScTitleBar;

        /// <summary>Gets or sets "Allow selection cycling" (SELECTIONCYCLING sign).</summary>
        public bool IsSelectionCyclingOn
        {
            get => _isSelectionCyclingOn;
            set => Set(ref _isSelectionCyclingOn, value);
        }

        /// <summary>Gets or sets "Display selection cycling list box" (SELECTIONCYCLING ±2 when on, ±1 when off).</summary>
        public bool IsSelectionCyclingListBox
        {
            get => _isSelectionCyclingListBox;
            set => Set(ref _isSelectionCyclingListBox, value);
        }

        /// <summary>Gets or sets "Cursor-dependent", the other choice of <see cref="IsSelectionCyclingStatic"/>.</summary>
        public bool IsSelectionCyclingCursorDependent
        {
            get => !_isSelectionCyclingStatic;
            set => IsSelectionCyclingStatic = !value;
        }

        /// <summary>Gets or sets "Static" (<see cref="GlobalSettings.SelectionCyclingStatic"/>).</summary>
        public bool IsSelectionCyclingStatic
        {
            get => _isSelectionCyclingStatic;
            set
            {
                if (Set(ref _isSelectionCyclingStatic, value))
                {
                    Raise(nameof(IsSelectionCyclingCursorDependent));
                }
            }
        }

        /// <summary>Gets or sets the Selection Cycling cursor-dependent quadrant (<see cref="GlobalSettings.SelectionCyclingQuadrant"/>).</summary>
        public string SelectionCyclingQuadrant
        {
            get => Quadrant(_selectionCyclingQuadrant);
            set => Set(ref _selectionCyclingQuadrant, value ?? GlobalSettings.CursorQuadrants[0]);
        }

        /// <summary>Gets or sets the Selection Cycling distance in pixels, as typed (0 to 400).</summary>
        public string SelectionCyclingDistance
        {
            get => _selectionCyclingDistance;
            set
            {
                if (Set(ref _selectionCyclingDistance, value ?? string.Empty))
                {
                    ClearFault(SelectionCyclingDistanceBox);
                }
            }
        }

        /// <summary>Gets or sets "Show title bar" (<see cref="GlobalSettings.SelectionCyclingTitleBar"/>).</summary>
        public bool IsSelectionCyclingTitleBar
        {
            get => _isSelectionCyclingTitleBar;
            set => Set(ref _isSelectionCyclingTitleBar, value);
        }

        private void LoadCycling()
        {
            int cycling = _model.SelectionCycling;
            GlobalSettings settings = _model.Settings;

            _isSelectionCyclingOn = cycling > 0;
            _isSelectionCyclingListBox = cycling == 0 || Math.Abs(cycling) == 2;
            _isSelectionCyclingStatic = settings.SelectionCyclingStatic;
            _selectionCyclingQuadrant = settings.SelectionCyclingQuadrant;
            _selectionCyclingDistance = settings.SelectionCyclingDistance.ToString(CultureInfo.InvariantCulture);
            _isSelectionCyclingTitleBar = settings.SelectionCyclingTitleBar;

            _loadedScOn = _isSelectionCyclingOn;
            _loadedScListBox = _isSelectionCyclingListBox;
            _loadedScStatic = _isSelectionCyclingStatic;
            _loadedScQuadrant = _selectionCyclingQuadrant;
            _loadedScDistance = settings.SelectionCyclingDistance;
            _loadedScTitleBar = _isSelectionCyclingTitleBar;
        }

        private bool CheckCycling(out CyclingValues values)
        {
            values = new CyclingValues { Distance = _loadedScDistance };

            if (
                IsSelectionCyclingListBox
                && IsSelectionCyclingCursorDependent
                && !WholeInRange(_selectionCyclingDistance, 0, 400, out values.Distance)
            )
            {
                return Refuse(
                    SelectionCyclingDistanceBox,
                    CadTexts.Get("ui.drafting-settings.the-distance-must-be-a-whole")
                );
            }

            return true;
        }

        private void ApplyCycling(CyclingValues values)
        {
            if (_isSelectionCyclingOn != _loadedScOn || _isSelectionCyclingListBox != _loadedScListBox)
            {
                int magnitude = _isSelectionCyclingListBox ? 2 : 1;
                _model.SelectionCycling = _isSelectionCyclingOn ? magnitude : -magnitude;
                _loadedScOn = _isSelectionCyclingOn;
                _loadedScListBox = _isSelectionCyclingListBox;
            }

            if (
                _isSelectionCyclingStatic != _loadedScStatic
                || !string.Equals(_selectionCyclingQuadrant, _loadedScQuadrant, StringComparison.OrdinalIgnoreCase)
                || values.Distance != _loadedScDistance
                || _isSelectionCyclingTitleBar != _loadedScTitleBar
            )
            {
                _model.UpdateGlobalSettings(s =>
                {
                    s.SelectionCyclingStatic = _isSelectionCyclingStatic;
                    s.SelectionCyclingQuadrant = _selectionCyclingQuadrant;
                    s.SelectionCyclingDistance = values.Distance;
                    s.SelectionCyclingTitleBar = _isSelectionCyclingTitleBar;
                });
                _loadedScStatic = _isSelectionCyclingStatic;
                _loadedScQuadrant = _selectionCyclingQuadrant;
                _loadedScDistance = values.Distance;
                _loadedScTitleBar = _isSelectionCyclingTitleBar;
            }
        }

        private struct CyclingValues
        {
            public int Distance;
        }
    }
}
