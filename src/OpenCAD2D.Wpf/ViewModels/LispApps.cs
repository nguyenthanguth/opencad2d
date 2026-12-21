using System;
using System.ComponentModel;
using System.Diagnostics;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Starts the programs AutoLISP's <c>startapp</c> names, as Windows starts a program given its name: one on the PATH, a
    /// full path, or a document its own program opens. A program that is not there is not started and gives false.
    /// </summary>
    internal static class LispApps
    {
        /// <summary>Starts a program, with the text after it as its arguments, as <c>(startapp "notepad.exe" "D:/out.txt")</c> gives them.</summary>
        /// <param name="program">The program, a name or a full path.</param>
        /// <param name="arguments">The arguments, as they are to be given; null or empty for none.</param>
        /// <returns>True where the program was started.</returns>
        internal static bool Start(string program, string arguments)
        {
            if (string.IsNullOrWhiteSpace(program))
            {
                return false;
            }

            try
            {
                var info = new ProcessStartInfo(program) { UseShellExecute = true };

                if (!string.IsNullOrEmpty(arguments))
                {
                    info.Arguments = arguments;
                }

                Process started = Process.Start(info);
                started?.Dispose();
                return started != null;
            }
            catch (Exception exception) when (exception is Win32Exception || exception is InvalidOperationException)
            {
                GeometryHelperLog.Debug("startapp could not start " + program + ": " + exception.Message);
                return false;
            }
        }
    }
}
