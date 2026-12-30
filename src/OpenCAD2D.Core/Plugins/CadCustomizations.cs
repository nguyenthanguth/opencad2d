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
                return Failed("Customization file " + path + " was not found.");
            }

            // The question comes before the file is read.
            if (!_mayLoad(full))
            {
                return Failed(full + " was not loaded: it is not in a trusted folder.");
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
                    return Failed("Customization group " + there.Name + " is loaded already.");
                }

                if (there.Bundle == null && standing?.Contains(there.Name) == true)
                {
                    CadCustomizationResult stands = Failed("Customization group " + there.Name + " is loaded already.");
                    stands.Stands = true;
                    return stands;
                }

                if (there.Bundle != null && bundle == null)
                {
                    return Failed(
                        "Customization group "
                            + there.Name
                            + " is loaded already, by "
                            + Path.GetFileName(there.Bundle)
                            + "."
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
                return Failed("Customization group " + (nameOrPath ?? string.Empty).Trim() + " is not loaded.");
            }

            if (group.Bundle != null)
            {
                return Failed(
                    "Customization group " + group.Name + " comes and goes with " + Path.GetFileName(group.Bundle) + "."
                );
            }

            _groups.Remove(group);
            Changed?.Invoke(this, EventArgs.Empty);
            return new CadCustomizationResult(true, new[] { "Customization group " + group.Name + " unloaded." })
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
                parts.Add(Counted(cuix.Tabs.Count, "ribbon tab"));
            }

            if (cuix.Menus.Count > 0)
            {
                parts.Add(Counted(cuix.Menus.Count, "menu"));
            }

            parts.Add(Counted(cuix.Macros.Count, "command"));
            string line = "Customization group " + cuix.Name + " loaded: " + string.Join(", ", parts) + ".";

            if (cuix.Ignored.Count > 0)
            {
                List<string> ignored = cuix.Ignored.Select(k => Counted(k.Value, k.Key)).ToList();
                string all =
                    ignored.Count == 1
                        ? ignored[0]
                        : string.Join(", ", ignored.Take(ignored.Count - 1)) + " and " + ignored[ignored.Count - 1];
                line += " " + all + (cuix.Ignored.Sum(k => k.Value) == 1 ? " is" : " are") + " not shown.";
            }

            var lines = new List<string> { line };

            if (cuix.Faults.Count > 0)
            {
                lines.Add(
                    "Left out: "
                        + string.Join("; ", cuix.Faults.Take(MostNamed))
                        + (
                            cuix.Faults.Count > MostNamed
                                ? "; and "
                                    + (cuix.Faults.Count - MostNamed).ToString(CultureInfo.InvariantCulture)
                                    + " more"
                                : string.Empty
                        )
                        + "."
                );
            }

            return lines;
        }

        private static string Counted(int count, string kind) =>
            count.ToString(CultureInfo.InvariantCulture) + " " + kind + (count == 1 ? string.Empty : "s");
    }
}
