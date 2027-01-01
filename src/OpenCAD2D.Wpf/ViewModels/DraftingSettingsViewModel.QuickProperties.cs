using System;
using System.Globalization;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Quick Properties tab of Drafting Settings: Display on selection (QPMODE sign), Palette Display (QPMODE 1/2),
    /// Palette Location (QPLOCATION 0 cursor-dependent with quadrant and 0–400 px distance, or 1 static), and Palette
    /// Behavior (collapse automatically and minimum rows 1–30, reusing GlobalSettings.QuickPropertiesCollapse and
    /// GlobalSettings.QuickPropertiesMinRows).
    /// </summary>
    public sealed partial class DraftingSettingsViewModel
    {
        /// <summary>The name <see cref="FaultyBox"/> gives Quick Properties Distance in pixels.</summary>
        public const string QuickPropertiesDistanceBox = "QuickPropertiesDistance";

        /// <summary>The name <see cref="FaultyBox"/> gives Quick Properties Minimum number of rows.</summary>
        public const string QuickPropertiesMinRowsBox = "QuickPropertiesMinRows";

        private bool _isQuickPropertiesOn;
        private bool _isQuickPropertiesDefinedOnly;
        private bool _isQuickPropertiesStatic;
        private string _quickPropertiesQuadrant;
        private string _quickPropertiesDistance;
        private bool _isQuickPropertiesCollapse;
        private string _quickPropertiesMinRows;

        private bool _loadedQpOn;
        private bool _loadedQpDefinedOnly;
        private bool _loadedQpStatic;
        private string _loadedQpQuadrant;
        private int _loadedQpDistance;
        private bool _loadedQpCollapse;
        private int _loadedQpMinRows;

        /// <summary>Gets or sets "Display the Quick Properties palette on selection" (QPMODE sign).</summary>
        public bool IsQuickPropertiesOn
        {
            get => _isQuickPropertiesOn;
            set => Set(ref _isQuickPropertiesOn, value);
        }

        /// <summary>Gets or sets "All objects" (QPMODE ±1), the other choice of <see cref="IsQuickPropertiesDefinedOnly"/>.</summary>
        public bool IsQuickPropertiesAllObjects
        {
            get => !_isQuickPropertiesDefinedOnly;
            set => IsQuickPropertiesDefinedOnly = !value;
        }

        /// <summary>Gets or sets "Only objects with defined Quick Properties" (QPMODE ±2).</summary>
        public bool IsQuickPropertiesDefinedOnly
        {
            get => _isQuickPropertiesDefinedOnly;
            set
            {
                if (Set(ref _isQuickPropertiesDefinedOnly, value))
                {
                    Raise(nameof(IsQuickPropertiesAllObjects));
                }
            }
        }

        /// <summary>Gets or sets "Cursor-dependent" (QPLOCATION 0), the other choice of <see cref="IsQuickPropertiesStatic"/>.</summary>
        public bool IsQuickPropertiesCursorDependent
        {
            get => !_isQuickPropertiesStatic;
            set => IsQuickPropertiesStatic = !value;
        }

        /// <summary>Gets or sets "Static" (QPLOCATION 1).</summary>
        public bool IsQuickPropertiesStatic
        {
            get => _isQuickPropertiesStatic;
            set
            {
                if (Set(ref _isQuickPropertiesStatic, value))
                {
                    Raise(nameof(IsQuickPropertiesCursorDependent));
                }
            }
        }

        /// <summary>Gets or sets the Quick Properties cursor-dependent quadrant (<see cref="GlobalSettings.QuickPropertiesQuadrant"/>).</summary>
        public string QuickPropertiesQuadrant
        {
            get => Quadrant(_quickPropertiesQuadrant);
            set => Set(ref _quickPropertiesQuadrant, value ?? GlobalSettings.CursorQuadrants[0]);
        }

        /// <summary>Gets or sets the Quick Properties distance in pixels, as typed (0 to 400).</summary>
        public string QuickPropertiesDistance
        {
            get => _quickPropertiesDistance;
            set
            {
                if (Set(ref _quickPropertiesDistance, value ?? string.Empty))
                {
                    ClearFault(QuickPropertiesDistanceBox);
                }
            }
        }

        /// <summary>Gets or sets "Collapse palette automatically" (<see cref="GlobalSettings.QuickPropertiesCollapse"/>).</summary>
        public bool IsQuickPropertiesCollapse
        {
            get => _isQuickPropertiesCollapse;
            set => Set(ref _isQuickPropertiesCollapse, value);
        }

        /// <summary>Gets or sets "Minimum number of rows", as typed (1 to 30).</summary>
        public string QuickPropertiesMinRows
        {
            get => _quickPropertiesMinRows;
            set
            {
                if (Set(ref _quickPropertiesMinRows, value ?? string.Empty))
                {
                    ClearFault(QuickPropertiesMinRowsBox);
                }
            }
        }

        private void LoadQuickProperties()
        {
            int mode = _model.QuickPropertiesMode;
            GlobalSettings settings = _model.Settings;

            _isQuickPropertiesOn = mode > 0;
            _isQuickPropertiesDefinedOnly = Math.Abs(mode) == 2;
            _isQuickPropertiesStatic = _model.QuickPropertiesLocation != 0;
            _quickPropertiesQuadrant = settings.QuickPropertiesQuadrant;
            _quickPropertiesDistance = settings.QuickPropertiesDistance.ToString(CultureInfo.InvariantCulture);
            _isQuickPropertiesCollapse = settings.QuickPropertiesCollapse;
            _quickPropertiesMinRows = settings.QuickPropertiesMinRows.ToString(CultureInfo.InvariantCulture);

            _loadedQpOn = _isQuickPropertiesOn;
            _loadedQpDefinedOnly = _isQuickPropertiesDefinedOnly;
            _loadedQpStatic = _isQuickPropertiesStatic;
            _loadedQpQuadrant = _quickPropertiesQuadrant;
            _loadedQpDistance = settings.QuickPropertiesDistance;
            _loadedQpCollapse = _isQuickPropertiesCollapse;
            _loadedQpMinRows = settings.QuickPropertiesMinRows;
        }

        private bool CheckQuickProperties(out QuickPropertiesValues values)
        {
            values = new QuickPropertiesValues { Distance = _loadedQpDistance, MinRows = _loadedQpMinRows };

            if (
                IsQuickPropertiesCursorDependent && !WholeInRange(_quickPropertiesDistance, 0, 400, out values.Distance)
            )
            {
                return Refuse(
                    QuickPropertiesDistanceBox,
                    CadTexts.Get("ui.drafting-settings.the-distance-must-be-a-whole")
                );
            }

            if (IsQuickPropertiesCollapse && !WholeInRange(_quickPropertiesMinRows, 1, 30, out values.MinRows))
            {
                return Refuse(QuickPropertiesMinRowsBox, CadTexts.Get("ui.drafting-settings.the-rows-must-be-a-whole"));
            }

            return true;
        }

        private void ApplyQuickProperties(QuickPropertiesValues values)
        {
            if (_isQuickPropertiesOn != _loadedQpOn || _isQuickPropertiesDefinedOnly != _loadedQpDefinedOnly)
            {
                int magnitude = _isQuickPropertiesDefinedOnly ? 2 : 1;
                _model.QuickPropertiesMode = _isQuickPropertiesOn ? magnitude : -magnitude;
                _loadedQpOn = _isQuickPropertiesOn;
                _loadedQpDefinedOnly = _isQuickPropertiesDefinedOnly;
            }

            if (_isQuickPropertiesStatic != _loadedQpStatic)
            {
                _model.QuickPropertiesLocation = _isQuickPropertiesStatic ? 1 : 0;
                _loadedQpStatic = _isQuickPropertiesStatic;
            }

            if (
                !string.Equals(_quickPropertiesQuadrant, _loadedQpQuadrant, StringComparison.OrdinalIgnoreCase)
                || values.Distance != _loadedQpDistance
                || _isQuickPropertiesCollapse != _loadedQpCollapse
                || values.MinRows != _loadedQpMinRows
            )
            {
                _model.UpdateGlobalSettings(s =>
                {
                    s.QuickPropertiesQuadrant = _quickPropertiesQuadrant;
                    s.QuickPropertiesDistance = values.Distance;
                    s.QuickPropertiesCollapse = _isQuickPropertiesCollapse;
                    s.QuickPropertiesMinRows = values.MinRows;
                });
                _loadedQpQuadrant = _quickPropertiesQuadrant;
                _loadedQpDistance = values.Distance;
                _loadedQpCollapse = _isQuickPropertiesCollapse;
                _loadedQpMinRows = values.MinRows;
            }
        }

        private struct QuickPropertiesValues
        {
            public int Distance;
            public int MinRows;
        }
    }
}
