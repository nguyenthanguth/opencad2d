using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace OpenCAD2D.Plugins
{
    // The customization groups that are loaded, as CUILOAD keeps them in AutoCAD: one of a name at a time, in the order they
    // came. The window draws their ribbon and keeps the files CUILOAD brought for the next start; a .bundle's come and go
    // with the bundle.

    /// <summary>A customization group that is loaded.</summary>
    internal sealed class CadCustomization
    {
        internal CadCustomization(CadCuix cuix, string bundle, string stamp)
        {
            Cuix = cuix;
            Bundle = bundle;
            Stamp = stamp;
        }

        internal CadCuix Cuix { get; }

        /// <summary>Gets the folder of the .bundle that brought it; null for one CUILOAD brought.</summary>
        internal string Bundle { get; }

        // The hash of the file as it was read.
        internal string Stamp { get; }

        internal string Name => Cuix.Name;

        internal string Path => Cuix.Path;
    }

    /// <summary>What came of a load or an unload: the lines for the command line.</summary>
    internal sealed class CadCustomizationResult
    {
        internal CadCustomizationResult(bool succeeded, IReadOnlyList<string> lines)
        {
            Succeeded = succeeded;
            Lines = lines;
        }

        internal bool Succeeded { get; }

        internal IReadOnlyList<string> Lines { get; }

        /// <summary>Gets the group loaded or unloaded; null where nothing was.</summary>
        internal CadCustomization Group { get; set; }

        /// <summary>Gets the file of the group the one loaded took the place of; null for none.</summary>
        internal string Replaced { get; set; }

        /// <summary>Gets whether the file was left because the group it holds was to keep its place.</summary>
        internal bool Stands { get; set; }
    }

    /// <summary>The loaded customization groups of a window.</summary>
    internal sealed class CadCustomizations
    {
        // A line of the command history names no more of the faults than this.
        private const int MostNamed = 20;

        private readonly List<CadCustomization> _groups = new List<CadCustomization>();
        private readonly Func<string, bool> _mayLoad;

        /// <param name="mayLoad">Whether a file may be loaded, as a DLL may; it may ask the user.</param>
        internal CadCustomizations(Func<string, bool> mayLoad) => _mayLoad = mayLoad;

        /// <summary>Gets the groups in the order they are shown.</summary>
        internal IReadOnlyList<CadCustomization> Groups => _groups;

        /// <summary>Raised after a group came or went.</summary>
        internal event EventHandler Changed;

        /// <summary>The group of a name, a file name or a path, either case the same; null where none is loaded.</summary>
        internal CadCustomization Find(string nameOrPath)
        {
            string key = (nameOrPath ?? string.Empty).Trim().Trim('"');

            if (key.Length == 0)
            {
                return null;
            }

            string full = Full(key);
            return _groups.Find(g => string.Equals(g.Name, key, StringComparison.OrdinalIgnoreCase))
                ?? _groups.Find(g => full != null && string.Equals(g.Path, full, StringComparison.OrdinalIgnoreCase))
                ?? _groups.Find(g =>
                    string.Equals(Path.GetFileName(g.Path), key, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Path.GetFileNameWithoutExtension(g.Path), key, StringComparison.OrdinalIgnoreCase)
                );
        }

        /// <summary>Loads a file, or a newer one of a group loaded already in its place.</summary>
        /// <param name="path">The file, in full.</param>
        /// <param name="bundle">The folder of the .bundle that brings it; null for CUILOAD.</param>
        /// <param name="standing">
        /// The groups the file must not take the place of, as those loaded before a kept file is; null for none. A file of one
        /// of them is not loaded and the result says so (<see cref="CadCustomizationResult.Stands"/>).
        /// </param>
        internal CadCustomizationResult Load(string path, string bundle = null, ICollection<string> standing = null)
        {
            string full = Full(path);

            if (full == null || !File.Exists(full))
            {
                return Failed(CadTexts.Format("cmd.customizations.customization-file-was-not-found", path));
            }

            // The question comes before the file is read.
            if (!_mayLoad(full))
            {
                return Failed(CadTexts.Format("cmd.customizations.was-not-loaded-it-is-not", full));
            }

            if (!CadCuix.TryRead(full, out CadCuix cuix, out string refused))
            {
                return Failed(refused);
            }

            string stamp = Stamp(full);
            int at = _groups.FindIndex(g => string.Equals(g.Name, cuix.Name, StringComparison.OrdinalIgnoreCase));
            string replaced = null;

            if (at >= 0)
            {
                CadCustomization there = _groups[at];
                bool same = string.Equals(there.Path, full, StringComparison.OrdinalIgnoreCase);

                if (same && there.Stamp == stamp)
                {
                    return Failed(
                        CadTexts.Format("cmd.customizations.customization-group-is-loaded-already", there.Name)
                    );
                }

                if (there.Bundle == null && standing?.Contains(there.Name) == true)
                {
                    CadCustomizationResult stands = Failed(
                        CadTexts.Format("cmd.customizations.customization-group-is-loaded-already", there.Name)
                    );
                    stands.Stands = true;
                    return stands;
                }

                if (there.Bundle != null && bundle == null)
                {
                    return Failed(
                        CadTexts.Format(
                            "cmd.customizations.customization-group-is-loaded-already-by",
                            there.Name,
                            Path.GetFileName(there.Bundle)
                        )
                    );
                }

                replaced = there.Path;
            }

            var group = new CadCustomization(cuix, bundle, stamp);

            if (at >= 0)
            {
                _groups[at] = group;
            }
            else
            {
                _groups.Add(group);
            }

            Changed?.Invoke(this, EventArgs.Empty);
            return new CadCustomizationResult(true, Report(cuix)) { Group = group, Replaced = replaced };
        }

        /// <summary>Unloads a group CUILOAD brought; one of a .bundle stays with its bundle.</summary>
        internal CadCustomizationResult Unload(string nameOrPath)
        {
            CadCustomization group = Find(nameOrPath);

            if (group == null)
            {
                return Failed(
                    CadTexts.Format(
                        "cmd.customizations.customization-group-is-not-loaded",
                        (nameOrPath ?? string.Empty).Trim()
                    )
                );
            }

            if (group.Bundle != null)
            {
                return Failed(
                    CadTexts.Format(
                        "cmd.customizations.customization-group-comes-and-goes-with",
                        group.Name,
                        Path.GetFileName(group.Bundle)
                    )
                );
            }

            _groups.Remove(group);
            Changed?.Invoke(this, EventArgs.Empty);
            return new CadCustomizationResult(true, new[] { "Customization group " + group.Name + " unloaded." }) // not translated: a name, compared with or stored
            {
                Group = group,
            };
        }

        private static CadCustomizationResult Failed(string line) => new CadCustomizationResult(false, new[] { line });

        private static string Full(string path)
        {
            try
            {
                return string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return null;
            }
        }

        private static string Stamp(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (SHA256 sha = SHA256.Create())
                {
                    return Convert.ToBase64String(sha.ComputeHash(stream));
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        // "Customization group STEELWORK loaded: 5 menus, 41 commands. 1 toolbar is not shown." and, where something of the
        // file could not be followed, a line that names it.
        private static IReadOnlyList<string> Report(CadCuix cuix)
        {
            var parts = new List<string>();

            if (cuix.Tabs.Count > 0)
            {
                parts.Add(Counted(cuix.Tabs.Count, "ribbon tab")); // not translated: the kind, which Counted reads
            }

            if (cuix.Menus.Count > 0)
            {
                parts.Add(Counted(cuix.Menus.Count, "menu"));
            }

            parts.Add(Counted(cuix.Macros.Count, "command"));
            string line = CadTexts.Format("cmd.customizations.group-loaded", cuix.Name, Listed(parts, ", "));

            if (cuix.Ignored.Count > 0)
            {
                List<string> ignored = cuix.Ignored.Select(k => Counted(k.Value, k.Key)).ToList();
                string all =
                    ignored.Count == 1
                        ? ignored[0]
                        : CadTexts.Format(
                            "cmd.customizations.and",
                            Listed(ignored.Take(ignored.Count - 1).ToList(), ", "),
                            ignored[ignored.Count - 1]
                        );
                line = CadTexts.Join(
                    line,
                    " ",
                    CadTexts.Plural("cmd.customizations.not-shown", cuix.Ignored.Sum(k => k.Value), all)
                );
            }

            var lines = new List<string> { line };

            if (cuix.Faults.Count > 0)
            {
                string named = Listed(cuix.Faults.Take(MostNamed).ToList(), "; ");
                lines.Add(
                    cuix.Faults.Count > MostNamed
                        ? CadTexts.Plural("cmd.customizations.left-out-and-more", cuix.Faults.Count - MostNamed, named)
                        : CadTexts.Format("cmd.customizations.left-out", named)
                );
            }

            return lines;
        }

        // Several sentences or names in one line, each translated.
        private static string Listed(IReadOnlyList<string> parts, string between)
        {
            string all = parts.Count == 0 ? string.Empty : parts[0];

            for (int i = 1; i < parts.Count; i++)
            {
                all = CadTexts.Join(all, between, parts[i]);
            }

            return all;
        }

        private static string Counted(int count, string kind)
        {
            switch (kind)
            {
                case "ribbon tab":
                    return CadTexts.Plural("cmd.customizations.ribbon-tabs", count);
                case "menu":
                    return CadTexts.Plural("cmd.customizations.menus", count);
                case "command":
                    return CadTexts.Plural("cmd.customizations.commands", count);
                case "contextual tab":
                    return CadTexts.Plural("cmd.customizations.contextual-tabs", count);
                case "system control":
                    return CadTexts.Plural("cmd.customizations.system-controls", count);
                case "shortcut menu":
                    return CadTexts.Plural("cmd.customizations.shortcut-menus", count);
                case "toolbar":
                    return CadTexts.Plural("cmd.customizations.toolbars", count);
                case "quick access toolbar":
                    return CadTexts.Plural("cmd.customizations.quick-access-toolbars", count);
                case "double click action":
                    return CadTexts.Plural("cmd.customizations.double-click-actions", count);
                case "shortcut key":
                    return CadTexts.Plural("cmd.customizations.shortcut-keys", count);
                case "screen menu":
                    return CadTexts.Plural("cmd.customizations.screen-menus", count);
                case "tablet menu":
                    return CadTexts.Plural("cmd.customizations.tablet-menus", count);
                case "image menu":
                    return CadTexts.Plural("cmd.customizations.image-menus", count);
                case "mouse button menu":
                    return CadTexts.Plural("cmd.customizations.mouse-button-menus", count);
                case "digitizer menu":
                    return CadTexts.Plural("cmd.customizations.digitizer-menus", count);
                case "workspace":
                    return CadTexts.Plural("cmd.customizations.workspaces", count);
                case "AutoLISP file":
                    return CadTexts.Plural("cmd.customizations.autolisp-files", count);
                default:
                    return count.ToString(CultureInfo.InvariantCulture)
                        + " "
                        + kind
                        + (count == 1 ? string.Empty : "s"); // not translated: a kind this build has no words for
            }
        }
    }
}
