using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    // What a tool of OpenCAD2D.Mgd asks the window to show and hold: its dialogs of colour, linetype and lineweight, its
    // items of the right-click menu, its panes and tray items of the status bar. Core knows no window: the presenter draws
    // them in its own look.

    /// <summary>Which dialog a tool asks for with the TOOLPICK request.</summary>
    internal enum CadToolPickKind
    {
        Color,
        Linetype,
        Lineweight,
    }

    /// <summary>
    /// What a tool hands the window with the TOOLPICK request: what the dialog opens on and offers. The window writes the
    /// choice back and sets <see cref="Accepted"/>; a dialog cancelled leaves it false.
    /// </summary>
    internal sealed class CadToolPick
    {
        internal CadToolPick(CadToolPickKind kind) => Kind = kind;

        internal CadToolPickKind Kind { get; }

        /// <summary>Gets or sets whether ByLayer and ByBlock are offered.</summary>
        internal bool OffersByLayerAndByBlock { get; set; } = true;

        /// <summary>Gets or sets the colour.</summary>
        internal DxfColor Color { get; set; }

        /// <summary>Gets or sets whether the Index Color tab is shown.</summary>
        internal bool IndexTab { get; set; } = true;

        /// <summary>Gets or sets whether the True Color tab is shown.</summary>
        internal bool TrueColorTab { get; set; } = true;

        /// <summary>Gets or sets the name of the linetype; null for the current one.</summary>
        internal string Linetype { get; set; }

        /// <summary>Gets or sets the lineweight.</summary>
        internal DxfLineWeight Lineweight { get; set; }

        internal bool Accepted { get; set; }
    }

    /// <summary>An item a tool adds to the right-click menu of the canvas.</summary>
    internal sealed class CadToolMenuItem
    {
        internal string Text { get; set; } = string.Empty;

        /// <summary>Gets or sets the picture beside the words, a PNG; null for none.</summary>
        internal byte[] Icon { get; set; }

        /// <summary>Gets or sets the letter of the words typed to choose it; '\0' for none.</summary>
        internal char AccessKey { get; set; }

        internal bool IsEnabled { get; set; } = true;

        internal bool IsChecked { get; set; }

        /// <summary>Gets or sets what choosing it does; null for a separator and for an item that only opens a menu.</summary>
        internal Action Run { get; set; }

        internal IReadOnlyList<CadToolMenuItem> Items { get; set; } = Array.Empty<CadToolMenuItem>();

        internal bool IsSeparator { get; set; }
    }

    /// <summary>A pane or a tray item a tool put on the status bar, as it is now.</summary>
    internal sealed class CadStatusItem
    {
        internal bool IsTray { get; set; }

        internal string Text { get; set; } = string.Empty;

        internal string ToolTip { get; set; } = string.Empty;

        /// <summary>Gets or sets its picture, a PNG; null for none.</summary>
        internal byte[] Icon { get; set; }

        internal bool IsEnabled { get; set; } = true;

        /// <summary>Gets or sets the least width, 0 for none.</summary>
        internal int MinimumWidth { get; set; }

        /// <summary>Gets or sets the greatest width, 0 for none.</summary>
        internal int MaximumWidth { get; set; }

        internal bool HasBorder { get; set; } = true;

        /// <summary>Gets or sets whether it is drawn pressed in.</summary>
        internal bool IsPoppedOut { get; set; }

        /// <summary>
        /// Gets or sets what a press on it is told: the button (0 left, 1 right, 2 middle), whether it is the second of a
        /// double click, and where, from the status bar's top left corner.
        /// </summary>
        internal Action<int, bool, int, int> Pressed { get; set; }

        /// <summary>Gets or sets the tool's own object, which its bubbles are shown by.</summary>
        internal object Source { get; set; }
    }

    /// <summary>A bubble a tray item shows.</summary>
    internal sealed class CadStatusBubble
    {
        internal string Title { get; set; } = string.Empty;

        internal string Text { get; set; } = string.Empty;

        internal string Text2 { get; set; } = string.Empty;

        internal string HyperText { get; set; } = string.Empty;

        internal string HyperLink { get; set; } = string.Empty;

        /// <summary>Gets or sets the sign: 0 none, 1 information, 2 critical, 3 warning.</summary>
        internal int IconType { get; set; }

        /// <summary>Gets or sets the tray item's own object, above whose picture the bubble stands.</summary>
        internal object Source { get; set; }

        /// <summary>Gets or sets what is told once the bubble has gone: 3 closed by the user, 4 timed out, 5 its link.</summary>
        internal Action<int> Closed { get; set; }
    }
}
