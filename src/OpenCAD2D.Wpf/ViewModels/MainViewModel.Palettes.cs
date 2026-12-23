using System;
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

        /// <summary>Gets whether DesignCenter leaves the column at one side as wide as the user made it.</summary>
        internal bool IsDesignCenterWidthSet(bool onRight) =>
            onRight != _settings.PropertiesOnLeft
                ? _settings.PropertiesWidthSetWithDesignCenter
                : _settings.PaletteColumnWidthSetWithDesignCenter;

        /// <summary>
        /// Saves the width of the column of palettes at one side: <see cref="GlobalSettings.PropertiesWidth"/> on the side of
        /// Properties, and the other column's on the other.
        /// </summary>
        internal void KeepPaletteWidth(bool onRight, double width, bool withDesignCenter = false) =>
            PersistSettings(s =>
            {
                bool ofProperties = onRight != s.PropertiesOnLeft;
                bool changed = Math.Abs(width - (ofProperties ? s.PropertiesWidth : s.PaletteColumnWidth)) >= 0.5;

                // A width the user gives the column widened for DesignCenter is theirs: nothing puts the old one back.
                if (changed && s.DesignCenterWidened is (double _, bool widened) && widened == ofProperties)
                {
                    s.DesignCenterWidened = null;
                }

                // Given with DesignCenter in it, it is the width the user wants DesignCenter to have there.
                if (changed && withDesignCenter)
                {
                    if (ofProperties)
                    {
                        s.PropertiesWidthSetWithDesignCenter = true;
                    }
                    else
                    {
                        s.PaletteColumnWidthSetWithDesignCenter = true;
                    }
                }

                if (ofProperties)
                {
                    s.PropertiesWidth = width;
                }
                else
                {
                    s.PaletteColumnWidth = width;
                }
            });

        /// <summary>Widens the column at one side for DesignCenter, keeping the width it had before.</summary>
        internal void WidenColumnForDesignCenter(bool onRight, double width)
        {
            bool ofProperties = onRight != _settings.PropertiesOnLeft;
            double from =
                _settings.DesignCenterWidened is (double was, bool widened) && widened == ofProperties ? was
                : ofProperties ? _settings.PropertiesWidth
                : _settings.PaletteColumnWidth;
            KeepPaletteWidth(onRight, width);
            PersistSettings(s => s.DesignCenterWidened = (from, ofProperties));
        }

        /// <summary>Gives the column widened for DesignCenter, which leaves it, the width it had before.</summary>
        internal void RestoreDesignCenterWidth()
        {
            if (_settings.DesignCenterWidened is (double from, bool ofProperties))
            {
                PersistSettings(s =>
                {
                    s.DesignCenterWidened = null;

                    if (ofProperties)
                    {
                        s.PropertiesWidth = from;
                    }
                    else
                    {
                        s.PaletteColumnWidth = from;
                    }
                });
            }
        }
    }
}
