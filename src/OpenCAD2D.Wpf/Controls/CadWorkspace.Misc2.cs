using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    public partial class CadWorkspace
    {
        /// <summary>
        /// Opens a hyperlink's web address, mail address or file with the program of the system for it, as a double click in the
        /// file manager would.
        /// </summary>
        /// <param name="address">The address or the full path.</param>
        /// <returns>Whether the system took it.</returns>
        private static bool OpenWithSystem(string address) =>
            // not translated: a log
            OpenWithSystem(address, "CadWorkspace: the hyperlink " + address + " was not opened.");

        private static bool OpenWithSystem(string target, string failureMessage)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                return true;
            }
            catch (Exception exception)
                when (exception is Win32Exception
                    || exception is InvalidOperationException
                    || exception is FileNotFoundException
                )
            {
                GeometryHelperLog.Warn(failureMessage, exception);
                return false;
            }
        }
    }
}
