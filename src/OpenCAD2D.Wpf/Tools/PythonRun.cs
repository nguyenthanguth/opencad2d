using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A program run to its end with its output kept: the Python of a tool asked its version, <c>-m venv</c> making an
    /// environment, <c>-m pip</c> reading what a tool needs and installing it. Nothing is shown and nothing is read from the
    /// keyboard; the program's text is UTF-8.
    /// </summary>
    internal sealed class PythonRun
    {
        private const int OutputMilliseconds = 10000;

        private PythonRun() { }

        /// <summary>Gets the exit code of the program; -1 where it was ended for taking longer than it was given.</summary>
        public int ExitCode { get; private set; }

        /// <summary>Gets what the program wrote on its standard output.</summary>
        public string Output { get; private set; }

        /// <summary>Gets what the program wrote on its standard error.</summary>
        public string Error { get; private set; }

        /// <summary>Runs a program and waits for it, with PYTHONUTF8 set and PYTHONPATH, PYTHONHOME and PYTHONSTARTUP taken out of its environment; one that takes longer than it was given is ended with every program it started, and the wait for its last output has an end of its own (10 s).</summary>
        /// <param name="program">The full path of the program.</param>
        /// <param name="arguments">Its arguments, each quoted as the C runtime reads it back.</param>
        /// <param name="timeoutMilliseconds">How long it is given before it is ended.</param>
        /// <param name="workingDirectory">The folder it runs in; null for the app's own. pip is given the folder of the environment being made, so that a name in <c>requirements.txt</c> is never read as a path from the app's folder.</param>
        /// <returns>What it wrote and how it ended.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the program or the arguments are null.</exception>
        /// <exception cref="System.ComponentModel.Win32Exception">Thrown when the program cannot be started.</exception>
        public static PythonRun Start(
            string program,
            IEnumerable<string> arguments,
            int timeoutMilliseconds,
            string workingDirectory = null
        )
        {
            if (program == null)
            {
                throw new ArgumentNullException(nameof(program));
            }

            if (arguments == null)
            {
                throw new ArgumentNullException(nameof(arguments));
            }

            var start = new ProcessStartInfo(program, string.Join(" ", arguments.Select(CadToolProcess.Quote)))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
                WorkingDirectory = workingDirectory ?? string.Empty,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            // The Python that pip is pointed at with --python (a venv's) is started by pip without -I: it must not find the
            // user's PYTHONPATH, PYTHONHOME or PYTHONSTARTUP, which would run a planted sitecustomize.py or startup file.
            foreach (string name in new[] { "PYTHONPATH", "PYTHONHOME", "PYTHONSTARTUP" })
            {
                start.EnvironmentVariables.Remove(name);
            }

            start.EnvironmentVariables["PYTHONUTF8"] = "1";
            start.EnvironmentVariables["PIP_DISABLE_PIP_VERSION_CHECK"] = "1";
            start.EnvironmentVariables["PIP_NO_INPUT"] = "1";
            var output = new StringBuilder();
            var error = new StringBuilder();

            // The program and everything it starts live in a job that ends them when it is closed: pip builds in children of its own.
            IntPtr job = MakeJob();

            try
            {
                using (Process process = Process.Start(start))
                {
                    if (job != IntPtr.Zero)
                    {
                        CadToolNative.AssignProcessToJobObject(job, process.Handle);
                    }

                    process.OutputDataReceived += (sender, e) => Append(output, e.Data);
                    process.ErrorDataReceived += (sender, e) => Append(error, e.Data);
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    process.StandardInput.Close();
                    bool ended = process.WaitForExit(timeoutMilliseconds);

                    if (!ended)
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }

                        // Closing the job ends the children, which hold the pipes of the run open until they end.
                        CloseJob(ref job);
                    }

                    // The overload with no time waits for the output events to finish too. A child that outlived the program (one
                    // the job could not hold) keeps the pipes open, so the wait has an end: what was read by then is the output.
                    Task.Run(() => WaitForOutput(process)).Wait(OutputMilliseconds);
                    return new PythonRun
                    {
                        ExitCode = ended ? process.ExitCode : -1,
                        Output = Text(output),
                        Error = Text(error),
                    };
                }
            }
            finally
            {
                CloseJob(ref job);
            }
        }

        private static IntPtr MakeJob()
        {
            try
            {
                return CadToolProcess.MakeJob();
            }
            catch (IOException)
            {
                // No job: the program alone is ended on a timeout.
                return IntPtr.Zero;
            }
        }

        private static void CloseJob(ref IntPtr job)
        {
            if (job != IntPtr.Zero)
            {
                CadToolNative.CloseHandle(job);
                job = IntPtr.Zero;
            }
        }

        private static void WaitForOutput(Process process)
        {
            try
            {
                process.WaitForExit();
            }
            catch (InvalidOperationException) { }
        }

        private static void Append(StringBuilder text, string line)
        {
            if (line != null)
            {
                lock (text)
                {
                    text.Append(line).Append('\n');
                }
            }
        }

        private static string Text(StringBuilder text)
        {
            lock (text)
            {
                return text.ToString();
            }
        }
    }
}
