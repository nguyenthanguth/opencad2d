using System;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Dynamic Input tab of Drafting Settings: Enable Pointer Input (DYNMODE bit 1), Enable Dimension Input where
    /// possible (DYNMODE bit 2), and Dynamic Prompts (DYNPROMPT). Toggling the two input bits preserves DYNMODE's sign
    /// while DYN is off (setting 0 when both are unchecked).
    /// </summary>
    public sealed partial class DraftingSettingsViewModel
    {
        private bool _isPointerInputEnabled;
        private bool _isDimensionInputEnabled;
        private bool _isDynamicPromptEnabled;

        private int _loadedDynMode;
        private int _loadedDynBits;
        private bool _loadedDynamicPrompt;

        /// <summary>Gets or sets "Enable Pointer Input" (DYNMODE bit 1).</summary>
        public bool IsPointerInputEnabled
        {
            get => _isPointerInputEnabled;
            set => Set(ref _isPointerInputEnabled, value);
        }

        /// <summary>Gets or sets "Enable Dimension Input where possible" (DYNMODE bit 2).</summary>
        public bool IsDimensionInputEnabled
        {
            get => _isDimensionInputEnabled;
            set => Set(ref _isDimensionInputEnabled, value);
        }

        /// <summary>Gets or sets "Show command prompting and command input near the crosshairs" (DYNPROMPT 0/1).</summary>
        public bool IsDynamicPromptEnabled
        {
            get => _isDynamicPromptEnabled;
            set => Set(ref _isDynamicPromptEnabled, value);
        }

        private void LoadDynamic()
        {
            _loadedDynMode = _model.DynamicModeValue;
            _loadedDynBits = Math.Abs(_loadedDynMode);
            _isPointerInputEnabled = (_loadedDynBits & 1) != 0;
            _isDimensionInputEnabled = (_loadedDynBits & 2) != 0;
            _isDynamicPromptEnabled = _model.Settings.DynamicPrompt;
            _loadedDynamicPrompt = _isDynamicPromptEnabled;
        }

        private void ApplyDynamic()
        {
            int bits = (_isPointerInputEnabled ? 1 : 0) | (_isDimensionInputEnabled ? 2 : 0);

            if (bits != _loadedDynBits)
            {
                int mode =
                    bits == 0 ? 0
                    : _loadedDynMode < 0 ? -bits
                    : bits;
                _model.SetDynamicMode(mode);
                _loadedDynMode = mode;
                _loadedDynBits = bits;
            }

            if (_isDynamicPromptEnabled != _loadedDynamicPrompt)
            {
                _model.SetDynamicPrompt(_isDynamicPromptEnabled ? 1 : 0);
                _loadedDynamicPrompt = _isDynamicPromptEnabled;
            }
        }
    }
}
