using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace OpenCAD2D.Plugins
{
    // A .bundle folder of AutoCAD's: PackageContents.xml says which of its files are for which program and when each loads.
    // Read as the format is documented by Autodesk; the app takes the .dll, .lsp and .cuix parts and says what it leaves.
    internal sealed class CadBundle
    {
        /// <summary>The series OpenCAD2D.Mgd answers for, AutoCAD 2021's.</summary>
        private const double Series = 24.0;

        private const string FileName = "PackageContents.xml";

        // A real one is a few KB; 4 MB is some 30,000 components, and a larger file would hold the start.
        private const int MostBytes = 4 * 1024 * 1024;

        // A line of the command history names no more of them than this.
        private const int MostNamed = 20;

        // What the file has named already, so that a part is loaded, or asked about, once.
        private readonly HashSet<string> _named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private CadBundle() { }

        /// <summary>Gets the name the file gives, else the folder's without <c>.bundle</c>.</summary>
        internal string Name { get; private set; }

        /// <summary>Gets the folder.</summary>
        internal string Folder { get; private set; }

        /// <summary>Gets the parts to load, in the order the file gives them.</summary>
        internal List<CadBundlePart> Parts { get; } = new List<CadBundlePart>();

        /// <summary>Gets what is left out, each module with why.</summary>
        internal List<KeyValuePair<string, string>> LeftOut { get; } = new List<KeyValuePair<string, string>>();

        /// <summary><see cref="LeftOut"/> in one line, the first 20 named and the rest counted.</summary>
        internal string LeftOutLine =>
            string.Join(", ", LeftOut.Take(MostNamed).Select(l => l.Key + " (" + l.Value + ")"))
            + (
                LeftOut.Count > MostNamed
                    ? " and " + (LeftOut.Count - MostNamed).ToString(CultureInfo.InvariantCulture) + " more"
                    : string.Empty
            );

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
        /// <exception cref="XmlException">Thrown where it is not XML, has a DTD, or is larger than 4 MB.</exception>
        internal static CadBundle Read(string folder)
        {
            XElement root = Parse(Path.Combine(folder, FileName));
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
                bundle.LeftOut.Add(
                    new KeyValuePair<string, string>(
                        CadTexts.Get("cmd.bundle.every-part"),
                        CadTexts.Get("cmd.bundle.none-is-for-autocad-r24-0")
                    )
                );
            }

            return bundle;
        }

        // Opened as a file, since a path given to XDocument is read as a URI, in which a folder "A %41" is "A A"; a DTD is
        // refused, which has the entities that reach other files or grow without end.
        private static XElement Parse(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (stream.Length > MostBytes)
                {
                    throw new XmlException(CadTexts.Format("cmd.bundle.is-larger-than-4-mb", FileName));
                }

                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

                using (XmlReader reader = XmlReader.Create(stream, settings))
                {
                    return XDocument.Load(reader).Root;
                }
            }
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

            if (module == null || !_named.Add(module))
            {
                return;
            }

            string path = Path.GetFullPath(Path.Combine(Folder, module.Replace('/', Path.DirectorySeparatorChar)));

            if (!CadPluginManager.IsIn(path, Folder) || !File.Exists(path))
            {
                LeftOut.Add(
                    new KeyValuePair<string, string>(module, CadTexts.Get("cmd.bundle.there-is-no-such-file-in"))
                );
                return;
            }

            string extension = Path.GetExtension(path).ToLowerInvariant();
            bool lisp = extension == ".lsp";
            bool menu = extension == ".cuix";

            if (!lisp && !menu && extension != ".dll")
            {
                string why =
                    extension == ".cui" || extension == ".mnu" ? CadTexts.Get("cmd.bundle.an-old-menu-file-is-not")
                    : extension == ".mnl" ? CadTexts.Get("cmd.bundle.the-autolisp-of-a-menu-is")
                    : extension == ".arx" || extension == ".dbx" || extension == ".crx"
                        ? CadTexts.Get("cmd.bundle.a-native-module-of-autocad-does")
                    : extension == ".fas" || extension == ".vlx"
                        ? CadTexts.Get("cmd.bundle.compiled-autolisp-does-not-run")
                    : CadTexts.Get("cmd.bundle.not-a-file-opencad2d-loads");
                LeftOut.Add(new KeyValuePair<string, string>(module, why));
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
                && !menu
                && commands.Count > 0
                && Says(entry, "LoadOnCommandInvocation")
                && !Says(entry, "LoadOnAutoCADStartup");

            // The same file written another way.
            if (!Parts.Exists(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                Parts.Add(new CadBundlePart(path, lisp, onDemand, commands) { IsMenu = menu, Module = module });
            }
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

        /// <summary>Gets whether it is a CUIX, loaded and unloaded with the bundle.</summary>
        internal bool IsMenu { get; set; }

        /// <summary>Gets the file as PackageContents.xml names it.</summary>
        internal string Module { get; set; }

        /// <summary>Gets whether it loads when one of its commands is first started.</summary>
        internal bool OnDemand { get; }

        internal IReadOnlyList<string> Commands { get; }
    }
}
