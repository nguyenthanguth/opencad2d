using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Shared folder picker for WPF controls: uses <c>OpenFolderDialog</c> on .NET 8 and later, and a
    /// <see cref="SaveFileDialog"/> folder fallback on .NET Framework where WPF has no folder dialog.
    /// </summary>
    internal static class CadFolderDialog
    {
        /// <summary>Shows a folder picker over <paramref name="owner"/> and returns the chosen folder, or null when cancelled.</summary>
        /// <param name="owner">The owner window; null for none.</param>
        /// <param name="title">The dialog title.</param>
        /// <param name="initialFolder">The folder to start in when it exists; null or empty for the dialog's own.</param>
        /// <param name="fallbackFileName">Placeholder name shown in the .NET Framework <see cref="SaveFileDialog"/> fallback.</param>
        /// <returns>The chosen folder path, or null when cancelled.</returns>
        internal static string Pick(
            Window owner,
            string title,
            string initialFolder = null,
            string fallbackFileName = null
        )
        {
            string start = ExistingFolder(initialFolder);
#if NET8_0_OR_GREATER
            var dialog = new OpenFolderDialog { Title = CadUiLanguage.Show(title) };

            if (start != null)
            {
                dialog.InitialDirectory = start;
            }

            return dialog.ShowDialog(owner) == true ? dialog.FolderName : null;
#else
            var dialog = new SaveFileDialog
            {
                Title = CadUiLanguage.Show(title),
                FileName = CadUiLanguage.Show(fallbackFileName ?? CadTexts.Get("ui.folder-dialog.use-this-folder")),
                Filter = "Folders|*.folder",
                OverwritePrompt = false,
            };

            if (start != null)
            {
                dialog.InitialDirectory = start;
            }

            return dialog.ShowDialog(owner) == true ? Path.GetDirectoryName(dialog.FileName) : null;
#endif
        }

        /// <summary>Returns <paramref name="folder"/> when it is a valid path to an existing directory; otherwise null.</summary>
        internal static string ExistingFolder(string folder)
        {
            try
            {
                return
                    !string.IsNullOrWhiteSpace(folder)
                    && CadShareProbe.Shared.Answers(folder)
                    && Directory.Exists(folder)
                    ? folder
                    : null;
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return null;
            }
        }
    }
}
