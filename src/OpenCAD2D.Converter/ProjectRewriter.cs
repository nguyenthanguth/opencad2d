using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OpenCAD2D.Converter
{
    /// <summary>What the code of a project asks of its project file.</summary>
    internal sealed class ProjectNeeds
    {
        public bool Wpf { get; set; }

        public bool WindowsForms { get; set; }

        /// <summary>A .resx with pictures or other values that are not strings.</summary>
        public bool BinaryResources { get; set; }
    }

    /// <summary>
    /// Changes the project files of a tool: the references to AutoCAD become one to OpenCAD2D.Mgd, the target becomes
    /// net8.0-windows, an old-style project becomes an SDK-style one, and what would copy the build out of the copy is taken
    /// out. Conditions, imports and elements the converter does not know stay.
    /// </summary>
    internal static class ProjectRewriter
    {
        public const string Framework = "net8.0-windows";

        /// <summary>The properties that name a place a build writes to, or the name of what it writes.</summary>
        internal static readonly string[] Writes =
        {
            "OutDir",
            "OutputPath",
            "BaseOutputPath",
            "IntermediateOutputPath",
            "BaseIntermediateOutputPath",
            "MSBuildProjectExtensionsPath",
            "DocumentationFile",
            "CompilerGeneratedFilesOutputPath",
            "PackageOutputPath",
            "PublishDir",
            "NuGetLockFilePath",
            "RestoreOutputPath",
            "ErrorLog",
            "AssemblyName",
            "TargetName",
            "TargetDir",
            "TargetPath",
            "RestorePackagesPath",
            "ProjectAssetsFile",
            "ProjectAssetsCacheFile",
            "GeneratedAssemblyInfoFile",
            "GeneratedGlobalUsingsFile",
            "GeneratedMSBuildEditorConfigFile",
            "TargetFrameworkMonikerAssemblyAttributesPath",
            "AppHostIntermediatePath",
            "ProjectDepsFilePath",
            "ProjectRuntimeConfigFilePath",
        };

        /// <summary>The items a build copies into the output folder only where they say so, and those it always copies.</summary>
        internal static readonly string[] CopiedWhereAsked =
        {
            "None",
            "Content",
            "EmbeddedResource",
            "Compile",
            "ContentWithTargetPath",
        };

        internal static readonly string[] CopiedAlways = { "ReferenceCopyLocalPaths", "Reference" };

        // A property that names a program or a task the build runs in place of the SDK's own.
        private static readonly Regex Program = new Regex(
            "(ToolPath|ToolExe)$|^(DOTNET_HOST_PATH|RoslynTargetsPath|CSharpCoreTargetsPath|RoslynTasksAssembly)$",
            RegexOptions.IgnoreCase
        );

        // What a target may hold that writes nothing and runs nothing.
        private static readonly string[] Harmless =
        {
            "PropertyGroup",
            "ItemGroup",
            "Message",
            "Warning",
            "Error",
            "CallTarget",
            "OnError",
        };

        // Assemblies of .NET Framework that .NET 8 has as packages.
        private static readonly Dictionary<string, (string Id, string Version)> Moved = new Dictionary<
            string,
            (string, string)
        >(StringComparer.OrdinalIgnoreCase)
        {
            ["System.Configuration"] = ("System.Configuration.ConfigurationManager", "8.0.1"),
            ["System.DirectoryServices"] = ("System.DirectoryServices", "8.0.0"),
            ["System.DirectoryServices.AccountManagement"] = ("System.DirectoryServices.AccountManagement", "8.0.1"),
            ["System.Management"] = ("System.Management", "8.0.0"),
            ["System.ServiceProcess"] = ("System.ServiceProcess.ServiceController", "8.0.1"),
            ["System.Speech"] = ("System.Speech", "8.0.0"),
        };

        // A drive, a share or a folder of the user's or of AutoCAD's, named by a command: it leads out of the copy.
        private static readonly Regex Away = new Regex(
            @"(?<![A-Za-z])[A-Za-z]:\\|\\\\\w|%\w*APPDATA%|%ProgramFiles|%ProgramData|%USERPROFILE%|\$\((APPDATA|LOCALAPPDATA|ProgramData|ProgramFiles|USERPROFILE)|\.bundle|ApplicationPlugins|(?<![\w.])\.\.(?![\w.])",
            RegexOptions.IgnoreCase
        );

        /// <summary>
        /// Takes out the build events, every target that runs a task or redirects what the SDK's own write, whenever it
        /// runs, and what puts a task or a program of the tool's in the SDK's place: any of them may write anywhere, and the
        /// copy is never to write outside itself. Of a project that is not converted only the steps that name a place
        /// outside are taken out.
        /// </summary>
        public static void TakeOutBuildSteps(ProjectFile file, bool onlyAway, List<string> changes)
        {
            foreach (
                XElement element in file.Elements("PostBuildEvent").Concat(file.Elements("PreBuildEvent")).ToList()
            )
            {
                string command = element.Value.Trim();
                if (command.Length == 0 || (onlyAway && !Away.IsMatch(command)))
                {
                    continue;
                }

                changes.Add($"{element.Name.LocalName} taken out, not run: {OneLine(command)}");
                ProjectFile.TakeOut(element);
            }

            foreach (XElement element in Tasks(file).ToList())
            {
                string text = element.Name.LocalName + " " + (element.Attribute("TaskName")?.Value ?? element.Value);
                if (onlyAway && !Away.IsMatch(element.ToString()))
                {
                    continue;
                }

                changes.Add($"{OneLine(text.Trim())} taken out, not run.");
                ProjectFile.TakeOut(element);
            }

            foreach (XElement target in file.Elements("Target").ToList())
            {
                string what = What(target);
                if (what == null || (onlyAway && !Away.IsMatch(what)))
                {
                    continue;
                }

                string name = target.Attribute("Name")?.Value ?? string.Empty;
                changes.Add($"Target {name} taken out, not run: {what}");

                // A target the file asks for by name stays, empty: MSBuild stops where one is not there.
                bool asked =
                    name.Length > 0
                    && file.Document.Root.DescendantsAndSelf()
                        .Any(e =>
                            e.Attributes()
                                .Any(a =>
                                    a.Name.LocalName
                                        is "DependsOnTargets"
                                            or "Targets"
                                            or "InitialTargets"
                                            or "DefaultTargets"
                                    && a.Value.Split(';').Any(t => t.Trim() == name)
                                )
                            || (
                                e.Name.LocalName.EndsWith("DependsOn", StringComparison.Ordinal)
                                && e.Value.Split(';').Any(t => t.Trim() == name)
                            )
                        );
                if (asked)
                {
                    var stub = new XElement(target.Name.Namespace + "Target", new XAttribute("Name", name));
                    target.AddAfterSelf(stub);
                }

                ProjectFile.TakeOut(target);
            }
        }

        // The tasks a file declares, and the properties outside a target that name a program to run (one in a target is
        // taken out with it).
        private static IEnumerable<XElement> Tasks(ProjectFile file) =>
            file.Elements("UsingTask")
                .Concat(
                    file.Document.Descendants()
                        .Where(e =>
                            Program.IsMatch(e.Name.LocalName)
                            && e.Parent?.Name.LocalName == "PropertyGroup"
                            && e.Parent.Parent?.Name.LocalName != "Target"
                            && e.Value.Trim().Length > 0
                        )
                );

        /// <summary>The first thing of a file that runs or writes during a build; null where there is none.</summary>
        internal static string Acting(ProjectFile file)
        {
            XElement target = file.Elements("Target").FirstOrDefault(t => What(t) != null);
            return target != null ? "target " + target.Attribute("Name")?.Value
                : Tasks(file).FirstOrDefault() is XElement task ? task.Name.LocalName
                : file.Elements("PreBuildEvent").Any(e => e.Value.Trim().Length > 0) ? "PreBuildEvent"
                : null;
        }

        // The tasks of a target and the places it sets, in words; null for one that does neither.
        private static string What(XElement target)
        {
            List<string> what = target
                .Elements()
                .Where(e => !Harmless.Contains(e.Name.LocalName))
                .Select(e => e.Name.LocalName + " " + string.Join(" ", e.Attributes().Select(a => a.Value)))
                .Concat(
                    target
                        .Elements()
                        .Where(e => e.Name.LocalName == "PropertyGroup")
                        .Elements()
                        .Where(e => Writes.Contains(e.Name.LocalName) || Program.IsMatch(e.Name.LocalName))
                        .Select(e => e.Name.LocalName + " " + e.Value)
                )
                .Concat(
                    target
                        .Elements()
                        .Where(e => e.Name.LocalName == "ItemGroup")
                        .Elements()
                        .Where(Redirects)
                        .Select(e => e.Name.LocalName + " " + string.Join(" ", e.Attributes().Select(a => a.Value)))
                )
                .ToList();
            return what.Count == 0 ? null : OneLine(string.Join("; ", what));
        }

        // An item a target makes that says where the SDK's own tasks are to copy.
        private static bool Redirects(XElement item) =>
            CopiedAlways.Concat(CopiedWhereAsked).Contains(item.Name.LocalName)
            && new[] { "Link", "TargetPath", "DestinationSubDirectory", "DestinationSubPath" }.Any(n =>
                ((string)item.Attribute(n) ?? ProjectFile.Child(item, n)) is string to
                && (n.StartsWith("Destination", StringComparison.Ordinal) || Away.IsMatch(to) || to.Contains("$("))
            );

        private static string OneLine(string text)
        {
            text = Regex.Replace(text, @"\s+", " ");
            return text.Length > 300 ? text.Substring(0, 300) + " ..." : text;
        }

        /// <summary>Takes out an output folder that is not inside the copy.</summary>
        public static void TakeOutOutputPaths(ProjectFile file, string folder, string copy, List<string> changes)
        {
            foreach (
                XElement element in file.Elements("OutputPath")
                    .Concat(file.Elements("OutDir"))
                    .Concat(file.Elements("BaseOutputPath"))
                    .Concat(file.Elements("BaseIntermediateOutputPath"))
                    .Concat(file.Elements("IntermediateOutputPath"))
                    .Concat(file.Elements("PublishDir"))
                    .ToList()
            )
            {
                string value = element.Value.Trim();
                string meant = file.Resolve(value, folder);
                if (
                    Path.IsPathRooted(value)
                    || (meant != null && !ToolCopy.IsInside(meant, copy))
                    || Regex.IsMatch(
                        value,
                        @"^\$\((APPDATA|LOCALAPPDATA|ProgramData|ProgramFiles|USERPROFILE|SolutionDir)",
                        RegexOptions.IgnoreCase
                    )
                )
                {
                    changes.Add($"{element.Name.LocalName} {value} taken out: the copy builds inside itself.");
                    ProjectFile.Remove(element);
                }
            }
        }

        /// <summary>Takes out the references to AutoCAD and moves those .NET 8 has as packages.</summary>
        public static void ChangeReferences(ProjectFile file, List<string> changes, bool centralVersions)
        {
            foreach (ProjectReferenceItem reference in file.References().ToList())
            {
                if (
                    reference.IsAutoCad
                    || reference.IsAutoCadCom
                    || (reference.Item == "Reference" && AutoCadNames.IsVertical(reference.Name))
                )
                {
                    changes.Add($"{reference.Item} {reference.Name} taken out.");
                    ProjectFile.Remove(reference.Element);
                }
                else if (
                    reference.Item == "Reference"
                    && reference.HintPath == null
                    && Moved.TryGetValue(reference.Name, out var package)
                )
                {
                    XElement element = ProjectFile.Append(reference.Element.Parent, "PackageReference");
                    element.SetAttributeValue("Include", package.Id);
                    element.SetAttributeValue(centralVersions ? "VersionOverride" : "Version", package.Version);
                    element.SetAttributeValue("Condition", reference.Element.Attribute("Condition")?.Value);
                    changes.Add($"Reference {reference.Name} is the package {package.Id} {package.Version} in .NET 8.");
                    ProjectFile.Remove(reference.Element);
                }
            }
        }

        /// <summary>Changes the namespaces of the global usings a project file lists.</summary>
        public static void ChangeUsings(ProjectFile file, List<string> changes)
        {
            foreach (XElement element in file.Elements("Using"))
            {
                if (element.Attribute("Include") is XAttribute include)
                {
                    string changed = Regex.Replace(include.Value, @"^Autodesk\.AutoCAD(?!\.Interop)", "OpenCAD2D");
                    changed = Regex.Replace(changed, @"^Autodesk\.Windows", "OpenCAD2D.UI");
                    if (changed != include.Value)
                    {
                        changes.Add($"Using {include.Value} is {changed}.");
                        include.Value = changed;
                    }
                }
            }
        }

        /// <summary>
        /// Takes out the COM references that are not AutoCAD's: <c>dotnet build</c> stops at one before the compiler has
        /// said anything. Their names are given back.
        /// </summary>
        public static IReadOnlyList<string> TakeOutComReferences(ProjectFile file, List<string> changes)
        {
            var names = new List<string>();
            foreach (ProjectReferenceItem reference in file.References().Where(r => r.Item == "COMReference").ToList())
            {
                names.Add(reference.Name);
                changes.Add($"COMReference {reference.Name} taken out: dotnet build cannot read it.");
                ProjectFile.TakeOut(reference.Element);
            }

            return names;
        }

        /// <summary>Sets every target the file names to net8.0-windows; netstandard stays.</summary>
        public static void ChangeFramework(ProjectFile file, List<string> changes)
        {
            foreach (
                XElement element in file.Elements("TargetFramework").Concat(file.Elements("TargetFrameworks")).ToList()
            )
            {
                string value = element.Value.Trim();
                if (value.StartsWith("netstandard", StringComparison.OrdinalIgnoreCase) && !value.Contains(';'))
                {
                    continue;
                }

                if (element.Name.LocalName == "TargetFramework" && Regex.IsMatch(value, @"^net(8|9|\d\d)\.0-windows"))
                {
                    continue;
                }

                changes.Add($"{element.Name.LocalName} {value} is {Framework}.");
                element.Name = element.Name.Namespace + "TargetFramework";
                element.Value = Framework;
            }

            foreach (
                XElement element in file.Elements("TargetFrameworkVersion")
                    .Concat(file.Elements("TargetFrameworkProfile"))
                    .ToList()
            )
            {
                ProjectFile.Remove(element);
            }
        }

        /// <summary>
        /// What a converted project has to have: its target, WPF or Windows Forms where it uses them, and the reference to
        /// OpenCAD2D.Mgd, from the folder the property OpenCAD2DDir names.
        /// </summary>
        public static void Complete(ProjectFile file, ProjectNeeds needs, List<string> changes, bool centralVersions)
        {
            XElement root = file.Document.Root;
            var properties = new List<(string, string)>();
            if (!file.Elements("TargetFramework").Any(e => e.Parent.Name.LocalName == "PropertyGroup"))
            {
                properties.Add(("TargetFramework", Framework));
            }

            if (needs.Wpf && !file.Elements("UseWPF").Any())
            {
                properties.Add(("UseWPF", "true"));

                // XAML the project lists itself would be taken a second time by the SDK's own pattern.
                if (file.Elements("Page").Any(e => e.Attribute("Include") != null))
                {
                    properties.Add(("EnableDefaultPageItems", "false"));
                }
            }

            if (needs.WindowsForms && !file.Elements("UseWindowsForms").Any())
            {
                properties.Add(("UseWindowsForms", "true"));
            }

            if (needs.BinaryResources && !file.Elements("GenerateResourceUsePreserializedResources").Any())
            {
                properties.Add(("GenerateResourceUsePreserializedResources", "true"));
            }

            XElement group = ProjectFile.Append(root, "PropertyGroup");
            foreach ((string name, string value) in properties)
            {
                ProjectFile.Append(group, name, value);
                changes.Add($"{name} {value} added.");
            }

            XElement folder = ProjectFile.Append(group, "OpenCAD2DDir", @"$(LOCALAPPDATA)\Programs\OpenCAD2D\");
            folder.SetAttributeValue("Condition", "'$(OpenCAD2DDir)' == ''");

            XElement items = ProjectFile.Append(root, "ItemGroup");
            // The installed app's library; a PackageReference to OpenCAD2D.Mgd takes this place once the package is there.
            XElement reference = ProjectFile.Append(items, "Reference");
            reference.SetAttributeValue("Include", "OpenCAD2D.Mgd");
            ProjectFile.Append(reference, "HintPath", @"$(OpenCAD2DDir)\OpenCAD2D.Mgd.dll");
            ProjectFile.Append(reference, "Private", "False");
            changes.Add("Reference OpenCAD2D.Mgd added, from $(OpenCAD2DDir).");

            if (
                needs.BinaryResources
                && !file.References()
                    .Any(r => r.Name.Equals("System.Resources.Extensions", StringComparison.OrdinalIgnoreCase))
            )
            {
                XElement package = ProjectFile.Append(items, "PackageReference");
                package.SetAttributeValue("Include", "System.Resources.Extensions");
                package.SetAttributeValue(centralVersions ? "VersionOverride" : "Version", "8.0.0");
                changes.Add("Package System.Resources.Extensions added for the resources that are not strings.");
            }
        }

        /// <summary>
        /// Makes an old-style project an SDK-style one that compiles the same files: the items stay as they are listed, the
        /// imports of Visual Studio's own targets go, and packages.config becomes PackageReference items.
        /// </summary>
        public static void ToSdkStyle(
            ProjectFile file,
            IReadOnlyList<(string Id, string Version, bool Development)> packages,
            List<string> changes
        )
        {
            XElement root = file.Document.Root;
            foreach (XElement import in file.Elements("Import").ToList())
            {
                string project = import.Attribute("Project")?.Value ?? string.Empty;
                if (
                    Regex.IsMatch(
                        project,
                        @"Microsoft\.(Common\.props|CSharp\.targets|VisualBasic\.targets|WinFx\.targets|Common\.targets)|[\\/]packages[\\/]|^packages[\\/]|\$\(VSToolsPath\)|WebApplication\.targets",
                        RegexOptions.IgnoreCase
                    )
                )
                {
                    ProjectFile.Remove(import);
                }
            }

            foreach (
                XElement element in file.Elements("Target")
                    .Where(t => t.Attribute("Name")?.Value == "EnsureNuGetPackageBuildImports")
                    .ToList()
            )
            {
                ProjectFile.Remove(element);
            }

            string[] gone =
            {
                "ProjectTypeGuids",
                "OldToolsVersion",
                "FileUpgradeFlags",
                "UpgradeBackupLocation",
                "NuGetPackageImportStamp",
                "VisualStudioVersion",
                "VSToolsPath",
            };
            foreach (
                XElement element in file.Document.Descendants().Where(e => gone.Contains(e.Name.LocalName)).ToList()
            )
            {
                ProjectFile.Remove(element);
            }

            foreach (XElement element in file.Elements("BootstrapperPackage").ToList())
            {
                ProjectFile.Remove(element);
            }

            foreach (
                ProjectReferenceItem reference in file.References()
                    .Where(r => r.Item == "Reference" && r.HintPath != null)
                    .ToList()
            )
            {
                if (
                    packages.Any(p =>
                        reference.HintPath.Contains($"\\{p.Id}.{p.Version}\\", StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    ProjectFile.Remove(reference.Element);
                }
            }

            foreach (
                XElement element in file.Elements("None")
                    .Concat(file.Elements("Content"))
                    .Where(e =>
                        string.Equals(
                            e.Attribute("Include")?.Value,
                            "packages.config",
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    .ToList()
            )
            {
                ProjectFile.Remove(element);
            }

            if (packages.Count > 0)
            {
                XElement items = ProjectFile.Append(root, "ItemGroup");
                foreach ((string id, string version, bool development) in packages)
                {
                    if (AutoCadNames.IsPackage(id))
                    {
                        changes.Add($"Package {id} of packages.config taken out.");
                        continue;
                    }

                    XElement package = ProjectFile.Append(items, "PackageReference");
                    package.SetAttributeValue("Include", id);
                    package.SetAttributeValue("Version", version);
                    package.SetAttributeValue("PrivateAssets", development ? "all" : null);
                }

                changes.Add("packages.config is PackageReference items.");
            }

            foreach (XElement element in root.DescendantsAndSelf())
            {
                element.Name = element.Name.LocalName;
                element.Attributes().Where(a => a.IsNamespaceDeclaration).ToList().ForEach(a => a.Remove());
            }

            root.Attribute("ToolsVersion")?.Remove();
            root.Attribute("DefaultTargets")?.Remove();
            root.SetAttributeValue("Sdk", "Microsoft.NET.Sdk");

            XElement group = ProjectFile.Append(root, "PropertyGroup");
            ProjectFile.Append(group, "TargetFramework", Framework);
            ProjectFile.Append(group, "AppendTargetFrameworkToOutputPath", "false");
            ProjectFile.Append(group, "EnableDefaultItems", "false");
            ProjectFile.Append(group, "GenerateAssemblyInfo", "false");
            changes.Add(
                $"Old-style project made SDK-style, for {Framework}; its own AssemblyInfo is kept and none is generated."
            );
        }

        /// <summary>
        /// Keeps the files under <c>_outside</c> out of the patterns of a project at the top of the copy: each is another
        /// project's, or is named by the project itself.
        /// </summary>
        public static void LeaveOutside(ProjectFile file, List<string> changes)
        {
            XElement group = ProjectFile.Append(file.Document.Root, "PropertyGroup");
            ProjectFile.Append(group, "DefaultItemExcludes", @"$(DefaultItemExcludes);_outside\**");
            changes.Add("_outside is left out of the project's patterns.");
        }

        /// <summary>The packages of a packages.config, in its order.</summary>
        public static IReadOnlyList<(string Id, string Version, bool Development)> Packages(string config)
        {
            ProjectFile file = File.Exists(config) ? ProjectFile.Load(config) : null;
            if (file == null)
            {
                return Array.Empty<(string, string, bool)>();
            }

            return file.Elements("package")
                .Where(e => e.Attribute("id") != null && e.Attribute("version") != null)
                .Select(e =>
                    (
                        e.Attribute("id").Value,
                        e.Attribute("version").Value,
                        (string)e.Attribute("developmentDependency") == "true"
                    )
                )
                .ToList();
        }
    }
}
