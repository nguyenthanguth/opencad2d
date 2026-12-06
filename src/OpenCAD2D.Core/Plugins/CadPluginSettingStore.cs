using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper;

namespace OpenCAD2D.Plugins
{
    /// <summary>
    /// Keeps the values of the plugins' settings in <see cref="GlobalSettings.PluginSettings"/>, one entry per setting as
    /// <c>Circles/textHeight=2.5</c> (the plugin's name, a slash, the setting's name, an equals sign and the value in the
    /// invariant culture: <c>True</c> or <c>False</c> for a boolean, the name of a choice). The values are kept by name, not by
    /// object, so that a plugin that is not loaded keeps its values for when it is. A value equal to the setting's default is
    /// not kept, so that a setting never set leaves no entry. Safe to use from any thread: one lock covers the entries.
    /// </summary>
    internal sealed class CadPluginSettingStore
    {
        private readonly Func<GlobalSettings> _settings;
        private readonly object _gate = new object();

        /// <summary>Makes a store over the settings the function gives; asked each time, as the app swaps its settings for a copy when the user applies changes.</summary>
        public CadPluginSettingStore(Func<GlobalSettings> settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>Raised after a value is set, on the thread that set it, with no lock held.</summary>
        public event EventHandler Changed;

        /// <summary>
        /// Makes the settings a tool declares, which read and write their values through this store: a setting never set has
        /// its default.
        /// </summary>
        public IReadOnlyList<CadPluginSetting> Declare(string plugin, IReadOnlyList<CadPluginSettingEntry> entries)
        {
            var made = new List<CadPluginSetting>();

            foreach (CadPluginSettingEntry entry in entries)
            {
                CadPluginSetting setting = null;
                setting = new CadPluginSetting(
                    entry,
                    () => Value(plugin, setting),
                    converted => Write(plugin, setting, converted)
                );
                made.Add(setting);
            }

            return made;
        }

        /// <summary>The value a setting has: the one kept, where there is one the setting takes, else its default.</summary>
        public object Value(string plugin, CadPluginSetting setting)
        {
            if (!TryStored(plugin, setting.Name, out string stored))
            {
                return setting.Default;
            }

            try
            {
                return Canonical(setting, setting.Convert(stored));
            }
            catch (ArgumentException)
            {
                return setting.Default;
            }
        }

        /// <summary>
        /// Sets a setting: the value is converted and checked by the setting, which refuses it in its own words, and kept
        /// unless it is the default, which takes the entry away.
        /// </summary>
        /// <exception cref="ArgumentException">Thrown, as <see cref="CadPluginSetting.Value"/> throws, when the setting refuses the value.</exception>
        public void Set(string plugin, CadPluginSetting setting, object value)
        {
            if (setting.IsDeclared)
            {
                setting.Value = value;
                return;
            }

            lock (_gate)
            {
                setting.Value = value;
                WriteLocked(plugin, setting, setting.Value);
            }

            RaiseChanged();
        }

        /// <summary>
        /// Gives a plugin's settings the values kept for them, as the plugin loads. A value the setting refuses, as a range a
        /// new version of the plugin has narrowed, is dropped with a Warn and the setting keeps its default.
        /// </summary>
        public void Apply(string plugin, IReadOnlyList<CadPluginSetting> settings)
        {
            lock (_gate)
            {
                foreach (CadPluginSetting setting in settings)
                {
                    if (!TryStoredLocked(plugin, setting.Name, out string stored))
                    {
                        continue;
                    }

                    try
                    {
                        // A declared setting reads the store itself: the value is only checked.
                        object converted = setting.Convert(stored);

                        if (!setting.IsDeclared)
                        {
                            setting.Value = converted;
                        }
                    }
                    catch (ArgumentException refusal)
                    {
                        GeometryHelperLog.Warn(
                            "CadPluginSettingStore: the value kept for "
                                + plugin
                                + "/"
                                + setting.Name
                                + " ("
                                + (stored ?? "null")
                                + ") was dropped: "
                                + CadPluginSetting.WordsOf(refusal)
                        );
                        ReplaceLocked(plugin, setting.Name, true, null);
                    }
                }
            }
        }

        private void Write(string plugin, CadPluginSetting setting, object converted)
        {
            lock (_gate)
            {
                WriteLocked(plugin, setting, converted);
            }

            RaiseChanged();
        }

        private void WriteLocked(string plugin, CadPluginSetting setting, object converted)
        {
            object value = Canonical(setting, converted);

            if (Equals(value, setting.Default))
            {
                ReplaceLocked(plugin, setting.Name, true, null);
            }
            else
            {
                ReplaceLocked(plugin, setting.Name, false, value == null ? null : Format(value));
            }
        }

        private void RaiseChanged()
        {
            try
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("CadPluginSettingStore: a handler of Changed threw.", exception);
            }
        }

