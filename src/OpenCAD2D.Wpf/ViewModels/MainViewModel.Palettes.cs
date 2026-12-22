using System.Collections.Generic;

namespace OpenCAD2D.Wpf
{
    /// <summary>What the view model keeps of the palettes that float or dock.</summary>
    public sealed partial class MainViewModel
    {
        /// <summary>Gets whether Properties floats, which Clean Screen then leaves as it is.</summary>
        internal bool IsPropertiesFloating => _settings.PaletteState("Properties").IsFloating;

        /// <summary>Saves a palette's state, without the drawing being drawn again.</summary>
        internal void KeepPaletteState(string name, CadPaletteState state) =>
            PersistSettings(s => s.KeepPaletteState(name, state));

        /// <summary>Saves the states of several palettes at once.</summary>
        internal void KeepPaletteStates(IReadOnlyList<(string Name, CadPaletteState State)> states) =>
            PersistSettings(settings =>
            {
                foreach ((string name, CadPaletteState state) in states)
                {
                    settings.KeepPaletteState(name, state);
                }
            });

        /// <summary>
        /// Saves the width of the column of palettes at one side: <see cref="GlobalSettings.PropertiesWidth"/> on the side of
        /// Properties, and the other column's on the other.
        /// </summary>
        internal void KeepPaletteWidth(bool onRight, double width) =>
            PersistSettings(s =>
            {
                if (onRight != s.PropertiesOnLeft)
                {
                    s.PropertiesWidth = width;
                }
                else
                {
                    s.PaletteColumnWidth = width;
                }
            });
    }
}
