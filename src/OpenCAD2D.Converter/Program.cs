using System;
using System.IO;

namespace OpenCAD2D.Converter
{
    /// <summary>
    /// The command line: <c>OpenCAD2D.Converter &lt;input&gt; &lt;output folder&gt; [--no-build] [--opencad2d &lt;folder&gt;]</c>.
    /// </summary>
    internal static class Program
    {
        private const string Usage =
            "OpenCAD2D.Converter <input> <output folder> [--no-build] [--opencad2d <folder>]\n"
            + "  Makes a copy of a C# tool written for AutoCAD that builds for OpenCAD2D, and says what is missing.\n"
            + "  input        a .sln, .slnx or .csproj file, a folder, or one .cs file; it is only read\n"
            + "  output       a folder that is not there or is empty, not inside the input\n"
            + "  --no-build   make the copy and run nothing of it\n"
            + "  --opencad2d  the folder that holds OpenCAD2D.Mgd.dll (default: beside this program, then the installed app)\n"
            + "  exit code    0 builds, 1 made but something is missing, 2 refused";

        public static int Main(string[] args)
        {
            var options = new ConversionOptions();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] is "-h" or "--help" or "/?")
                {
                    Console.WriteLine(Usage);
                    return 0;
                }

                if (args[i] == "--no-build")
                {
                    options.Build = false;
                }
                else if (args[i] == "--opencad2d" && i + 1 < args.Length)
                {
                    options.OpenCAD2DFolder = args[++i];
                }
                else if (args[i].StartsWith("--", StringComparison.Ordinal) || options.Output != null)
                {
                    Console.Error.WriteLine($"Not understood: {args[i]}\n{Usage}");
                    return 2;
                }
                else if (options.Input == null)
                {
                    options.Input = args[i];
                }
                else
                {
                    options.Output = args[i];
                }
            }

            if (options.Output == null)
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }

            ConversionReport report = ToolConverter.Convert(options, Console.WriteLine);
            if (report.Refusal != null)
            {
                Console.Error.WriteLine("Refused: " + report.Refusal);
            }
            else
            {
                Console.WriteLine();
                Console.Write(ReportText.ToMarkdown(report, false));
                Console.WriteLine();
                Console.WriteLine($"The whole report: {Path.Combine(report.Output, "conversion-report.md")} and .json");
            }

            return report.ExitCode;
        }
    }
}
