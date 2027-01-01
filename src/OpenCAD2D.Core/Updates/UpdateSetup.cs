using System;
using System.Diagnostics;

namespace OpenCAD2D.Updates
{
    /// <summary>Starts the setup of a downloaded release.</summary>
    internal static class UpdateSetup
    {
        /// <summary>
        /// The switches the setup is started with: no wizard (<c>/SILENT</c>; the setup still shows its own Retry or Abort question if files are in use, which <c>/SUPPRESSMSGBOXES</c> would answer by aborting), the computer never
        /// restarted (<c>/NORESTART</c>), the program closed if it is still open (<c>/CLOSEAPPLICATIONS</c>, through the Restart
        /// Manager, which waits for it to end before any file is replaced: the app exits as it starts the setup, so this is what
        /// makes the setup wait), the setup's own restart of closed programs off (<c>/NORESTARTAPPLICATIONS</c>, which would start
        /// the app a second time) and <c>/RELAUNCH=1</c>, which makes the setup start OpenCAD2D when it is done.
        /// </summary>
        internal const string Arguments = "/SILENT /NORESTART /NORESTARTAPPLICATIONS /CLOSEAPPLICATIONS /RELAUNCH=1";

        /// <summary>
        /// The switch that gives the setup the language of the app, <c>/LANG=vietnamese</c>: by itself it goes by the language
        /// of Windows. The name is that of the setup's own list (<c>[Languages]</c> of tools/installer/OpenCAD2D.iss).
        /// </summary>
        /// <param name="language">The language.</param>
        internal static string LanguageSwitch(CadLanguage language)
        {
            switch (language.Tag)
            {
                case "zh-CN":
                    return "/LANG=chinesesimplified";
                case "es":
                    return "/LANG=spanish";
                case "pt-BR":
                    return "/LANG=brazilianportuguese";
                case "fr":
                    return "/LANG=french";
                case "de":
                    return "/LANG=german";
                case "ja":
                    return "/LANG=japanese";
                case "ko":
                    return "/LANG=korean";
                case "ru":
                    return "/LANG=russian";
                case "vi":
                    return "/LANG=vietnamese";
                default:
                    return "/LANG=english";
            }
        }

        /// <summary>Makes what starts the setup: the file itself, through the shell, so that a setup that asks for permission is asked for it. It speaks the language of the app.</summary>
        /// <param name="setupPath">The full path of the setup.</param>
        /// <returns>The start information.</returns>
        /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
        public static ProcessStartInfo StartInfo(string setupPath)
        {
            if (string.IsNullOrWhiteSpace(setupPath))
            {
                throw new ArgumentException("The path is empty.", nameof(setupPath));
            }

            return new ProcessStartInfo(setupPath, Arguments + " " + LanguageSwitch(CadTexts.Screen))
            {
                UseShellExecute = true,
            };
        }

        /// <summary>Starts the setup and does not wait for it.</summary>
        /// <param name="setupPath">The full path of the setup.</param>
        /// <param name="start">Starts a process; <see cref="Process.Start(ProcessStartInfo)"/> where null. A test gives its own, so that no setup is ever run.</param>
        /// <exception cref="ArgumentException">Thrown when the path is empty.</exception>
        /// <exception cref="System.ComponentModel.Win32Exception">Thrown when Windows does not start it (permission refused: error 1223; file not found: 2).</exception>
        public static void Start(string setupPath, Action<ProcessStartInfo> start = null)
        {
            ProcessStartInfo info = StartInfo(setupPath);

            if (start != null)
            {
                start(info);
                return;
            }

            Process.Start(info)?.Dispose();
        }
    }
}
