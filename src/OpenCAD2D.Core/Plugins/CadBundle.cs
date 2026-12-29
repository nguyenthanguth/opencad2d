using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace OpenCAD2D.Plugins
{
    // A .bundle folder of AutoCAD's: PackageContents.xml says which of its files are for which program and when each loads.
    // Read as the format is documented by Autodesk; the app takes the .dll and .lsp parts and says what it leaves.
    internal sealed class CadBundle
    {
        /// <summary>The series OpenCAD2D.Mgd answers for, AutoCAD 2021's.</summary>
        private const double Series = 24.0;

        private const string FileName = "PackageContents.xml";

        private CadBundle() { }

        /// <summary>Gets the name the file gives, else the folder's without <c>.bundle</c>.</summary>
        internal string Name { get; private set; }

        /// <summary>Gets the folder.</summary>
        internal string Folder { get; private set; }

        /// <summary>Gets the parts to load, in the order the file gives them.</summary>
        internal List<CadBundlePart> Parts { get; } = new List<CadBundlePart>();

        /// <summary>Gets what is left out, a line each.</summary>
        internal List<string> LeftOut { get; } = new List<string>();

        /// <summary>The bundles directly in a folder, in name order; none where it is not there or cannot be read.</summary>
        internal static List<string> In(string folder)
        {
            var found = new List<string>();

            try
            {
                if (Directory.Exists(folder))
                {
                    found.AddRange(
                        Directory
                            .GetDirectories(folder)
                            .Where(f => f.EndsWith(".bundle", StringComparison.OrdinalIgnoreCase))
                            .Where(f => File.Exists(Path.Combine(f, FileName)))
                    );
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                GeometryHelper.GeometryHelperLog.Warn("CadBundle: " + folder + " cannot be read.", exception);
            }

            found.Sort(StringComparer.OrdinalIgnoreCase);
            return found;
        }

        /// <summary>Reads a bundle's PackageContents.xml.</summary>
        /// <exception cref="System.Xml.XmlException">Thrown where it is not XML.</exception>
        internal static CadBundle Read(string folder)
        {
            XElement root = XDocument.Load(Path.Combine(folder, FileName)).Root;
            var bundle = new CadBundle
            {
                Folder = folder,
                Name = Of(root, "Name") ?? Path.GetFileNameWithoutExtension(folder),
            };
            bool any = false;
            bool matched = false;

            foreach (XElement components in root.Elements("Components"))
            {
                XElement needs = components.Element("RuntimeRequirements") ?? root.Element("RuntimeRequirements");

                foreach (XElement entry in components.Elements("ComponentEntry"))
                {
                    any = true;

                    if (IsForThis(entry.Element("RuntimeRequirements") ?? needs))
                    {
                        matched = true;
                        bundle.Add(entry);
                    }
                }
            }

            if (any && !matched)
            {
                bundle.LeftOut.Add("nothing in it is for this program, AutoCAD R24.0 on Windows");
            }

            return bundle;
        }

        private static string Of(XElement element, string attribute)
        {
            string value = element?.Attribute(attribute)?.Value.Trim();
            return string.IsNullOrEmpty(value) ? null : value;
        }

        private static bool Says(XElement element, string attribute) =>
            string.Equals(Of(element, attribute), "True", StringComparison.OrdinalIgnoreCase);

        // Whether OS, Platform and the series take this program; what a file does not say, it does not ask for.
        private static bool IsForThis(XElement needs)
        {
            bool Names(string attribute, params string[] ours)
            {
                string value = Of(needs, attribute);
                return value == null
                    || value.Split('|', ';', ',').Any(v => ours.Contains(v.Trim(), StringComparer.OrdinalIgnoreCase));
            }

            double Bound(string attribute, double none)
            {
                string value = Of(needs, attribute);
                return
                    value != null
                    && double.TryParse(
                        value.TrimStart('R', 'r'),
                        NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,
                        out double series
                    )
                    ? series
                    : none;
            }

            return Names("OS", "Win64", "NT64")
                && Names("Platform", "AutoCAD", "AutoCAD*", "OpenCAD2D", "*")
                && Bound("SeriesMin", Series) <= Series
                && Bound("SeriesMax", Series) >= Series;
        }

        private void Add(XElement entry)
        {
            string module = Of(entry, "ModuleName");

            if (module == null)
            {
                return;
            }

            string path = Path.GetFullPath(Path.Combine(Folder, module.Replace('/', Path.DirectorySeparatorChar)));

            if (!CadPluginManager.IsIn(path, Folder) || !File.Exists(path))
            {
                LeftOut.Add(module + " (there is no such file in the bundle)");
                return;
            }

            string extension = Path.GetExtension(path).ToLowerInvariant();
            bool lisp = extension == ".lsp";

            if (!lisp && extension != ".dll")
            {
                string why =
                    extension == ".cuix" || extension == ".cui" || extension == ".mnl"
                        ? "menus and ribbons of a CUIX are not read"
                    : extension == ".arx" || extension == ".dbx" || extension == ".crx"
                        ? "a native module of AutoCAD does not run"
                    : extension == ".fas" || extension == ".vlx" ? "compiled AutoLISP does not run"
                    : "not a file OpenCAD2D loads";
                LeftOut.Add(module + " (" + why + ")");
                return;
            }

            List<string> commands = entry
                .Elements("Commands")
                .Elements("Command")
                .Select(c => Of(c, "Global")?.ToUpperInvariant())
                .Where(c => c != null && !c.Any(char.IsWhiteSpace))
                .Distinct()
                .ToList();
            bool onDemand =
                !lisp
                && commands.Count > 0
                && Says(entry, "LoadOnCommandInvocation")
                && !Says(entry, "LoadOnAutoCADStartup");
            Parts.Add(new CadBundlePart(path, lisp, onDemand, commands));
        }
    }

    // One file of a bundle.
    internal sealed class CadBundlePart
    {
        internal CadBundlePart(string path, bool isLisp, bool onDemand, IReadOnlyList<string> commands)
        {
            Path = path;
            IsLisp = isLisp;
            OnDemand = onDemand;
            Commands = commands;
        }

        internal string Path { get; }

        internal bool IsLisp { get; }

        /// <summary>Gets whether it loads when one of its commands is first started.</summary>
        internal bool OnDemand { get; }

        internal IReadOnlyList<string> Commands { get; }
    }
}
