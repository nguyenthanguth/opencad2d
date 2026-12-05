using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using OpenCAD2D.Plugins;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// An item of a menu the window shows, as the view model gives it: its text, whether it is on, ticked or a separator, its
    /// tooltip, and what choosing it does. The window makes the menu from these each time it opens, so that a test reads the
    /// same items.
    /// </summary>
    public sealed class CadMenuItemViewModel
    {
        internal CadMenuItemViewModel(
            string header,
            Action run,
            bool isEnabled = true,
            string toolTip = null,
            bool? isChecked = null,
            CadSnapKind marker = CadSnapKind.None,
            string shortcut = null,
            char accessKey = '\0'
        )
        {
            Header = header ?? string.Empty;
            Shortcut = shortcut ?? string.Empty;
            AccessKey = accessKey;
            IsEnabled = isEnabled;
            ToolTip = toolTip;
            IsCheckable = isChecked.HasValue;
            IsChecked = isChecked ?? false;
            Marker = marker;
            Command = run == null ? null : new DelegateCommand(_ => run(), _ => isEnabled);
        }

        /// <summary>Makes an item that opens a menu of its own, as "Point Filters" of the Shift+right-click menu.</summary>
        internal CadMenuItemViewModel(string header, IReadOnlyList<CadMenuItemViewModel> items)
            : this(header, true, items) { }

        /// <summary>
        /// Makes an item that opens a menu of its own, greyed where it is off: a grey one never opens its menu; ticked where
        /// <paramref name="isChecked"/> says, as Lettered of Bullets and Numbering.
        /// </summary>
        internal CadMenuItemViewModel(
            string header,
            bool isEnabled,
            IReadOnlyList<CadMenuItemViewModel> items,
            char accessKey = '\0',
            bool? isChecked = null
        )
            : this(header, (Action)null, isEnabled, isChecked: isChecked, accessKey: accessKey)
        {
            Items = items;
        }

        /// <summary>Gets the keys written at its right, as "Ctrl+1"; empty for none.</summary>
        public string Shortcut { get; }

        /// <summary>
        /// Gets the access key, the letter of <see cref="Header"/> underlined that picks the item when typed while its menu is
        /// open, as AutoCAD's menus have them: 'F' for From of the Shift+right-click menu. The first of that letter in the
        /// header, in either case, is the one underlined; '\0' for none.
        /// </summary>
        public char AccessKey { get; }

        /// <summary>Gets the text, as "Close All Other Drawings"; empty for a separator.</summary>
        public string Header { get; }

        /// <summary>Gets the items of the menu it opens, as the six filters under "Point Filters"; empty for an item that opens none.</summary>
        public IReadOnlyList<CadMenuItemViewModel> Items { get; } = Array.Empty<CadMenuItemViewModel>();

        /// <summary>Gets whether it is a line between groups of items.</summary>
        public bool IsSeparator => Command == null && Items.Count == 0;

        /// <summary>Gets whether it can be chosen.</summary>
        public bool IsEnabled { get; }

        /// <summary>Gets the tooltip, as "Not built yet."; null for none.</summary>
        public string ToolTip { get; }

        /// <summary>Gets whether it shows a tick, as an object snap of the OSNAP menu.</summary>
        public bool IsCheckable { get; }

        /// <summary>Gets whether its tick is shown.</summary>
        public bool IsChecked { get; }

        /// <summary>Gets the snap whose marker is drawn beside it; <see cref="CadSnapKind.None"/> for none.</summary>
        public CadSnapKind Marker { get; }

        /// <summary>
        /// The strokes of a plugin's snap drawn beside the words in the 16 pixel box of the built-in markers, as
        /// <see cref="CadSnapMarker.Strokes"/> gives them; null for none.
        /// </summary>
        internal IReadOnlyList<CadMarkerStroke> Glyph { get; set; }

        /// <summary>
        /// The icon drawn before the words, a path on a grid of 16 as Numbered of Bullets and Numbering has; empty for the room
        /// of one left blank, so that the words of a menu with icons line up; null for none.
        /// </summary>
        internal string Icon { get; set; }

        /// <summary>Gets whether the item is the one a double click does, written in bold as AutoCAD writes Open at the top of the Sheet Set Manager's sheet menu.</summary>
        internal bool IsDefault { get; set; }

        /// <summary>Gets or sets whether clicking the item keeps its menu open for further picks (such as status bar Customization).</summary>
        internal bool StaysOpenOnClick { get; set; }

        /// <summary>Gets what choosing it does; null for a separator.</summary>
        public ICommand Command { get; }

        /// <inheritdoc/>
        public override string ToString() => Header;

        internal static CadMenuItemViewModel Separator() => new CadMenuItemViewModel(string.Empty, null, false);
    }

    /// <summary>
    /// The object snaps as AutoCAD's interface has them: Drafting Settings (DSETTINGS, DS, OS), the OSNAP menu of the status
    /// bar, the Shift+right-click menu at a point prompt, and an override typed at a point prompt (END, MID, CEN) for the next
    /// point alone.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>Said of an object snap AutoCAD has and the presenter does not.</summary>
        public const string NotBuiltYet = "Not built yet.";

        /// <summary>
        /// AutoCAD's fourteen object snaps in the order of its Object Snap tab: the name, the marker, the flag (none for a snap
        /// not built yet), the keyword typed at a point prompt, and the word it starts.
        /// </summary>
        internal static readonly IReadOnlyList<SnapModeInfo> SnapModeTable = new[]
        {
            new SnapModeInfo(CadSnapKind.Endpoint, CadSnapModes.Endpoint, "END", "ENDPOINT"),
            new SnapModeInfo(CadSnapKind.Midpoint, CadSnapModes.Midpoint, "MID", "MIDPOINT"),
            new SnapModeInfo(CadSnapKind.Center, CadSnapModes.Center, "CEN", "CENTER"),
            new SnapModeInfo(CadSnapKind.GeometricCenter, CadSnapModes.GeometricCenter, "GCE", "GCENTER"),
            new SnapModeInfo(CadSnapKind.Node, CadSnapModes.Node, "NOD", "NODE"),
            new SnapModeInfo(CadSnapKind.Quadrant, CadSnapModes.Quadrant, "QUA", "QUADRANT"),
            new SnapModeInfo(CadSnapKind.Intersection, CadSnapModes.Intersection, "INT", "INTERSECTION"),
            new SnapModeInfo(CadSnapKind.Extension, CadSnapModes.Extension, "EXT", "EXTENSION"),
            new SnapModeInfo(CadSnapKind.Insertion, CadSnapModes.Insertion, "INS", "INSERTION"),
            new SnapModeInfo(CadSnapKind.Perpendicular, CadSnapModes.Perpendicular, "PER", "PERPENDICULAR"),
            new SnapModeInfo(CadSnapKind.Tangent, CadSnapModes.Tangent, "TAN", "TANGENT"),
            new SnapModeInfo(CadSnapKind.Nearest, CadSnapModes.Nearest, "NEA", "NEAREST"),
            new SnapModeInfo(CadSnapKind.ApparentIntersection, CadSnapModes.ApparentIntersection, "APP", "APPINT"),
            new SnapModeInfo(CadSnapKind.Parallel, CadSnapModes.Parallel, "PAR", "PARALLEL"),
        };

        /// <summary>The order of AutoCAD's Shift+right-click menu, its object snaps.</summary>
        private static readonly CadSnapKind[] OverrideMenuOrder =
        {
            CadSnapKind.Endpoint,
            CadSnapKind.Midpoint,
            CadSnapKind.Intersection,
            CadSnapKind.ApparentIntersection,
            CadSnapKind.Extension,
            CadSnapKind.Center,
            CadSnapKind.GeometricCenter,
            CadSnapKind.Quadrant,
            CadSnapKind.Tangent,
            CadSnapKind.Perpendicular,
            CadSnapKind.Parallel,
            CadSnapKind.Node,
            CadSnapKind.Insertion,
            CadSnapKind.Nearest,
        };

        private EventHandler _draftingSettingsRequested;

        /// <summary>Raised by DSETTINGS (DS), OSNAP (OS) and the menus' "Object Snap Settings...": the window shows Drafting Settings over <see cref="CreateDraftingSettings"/>.</summary>
        public event EventHandler DraftingSettingsRequested
        {
            add => _draftingSettingsRequested += value;
            remove => _draftingSettingsRequested -= value;
        }

        /// <summary>
        /// Gets or sets the object snaps on, as AutoCAD's OSMODE: what the OSNAP menu and Drafting Settings tick. Set, it is
        /// given to <see cref="Snap"/> and to <see cref="Settings"/>, and raises a change a host keeps in the settings file, as
        /// the window does; <see cref="ApplySettings"/> sets it too, without the change.
        /// </summary>
        public CadSnapModes SnapModes
        {
            get => Snap.Modes;
            set
            {
                if (Snap.Modes == value && _settings.Snaps == value)
                {
                    return;
                }

                Snap.Modes = value;
                _settings.Snaps = value;
                Raise(nameof(SnapModes));
            }
        }

        /// <summary>
        /// Takes object snaps for the next point alone, as AutoCAD's override: whether OSNAP is on or off, only these give the
        /// point, and <see cref="CadSnapModes.None"/> none (NONe). The command line says it, "Specify next point: _end of", and
        /// the override ends once the prompt has its answer or goes. At "Select objects:" and at a prompt for one object, as AutoCAD
        /// 2021 takes it, the object is picked at the point the snap finds near the click.
        /// </summary>
        /// <param name="modes">The snaps.</param>
        /// <returns>Whether it was taken: false where no prompt waits for a point or objects.</returns>
        public bool OverrideSnap(CadSnapModes modes)
        {
            if (_current == null || !CadPicking.WantsModifiers(_current.Session))
            {
                return false;
            }

            SnapModeInfo info = SnapModeTable.FirstOrDefault(i => i.Mode == modes && modes != CadSnapModes.None);

            // " and" takes no override either: what the menu chose is answered as typed text, which that prompt refuses.
            if (_current.Session.IsAskingSecondObject)
            {
                _current.Session.Feed("_" + (info?.Keyword.ToLowerInvariant() ?? "non"));
                SyncHistory();
                return true;
            }

            ClearPluginSnapOverride();
            Snap.Override = modes;
            _current.Session.SnapOverride = modes;
            _current.Session.Write(
                _current.Session.Prompt.Text
                    + " _"
                    + (info?.Keyword.ToLowerInvariant() ?? "non")
                    + (SnapSaysTo(modes) ? " to" : " of")
            );
            SyncHistory();
            return true;
        }

        /// <summary>
        /// Whether the command line says "to" after the snap, as AutoCAD 2021 does for PERpendicular, NEArest, TANgent and
        /// PARallel ("_per to"); "of" follows the others ("_end of").
        /// </summary>
        private static bool SnapSaysTo(CadSnapModes modes) =>
            modes == CadSnapModes.Perpendicular
            || modes == CadSnapModes.Nearest
            || modes == CadSnapModes.Tangent
            || modes == CadSnapModes.Parallel;

        /// <summary>
        /// Starts a point modifier at the prompt waiting for a point, as the Shift+right-click menu does: "_tt", "_from",
        /// "_m2p" or a point filter ".X" to ".YZ" (<see cref="CadCommandSession.StartPointModifier"/>). The command line says
        /// it, "Specify first point: _from", and asks "Base point:". Where AutoCAD 2021 does not take it (TT inside FROM, a
        /// second M2P inside M2P) or no point is asked, the prompt waiting is answered as if the word were typed there: the
        /// command line says "Base point: _tt" and then the prompt's refusal, "Point or option keyword required." there, and
        /// asks again. Nothing is said while no command runs. At "Select objects:" and at a prompt for one object it starts as
        /// at any prompt, as AutoCAD 2021 takes the modifiers there: the point it gives picks, or starts the window.
        /// </summary>
        /// <param name="modifier">The modifier, as typed.</param>
        /// <returns>Whether it was started: false where it was refused or no prompt waits for a point.</returns>
        public bool ModifyPoint(string modifier)
        {
            if (_current == null)
            {
                return false;
            }

            CadCommandSession session = _current.Session;
            bool started = session.StartPointModifier(modifier);

            if (!started && session.Prompt != null)
            {
                session.Feed(modifier);
            }

            SyncHistory();
            return started;
        }

        /// <summary>Makes the view model of Drafting Settings over the snaps, the grid and the polar tracking in use.</summary>
        /// <param name="tab">The tab shown first: "Snap and Grid", "Polar Tracking" or "Object Snap"; null for Object Snap.</param>
        /// <returns>The view model.</returns>
        public DraftingSettingsViewModel CreateDraftingSettings(string tab = null) =>
            new DraftingSettingsViewModel(this, tab);

        /// <summary>
        /// Gets the items of the menu of the status bar's OSNAP (its arrow, or a right click on it): each object snap of
        /// AutoCAD's ticked when on, one not built yet shown off with "Not built yet."; then, behind a line, a row for each snap
        /// a plugin loaded adds, with its marker and ticked where on, which a click switches (kept by keyword in the
        /// settings); then "Object Snap Settings...".
        /// </summary>
        /// <returns>The items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> OsnapMenu()
        {
            var items = SnapModeTable
                .Select(i =>
                    i.IsBuilt
                        ? new CadMenuItemViewModel(
                            i.Name,
                            () => SnapModes ^= i.Mode,
                            true,
                            null,
                            (SnapModes & i.Mode) != 0,
                            i.Kind
                        )
                        : new CadMenuItemViewModel(i.Name, () => { }, false, NotBuiltYet, false, i.Kind)
                )
                .ToList();

            // The snaps of the plugins loaded, behind a line of their own, each ticked where on, with its own marker.
            if (_pluginSnapList.Count > 0)
            {
                items.Add(CadMenuItemViewModel.Separator());
                items.AddRange(
                    _pluginSnapList.Select(i =>
                    {
                        CadCustomSnap snap = i.Snap;
                        bool on = IsPluginSnapOn(snap);
                        return new CadMenuItemViewModel(
                            snap.Name,
                            () => SetPluginSnaps(new[] { new KeyValuePair<CadCustomSnap, bool>(snap, !on) }),
                            true,
                            null,
                            on
                        )
                        {
                            Glyph = CadSnapMarker.StrokesOf(snap),
                        };
                    })
                );
            }

            items.Add(CadMenuItemViewModel.Separator());
            items.Add(new CadMenuItemViewModel("Object Snap Settings...", () => RequestDraftingSettings(null)));
            return items;
        }

        /// <summary>
        /// Gets the items of the Shift+right-click menu while a point is asked, in AutoCAD's order: the point modifiers
        /// Temporary track point, From, Mid Between 2 Points and Point Filters (.X to .YZ), each started at the prompt as typed
        /// (<see cref="ModifyPoint"/>); then the fourteen snaps in three groups, named as AutoCAD's menu names them (Apparent
        /// Intersect, Insert), each taken for the next point alone (<see cref="OverrideSnap"/>); the snaps plugins add, in a
        /// group of their own after Nearest, each taken alone the same way (the command line says "_ctop of"); None, then
        /// "Osnap Settings...". The Command menu of the canvas opens the same items under Osnap Overrides. Empty while no point or
        /// object is asked: AutoCAD 2021 shows the menu at "Select objects:" too, where its modifiers pick at the point they
        /// give.
        /// </summary>
        /// <returns>The items.</returns>
        public IReadOnlyList<CadMenuItemViewModel> SnapOverrideMenu()
        {
            if (_current == null || !CadPicking.WantsModifiers(_current.Session))
            {
                return Array.Empty<CadMenuItemViewModel>();
            }

            return SnapOverrideItems();
        }

        /// <summary>The items of the Shift+right-click menu (<see cref="SnapOverrideMenu"/>), made whether or not a point is asked.</summary>
        private List<CadMenuItemViewModel> SnapOverrideItems()
        {
            var items = new List<CadMenuItemViewModel>
            {
                new CadMenuItemViewModel("Temporary track point", () => ModifyPoint("_tt"), accessKey: 'k'),
                new CadMenuItemViewModel("From", () => ModifyPoint("_from"), accessKey: 'F'),
                new CadMenuItemViewModel("Mid Between 2 Points", () => ModifyPoint("_m2p"), accessKey: 't'),
                new CadMenuItemViewModel(
                    "Point Filters",
                    true,
                    // A line after .Z, as AutoCAD's menu parts the one-coordinate filters from the two-coordinate ones.
                    new[] { ".X", ".Y", ".Z", string.Empty, ".XY", ".XZ", ".YZ" }
                        .Select(f =>
                            f.Length == 0
                                ? CadMenuItemViewModel.Separator()
                                : new CadMenuItemViewModel(f, () => ModifyPoint(f))
                        )
                        .ToList(),
                    't'
                ),
                CadMenuItemViewModel.Separator(),
            };
            foreach (SnapModeInfo info in OverrideMenuOrder.Select(k => SnapModeTable.First(i => i.Kind == k)))
            {
                SnapModeInfo chosen = info;

                // AutoCAD's menu names two snaps shorter than its Object Snap tab does.
                string name =
                    info.Kind == CadSnapKind.ApparentIntersection ? "Apparent Intersect"
                    : info.Kind == CadSnapKind.Insertion ? "Insert"
                    : info.Name;
                items.Add(
                    new CadMenuItemViewModel(
                        name,
                        () => OverrideSnap(chosen.Mode),
                        true,
                        null,
                        null,
                        info.Kind,
                        accessKey: OverrideMenuKey(info.Kind)
                    )
                );

                // Its three groups: ends and crossings, centres and tangents, the rest.
                if (info.Kind == CadSnapKind.Extension || info.Kind == CadSnapKind.Tangent)
                {
                    items.Add(CadMenuItemViewModel.Separator());
                }
            }

            // The snaps of the plugins loaded, in a group of their own between Nearest and None.
            if (_pluginSnapList.Count > 0)
            {
                items.Add(CadMenuItemViewModel.Separator());
                items.AddRange(
                    _pluginSnapList.Select(i =>
                    {
                        CadCustomSnap snap = i.Snap;
                        return new CadMenuItemViewModel(snap.Name, () => OverridePluginSnap(snap))
                        {
                            Glyph = CadSnapMarker.StrokesOf(snap),
                        };
                    })
                );
                items.Add(CadMenuItemViewModel.Separator());
            }

            items.Add(new CadMenuItemViewModel("None", () => OverrideSnap(CadSnapModes.None), accessKey: 'N'));
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(
                new CadMenuItemViewModel("Osnap Settings...", () => RequestDraftingSettings(null), accessKey: 'O')
            );
            return items;
        }

        /// <summary>
        /// The access key of an object snap in the Shift+right-click menu, as AutoCAD's menu underlines it: Endpoint E,
        /// Midpoint M, Intersection I, Apparent Intersect A, Extension X, Center C, Quadrant Q, Tangent G,
        /// Perpendicular P, Parallel L, Node D, Insert S, Nearest R; Geometric Center none, as in AutoCAD 2021's acad.cuix.
        /// </summary>
        private static char OverrideMenuKey(CadSnapKind kind)
        {
            switch (kind)
            {
                case CadSnapKind.Endpoint:
                    return 'E';
                case CadSnapKind.Midpoint:
                    return 'M';
                case CadSnapKind.Intersection:
                    return 'I';
                case CadSnapKind.ApparentIntersection:
                    return 'A';
                case CadSnapKind.Extension:
                    return 'x';
                case CadSnapKind.Center:
                    return 'C';
                case CadSnapKind.Quadrant:
                    return 'Q';
                case CadSnapKind.Tangent:
                    return 'g';
                case CadSnapKind.Perpendicular:
                    return 'P';
                case CadSnapKind.Parallel:
                    return 'l';
                case CadSnapKind.Node:
                    return 'd';
                case CadSnapKind.Insertion:
                    return 's';
                case CadSnapKind.Nearest:
                    return 'r';
                default:
                    return '\0';
            }
        }

        /// <summary>
        /// Asks the window for Drafting Settings on a tab, which it then remembers (<see cref="LastDraftingTab"/>); with no
        /// window, says so on the command line.
        /// </summary>
        /// <param name="tab">The tab to show first; null for Object Snap.</param>
        internal void RequestDraftingSettings(string tab)
        {
            if (_draftingSettingsRequested == null)
            {
                Say("Drafting Settings are shown by the window.");
                return;
            }

            LastDraftingTab = tab ?? DraftingSettingsViewModel.ObjectSnapTab;
            _draftingSettingsRequested(this, new DraftingSettingsRequestedEventArgs(LastDraftingTab));
        }

        /// <summary>Gets or sets the tab of Drafting Settings used last, which DSETTINGS (DS, SE) opens on; Object Snap at first.</summary>
        internal string LastDraftingTab { get; set; } = DraftingSettingsViewModel.ObjectSnapTab;

        /// <summary>DSETTINGS: Drafting Settings on the tab used last, shown by the window once the command has ended.</summary>
        private IEnumerable<CadPrompt> DraftingSettingsBody(CadCommandContext c) => ShowDraftingSettings(c, null);

        /// <summary>OSNAP: Drafting Settings on the Object Snap tab; F3 and the status bar toggle the snaps without it.</summary>
        private IEnumerable<CadPrompt> OsnapBody(CadCommandContext c) =>
            ShowDraftingSettings(c, DraftingSettingsViewModel.ObjectSnapTab);

        private IEnumerable<CadPrompt> ShowDraftingSettings(CadCommandContext c, string tab)
        {
            if (_draftingSettingsRequested == null)
            {
                c.Write("Drafting Settings are shown by the window.");
            }
            else
            {
                _afterCommand = () => RequestDraftingSettings(tab ?? LastDraftingTab);
            }

            return Array.Empty<CadPrompt>();
        }

        /// <summary>
        /// A word typed at a point prompt, or at "Select objects:", that names an object snap, END or ENDPOINT, or _END with
        /// AutoCAD's underscore, takes it for the next point; one not built yet is said so. The keyword of a plugin's snap (CTOP, ctop, _CTOP), typed whole, is tried
        /// first. A keyword of the prompt itself wins, as in AutoCAD.
        /// </summary>
        private bool TakeSnapOverride(CadCommandSession session, string word)
        {
            // " and" takes no override: AutoCAD 2021 refuses END there as it refuses any text, and the prompt INT was typed at is asked again.
            if (
                !CadPicking.WantsModifiers(session)
                || session.IsAskingSecondObject
                || session.Prompt.MatchKeyword(word) != null
            )
            {
                return false;
            }

            // The keyword of a plugin's snap, whole, comes before the built-in ones.
            PluginSnapInfo plugin = PluginSnapTyped(word);

            if (plugin != null)
            {
                return OverridePluginSnap(plugin.Snap);
            }

            string typed = WithoutUnderscore(word.Trim().ToUpperInvariant());

            // CIRCLE's Tan, Tan, Tan takes TAN itself, as the tangent point of the circle ("to", the object touched), not as a snap.
            if (typed == "TAN" && session.Prompt.AcceptsText && session.Current?.Name == "CIRCLE")
            {
                return false;
            }

            bool none = typed.Length >= 3 && "NONE".StartsWith(typed, StringComparison.Ordinal);
            SnapModeInfo info = SnapModeTable.FirstOrDefault(i =>
                typed.StartsWith(i.Keyword, StringComparison.Ordinal)
                && i.Word.StartsWith(typed, StringComparison.Ordinal)
            );

            if (none)
            {
                return OverrideSnap(CadSnapModes.None);
            }

            if (info == null)
            {
                return false;
            }

            if (!info.IsBuilt)
            {
                session.Write(session.Prompt.Text + " " + typed);
                session.Write(info.Name + " object snap is not built yet.");
                return true;
            }

            return OverrideSnap(info.Mode);
        }

        /// <summary>The word without the underscore AutoCAD takes in front of an English name, as "_END" is END.</summary>
        private static string WithoutUnderscore(string word) =>
            word.StartsWith("_", StringComparison.Ordinal) ? word.Substring(1) : word;

        /// <summary>An object snap of AutoCAD's: its marker, its flag (none where not built), its keyword and the word it starts.</summary>
        internal sealed class SnapModeInfo
        {
            public SnapModeInfo(CadSnapKind kind, CadSnapModes mode, string keyword, string word)
            {
                Kind = kind;
                Mode = mode;
                Keyword = keyword;
                Word = word;
            }

            public CadSnapKind Kind { get; }

            public string Name => CadSnapMarker.NameOf(Kind);

            public CadSnapModes Mode { get; }

            public bool IsBuilt => Mode != CadSnapModes.None;

            public string Keyword { get; }

            public string Word { get; }
        }
    }
}
