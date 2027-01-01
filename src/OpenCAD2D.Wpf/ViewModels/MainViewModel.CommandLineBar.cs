using System;
using System.Collections.Generic;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// What the command line floating, or docked at the top, asks of the view model: its menu, its place kept in the settings,
    /// and the transparency of the bar at rest.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// Asks how see-through the floating command line is at rest, from the value given, 0 to 80 percent; null for no
        /// change. The window sets it (<see cref="CommandLineTransparencyWindow.Ask"/>), or a test without showing a window.
        /// </summary>
        public Func<int, int?> AskCommandLineTransparency { get; set; }

        /// <summary>
        /// The menu of the wrench of the floating command line, and of a right click on its bar: Input Settings, Lines of
        /// Prompt History…, which asks CLIPROMPTLINES, Dock at Top, Dock at Bottom, Transparency… and Options….
        /// </summary>
        /// <returns>The items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> CommandLineBarMenu() =>
            new[]
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.main.input-settings"), InputSettingsItems()),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.lines-of-prompt-history"),
                    () => StartCommandLineSetting("CLIPROMPTLINES"),
                    _current != null,
                    _current == null ? CadTexts.Get("ui.main.tip.needs-a-drawing-open-the-number") : null
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.dock-at-top"), () =>
                    DockCommandLine(CadCommandLinePlace.Top)
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.dock-at-bottom"), () =>
                    DockCommandLine(CadCommandLinePlace.Bottom)
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.transparency"), ChangeCommandLineTransparency),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.options-2"), () => RequestSettings(null)),
            };

        /// <summary>Whether a key is given TEXTSCR, as F2 is unless the shortcuts give it something else.</summary>
        internal bool IsTextWindowKey(string gesture) =>
            TryGetKeyShortcut(gesture, out string target)
            && string.Equals(target, "TEXTSCR", StringComparison.OrdinalIgnoreCase);

        /// <summary>Shows the text window, as the arrow of the command line docked at the top does.</summary>
        internal void ShowCommandHistoryWindow() => StartCommandLineSetting("TEXTSCR");

        /// <summary>Keeps where the command line stands: the window puts it there as the settings change.</summary>
        internal void KeepCommandLinePlace(CadCommandLinePlace place) =>
            PersistSettings(s => s.CommandLinePlace = place);

        /// <summary>Gets where the command line stands; null for one never moved, docked at the bottom.</summary>
        internal CadCommandLinePlace CommandLinePlace => _settings.CommandLinePlace;

        private void DockCommandLine(string dock)
        {
            CadCommandLinePlace place = CommandLinePlace;

            if (place != null)
            {
                KeepCommandLinePlace(place.WithDock(dock));
            }
        }

        private void ChangeCommandLineTransparency()
        {
            int? chosen = AskCommandLineTransparency?.Invoke(_settings.CommandLineTransparency);

            if (chosen.HasValue)
            {
                PersistSettings(s => s.CommandLineTransparency = chosen.Value);
            }
        }
    }
}
