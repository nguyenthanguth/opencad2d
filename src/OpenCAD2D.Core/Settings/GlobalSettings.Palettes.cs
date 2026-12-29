using System;
using System.Collections.Generic;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    public sealed partial class GlobalSettings
    {
        /// <summary>The palettes that float or dock, in the order they stand at a side where nothing else tells them apart.</summary>
        internal static readonly IReadOnlyList<string> PaletteNames = new[]
        {
            "Properties",
            "ToolPalettes",
            "DesignCenter",
            "ExternalReferences",
            "SheetSetManager",
            "Blocks",
        };

        private Dictionary<string, CadPaletteState> _palettes = new Dictionary<string, CadPaletteState>(
            StringComparer.Ordinal
        );
        private double _paletteColumnWidth = 312.0;

        /// <summary>
        /// Gets or sets the width of the column of docked palettes on the side PROPERTIES does not call its own, in pixels, 180
        /// to 600: 312 by default. The other side is <see cref="PropertiesWidth"/> wide.
        /// </summary>
        internal double PaletteColumnWidth
        {
            get => _paletteColumnWidth;
            set => _paletteColumnWidth = Range(value, 180.0, 600.0, nameof(PaletteColumnWidth));
        }

        /// <summary>
        /// Gets or sets the width a column had before it was widened for DesignCenter, and whether that is
        /// <see cref="PropertiesWidth"/> rather than <see cref="PaletteColumnWidth"/>; null once it is back, or the column was
        /// resized since.
        /// </summary>
        internal (double From, bool OfProperties)? DesignCenterWidened { get; set; }

        /// <summary>
        /// Gets or sets whether the user has given <see cref="PropertiesWidth"/>'s column a width with DesignCenter in it:
        /// DesignCenter does not widen it again.
        /// </summary>
        internal bool PropertiesWidthSetWithDesignCenter { get; set; }

        /// <summary>Gets or sets the same of the other column, <see cref="PaletteColumnWidth"/> wide.</summary>
        internal bool PaletteColumnWidthSetWithDesignCenter { get; set; }

        /// <summary>Gets or sets where the floating Properties palette stood, as <see cref="DesignCenterWindow"/>.</summary>
        internal CadWindowPlacement PropertiesPaletteWindow { get; set; }

        /// <summary>Gets or sets where the tool palettes stood, as <see cref="DesignCenterWindow"/>.</summary>
        internal CadWindowPlacement ToolPalettesWindow { get; set; }

        /// <summary>
        /// Gets the state of a palette of <see cref="PaletteNames"/>. One never moved is as it has always been: Properties
        /// docked on the side <see cref="PropertiesOnLeft"/> says, the others floating.
        /// </summary>
        internal CadPaletteState PaletteState(string name)
        {
            _palettes.TryGetValue(name, out CadPaletteState kept);

            if (name != "Properties")
            {
                return kept
                    ?? new CadPaletteState(CadPaletteState.Float, CadPaletteState.Right, 0, 1.0, allowDocking: true);
            }

            // The side of Properties is PropertiesOnLeft, which files of before palettes floated keep it in.
            string side = PropertiesOnLeft ? CadPaletteState.Left : CadPaletteState.Right;
            return kept == null
                ? new CadPaletteState(side, side, 0, 1.0, allowDocking: true)
                : new CadPaletteState(
                    kept.IsFloating ? CadPaletteState.Float : side,
                    side,
                    kept.Order,
                    kept.Share,
                    kept.AllowDocking
                );
        }

        /// <summary>Keeps the state of a palette; the side of Properties goes into <see cref="PropertiesOnLeft"/> too.</summary>
        internal void KeepPaletteState(string name, CadPaletteState state)
        {
            _palettes[name] = state;

            if (name == "Properties")
            {
                PropertiesOnLeft = state.Side == CadPaletteState.Left;
            }
        }

        private void CopyPalettesTo(GlobalSettings copy)
        {
            var states = new Dictionary<string, CadPaletteState>(_palettes, StringComparer.Ordinal);

            // As the entries of the tools' sets: what the other settings never heard of stays.
            foreach (KeyValuePair<string, CadPaletteState> own in copy._palettes)
            {
                if (CadToolPaletteSet.IsToolKey(own.Key) && !states.ContainsKey(own.Key))
                {
                    states.Add(own.Key, own.Value);
                }
            }

            copy._palettes = states;
            CopyToolPalettesTo(copy);
            copy.DesignCenterWidened = DesignCenterWidened;
            copy.PropertiesWidthSetWithDesignCenter = PropertiesWidthSetWithDesignCenter;
            copy.PaletteColumnWidthSetWithDesignCenter = PaletteColumnWidthSetWithDesignCenter;
        }

        /// <summary>
        /// Merges what is remembered of the two columns of palettes with the width it describes, after
        /// <see cref="MergeChanged"/> took the rest: where this copy changed a column's width, the file's note that the column
        /// was widened for DesignCenter and its mark of a width given with DesignCenter in it are this copy's. With one copy
        /// widening 312 to 500 and another then dragging the column to 350, the file holds 350 and no note.
        /// </summary>
        /// <param name="baseline">What this copy read last.</param>
        /// <param name="current">What it holds now.</param>
        /// <param name="disk">The file's content, before <see cref="MergeChanged"/>.</param>
        /// <param name="merged">The file's content, after it.</param>
        private static void MergeColumnNotes(
            JsonObject baseline,
            JsonObject current,
            (object Note, object Marks) disk,
            JsonObject merged
        )
        {
            var was = baseline.Get("designCenterWidened") as JsonObject;
            var mine = current.Get("designCenterWidened") as JsonObject;
            var theirs = disk.Note as JsonObject;
            var marks = new JsonObject();

            foreach (bool ofProperties in new[] { true, false })
            {
                string width = ofProperties ? "propertiesWidth" : "paletteColumnWidth";
                string mark = ofProperties ? "properties" : "column";
                bool resized = !JsonEquals(
                    (baseline.Get("panels") as JsonObject)?.Get(width),
                    (current.Get("panels") as JsonObject)?.Get(width)
                );
                bool Describes(JsonObject note) => note?.Get("ofProperties") is bool of && of == ofProperties;

                // A note of a width this copy wrote over goes, unless it is this copy's own; one this copy put back goes too.
                if (Describes(theirs) && (resized || (Describes(was) && mine == null)) && !Describes(mine))
                {
                    theirs = null;
                }

                if (Describes(mine) && (resized || !JsonEquals(was, mine)))
                {
                    theirs = mine;
                }

                bool before = (baseline.Get("designCenterWidthSet") as JsonObject)?.Get(mark) is true;
                bool now = (current.Get("designCenterWidthSet") as JsonObject)?.Get(mark) is true;
                bool onDisk = (disk.Marks as JsonObject)?.Get(mark) is true;

                if (resized || before != now ? now : onDisk)
                {
                    marks.Set(mark, true);
                }
            }

            merged.Remove("designCenterWidened");
            merged.Remove("designCenterWidthSet");

            if (theirs != null)
            {
                merged.Set("designCenterWidened", theirs);
            }

            if (marks.Members.Count > 0)
            {
                merged.Set("designCenterWidthSet", marks);
            }
        }

        private static void WritePalette(JsonText w, string name, CadPaletteState state)
        {
            w.Open(StateGroup + name);
            w.Value("dock", state.Dock);
            w.Value("side", state.Side);
            w.Value("order", state.Order);
            w.Value("share", state.Share);
            w.Value("allowDocking", state.AllowDocking);
            w.Close();
        }

        /// <summary>Writes a group for each palette that was moved, in the order of <see cref="PaletteNames"/>.</summary>
        private void WritePalettes(JsonText w)
        {
            foreach (string name in PaletteNames)
            {
                if (_palettes.TryGetValue(name, out CadPaletteState state))
                {
                    WritePalette(w, name, state);
                }
            }

            WriteToolPalettes(w);

            if (DesignCenterWidened is (double from, bool ofProperties))
            {
                w.Open("designCenterWidened");
                w.Value("from", from);
                w.Value("ofProperties", ofProperties);
                w.Close();
            }

            if (PropertiesWidthSetWithDesignCenter || PaletteColumnWidthSetWithDesignCenter)
            {
                // Only the marks that hold: an app that has one of them says nothing of the other column.
                w.Open("designCenterWidthSet");

                if (PropertiesWidthSetWithDesignCenter)
                {
                    w.Value("properties", true);
                }

                if (PaletteColumnWidthSetWithDesignCenter)
                {
                    w.Value("column", true);
                }

                w.Close();
            }
        }
    }
}
