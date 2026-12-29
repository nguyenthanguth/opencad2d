using System;
using System.Collections.Generic;

namespace OpenCAD2D
{
    // A set of palettes a tool of OpenCAD2D.Mgd makes (PaletteSet), as the window takes it: the window shows it as one of
    // its own palettes, floating or docked, its palettes as tabs. Core knows no window, so what a palette shows is an
    // object the window makes a part of itself. Lengths are device-independent units.

    /// <summary>One palette of a set: a tab.</summary>
    internal sealed class CadToolPaletteTab
    {
        private readonly Func<object> _make;

        /// <summary>Makes a tab of a name; <paramref name="make"/> makes what it shows.</summary>
        internal CadToolPaletteTab(string name, Func<object> make)
        {
            Name = name ?? string.Empty;
            _make = make;
        }

        internal string Name { get; set; }

        /// <summary>
        /// Gives what the tab shows, a WPF UIElement that is the same at each call; asked on the window's thread, where the
        /// tool's control is put into what hosts it.
        /// </summary>
        internal object View() => _make();
    }

    /// <summary>A tool's set of palettes: what the tool asks for. Where the user has put it is the window's.</summary>
    internal sealed class CadToolPaletteSet
    {
        private static int _serial;

        internal CadToolPaletteSet(string name, Guid id, string command)
        {
            Name = name ?? string.Empty;
            Id = id;
            Command = command ?? string.Empty;
            // A set with no Guid is known to this run only.
            Key = IsKept
                ? KeptPrefix + id.ToString("N")
                : RunPrefix + System.Threading.Interlocked.Increment(ref _serial);
        }

        /// <summary>What the key of a set with a Guid begins with: its place is kept across runs.</summary>
        internal const string KeptPrefix = "Tool.";

        private const string RunPrefix = "ToolRun.";

        internal string Name { get; set; }

        /// <summary>Gets or sets whether the tool has it open: shown unless CLEANSCREEN or HIDEPALETTES hide it.</summary>
        internal bool Open { get; set; }

        internal Guid Id { get; }

        /// <summary>Gets the command that shows the set, run at the start of the app where the set was left open.</summary>
        internal string Command { get; }

        internal string Key { get; }

        internal bool IsKept => Id != Guid.Empty;

        internal static bool IsToolKey(string name) =>
            name.StartsWith(KeptPrefix, StringComparison.Ordinal)
            || name.StartsWith(RunPrefix, StringComparison.Ordinal);

        internal List<CadToolPaletteTab> Tabs { get; } = new List<CadToolPaletteTab>();

        /// <summary>Gets or sets the place of the palette shown; -1 with none.</summary>
        internal int Active { get; set; } = -1;

        /// <summary>Gets or sets the floating size the tool asked for; null where it asked for none.</summary>
        internal double? Width { get; set; }

        internal double? Height { get; set; }

        internal double? Left { get; set; }

        internal double? Top { get; set; }

        internal double MinWidth { get; set; }

        internal double MinHeight { get; set; }

        /// <summary>Gets or sets Float, Left or Right, as the tool asked; null where it asked for none.</summary>
        internal string Dock { get; set; }

        /// <summary>Gets or sets the side of the floating title strip the tool asked for; null for where the set is.</summary>
        internal string TitleSide { get; set; }

        internal bool DocksLeft { get; set; } = true;

        internal bool DocksRight { get; set; } = true;

        /// <summary>Gets or sets whether the keyboard stays in the set once a click there has drawn.</summary>
        internal bool KeepFocus { get; set; }

        internal ICadToolPaletteOwner Owner { get; set; }
    }

    /// <summary>What the window tells the tool of its set.</summary>
    internal interface ICadToolPaletteOwner
    {
        /// <summary>A workspace switched to keeps it open or closed.</summary>
        void Show(bool open);

        /// <summary>The user closed it: the cross, or Close of its menu.</summary>
        void Closed();

        /// <summary>The user chose another palette.</summary>
        void Activated(int index);

        /// <summary>Whether it is shown, where it is or how large it is may have changed.</summary>
        void Changed();

        /// <summary>The keyboard came into it.</summary>
        void Focused();

        /// <summary>F1 in it; false where the tool has nothing to say.</summary>
        bool Help();

        /// <summary>A drag of its title began (true) or ended.</summary>
        void Moving(bool begins);

        /// <summary>The app's window moved.</summary>
        void HostMoved();

        /// <summary>The items the tool adds to the palette's menu.</summary>
        IReadOnlyList<CadToolMenuItem> MenuItems();
    }

    /// <summary>
    /// A drag a tool started, as the window tells it of the drawing. The keys held and the effects are the numbers of
    /// Windows; the point is in pixels of the screen.
    /// </summary>
    internal interface ICadToolDrag
    {
        /// <summary>It is over the drawing; gives the effect of a drop there, 0 for none.</summary>
        int Over(int keyState, int x, int y);

        /// <summary>It is no longer over the drawing.</summary>
        void Leave();

        /// <summary>It was let go over the drawing; gives the effect taken.</summary>
        int Drop(int keyState, int x, int y);
    }

    /// <summary>Where a set is, as the window has it.</summary>
    internal sealed class CadToolPalettePlace
    {
        /// <summary>Gets or sets whether it is open and not hidden by CLEANSCREEN or HIDEPALETTES.</summary>
        internal bool Shown { get; set; }

        /// <summary>Gets or sets Float, Left or Right.</summary>
        internal string Where { get; set; } = CadPaletteState.Float;

        internal double Left { get; set; }

        internal double Top { get; set; }

        internal double Width { get; set; }

        internal double Height { get; set; }

        /// <summary>Gets or sets the size of what a palette of it shows in, without the title and the tabs.</summary>
        internal double ContentWidth { get; set; }

        internal double ContentHeight { get; set; }

        /// <summary>Gets or sets the side the floating title strip stands on, Left or Right.</summary>
        internal string TitleSide { get; set; } = CadPaletteState.Left;

        /// <summary>Gets or sets the handle of the window it is in: its own while it floats, else the app's.</summary>
        internal IntPtr Handle { get; set; }
    }

    /// <summary>The window that shows the tools' sets of palettes. Its members are called on the window's thread.</summary>
    internal interface ICadToolPaletteWindow
    {
        /// <summary>Shows a set as it was left, else as the tool asks; a set shown already is shown again where hidden.</summary>
        void Open(CadToolPaletteSet set);

        /// <summary>Takes a set away, by the tool: it is no close of the user's.</summary>
        /// <param name="set">The set.</param>
        /// <param name="stays">Whether the set is still left open for the next start: the app or the tool ends.</param>
        void Close(CadToolPaletteSet set, bool stays);

        /// <summary>The name, the palettes, the one shown or the least size changed.</summary>
        void Refresh(CadToolPaletteSet set);

        /// <summary>The tool docked, floated, moved or sized a set that is open.</summary>
        void Place(CadToolPaletteSet set, bool dock, bool move, bool size);

        /// <summary>Where a set is; null where it is not open here.</summary>
        CadToolPalettePlace Read(CadToolPaletteSet set);

        /// <summary>Lays the palettes out again.</summary>
        void Arrange();

        /// <summary>
        /// The tool's code acts on the drawing: the keyboard leaves a tool's palette for the drawing. For a question of the
        /// drawing always; else only from a button, and not where the set keeps it.
        /// </summary>
        void GiveKeyboardBack(bool question);
    }
}
