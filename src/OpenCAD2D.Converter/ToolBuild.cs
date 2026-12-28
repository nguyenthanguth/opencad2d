using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenCAD2D.Converter
{
    /// <summary>One error of a build, as MSBuild prints it.</summary>
    internal sealed record BuildError(string File, int Line, int Column, string Code, string Message, string Project);

    /// <summary>Runs the .NET SDK's <c>dotnet</c> over a project of the copy.</summary>
    internal static class ToolBuild
    {
        private static readonly Regex ErrorLine = new Regex(
            @"^\s*(?:\d+>)?(?<file>.+?)(?:\((?<line>\d+),(?<column>\d+)(?:,\d+,\d+)?\))?\s*: (?:[A-Za-z ]+ )?error\s*(?<code>[A-Z]+\d+)?\s*:\s*(?<message>.*?)(?:\s+\[(?<project>[^\[\]]+proj)(?:::[^\]]*)?\])?\s*$"
        );

        /// <summary>Why nothing can be built on this machine; null where there is an SDK of .NET 8 or later.</summary>
        public static string Lack()
        {
            (int exit, string output) = Run(new[] { "--list-sdks" }, Path.GetTempPath(), TimeSpan.FromMinutes(1));
            bool has =
                exit == 0
                && output
                    .Split('\n')
                    .Any(line =>
                        int.TryParse(line.Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out int major)
                        && major >= 8
                    );
            return has
                ? null
                : "There is no .NET SDK 8 or later on this machine (dotnet --list-sdks), so nothing was built.";
        }

        /// <summary>Restores and builds a project, and gives the errors, each once.</summary>
        public static (bool Succeeded, List<BuildError> Errors) Build(string project, string openCad2D)
        {
            string[] arguments =
            {
                "build",
                project,
                "-nologo",
                "-v:q",
                "-nodeReuse:false",
                "-p:UseSharedCompilation=false",
                "-p:PostBuildEvent=",
                "-p:OpenCAD2DDir=" + Path.TrimEndingDirectorySeparator(openCad2D),
            };
            (int exit, string output) = Run(arguments, Path.GetDirectoryName(project), TimeSpan.FromMinutes(10));
            var errors = Parse(output, project);
            if (exit != 0 && errors.Count == 0)
            {
                string tail = string.Join(
                    " ",
                    output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(3)
                );
                errors.Add(
                    new BuildError(
                        project,
                        0,
                        0,
                        null,
                        exit == -1 ? "The build did not end within ten minutes and was stopped." : tail,
                        project
                    )
                );
            }

            return (exit == 0, errors);
        }

        internal static List<BuildError> Parse(string output, string project)
        {
            var errors = new List<BuildError>();
            var seen = new HashSet<BuildError>();
            foreach (string line in output.Split('\n'))
            {
                Match match = ErrorLine.Match(line.TrimEnd('\r'));
                if (!match.Success)
                {
                    continue;
                }

                var error = new BuildError(
                    match.Groups["file"].Value.Trim(),
                    match.Groups["line"].Success
                        ? int.Parse(match.Groups["line"].Value, CultureInfo.InvariantCulture)
                        : 0,
                    match.Groups["column"].Success
                        ? int.Parse(match.Groups["column"].Value, CultureInfo.InvariantCulture)
                        : 0,
                    match.Groups["code"].Success ? match.Groups["code"].Value : null,
                    match.Groups["message"].Value.Trim(),
                    match.Groups["project"].Success ? match.Groups["project"].Value : project
                );
                if (seen.Add(error))
                {
                    errors.Add(error);
                }
            }

            return errors;
        }

        private static (int Exit, string Output) Run(string[] arguments, string folder, TimeSpan limit)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            // The messages in English, which the report reads them by.
            start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
            start.Environment["VSLANG"] = "1033";

            // Set by a dotnet that started this program; a build under it is to find its own.
            start.Environment.Remove("MSBuildSDKsPath");
            start.Environment.Remove("MSBUILD_EXE_PATH");
            start.Environment.Remove("MSBuildExtensionsPath");
            try
            {
                using var process = new Process { StartInfo = start };
                var output = new StringBuilder();
                DataReceivedEventHandler collect = (_, e) =>
                {
                    lock (output)
                    {
                        output.Append(e.Data).Append('\n');
                    }
                };
                process.OutputDataReceived += collect;
                process.ErrorDataReceived += collect;
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit((int)limit.TotalMilliseconds))
                {
                    process.Kill(true);
                    process.WaitForExit();
                    return (-1, output.ToString());
                }

                process.WaitForExit();
                return (process.ExitCode, output.ToString());
            }
            catch (Win32Exception)
            {
                return (-2, string.Empty);
            }
        }
    }
}
