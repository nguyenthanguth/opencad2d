using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Threading;
using GeometryHelper;
using OpenCAD2D.Plugins;
using OpenCAD2D.Remote;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The values of the settings the plugins and the Python tools declare, kept in <see cref="GlobalSettings.PluginSettings"/>
    /// by the settings store: a C# plugin that loads is given the values kept for it, Plugin Settings (opened from Load/Unload
    /// Applications) changes them, and a tool sets its own over the channel of the tools, from its own thread. The settings file
    /// is written on the window's thread after a value changes; an open dialog is told to read the values again.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private CadPluginSettingStore _pluginSettingStore;
        private readonly ConditionalWeakTable<CadPlugin, object> _settingsGiven =
            new ConditionalWeakTable<CadPlugin, object>();
        private int _pluginSettingsBatch;
        private int _pluginSettingsBatchThreadId;
        private bool _pluginSettingsBatchDirty;
        private bool _pluginSettingsSavePosted;
        private List<string> _syncedPluginSettings;
        private GlobalSettings _pendingSwapSettings;
        private int _pluginSettingsOwnerThreadId;
        private int _swapThreadId;
        private bool _backgroundStoreTouched;
        private IReadOnlyList<CadPluginSetting> _swapProbe;
        private readonly object _pluginSettingsGate = new object();

        /// <summary>Occurs, on the window's thread, when the value of a plugin's or a tool's setting changed and the settings file was written: an open Plugin Settings reads the values again.</summary>
        internal event EventHandler PluginSettingsChanged;

        /// <summary>Gets the store of the values of the plugins' settings, over the settings in use.</summary>
        internal CadPluginSettingStore PluginSettingStore
        {
            get
            {
                if (_pluginSettingStore == null)
                {
                    _pluginSettingsOwnerThreadId = Environment.CurrentManagedThreadId;
                    _syncedPluginSettings = _syncedPluginSettings ?? Volatile.Read(ref _settings)?.PluginSettings;
                    _pluginSettingStore = new CadPluginSettingStore(ReadSettingsForStore);
                    _pluginSettingStore.Changed += OnPluginSettingChanged;
                }

                return _pluginSettingStore;
            }
        }

        /// <summary>
        /// Called by <see cref="CadPluginSettingStore"/> while holding its internal lock. Serves the current settings,
        /// records when a background thread accessed the store, and executes any pending <see cref="SwapSettings"/>
        /// atomically inside the store's lock so no background write can land on an obsolete instance or be overwritten.
        /// </summary>
        private GlobalSettings ReadSettingsForStore()
        {
            GlobalSettings next = _pendingSwapSettings;

            if (next != null && Environment.CurrentManagedThreadId == _swapThreadId)
            {
                GlobalSettings previous = _settings;
                List<string> previousPluginSettings = previous?.PluginSettings;
                bool hadPendingToolSave;

                lock (_pluginSettingsGate)
                {
                    hadPendingToolSave = _pluginSettingsSavePosted;
                }

                if (
                    (_backgroundStoreTouched || hadPendingToolSave)
                    && previous != null
                    && _syncedPluginSettings != null
                    && !ReferenceEquals(previousPluginSettings, _syncedPluginSettings)
                )
                {
                    ApplyPluginSettingsDelta(next, _syncedPluginSettings, previousPluginSettings);
                }

                Volatile.Write(ref _settings, next);
                _syncedPluginSettings = next.PluginSettings;
                _backgroundStoreTouched = false;
                _pendingSwapSettings = null;
                return next;
            }

            if (
                (_pythonDispatcher != null && !_pythonDispatcher.CheckAccess())
                || (_pythonDispatcher == null && Environment.CurrentManagedThreadId != _pluginSettingsOwnerThreadId)
            )
            {
                _backgroundStoreTouched = true;
            }

            return Volatile.Read(ref _settings);
        }

        /// <summary>A value was set, on the window's thread or a tool's: the settings file is written on the window's thread, once for the values set while that waits to run.</summary>
        private void OnPluginSettingChanged(object sender, EventArgs e)
        {
            lock (_pluginSettingsGate)
            {
                if (_pluginSettingsBatch > 0 && Environment.CurrentManagedThreadId == _pluginSettingsBatchThreadId)
                {
                    _pluginSettingsBatchDirty = true;
                    return;
                }
            }

            if (_pythonDispatcher == null || _pythonDispatcher.CheckAccess())
            {
                SavePluginSettings();
                return;
            }

            lock (_pluginSettingsGate)
            {
                if (_pluginSettingsSavePosted)
                {
                    return;
                }

                _pluginSettingsSavePosted = true;
            }

            _pythonDispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(() =>
                {
                    lock (_pluginSettingsGate)
                    {
                        _pluginSettingsSavePosted = false;
                    }

                    SavePluginSettings();
                })
            );
        }

        private void SavePluginSettings()
        {
            // not translated: the reason a log of the settings gives
            ChangeSettings(s => { }, "a plugin setting was changed");
            _syncedPluginSettings = Volatile.Read(ref _settings)?.PluginSettings;
            PluginSettingsChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// Swaps <see cref="_settings"/> to <paramref name="next"/> while preserving any plugin setting writes made on a
        /// background tool thread either right before or concurrently with <see cref="ApplySettings"/>.
        /// </summary>
        private void SwapSettings(GlobalSettings next)
        {
            if (_pluginSettingStore == null)
            {
                Volatile.Write(ref _settings, next);
                _syncedPluginSettings = next.PluginSettings;
                return;
            }

            if (_swapProbe == null)
            {
                CadPluginSettingEntry entry = CadPluginSettingEntry.From(
                    new JsonObject().Set("name", "_swap").Set("kind", "text").Set("default", string.Empty),
                    1,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                );
                _swapProbe = _pluginSettingStore.Declare(string.Empty, new[] { entry });
            }

            _swapThreadId = Environment.CurrentManagedThreadId;
            _pendingSwapSettings = next;

            try
            {
                // Acquires CadPluginSettingStore's lock and invokes ReadSettingsForStore() to perform the swap atomically.
                _pluginSettingStore.Apply(string.Empty, _swapProbe);
            }
            finally
            {
                _pendingSwapSettings = null;
            }
        }

        private static void ApplyPluginSettingsDelta(
            GlobalSettings target,
            IReadOnlyList<string> baseline,
            IReadOnlyList<string> updated
        )
        {
            ComputePluginSettingsDelta(
                baseline,
                updated,
                out List<PluginSettingEntry> changed,
                out List<PluginSettingEntry> removed
            );

            if (changed.Count == 0 && removed.Count == 0)
            {
                return;
            }

            var entries = new List<string>(target.PluginSettings);

            foreach (PluginSettingEntry item in removed)
            {
                RemoveMatchingEntries(entries, item.Plugin, item.Name);
            }

            foreach (PluginSettingEntry item in changed)
            {
                RemoveMatchingEntries(entries, item.Plugin, item.Name);
                entries.Add(item.Plugin + "/" + item.Name + "=" + item.Value);
            }

            target.PluginSettings = entries;
        }

        private static void ComputePluginSettingsDelta(
            IReadOnlyList<string> baseline,
            IReadOnlyList<string> updated,
            out List<PluginSettingEntry> changed,
            out List<PluginSettingEntry> removed
        )
        {
            changed = new List<PluginSettingEntry>();
            removed = new List<PluginSettingEntry>();
            List<PluginSettingEntry> before = ParsePluginSettings(baseline);
            List<PluginSettingEntry> after = ParsePluginSettings(updated);

            foreach (PluginSettingEntry item in after)
            {
                PluginSettingEntry match = FindPluginSetting(before, item.Plugin, item.Name);

                if (match == null || !string.Equals(match.Value, item.Value, StringComparison.Ordinal))
                {
                    changed.Add(item);
                }
            }

            foreach (PluginSettingEntry item in before)
            {
                if (FindPluginSetting(after, item.Plugin, item.Name) == null)
                {
                    removed.Add(item);
                }
            }
        }

        private static List<PluginSettingEntry> ParsePluginSettings(IReadOnlyList<string> entries)
        {
            var list = new List<PluginSettingEntry>();

            if (entries == null)
            {
                return list;
            }

            foreach (string raw in entries)
            {
                if (TryParsePluginSettingEntry(raw, out string plugin, out string name, out string value))
                {
                    list.RemoveAll(e =>
                        string.Equals(e.Plugin, plugin, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(e.Name, name, StringComparison.Ordinal)
                    );
                    list.Add(new PluginSettingEntry(plugin, name, value));
                }
            }

            return list;
        }

        private static PluginSettingEntry FindPluginSetting(
            List<PluginSettingEntry> entries,
            string plugin,
            string name
        ) =>
            entries.Find(e =>
                string.Equals(e.Plugin, plugin, StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.Name, name, StringComparison.Ordinal)
            );

        private static void RemoveMatchingEntries(List<string> entries, string plugin, string name) =>
            entries.RemoveAll(raw =>
                TryParsePluginSettingEntry(raw, out string p, out string n, out _)
                && string.Equals(p, plugin, StringComparison.OrdinalIgnoreCase)
                && string.Equals(n, name, StringComparison.Ordinal)
            );

        private static bool TryParsePluginSettingEntry(
            string entry,
            out string plugin,
            out string name,
            out string value
        )
        {
            plugin = null;
            name = null;
            value = null;

            if (string.IsNullOrEmpty(entry))
            {
                return false;
            }

            int equals = entry.IndexOf('=');

            if (equals <= 0)
            {
                return false;
            }

            int slash = entry.LastIndexOf('/', equals - 1);

            if (slash <= 0 || slash + 1 >= equals)
            {
                return false;
            }

            plugin = entry.Substring(0, slash);
            name = entry.Substring(slash + 1, equals - slash - 1);
            value = entry.Substring(equals + 1);
            return true;
        }

        private sealed class PluginSettingEntry
        {
            public PluginSettingEntry(string plugin, string name, string value)
            {
                Plugin = plugin;
                Name = name;
                Value = value;
            }

            public string Plugin { get; }

            public string Name { get; }

            public string Value { get; }
        }

        /// <summary>
        /// Sets the values Plugin Settings was given OK on, all at once: each is converted and checked by its setting before any
        /// is set, and the settings file is written once, for the values that differ from what the settings hold, and not at all
        /// where none does.
        /// </summary>
        /// <param name="plugin">The name of the plugin or tool, as its row in Load/Unload Applications shows it.</param>
        /// <param name="values">The settings and the values to give them.</param>
        /// <exception cref="PluginSettingRefusedException">
        /// Thrown, saying which setting, when a setting refuses its value, whether in its range or kind or in the property of the
        /// plugin it is written to (a setter that throws anything but a fatal error); none is set then, a value set before the
        /// refusal being put back.
        /// </exception>
        internal void SetPluginSettings(string plugin, IEnumerable<KeyValuePair<CadPluginSetting, object>> values)
        {
            var changes = new List<KeyValuePair<CadPluginSetting, object>>();

            foreach (KeyValuePair<CadPluginSetting, object> pair in values)
            {
                object converted = pair.Key.Convert(pair.Value);

                // A choice is held as its name, whatever it was converted to.
                if (
                    !string.Equals(
                        Convert.ToString(converted, CultureInfo.InvariantCulture),
                        Convert.ToString(pair.Key.Value, CultureInfo.InvariantCulture),
                        StringComparison.Ordinal
                    )
                )
                {
                    changes.Add(pair);
                }
            }

            if (changes.Count == 0)
            {
                return;
            }

            bool anyWritten = false;

            lock (_pluginSettingsGate)
            {
                _pluginSettingsBatch++;
                _pluginSettingsBatchThreadId = Environment.CurrentManagedThreadId;
            }

            try
            {
                // A plugin's property may still refuse a value its setting took (a setter that throws): the values set so far
                // are put back, so that a refusal sets none. Every Set and every put-back marks the batch dirty, so the settings
                // file is written again after a refusal, with the same values, an entry put back standing after the others.
                var before = new List<KeyValuePair<CadPluginSetting, object>>();

                try
                {
                    foreach (KeyValuePair<CadPluginSetting, object> pair in changes)
                    {
                        object was = pair.Key.Value;
                        PluginSettingStore.Set(plugin, pair.Key, pair.Value);
                        before.Add(new KeyValuePair<CadPluginSetting, object>(pair.Key, was));
                        anyWritten = true;
                    }
                }
                catch (Exception exception) when (!CadCrashLog.IsFatal(exception))
                {
                    // Nothing is left that differs from before, unless a value would not go back: that one is logged, and the
                    // file is written with it.
                    anyWritten = !PutBack(plugin, before);
                    throw new PluginSettingRefusedException(changes[before.Count].Key, exception);
                }
            }
            finally
            {
                bool shouldSave;

                lock (_pluginSettingsGate)
                {
                    _pluginSettingsBatch--;

                    if (_pluginSettingsBatch == 0)
                    {
                        _pluginSettingsBatchThreadId = 0;
                    }

                    shouldSave = _pluginSettingsBatch == 0 && (anyWritten || _pluginSettingsBatchDirty);
                    _pluginSettingsBatchDirty = false;
                }

                if (shouldSave)
                {
                    SavePluginSettings();
                }
            }
        }

        /// <summary>Gives the settings the values they had, last first; false where one would not take its old value back, which is logged.</summary>
        private bool PutBack(string plugin, List<KeyValuePair<CadPluginSetting, object>> before)
        {
            bool all = true;

            for (int i = before.Count - 1; i >= 0; i--)
            {
                try
                {
                    PluginSettingStore.Set(plugin, before[i].Key, before[i].Value);
                }
                catch (Exception exception) when (!CadCrashLog.IsFatal(exception))
                {
                    all = false;
                    GeometryHelperLog.Warn(
                        "MainViewModel: the setting "
                            + plugin
                            + "/"
                            + before[i].Key.Name
                            + " would not take its old value back.",
                        exception
                    );
                }
            }

            return all;
        }

        /// <summary>Gets the settings a Python tool loaded declares, in its order; empty where it declares none or is not loaded.</summary>
        /// <param name="path">The tool's folder.</param>
        internal IReadOnlyList<CadPluginSetting> PythonSettingsOf(string path) =>
            _pythonTools?.SettingsOf(path) ?? (IReadOnlyList<CadPluginSetting>)Array.Empty<CadPluginSetting>();

        /// <summary>
        /// Gives each plugin loaded since the last call the values kept for its settings: a value is written to its property as
        /// the plugin loads (start, NETLOAD, reload), a plugin never set keeps its defaults, and one the plugin's setting now
        /// refuses is dropped with a Warn.
        /// </summary>
        private void GivePluginSettingValues()
        {
            if (_plugins == null)
            {
                return;
            }

            foreach (CadLoadedPlugin entry in _plugins.LoadedInOrder())
            {
                CadPlugin plugin = entry.Plugin;

                if (plugin == null || _settingsGiven.TryGetValue(plugin, out _))
                {
                    continue;
                }

                _settingsGiven.Add(plugin, null);

                try
                {
                    PluginSettingStore.Apply(entry.Name, plugin.Settings);
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    GeometryHelperLog.Warn(
                        "MainViewModel: the values kept for the settings of the plugin "
                            + entry.Name
                            + " could not be given to it.",
                        exception
                    );
                }
            }
        }
    }
}
