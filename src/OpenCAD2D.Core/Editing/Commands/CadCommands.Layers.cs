using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The layer commands of the Layers panel that act on the layer of an object picked: LAYOFF and LAYFRZ, a layer for each
    /// pick until Enter; LAYLCK and LAYULK, one; LAYISO, every layer but those of the objects selected off; and those that act
    /// on all: LAYON, LAYTHW, and LAYUNISO, which turns on what LAYISO turned off; and LAYERP, which puts back the last change to
    /// the settings of layers, and LAYERPMODE, which turns keeping them on or off. Each run is one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The prefixes LAYISO remembers isolated layers and the previous current layer under, for LAYUNISO.</summary>
        private const string Isolated = "layiso:";
        private const string IsolatedState = "layiso:state:";
        private const string IsolatedVpFreeze = "layiso:vpf:";
        private const string IsolatedCurrent = "layiso:clayer:";

        // The settings of LAYOFF and LAYFRZ, kept for the session as AutoCAD keeps them for each: how an object in a paper space
        // viewport is treated (0 Vpfreeze, 1 Off at LAYOFF and Freeze at LAYFRZ, which says Off for both) and how deep a pick in
        // a block goes (0 Block, 1 Entity, 2 None). A pick takes the layer of the object by them (LayerPicked).
        private static readonly string[] BlockNesting = { "Block", "Entity", "None" };

        /// <summary>A layer LAYOFF or LAYFRZ changed, with the viewport it was frozen in where it was frozen in one alone, for U.</summary>
        private sealed class LayerChanged
        {
            public LayerChanged(string name, string viewport)
            {
                Name = name;
                Viewport = viewport;
            }

            public string Name { get; }

            public string Viewport { get; }
        }

        /// <summary>"Current settings: Viewports=Vpfreeze, Block nesting level=Block", written by LAYOFF and LAYFRZ before they ask.</summary>
        private static void WriteLayerSettings(CadCommandContext c, string key)
        {
            c.Write(
                "Current settings: Viewports="
                    + (c.Remembered(key + ".viewports", 0.0) > 0.5 ? "Off" : "Vpfreeze")
                    + ", Block nesting level="
                    + BlockNesting[(int)c.Remembered(key + ".block", 0.0)]
            );
        }

        /// <summary>
        /// The Settings option of LAYOFF and LAYFRZ: "Enter setting type for [Viewports/Block selection]:", then
        /// "In paper space viewport use [Vpfreeze/Off] &lt;Vpfreeze&gt;:" (Freeze in place of Off at LAYFRZ) or "Enter Block
        /// Selection nesting level [Block/Entity/None] &lt;Block&gt;:", each answered by a keyword or Enter, which keeps the
        /// setting; text that is none is "Invalid option keyword." and asked again. The prompt for the object comes back.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerSettings(CadCommandContext c, string key, string offWord)
        {
            yield return CadPrompt.ForKeyword("Enter setting type for", new[] { "Viewports", "Block selection" });

            if (c.Input.Is("Viewports"))
            {
                double now = c.Remembered(key + ".viewports", 0.0);
                yield return CadPrompt.ForKeyword(
                    "In paper space viewport use",
                    offWord == "Off" ? new[] { "Vpfreeze", "Off" } : new[] { offWord, "Vpfreeze" },
                    now > 0.5 ? offWord : "Vpfreeze"
                );

                if (c.Input.Kind == CadInputKind.Keyword)
                {
                    c.Remember(key + ".viewports", c.Input.Is("Vpfreeze") ? 0.0 : 1.0);
                }
            }
            else if (c.Input.Is("Block selection"))
            {
                int now = (int)c.Remembered(key + ".block", 0.0);
                yield return CadPrompt.ForKeyword(
                    "Enter Block Selection nesting level",
                    BlockNesting,
                    BlockNesting[now]
                );

                if (c.Input.Kind == CadInputKind.Keyword)
                {
                    c.Remember(key + ".block", Array.IndexOf(BlockNesting, c.Input.Text));
                }
            }
        }

        private static IEnumerable<CadPrompt> LayerOff(CadCommandContext c)
        {
            var done = new List<LayerChanged>();
            WriteLayerSettings(c, "layoff");
            c.OpenUndoStep();

            while (true)
            {
                yield return CadPrompt
                    .ForEntity("Select an object on the layer to be turned off", new[] { "Settings", "Undo" })
                    .Expecting("Settings")
                    .MissingWith("Nothing Selected.");

                if (c.Input.Is("Settings"))
                {
                    foreach (CadPrompt prompt in LayerSettings(c, "layoff", "Off"))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    UndoLayer(c, done, n => CadLayerEditor.SetOn(c.Document, n, true));
                    continue;
                }

                string name = LayerOf(c, "layoff");

                if (name == null)
                {
                    yield break;
                }

                // In a viewport worked through, Viewports=Vpfreeze freezes the layer in that viewport alone.
                DxfViewport viewport = ViewportToFreezeIn(c, "layoff");

                if (string.Equals(name, c.Database.Clayer, StringComparison.OrdinalIgnoreCase))
                {
                    yield return CadPrompt.ForKeyword(
                        "Layer \""
                            + name
                            + "\" is current, do you want to "
                            + (viewport != null ? "Vpfreeze it" : "turn it off")
                            + "?",
                        new[] { "Yes", "No" },
                        "No"
                    );

                    if (!c.Input.Is("Yes"))
                    {
                        continue;
                    }
                }

                if (viewport != null)
                {
                    FreezeInViewport(c, done, viewport, name, "LAYOFF");
                    continue;
                }

                ChangeLayer(c, done, name, CadLayerEditor.SetOn(c.Document, name, false), "turned off");
            }
        }

        private static IEnumerable<CadPrompt> LayerFreeze(CadCommandContext c)
        {
            var done = new List<LayerChanged>();
            WriteLayerSettings(c, "layfrz");
            c.OpenUndoStep();

            while (true)
            {
                yield return CadPrompt
                    .ForEntity("Select an object on the layer to be frozen", new[] { "Settings", "Undo" })
                    .Expecting("Settings")
                    .MissingWith("Nothing Selected.");

                if (c.Input.Is("Settings"))
                {
                    foreach (CadPrompt prompt in LayerSettings(c, "layfrz", "Freeze"))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                if (c.Input.Is("Undo"))
                {
                    UndoLayer(c, done, n => CadLayerEditor.SetFrozen(c.Document, n, false));
                    continue;
                }

                string name = LayerOf(c, "layfrz");

                if (name == null)
                {
                    yield break;
                }

                DxfViewport viewport = ViewportToFreezeIn(c, "layfrz");
                bool current = string.Equals(name, c.Database.Clayer, StringComparison.OrdinalIgnoreCase);

                if (current && viewport != null)
                {
                    yield return CadPrompt.ForKeyword(
                        "Layer \"" + name + "\" is current, do you want to Vpfreeze it?",
                        new[] { "Yes", "No" },
                        "No"
                    );

                    if (!c.Input.Is("Yes"))
                    {
                        continue;
                    }
                }
                else if (current)
                {
                    // LAYFRZ words it with one space after the full stop, where -LAYER and the Layer manager have two.
                    c.Write("Cannot freeze layer \"" + name + "\". It is the CURRENT layer.");
                    continue;
                }

                if (viewport != null)
                {
                    FreezeInViewport(c, done, viewport, name, "LAYFRZ");
                    continue;
                }

                ChangeLayer(c, done, name, CadLayerEditor.SetFrozen(c.Document, name, true), "frozen");
            }
        }

        /// <summary>
        /// The viewport LAYOFF or LAYFRZ freezes a layer in: the one worked through, where its Viewports setting is Vpfreeze, as
        /// AutoCAD 2021 does for an object picked in a paper space viewport; null where the layer is turned off or frozen
        /// everywhere, with the setting at Off or Freeze, in model space, and on the paper of a layout.
        /// </summary>
        private static DxfViewport ViewportToFreezeIn(CadCommandContext c, string key) =>
            c.Remembered(key + ".viewports", 0.0) > 0.5 ? null : c.Document.ActiveViewport;

        /// <summary>Freezes the layer in a viewport as LAYOFF and LAYFRZ with Vpfreeze do: "Layer "WALLS" has been frozen in this viewport."</summary>
        private static void FreezeInViewport(
            CadCommandContext c,
            List<LayerChanged> done,
            DxfViewport viewport,
            string name,
            string command
        )
        {
            CadEditResult result = CadViewportLayerEditor.SetFrozen(
                c.Document,
                new[] { viewport.Handle },
                new[] { name },
                true,
                command
            );

            if (result.Succeeded)
            {
                done.Add(new LayerChanged(name, viewport.Handle));
                c.Write("Layer \"" + name + "\" has been frozen in this viewport.");
            }
            else
            {
                c.Write(result.Message);
            }
        }

        private static IEnumerable<CadPrompt> LayerLock(CadCommandContext c, bool locked)
        {
            string name;

            // Enter picks nothing: "Nothing selected." and the prompt again, as AutoCAD 2021 asks until an object or Esc.
            while (true)
            {
                yield return CadPrompt
                    .ForEntity(
                        locked
                            ? "Select an object on the layer to be locked"
                            : "Select an object on the layer to be unlocked"
                    )
                    .Expecting("Last")
                    .MissingWith("Nothing Selected.");
                name = LayerOf(c);

                if (name != null || !c.Input.IsNone)
                {
                    break;
                }

                c.Write("Nothing selected.");
            }

            if (name != null)
            {
                c.OpenUndoStep();
                ChangeLayer(
                    c,
                    new List<LayerChanged>(),
                    name,
                    CadLayerEditor.SetLocked(c.Document, name, locked),
                    locked ? "locked" : "unlocked"
                );
            }
        }

        /// <summary>LAYON and LAYTHW: every layer turned on, or thawed.</summary>
        private static IEnumerable<CadPrompt> LayersAll(CadCommandContext c, bool thaw)
        {
            c.OpenUndoStep();

            // The layers are all changed in one edit, so that the window is told once and not once for each layer.
            var changing = new List<string>();

            foreach (DxfLayerTableRecord layer in c.Database.LayerTable)
            {
                if (!string.IsNullOrWhiteSpace(layer.Name) && (thaw ? layer.IsFrozen : layer.IsOff))
                {
                    changing.Add(layer.Name);
                }
            }

            changing.Sort(StringComparer.Ordinal);
            CadEditResult result = thaw
                ? CadLayerEditor.SetFrozen(c.Document, changing, false)
                : CadLayerEditor.SetOn(c.Document, changing, true);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
            }

            c.Write(thaw ? "All layers have been thawed." : "All layers have been turned on.");
            yield break;
        }

        // The session keys of the LAYISO setting (mode 1 is Lock and fade; viewports 1 is Off and 0 is Vpfreeze, the default), which
        // MainViewModel keeps in the settings between sessions.
        internal const string LayerIsolateModeKey = "layiso.mode";
        internal const string LayerIsolateViewportsKey = "layiso.viewports";

        /// <summary>
        /// LAYISO: isolates the layers of selected objects by turning off (or VP-freezing) or locking and fading all other
        /// layers, with AutoCAD 2021's Settings [Off/Lock and fade] options, current-layer switch and wording.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerIsolate(CadCommandContext c)
        {
            bool lockMode = c.Remembered(LayerIsolateModeKey, 0.0) > 0.5;
            bool vpOff = c.Remembered(LayerIsolateViewportsKey, 0.0) > 0.5;
            c.Write(
                lockMode
                    ? "Current setting: Lock layers, Fade="
                        + Math.Abs(c.Document.LayerLockFadeControl).ToString(CultureInfo.InvariantCulture)
                    : "Current setting: Hide layers, Viewports=" + (vpOff ? "Off" : "Vpfreeze")
            );

            while (true)
            {
                foreach (
                    CadPrompt prompt in c.SelectFirst(
                        CadPrompt.ForSelection("Select objects on the layer(s) to be isolated", new[] { "Settings" })
                    )
                )
                {
                    yield return prompt;
                }

                if (c.Input.Is("Settings"))
                {
                    foreach (CadPrompt prompt in LayerIsolateSettings(c))
                    {
                        yield return prompt;
                    }

                    continue;
                }

                break;
            }

            if (c.Input.Kind != CadInputKind.Selection || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            var keptOrder = new List<string>();
            var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in c.Input.Handles)
            {
                DxfEntity entity = c.Document.FindEntity(handle);

                if (entity != null && c.Database.LayerTable.Has(entity.Layer))
                {
                    string canonical = c.Database.LayerTable[entity.Layer].Name;

                    if (kept.Add(canonical))
                    {
                        keptOrder.Add(canonical);
                    }
                }
            }

            if (kept.Count == 0)
            {
                yield break;
            }

            lockMode = c.Remembered(LayerIsolateModeKey, 0.0) > 0.5;
            vpOff = c.Remembered(LayerIsolateViewportsKey, 0.0) > 0.5;
            c.OpenUndoStep();
            SortedDictionary<string, double> before = IsolationKeys(c);
            List<KeyValuePair<string, double>> states = LayerStatesNow(c);
            string previousCurrent = c.Database.Clayer;

            if (!kept.Contains(previousCurrent))
            {
                bool switched = false;

                foreach (string candidate in keptOrder)
                {
                    if (CadLayerEditor.SetCurrent(c.Document, candidate).Succeeded)
                    {
                        switched = true;
                        break;
                    }
                }

                if (switched)
                {
                    RememberPreviousIsolatedCurrent(c, previousCurrent);
                }
                else
                {
                    kept.Add(previousCurrent);
                }
            }

            DxfViewport viewport = !lockMode && !vpOff ? c.Document.ActiveViewport : null;

            // The layers not isolated are changed in one edit, so that the window is told once and not once for each layer.
            var others = new List<string>();

            foreach (DxfLayerTableRecord record in c.Database.LayerTable)
            {
                if (
                    !string.IsNullOrWhiteSpace(record.Name)
                    && !kept.Contains(record.Name)
                    && (
                        lockMode ? !record.IsLocked
                        : viewport != null ? !viewport.IsLayerFrozenInViewport(record)
                        : !record.IsOff
                    )
                )
                {
                    others.Add(record.Name);
                }
            }

            others.Sort(StringComparer.Ordinal);
            CadEditResult changed;

            if (others.Count == 0)
            {
                changed = CadEditResult.Done(Array.Empty<CadEditRecord>());
            }
            else if (lockMode)
            {
                changed = CadLayerEditor.SetLocked(c.Document, others, true);
            }
            else if (viewport != null)
            {
                changed = CadViewportLayerEditor.SetFrozen(
                    c.Document,
                    new[] { viewport.Handle },
                    others,
                    true,
                    "LAYISO"
                );
            }
            else
            {
                changed = CadLayerEditor.SetOn(c.Document, others, false);
            }

            if (changed.Succeeded && others.Count > 0)
            {
                // LAYUNISO undoes the last LAYISO alone, as AutoCAD 2021's: what an earlier one saved is let go.
                foreach (
                    string key in c
                        .Session.Remembered.Keys.Where(k =>
                            k.StartsWith(Isolated, StringComparison.Ordinal)
                            && !k.StartsWith(IsolatedCurrent, StringComparison.Ordinal)
                        )
                        .ToList()
                )
                {
                    c.Session.Remembered.Remove(key);
                }

                foreach (KeyValuePair<string, double> state in states)
                {
                    c.Remember(IsolatedState + state.Key, state.Value);
                }

                if (viewport != null)
                {
                    foreach (string name in others)
                    {
                        c.Remember(IsolatedVpFreeze + viewport.Handle + "|" + name, 1.0);
                    }
                }
            }

            RecordIsolation(c, "LAYISO", before);
            c.ClearsSelection = true;
            c.Write(
                keptOrder.Count == 1
                    ? "Layer " + keptOrder[0] + " has been isolated."
                    : keptOrder.Count.ToString(CultureInfo.InvariantCulture)
                        + " layers have been isolated. Layer "
                        + c.Database.Clayer
                        + " is current."
            );
        }

        /// <summary>Settings option of LAYISO: [Off/Lock and fade], then [Vpfreeze/Off] or fade value (0-90) updating LAYLOCKFADECTL.</summary>
        private static IEnumerable<CadPrompt> LayerIsolateSettings(CadCommandContext c)
        {
            bool lockMode = c.Remembered(LayerIsolateModeKey, 0.0) > 0.5;
            yield return CadPrompt.ForKeyword(
                "Enter setting for layers not isolated",
                new[] { "Off", "Lock and fade" },
                lockMode ? "Lock and fade" : "Off"
            );

            if (c.Input.Is("Off"))
            {
                c.Remember(LayerIsolateModeKey, 0.0);
                bool vpOff = c.Remembered(LayerIsolateViewportsKey, 0.0) > 0.5;
                yield return CadPrompt.ForKeyword(
                    "In paper space viewport use",
                    new[] { "Vpfreeze", "Off" },
                    vpOff ? "Off" : "Vpfreeze"
                );

                if (c.Input.Kind == CadInputKind.Keyword)
                {
                    c.Remember(LayerIsolateViewportsKey, c.Input.Is("Vpfreeze") ? 0.0 : 1.0);
                }
            }
            else if (c.Input.Is("Lock and fade"))
            {
                c.Remember(LayerIsolateModeKey, 1.0);
                int currentFade = Math.Abs(c.Document.LayerLockFadeControl);

                while (true)
                {
                    yield return CadPrompt
                        .ForInteger("Enter fade value (0-90)", null, currentFade.ToString(CultureInfo.InvariantCulture))
                        .Refusing("Requires an integer between 0 and 90.");

                    if (c.Input.IsNone)
                    {
                        c.Document.LayerLockFadeControl = currentFade;
                        yield break;
                    }

                    if (c.Input.Kind != CadInputKind.Number)
                    {
                        yield break;
                    }

                    int fade = (int)c.Input.Number;

                    if (fade >= 0 && fade <= 90)
                    {
                        c.Document.LayerLockFadeControl = fade;
                        yield break;
                    }

                    c.Write("Requires an integer between 0 and 90.");
                }
            }
        }

        private static void RememberPreviousIsolatedCurrent(CadCommandContext c, string previousCurrent)
        {
            foreach (
                string key in c
                    .Session.Remembered.Keys.Where(k => k.StartsWith(IsolatedCurrent, StringComparison.Ordinal))
                    .ToList()
            )
            {
                c.Session.Remembered.Remove(key);
            }

            c.Remember(IsolatedCurrent + previousCurrent, 1.0);
        }

        // Whether each layer is off (1), frozen (2) and locked (4) as it stands; what reads the keys sorts them.
        private static List<KeyValuePair<string, double>> LayerStatesNow(CadCommandContext c) =>
            c
                .Database.LayerTable.Select(r => new KeyValuePair<string, double>(
                    r.Name,
                    (r.IsOff ? 1 : 0) + (r.IsFrozen ? 2 : 0) + (r.IsLocked ? 4 : 0)
                ))
                .ToList();

        /// <summary>What LAYISO has saved of the layers it changed, the keys kept in the session, in the order of their names.</summary>
        private static SortedDictionary<string, double> IsolationKeys(CadCommandContext c) =>
            new SortedDictionary<string, double>(
                c.Session.Remembered.Where(pair => pair.Key.StartsWith(Isolated, StringComparison.Ordinal))
                    .ToDictionary(pair => pair.Key, pair => pair.Value),
                StringComparer.Ordinal
            );

        /// <summary>
        /// Puts what LAYISO and LAYUNISO saved in the undo step of the command running: U takes the saved layers back to what they
        /// were before it (nothing after a U of LAYISO, all of them after a U of LAYUNISO) and REDO puts them again, as AutoCAD 2021
        /// does (measured in accoreconsole).
        /// </summary>
        private static void RecordIsolation(
            CadCommandContext c,
            string command,
            SortedDictionary<string, double> before
        )
        {
            SortedDictionary<string, double> after = IsolationKeys(c);

            if (before.SequenceEqual(after))
            {
                return;
            }

            Dictionary<string, double> kept = c.Session.Remembered;
            c.Document.RecordSetting(
                command,
                "LAYISO",
                () => string.Join("|", before.Keys),
                () => { },
                (document, forward) =>
                {
                    foreach (string key in IsolationKeys(c).Keys)
                    {
                        kept.Remove(key);
                    }

                    foreach (KeyValuePair<string, double> pair in forward ? after : before)
                    {
                        kept[pair.Key] = pair.Value;
                    }
                },
                false,
                true,
                true
            );
        }

        /// <summary>
        /// LAYUNISO: every layer on, frozen and locked as it was before the last LAYISO, as AutoCAD 2021 restores them (a
        /// layer locked, frozen or turned off since among them; its colour and a layer made since stay), the viewport's layers
        /// LAYISO froze thawed, and the previous CLAYER restored.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerUnisolate(CadCommandContext c)
        {
            var keys = new List<string>();

            foreach (string key in c.Session.Remembered.Keys)
            {
                if (key.StartsWith(Isolated, StringComparison.Ordinal))
                {
                    keys.Add(key);
                }
            }

            if (keys.Count == 0)
            {
                c.Write("No layers to restore from LAYISO command.");
                yield break;
            }

            keys.Sort(StringComparer.Ordinal);
            c.OpenUndoStep();
            SortedDictionary<string, double> before = IsolationKeys(c);
            string restoreCurrent = null;

            // What is restored is changed in one edit for each kind, so that the window is told three times at most and not once
            // for each layer: the layers locked, those turned off, and those frozen in a viewport, a viewport at a time.
            var present = new HashSet<string>(LayerNames(c), StringComparer.OrdinalIgnoreCase);
            var unlock = new List<string>();
            var lockAgain = new List<string>();
            var turnOn = new List<string>();
            var turnOff = new List<string>();
            var freeze = new List<string>();
            var unfreeze = new List<string>();
            var thaw = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);

            foreach (string key in keys)
            {
                double state = c.Remembered(key, 0.0);
                c.Session.Remembered.Remove(key);

                if (key.StartsWith(IsolatedCurrent, StringComparison.Ordinal))
                {
                    restoreCurrent = key.Substring(IsolatedCurrent.Length);
                }
                else if (key.StartsWith(IsolatedVpFreeze, StringComparison.Ordinal))
                {
                    string rest = key.Substring(IsolatedVpFreeze.Length);
                    int bar = rest.IndexOf('|');

                    if (bar > 0)
                    {
                        string vpHandle = rest.Substring(0, bar);

                        if (!thaw.TryGetValue(vpHandle, out List<string> names))
                        {
                            names = new List<string>();
                            thaw[vpHandle] = names;
                        }

                        AddLayerOf(present, names, rest.Substring(bar + 1));
                    }
                }
                else if (key.StartsWith(IsolatedState, StringComparison.Ordinal))
                {
                    string name = key.Substring(IsolatedState.Length);

                    if (present.Contains(name))
                    {
                        var record = c.Database.LayerTable[name];
                        int was = (int)state;

                        if (record.IsOff != ((was & 1) != 0))
                        {
                            ((was & 1) != 0 ? turnOff : turnOn).Add(record.Name);
                        }

                        if (record.IsFrozen != ((was & 2) != 0))
                        {
                            ((was & 2) != 0 ? freeze : unfreeze).Add(record.Name);
                        }

                        if (record.IsLocked != ((was & 4) != 0))
                        {
                            ((was & 4) != 0 ? lockAgain : unlock).Add(record.Name);
                        }
                    }
                }
            }

            // The current layer first: it cannot be frozen, and what was current may be.
            if (unfreeze.Count > 0)
            {
                CadLayerEditor.SetFrozen(c.Document, unfreeze, false);
            }

            if (restoreCurrent != null && c.Database.LayerTable.Has(restoreCurrent))
            {
                CadLayerEditor.SetCurrent(c.Document, restoreCurrent);
            }

            if (unlock.Count > 0)
            {
                CadLayerEditor.SetLocked(c.Document, unlock, false);
            }

            if (lockAgain.Count > 0)
            {
                CadLayerEditor.SetLocked(c.Document, lockAgain, true);
            }

            foreach (KeyValuePair<string, List<string>> viewport in thaw)
            {
                CadViewportLayerEditor.SetFrozen(c.Document, new[] { viewport.Key }, viewport.Value, false, "LAYUNISO");
            }

            if (turnOn.Count > 0)
            {
                CadLayerEditor.SetOn(c.Document, turnOn, true);
            }

            if (turnOff.Count > 0)
            {
                CadLayerEditor.SetOn(c.Document, turnOff, false);
            }

            if (freeze.Count > 0)
            {
                CadLayerEditor.SetFrozen(c.Document, freeze, true);
            }

            RecordIsolation(c, "LAYUNISO", before);
            c.Write("Layers isolated by LAYISO command have been restored.");
        }

        /// <summary>
        /// LAYERP: the last change or set of changes to the settings of layers undone, as AutoCAD 2021 words it; one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> LayerPrevious(CadCommandContext c)
        {
            var notes = new List<string>();
            CadEditResult result = c.Document.RestorePreviousLayers(notes);

            if (!result.Succeeded)
            {
                c.Write(result.Message);
                yield break;
            }

            c.Write("Restored previous layer status.");

            foreach (string note in notes)
            {
                c.Write(note);
            }
        }

        /// <summary>LAYERPMODE: turns the tracking of layer changes on or off, as AutoCAD 2021's command does; the mode it has is the default.</summary>
        private static IEnumerable<CadPrompt> LayerPreviousMode(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                "Enter LAYERP mode",
                new[] { "ON", "OFF" },
                c.Document.LayerPreviousMode ? "ON" : "OFF"
            );
            c.Document.LayerPreviousMode = c.Input.Is("ON");
        }

        /// <summary>
        /// The layer of the object the last prompt picked, by its name in the table; null where none was picked. Given the key of
        /// LAYOFF or LAYFRZ, a pick on a block reference takes the layer by their Block selection setting, as AutoCAD 2021 does
        /// (<see cref="CadDocument.FindNestedLayer"/>): Block the reference the object picked is in, the innermost, Entity the
        /// object itself, None the reference picked. An object of an external reference is on the layer of its drawing under
        /// the reference's name (<c>grid|WALL</c>, and <c>column|WALL</c> for one of a reference inside it), and that layer is the
        /// one turned off, not the layer of the reference; where the drawing has no record of that layer (a file a program that
        /// keeps no xref-dependent layers wrote), the layer of the reference the object is in is taken, the nested one for an
        /// object of a reference inside a reference, and the command says so.
        /// </summary>
        private static string LayerOf(CadCommandContext c, string key = null)
        {
            DxfEntity entity =
                c.Input.Kind == CadInputKind.Selection ? c.Document.FindEntity(c.Input.Handles[0]) : null;
            string layer = entity?.Layer;
            string holder = layer;

            if (key != null && entity is DxfBlockReference top && c.Input.IsPickedAt)
            {
                int nesting = (int)c.Remembered(key + ".block", 0.0);

                if (nesting != 2)
                {
                    layer = c.Document.FindNestedLayer(
                        top,
                        c.Input.Point,
                        c.Session.PickAperture,
                        nesting == 1,
                        out holder
                    );
                }
            }

            // An xref-dependent layer the drawing has no record of (a file written by a program that does not keep them): the
            // layer of the reference the object is in is taken, that of the one nested where the object is in one nested, and
            // that of the reference picked where it has no record of that either or the nested one is on layer 0 (it takes the layer of the
            // reference that holds it); the command says so.
            if (layer != null && entity != null && layer.IndexOf('|') >= 0 && !c.Database.LayerTable.Has(layer))
            {
                string instead = holder != "0" && c.Database.LayerTable.Has(holder) ? holder : entity.Layer;

                if (c.Database.LayerTable.Has(instead))
                {
                    c.Write(
                        "Layer \"" + layer + "\" is not in the drawing: the layer of the external reference is used."
                    );
                    layer = instead;
                }
            }

            return layer == null || !c.Database.LayerTable.Has(layer) ? null : c.Database.LayerTable[layer].Name;
        }

        private static void ChangeLayer(
            CadCommandContext c,
            List<LayerChanged> done,
            string name,
            CadEditResult result,
            string what
        )
        {
            if (result.Succeeded)
            {
                done.Add(new LayerChanged(name, null));
                c.Write("Layer \"" + name + "\" has been " + what + ".");
            }
            else
            {
                c.Write(result.Message);
            }
        }

        private static void UndoLayer(CadCommandContext c, List<LayerChanged> done, Func<string, CadEditResult> back)
        {
            if (done.Count == 0)
            {
                c.Write("Everything has been undone.");
                return;
            }

            LayerChanged last = done[done.Count - 1];

            if (last.Viewport != null)
            {
                CadViewportLayerEditor.SetFrozen(
                    c.Document,
                    new[] { last.Viewport },
                    new[] { last.Name },
                    false,
                    c.Command.Name
                );
            }
            else
            {
                back(last.Name);
            }

            done.RemoveAt(done.Count - 1);
        }

        /// <summary>The names of the layers of the drawing, in ordinal order.</summary>
        private static List<string> LayerNames(CadCommandContext c)
        {
            var names = new List<string>();

            foreach (DxfLayerTableRecord layer in c.Database.LayerTable)
            {
                names.Add(layer.Name);
            }

            names.Sort(StringComparer.Ordinal);
            return names;
        }

        /// <summary>Adds the name of a layer to a list where the drawing still has the layer, as the names of its layers say.</summary>
        private static void AddLayerOf(HashSet<string> present, List<string> names, string name)
        {
            if (!string.IsNullOrWhiteSpace(name) && present.Contains(name))
            {
                names.Add(name);
            }
        }
    }
}