        /// <summary>Reads the value kept for a setting: the last entry of it (null for an explicit null text value); false where there is none.</summary>
        private bool TryStored(string plugin, string name, out string value)
        {
            lock (_gate)
            {
                return TryStoredLocked(plugin, name, out value);
            }
        }

        private bool TryStoredLocked(string plugin, string name, out string value)
        {
            bool found = false;
            value = null;

            foreach (string entry in _settings().PluginSettings)
            {
                if (TryMatch(entry, plugin, name, out string matched))
                {
                    found = true;
                    value = matched;
                }
            }

            return found;
        }

        /// <summary>Takes the entries of a setting away and, unless <paramref name="remove"/> is set, puts one with the value (or an explicit null marker) in their place. The list is replaced whole, so that a thread saving the settings meanwhile reads one list or the other.</summary>
        private void ReplaceLocked(string plugin, string name, bool remove, string value)
        {
            GlobalSettings settings = _settings();
            var entries = new List<string>(settings.PluginSettings.Count + 1);

            foreach (string entry in settings.PluginSettings)
            {
                if (!TryMatch(entry, plugin, name, out _))
                {
                    entries.Add(entry);
                }
            }

            if (!remove)
            {
                string key = EscapePlugin(plugin) + "/" + name;
                entries.Add(value == null ? key : key + "=" + value);
            }

            settings.PluginSettings = entries;
        }

        /// <summary>A value as the setting's kind holds it: a choice by its name, whatever it was given as.</summary>
        private static object Canonical(CadPluginSetting setting, object value) =>
            setting.Kind == CadSettingKind.Choice ? value?.ToString() : value;

        private static string Format(object value)
        {
            switch (value)
            {
                case double number:
                    return CadPluginSetting.FormatDouble(number);
                case bool flag:
                    return flag ? "True" : "False";
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }

        /// <summary>Escapes <c>%</c> and <c>/</c> in a plugin name so the first <c>/</c> in a stored entry always separates the plugin from its setting name.</summary>
        private static string EscapePlugin(string plugin) => plugin.Replace("%", "%25").Replace("/", "%2F");

        /// <summary>
        /// Matches an entry against a known plugin name and setting name: <c>plugin/name=value</c> (or <c>plugin/name</c>
        /// for an explicit null text value), with the escaped plugin name compared ignoring case and the setting name
        /// character by character.
        /// </summary>
        private static bool TryMatch(string entry, string plugin, string name, out string value)
        {
            value = null;

            if (entry == null || string.IsNullOrEmpty(plugin) || string.IsNullOrEmpty(name))
            {
                return false;
            }

            string key = EscapePlugin(plugin);
            int slash = key.Length;
            int equals = slash + 1 + name.Length;

            if (
                entry.Length < equals
                || entry[slash] != '/'
                || !entry.StartsWith(key, StringComparison.OrdinalIgnoreCase)
                || string.CompareOrdinal(entry, slash + 1, name, 0, name.Length) != 0
            )
            {
                return false;
            }

            if (entry.Length == equals)
            {
                value = null;
                return true;
            }

            if (entry[equals] != '=')
            {
                return false;
            }

            value = entry.Substring(equals + 1);
            return true;
        }
    }
}
