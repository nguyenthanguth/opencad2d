using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// Reads an error of the compiler and says whose it is: a name AutoCAD has and OpenCAD2D.Mgd does not, something outside
    /// the plan, something .NET 8 no longer has, or the source's own. The names of AutoCAD's libraries, where the machine
    /// has them, say for certain; without them a file that uses the OpenCAD2D namespaces is taken to ask for AutoCAD's.
    /// </summary>
    internal sealed class Explainer
    {
        public const string MissingAdvice =
            "AutoCAD has this and OpenCAD2D.Mgd does not yet: leave it out for now, or ask for it to be added.";
        public const string ThreeDAdvice = "3D is outside what OpenCAD2D covers: take this part out of the tool.";
        public const string ComAdvice =
            "COM automation of AutoCAD is not there: use the .NET names (Document, Database, Editor) instead, as the "
            + "converter's guide lists them (In COM, here instead).";
        public const string NativeAdvice =
            "OpenCAD2D has none of AutoCAD's native libraries: replace the call with managed code or take the command out.";
        public const string VerticalAdvice = "Civil 3D, Architecture and Map are outside what OpenCAD2D covers.";
        public const string DomainAdvice = "Application domains are not in .NET 8: load by AssemblyLoadContext.";
        public const string ProgramAdvice =
            "OpenCAD2D is another program, OpenCAD2D.exe: change what looks for or starts acad.exe.";
        public const string BuiltAgainstAdvice =
            "This library was built against AutoCAD: convert its source too, or do without it.";
        public const string SourceAdvice =
            "An error of the source or of a library it uses: build the original to compare.";
        public const string ComReferenceAdvice =
            "dotnet build cannot read a COM reference: reference the interop assembly, from NuGet, in its place.";
        public const string SetupAdvice =
            "A package, a reference or a tool of the build could not be had: see the message, then build the copy again.";

        public const string GuardAdvice =
            "The converter builds only what stays inside the copy: read what was taken out, then build the copy yourself.";

        private static readonly Regex ThreeD = new Regex(
            @"(^|\.)(BoundaryRepresentation|GraphicsSystem|PointClouds?)(\.|$)|^(Solid3d|Body|Surface|NurbSurface|PlaneSurface|LoftedSurface|ExtrudedSurface|RevolvedSurface|SweptSurface|BlendSurface|FilletSurface|OffsetSurface|PatchSurface|NetworkSurface|ExtendSurface|SubDMesh|Brep|Light|Sun|Camera|VisualStyle|RenderEnvironment|RenderSettings|RenderGlobal|MentalRay\w*|PointCloud\w*|Sweep\w*Options|Loft\w*Options|Revolve\w*Options)$"
        );

        private static readonly (Regex What, string Advice)[] Net8 =
        {
            (new Regex(@"Remoting"), "Remoting is not in .NET 8: talk between programs by named pipes or gRPC."),
            (new Regex(@"AppDomain\.(CreateDomain|Unload)|AppDomainSetup"), DomainAdvice),
            (
                new Regex(@"System\.Web(\.|$)|System\.ServiceModel|System\.EnterpriseServices|System\.Activities"),
                "WebForms, WCF servers and workflows are not in .NET 8: use HttpClient, or move that part to a program of its own."
            ),
            (
                new Regex(@"GetActiveObject"),
                "Marshal.GetActiveObject is not in .NET 8: call oleaut32's GetActiveObject by P/Invoke."
            ),
            (
                new Regex(@"BinaryFormatter|SYSLIB0011"),
                "BinaryFormatter is not in .NET 8: write the data as JSON or a form of your own."
            ),
            (
                new Regex(@"Thread\.(Abort|ResetAbort|Suspend|Resume)"),
                "Threads are not aborted in .NET 8: stop work by a CancellationToken."
            ),
            (new Regex(@"SYSLIB0006"), "Threads are not aborted in .NET 8: stop work by a CancellationToken."),
            (new Regex(@"System\.Data\.Linq"), "LINQ to SQL is not in .NET 8: use Entity Framework Core or Dapper."),
        };

        private readonly LibraryNames _ours;
        private readonly LibraryNames _acad;

        public Explainer(LibraryNames ours, LibraryNames acad)
        {
            _ours = ours;
            _acad = acad;
        }

        /// <summary>
        /// The finding of an error; <paramref name="usesCad"/> says whether its file uses the OpenCAD2D namespaces, and
        /// <paramref name="left"/> is a name of Autodesk's left in the code at the line of the error.
        /// </summary>
        public Finding Explain(string code, string message, bool usesCad, string left = null)
        {
            var quoted = Regex.Matches(message, "'([^']*)'").Select(m => m.Groups[1].Value).ToList();
            Finding Say(FindingKind kind, string advice, string name = null) =>
                new Finding
                {
                    Kind = kind,
                    Code = code,
                    Message = message,
                    Advice = advice,
                    Name = name,
                };

            if (
                code == null
                || code.StartsWith("NU", StringComparison.Ordinal)
                || code.StartsWith("MSB", StringComparison.Ordinal)
                || code.StartsWith("NETSDK", StringComparison.Ordinal)
            )
            {
                return Say(FindingKind.Setup, SetupAdvice);
            }

            string first = quoted.Count > 0 ? quoted[0] : string.Empty;
            string second = quoted.Count > 1 ? quoted[1] : string.Empty;

            // The name that is wanted, as "Type.Member", "Namespace.Type" or a lone name.
            string wanted = code switch
            {
                "CS0234" => second + "." + first,
                "CS1061" or "CS0117" => Simple(first) + "." + second,
                "CS0246" or "CS0103" or "CS1501" or "CS7036" => Bare(first),
                "CS1729" => Simple(first),
                _ => null,
            };

            // A name of Autodesk's that was left as it is has none here: the compiler only says "Autodesk".
            if (left != null && (first == "Autodesk" || second.StartsWith("Autodesk", StringComparison.Ordinal)))
            {
                return Say(
                    FindingKind.OutsidePlan,
                    left.StartsWith("Autodesk.AutoCAD.Interop", StringComparison.Ordinal) ? ComAdvice : VerticalAdvice,
                    left
                );
            }

            string all = string.Join(" ", quoted) + " " + wanted;
            if (
                all.Contains("Autodesk.AutoCAD.Interop")
                || (code is "CS0234" && first == "Interop" && second.EndsWith("AutoCAD", StringComparison.Ordinal))
                || Regex.IsMatch(all, @"\bAcad(Application|Document|Object|Entity)\b")
            )
            {
                return Say(FindingKind.OutsidePlan, ComAdvice, wanted);
            }

            if (Regex.IsMatch(all, @"\bAutodesk\.(Civil|Aec|Gis)\b"))
            {
                return Say(FindingKind.OutsidePlan, VerticalAdvice, wanted);
            }

            if (
                code == "CS0012"
                && Regex.Matches(message, "'([^',]+),").Any(m => AutoCadNames.IsLibrary(m.Groups[1].Value))
            )
            {
                return Say(FindingKind.OutsidePlan, BuiltAgainstAdvice, Simple(first));
            }

            // The interop assemblies of Office and its like, which came by COM references that are taken out.
            if (
                code == "CS0234"
                && (
                    wanted.StartsWith("Microsoft.Office", StringComparison.Ordinal)
                    || wanted.StartsWith("Microsoft.Vbe", StringComparison.Ordinal)
                )
            )
            {
                return Say(FindingKind.Setup, ComReferenceAdvice, wanted);
            }

            foreach ((Regex what, string advice) in Net8)
            {
                if (what.IsMatch(all) || what.IsMatch(code))
                {
                    return Say(FindingKind.Net8, advice, wanted);
                }
            }

            // A type .NET 8 added with the name of one of the source's.
            if (
                code == "CS0104"
                && (
                    second.StartsWith("System.", StringComparison.Ordinal)
                    || (quoted.Count > 2 && quoted[2].StartsWith("System.", StringComparison.Ordinal))
                )
            )
            {
                return Say(
                    FindingKind.Net8,
                    "A type of .NET 8 has this name too: write the one meant with its namespace.",
                    first
                );
            }

            switch (code)
            {
                case "CS0234":
                    if (
                        second.StartsWith("OpenCAD2D", StringComparison.Ordinal)
                        || second.StartsWith("Autodesk", StringComparison.Ordinal)
                    )
                    {
                        // A type goes by its own name, as where no namespace of it was written.
                        string named = _acad.HasType(first) || _ours.HasType(first) ? first : wanted;
                        return ThreeD.IsMatch(first) || ThreeD.IsMatch(wanted)
                            ? Say(FindingKind.OutsidePlan, ThreeDAdvice, named)
                            : Say(FindingKind.Missing, MissingAdvice, named);
                    }

                    if (second.StartsWith("System", StringComparison.Ordinal))
                    {
                        return Say(
                            FindingKind.Net8,
                            "This was in .NET Framework and is not in .NET 8: find its replacement or a NuGet package.",
                            wanted
                        );
                    }

                    break;

                case "CS0246":
                case "CS0103":
                    if (_acad.Any ? _acad.HasType(wanted) : code == "CS0246" && usesCad)
                    {
                        return ThreeD.IsMatch(wanted)
                            ? Say(FindingKind.OutsidePlan, ThreeDAdvice, wanted)
                            : Say(FindingKind.Missing, MissingAdvice, wanted);
                    }

                    break;

                case "CS1061":
                case "CS0117":
                    string type = Simple(first);
                    if (_acad.Any ? _acad.HasMember(type, second) : usesCad && _ours.HasType(type))
                    {
                        return ThreeD.IsMatch(type)
                            ? Say(FindingKind.OutsidePlan, ThreeDAdvice, wanted)
                            : Say(FindingKind.Missing, MissingAdvice, wanted);
                    }

                    break;

                case "CS1501":
                case "CS7036":
                    // A form of a method that is not made: the method is known on both sides by its name alone.
                    string method = wanted.Split('.').Last();
                    if (usesCad && _ours.HasMemberAnywhere(method) && (!_acad.Any || _acad.HasMemberAnywhere(method)))
                    {
                        return Say(FindingKind.Missing, MissingAdvice, wanted + " (another form)");
                    }

                    break;

                case "CS0012":
                    break;

                case "CS0538":
                    // What follows of a type of AutoCAD's that is not there: the compiler does not know it is an interface.
                    if (
                        usesCad
                        && first.Length > 0
                        && !_ours.HasType(Simple(first))
                        && (!_acad.Any || _acad.HasType(Simple(first)))
                    )
                    {
                        return Say(FindingKind.Missing, MissingAdvice, Simple(first));
                    }

                    break;

                default:
                    // A different shape of a member (its arguments, its type, a set that is not there) names a type of ours.
                    string ours = quoted
                        .Select(Simple)
                        .FirstOrDefault(q =>
                            _ours.HasType(q.Split('.')[0]) && (!_acad.Any || _acad.HasType(q.Split('.')[0]))
                        );
                    if (usesCad && ours != null)
                    {
                        return Say(FindingKind.Missing, MissingAdvice, ours + " (another form)");
                    }

                    break;
            }

            return Say(FindingKind.Source, SourceAdvice, wanted);
        }

        // "OpenCAD2D.DatabaseServices.Line" and "Line<T>" are "Line"; "Line.Length" stays "Line.Length".
        private string Simple(string name)
        {
            name = Regex.Replace(name, @"[<(\[].*$", string.Empty).TrimEnd('?');
            string[] parts = name.Split('.');
            if (parts.Length > 1 && _ours.HasType(parts[^2]))
            {
                return parts[^2] + "." + parts[^1];
            }

            return parts[^1];
        }

        private static string Bare(string name)
        {
            // "CommandClassAttribute", "List<>", "Editor.GetPoint(PromptPointOptions)": the name alone.
            name = Regex.Replace(name, @"[<(\[].*$", string.Empty);
            return name.EndsWith("Attribute", StringComparison.Ordinal) && name.Length > 9
                ? name.Substring(0, name.Length - 9)
                : name;
        }
    }
}
