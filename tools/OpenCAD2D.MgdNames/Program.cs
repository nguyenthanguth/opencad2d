using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace OpenCAD2D.MgdNames
{
    internal static class Program
    {
        private const string Usage =
            "OpenCAD2D.MgdNames generate <src/OpenCAD2D.Mgd>\n"
            + "OpenCAD2D.MgdNames api <OpenCAD2D.Mgd.dll> <folder PublicApi>\n"
            + "OpenCAD2D.MgdNames compare <catalog.json> <OpenCAD2D.Mgd.dll> <folder Differences> <report.txt>";

        private static int Main(string[] args)
        {
            switch (args.Length > 0 ? args[0] : null)
            {
                case "generate" when args.Length == 2:
                    Generate(args[1]);
                    return 0;
                case "api" when args.Length == 3:
                    WriteFiles(args[2], "*.txt", Surface.WriteByNamespace(Shapes(args[1])));
                    return 0;
                case "compare" when args.Length == 5:
                    var catalogue = JsonSerializer.Deserialize<List<CatalogueType>>(File.ReadAllText(args[1]));
                    var answer = Comparison.Of(catalogue, Shapes(args[2]), Differences.ReadFolder(args[3]));
                    File.WriteAllText(args[4], answer.Report());
                    Console.WriteLine(answer.Report().Split("\n\n")[0]);
                    Console.WriteLine(answer.Faults.Count + " faults, the whole answer in " + args[4]);
                    return answer.Faults.Count == 0 ? 0 : 1;
                default:
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }

        private static void Generate(string library)
        {
            string folder = Path.Combine(library, "Generated");
            SortedDictionary<string, string> files = Generator.Generate(library);
            WriteFiles(folder, "*.g.cs", files);
            Console.WriteLine(files.Count + " files in " + folder);
        }

        // Writes the files made, and takes away those of the pattern that are made no more.
        private static void WriteFiles(string folder, string pattern, SortedDictionary<string, string> files)
        {
            Directory.CreateDirectory(folder);

            foreach (string old in Directory.GetFiles(folder, pattern))
            {
                if (!files.ContainsKey(Path.GetFileName(old)))
                {
                    File.Delete(old);
                }
            }

            foreach ((string name, string text) in files)
            {
                File.WriteAllText(Path.Combine(folder, name), text);
            }
        }

        // The exported types of a library, read without running any of it.
        private static List<TypeShape> Shapes(string library)
        {
            string runtime = RuntimeEnvironment.GetRuntimeDirectory();
            string desktop = runtime.Replace("Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App");
            IEnumerable<string> paths = Directory
                .GetFiles(Path.GetDirectoryName(Path.GetFullPath(library)), "*.dll")
                // The desktop's before the runtime's: the runtime has a WindowsBase of its own that only forwards a few types.
                .Concat(Directory.Exists(desktop) ? Directory.GetFiles(desktop, "*.dll") : Array.Empty<string>())
                .Concat(Directory.GetFiles(runtime, "*.dll"))
                .GroupBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First());

            using var context = new MetadataLoadContext(new PathAssemblyResolver(paths));
            return context
                .LoadFromAssemblyPath(Path.GetFullPath(library))
                .GetExportedTypes()
                .Select(Surface.Describe)
                .ToList();
        }
    }
}
