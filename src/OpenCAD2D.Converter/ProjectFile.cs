using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace OpenCAD2D.Converter
{
    /// <summary>A reference of a project file, as it is written.</summary>
    internal sealed class ProjectReferenceItem
    {
        public XElement Element { get; init; }

        /// <summary>The element's name: Reference, PackageReference, PackageVersion or COMReference.</summary>
        public string Item { get; init; }

        /// <summary>The assembly's simple name or the package's id.</summary>
        public string Name { get; init; }

        public string HintPath { get; init; }

        public string Version { get; init; }

        public bool IsAutoCad =>
            Item == "Reference" ? AutoCadNames.IsLibrary(Name) || AutoCadNames.IsLibrary(FileName)
            : Item == "COMReference" ? AutoCadNames.IsCom(Name)
            : AutoCadNames.IsPackage(Name);

        public bool IsAutoCadCom =>
            Item != "PackageReference"
            && Item != "PackageVersion"
            && (AutoCadNames.IsCom(Name) || AutoCadNames.IsCom(FileName));

        /// <summary>The file name of the hint, without folder and ".dll"; empty without one.</summary>
        public string FileName
        {
            get
            {
                if (HintPath == null)
                {
                    return string.Empty;
                }

                string file = HintPath.Substring(HintPath.LastIndexOfAny(new[] { '\\', '/', ')' }) + 1);
                return file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    ? file.Substring(0, file.Length - 4)
                    : file;
            }
        }
    }

    /// <summary>A .csproj, .props, .targets or .projitems file: read with its layout kept, so that what is not changed stays.</summary>
    internal sealed class ProjectFile
    {
        private static readonly string[] PathItems =
        {
            "Compile",
            "EmbeddedResource",
            "Resource",
            "Page",
            "ApplicationDefinition",
            "SplashScreen",
            "None",
            "Content",
            "AdditionalFiles",
            "Analyzer",
            "ProjectReference",
        };

        private static readonly string[] PathElements =
        {
            "HintPath",
            "ApplicationIcon",
            "ApplicationManifest",
            "AssemblyOriginatorKeyFile",
            "Win32Resource",
        };

        private readonly SourceText _source;
        private readonly string _before;

        private ProjectFile(string path, SourceText source, XDocument document)
        {
            Path = path;
            _source = source;
            Document = document;
            _before = document.ToString(SaveOptions.DisableFormatting);
        }

        /// <summary>The original file.</summary>
        public string Path { get; }

        public XDocument Document { get; }

        public bool IsProject => Path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);

        public bool IsOldStyle =>
            IsProject
            && Document.Root.Attribute("Sdk") == null
            && !Elements("Sdk").Any()
            && !Elements("Import").Any(e => e.Attribute("Sdk") != null);

        /// <summary>Reads a project file; null for one that is not XML.</summary>
        public static ProjectFile Load(string path)
        {
            SourceText source = SourceText.Read(path);
            if (source == null)
            {
                return null;
            }

            try
            {
                return new ProjectFile(path, source, XDocument.Parse(source.Text, LoadOptions.PreserveWhitespace));
            }
            catch (XmlException)
            {
                return null;
            }
        }

        public IEnumerable<XElement> Elements(string name) =>
            Document.Descendants().Where(e => e.Name.LocalName == name);

        public IEnumerable<ProjectReferenceItem> References() =>
            Document
                .Descendants()
                .Where(e => e.Name.LocalName is "Reference" or "PackageReference" or "PackageVersion" or "COMReference")
                .Where(e => e.Attribute("Include") != null)
                .Select(e => new ProjectReferenceItem
                {
                    Element = e,
                    Item = e.Name.LocalName,
                    Name = SimpleName(e.Attribute("Include").Value),
                    HintPath = Child(e, "HintPath"),
                    Version = e.Attribute("Version")?.Value ?? Child(e, "Version"),
                });

        private static string SimpleName(string include)
        {
            // "acdbmgd, Version=24.0.0.0, ...", or a path to the file itself.
            string name = include.Split(',')[0].Trim();
            if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(name.LastIndexOfAny(new[] { '\\', '/', ')' }) + 1);
                name = name.Substring(0, name.Length - 4);
            }

            return name;
        }

        public static string Child(XElement element, string name) =>
            element.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value.Trim();

        /// <summary>
        /// The full path a value of this file means, with the folders MSBuild names for it put in; null where it holds a
        /// property or a list the converter does not know.
        /// </summary>
        public string Resolve(string value) => Resolve(value, System.IO.Path.GetDirectoryName(Path));

        /// <summary>The same with the file taken to lie in another folder.</summary>
        public string Resolve(string value, string folder)
        {
            value = Regex.Replace(
                value.Trim(),
                @"\$\(MSBuildThisFileDirectory\)",
                _ => folder + "\\",
                RegexOptions.IgnoreCase
            );
            if (IsProject)
            {
                value = Regex.Replace(value, @"\$\(ProjectDir\)", _ => folder + "\\", RegexOptions.IgnoreCase);
                value = Regex.Replace(value, @"\$\(MSBuildProjectDirectory\)", _ => folder, RegexOptions.IgnoreCase);
            }

            if (value.Length == 0 || value.Contains("$(") || value.Contains("@(") || value.Contains("%("))
            {
                return null;
            }

            try
            {
                return System.IO.Path.GetFullPath(value.Replace('\\', System.IO.Path.DirectorySeparatorChar), folder);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// The values of this file that are paths, each with a way to set it: items' Include, Update and Remove (a list each),
        /// the files imported, and the elements that name a file.
        /// </summary>
        public IEnumerable<(string Item, string Value, Action<string> Set)> Paths()
        {
            foreach (XElement element in Document.Descendants().ToList())
            {
                string name = element.Name.LocalName;
                if (
                    name == "Import"
                    && element.Attribute("Project") is XAttribute import
                    && element.Attribute("Sdk") == null
                )
                {
                    yield return (name, import.Value, v => import.Value = v);
                }
                else if (PathElements.Contains(name) && !element.HasElements)
                {
                    yield return (name, element.Value, v => element.Value = v);
                }
                else if (
                    PathItems.Contains(name)
                    || (
                        name == "Reference"
                        && element.Attribute("Include")?.Value.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                            == true
                    )
                )
                {
                    foreach (string key in new[] { "Include", "Update", "Remove" })
                    {
                        if (element.Attribute(key) is XAttribute attribute)
                        {
                            string[] parts = attribute.Value.Split(';');
                            for (int i = 0; i < parts.Length; i++)
                            {
                                int at = i;
                                yield return (name, parts[at], v =>
                                {
                                    string[] now = attribute.Value.Split(';');
                                    now[at] = v;
                                    attribute.Value = string.Join(";", now);
                                });
                            }
                        }
                    }
                }
            }
        }

        /// <summary>Adds a child after the last one, on a line of its own.</summary>
        public static XElement Append(XElement parent, string name, object content = null)
        {
            var element = new XElement(parent.Name.Namespace + name, content);
            string indent = parent.Ancestors().Any() ? new string(' ', 2 * (parent.Ancestors().Count() + 1)) : "  ";
            if (parent.LastNode is XText last && string.IsNullOrWhiteSpace(last.Value))
            {
                last.AddBeforeSelf(new XText("\n" + indent), element);
            }
            else
            {
                parent.Add(new XText("\n" + indent), element, new XText("\n" + indent.Substring(2)));
            }

            return element;
        }

        /// <summary>Takes an element out with the space before it, and its group with it when nothing is left there.</summary>
        public static void Remove(XElement element)
        {
            XElement parent = element.Parent;
            if (element.PreviousNode is XText space && string.IsNullOrWhiteSpace(space.Value))
            {
                space.Remove();
            }

            element.Remove();
            if (
                parent != null
                && parent.Name.LocalName is "ItemGroup" or "PropertyGroup"
                && !parent.Nodes().Any(n => n is XElement or XComment)
            )
            {
                Remove(parent);
            }
        }

        /// <summary>Puts a comment that shows the element where the element was, so that nothing of it runs.</summary>
        public static void TakeOut(XElement element)
        {
            string text = element
                .ToString()
                .Replace("--", "- -")
                .Replace(" xmlns=\"http://schemas.microsoft.com/developer/msbuild/2003\"", string.Empty);
            element.ReplaceWith(new XComment(" Taken out by the OpenCAD2D converter, not run: " + text + " "));
        }

        /// <summary>Writes the file at its place in the copy, if anything of it was changed.</summary>
        public void Save(string to)
        {
            if (Document.ToString(SaveOptions.DisableFormatting) == _before)
            {
                return;
            }

            var settings = new XmlWriterSettings
            {
                OmitXmlDeclaration = true,
                NewLineChars = _source.NewLine,
                NewLineHandling = NewLineHandling.Replace,
                ConformanceLevel = ConformanceLevel.Fragment,
            };
            var text = new StringBuilder();
            Match declaration = Regex.Match(_source.Text, @"^<\?xml[^>]*\?>");
            text.Append(declaration.Value);
            using (XmlWriter writer = XmlWriter.Create(text, settings))
            {
                foreach (XNode node in Document.Nodes())
                {
                    node.WriteTo(writer);
                }
            }

            if (_source.Text.EndsWith('\n') && text.Length > 0 && text[text.Length - 1] != '\n')
            {
                text.Append(_source.NewLine);
            }

            _source.Write(to, text.ToString());
        }
    }
}
