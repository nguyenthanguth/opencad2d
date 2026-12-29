using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    /// <summary>
    /// What the settings keep of a tool's set of palettes with a Guid beside where it is docked: whether it was left open,
    /// the command that shows it and where it floated. It is not changed once made: a change is a new one in its place.
    /// </summary>
    internal sealed class CadToolPaletteKept
    {
        internal CadToolPaletteKept(bool open, string command, CadWindowPlacement window)
        {
            Open = open;
            Command = command ?? string.Empty;
            Window = window;
        }

        internal bool Open { get; }

        internal string Command { get; }

        internal CadWindowPlacement Window { get; }

        internal CadToolPaletteKept WithOpen(bool open) => new CadToolPaletteKept(open, Command, Window);

        internal CadToolPaletteKept WithWindow(CadWindowPlacement window) =>
            new CadToolPaletteKept(Open, Command, window);
    }

    public sealed partial class GlobalSettings
    {
        private const string ToolGroup = "kept";
        private const string StateGroup = "palette";

        private Dictionary<string, CadToolPaletteKept> _toolPalettes = new Dictionary<string, CadToolPaletteKept>(
            StringComparer.Ordinal
        );

        /// <summary>Gets the keys of the tools' sets of palettes that are kept, in ordinal order.</summary>
        internal IReadOnlyList<string> ToolPaletteKeys =>
            _toolPalettes.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

        /// <summary>Gets what is kept of a tool's set of palettes; null for one never shown.</summary>
        internal CadToolPaletteKept ToolPalette(string key) =>
            _toolPalettes.TryGetValue(key, out CadToolPaletteKept kept) ? kept : null;

        internal void KeepToolPalette(string key, CadToolPaletteKept kept) => _toolPalettes[key] = kept;

        // A set the other settings never heard of stays as it is: a workspace saved before a tool was loaded moves none of
        // its palettes.
        private void CopyToolPalettesTo(GlobalSettings copy)
        {
            var entries = new Dictionary<string, CadToolPaletteKept>(_toolPalettes, StringComparer.Ordinal);

            foreach (KeyValuePair<string, CadToolPaletteKept> own in copy._toolPalettes)
            {
                if (!entries.ContainsKey(own.Key))
                {
                    entries.Add(own.Key, own.Value);
                }
            }

            // A dictionary of its own: a clone shares this one until here.
            copy._toolPalettes = entries;
        }

        private void WriteToolPalettes(JsonText w)
        {
            // A set with no Guid is of this run only.
            foreach (string key in _palettes.Keys.OrderBy(k => k, StringComparer.Ordinal))
            {
                if (key.StartsWith(CadToolPaletteSet.KeptPrefix, StringComparison.Ordinal))
                {
                    WritePalette(w, key, _palettes[key]);
                }
            }

            foreach (string key in ToolPaletteKeys)
            {
                if (key.StartsWith(CadToolPaletteSet.KeptPrefix, StringComparison.Ordinal))
                {
                    CadToolPaletteKept kept = _toolPalettes[key];
                    w.Open(ToolGroup + key);
                    w.Value("open", kept.Open);
                    w.Value("command", kept.Command);
                    WritePlacement(w, "window", kept.Window);
                    w.Close();
                }
            }
        }

        private sealed partial class Reader
        {
            private void ReadToolPalettes()
            {
                string states = StateGroup + CadToolPaletteSet.KeptPrefix;
                string entries = ToolGroup + CadToolPaletteSet.KeptPrefix;

                foreach (KeyValuePair<string, object> member in _root.Members)
                {
                    if (member.Key.StartsWith(states, StringComparison.Ordinal))
                    {
                        ReadPalette(member.Key.Substring(StateGroup.Length));
                    }
                    else if (member.Key.StartsWith(entries, StringComparison.Ordinal))
                    {
                        string group = member.Key;
                        bool open = false;
                        string command = string.Empty;
                        Flag(group, "open", v => open = v);
                        Text(group, "command", v => command = v);
                        CadWindowPlacement window = null;

                        if (member.Value is JsonObject kept && kept.ContainsKey("window"))
                        {
                            window = new Reader(kept, _path, _s).ReadPlacement("window");
                        }

                        _s.KeepToolPalette(
                            group.Substring(ToolGroup.Length),
                            new CadToolPaletteKept(open, command, window)
                        );
                    }
                }
            }
        }
    }
}
