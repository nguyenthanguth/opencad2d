using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The file dialog of AutoLISP's <c>getfiled</c>: an open dialog, or a save dialog where the request is for a new file, with
    /// the extensions the routine named as its filter and the starting name or folder it gave.
    /// </summary>
    internal static class CadGetFileDialog
    {
        /// <summary>
        /// Shows the dialog: Save where flag 1 is set (asking before it overwrites a file unless flag 32 is), Open otherwise.
        /// </summary>
        /// <param name="owner">The window the dialog belongs to.</param>
        /// <param name="request">What <c>getfiled</c> asked.</param>
        /// <returns>The path chosen; null when the user cancelled.</returns>
        internal static string Show(Window owner, CadGetFileRequest request)
        {
            bool save = (request.Flags & 1) != 0;

            if (request.FoldersOnly)
            {
                StartOf(request, out string start, out _);
                return CadFolderDialog.Pick(owner, request.Title, start);
            }

            FileDialog dialog = save
                ? new SaveFileDialog { OverwritePrompt = (request.Flags & 32) == 0 }
                : (FileDialog)new OpenFileDialog { CheckFileExists = true };

            if (dialog is OpenFileDialog open)
            {
                open.Multiselect = request.AllowsMultiple;
            }

            dialog.Title = CadUiLanguage.Show(request.Title);
            dialog.Filter = FilterOf(request);
            StartOf(request, out string folder, out string name);
            dialog.FileName = name;

            if (folder.Length > 0)
            {
                dialog.InitialDirectory = folder;
            }

            string first = ExtensionsOf(request).FirstOrDefault();

            if (save && first != null)
            {
                dialog.DefaultExt = first;
            }

            // Several files are answered parted by |, which no file name holds.
            return dialog.ShowDialog(owner) != true ? null
                : request.AllowsMultiple ? string.Join("|", dialog.FileNames)
                : dialog.FileName;
        }

        /// <summary>
        /// The filter of the dialog: the extensions the routine gave as one entry (<c>dwg;dxf</c> gives
        /// <c>*.dwg;*.dxf</c>), and <c>All files (*.*)</c> after it, or alone where the routine gave none or asked for any
        /// extension with flag 4.
        /// </summary>
        /// <param name="request">What <c>getfiled</c> asked.</param>
        /// <returns>The filter, in the form the Windows dialogs take.</returns>
        internal static string FilterOf(CadGetFileRequest request)
        {
            List<string> extensions = ExtensionsOf(request);
            string all = CadUiLanguage.Show(CadTexts.Get("ui.get-file.all-files"));

            if (extensions.Count == 0)
            {
                return all;
            }

            string patterns = string.Join(";", extensions.Select(e => "*." + e));
            // Each part is shown on its own: what is joined of two has no source.
            string entry = CadUiLanguage.Show(
                CadTexts.Format("ui.get-file.files", string.Join(", ", extensions), patterns, patterns)
            );
            return (request.Flags & 4) != 0 ? entry + "|" + all : entry;
        }

        /// <summary>
        /// Where the dialog starts: with flag 16 the default is a folder, and so is a default that names a folder that exists;
        /// else the folder of the default and its file name.
        /// </summary>
        /// <param name="request">What <c>getfiled</c> asked.</param>
        /// <param name="folder">The folder to start in; empty for the dialog's own.</param>
        /// <param name="name">The file name to offer; empty for none.</param>
        internal static void StartOf(CadGetFileRequest request, out string folder, out string name)
        {
            folder = string.Empty;
            name = string.Empty;
            string given = request.DefaultName;

            if (string.IsNullOrWhiteSpace(given))
            {
                return;
            }

            try
            {
                // On a share that does not answer the dialog starts in its own folder, the name alone offered.
                if (!CadShareProbe.Shared.Answers(given))
                {
                    name = (request.Flags & 16) != 0 ? string.Empty : Path.GetFileName(given);
                    return;
                }

                if ((request.Flags & 16) != 0 || Directory.Exists(given))
                {
                    folder = Directory.Exists(given) ? given : string.Empty;
                    return;
                }

                string directory = Path.GetDirectoryName(given);
                folder = !string.IsNullOrEmpty(directory) && Directory.Exists(directory) ? directory : string.Empty;
                name = Path.GetFileName(given);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                folder = string.Empty;
                name = string.Empty;
            }
        }

        /// <summary>Returns <see cref="Path.GetDirectoryName(string)"/> when it exists on disk, or null when <paramref name="path"/> is empty, invalid, or does not exist.</summary>
        internal static string SafeExistingDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            try
            {
                string folder = Path.GetDirectoryName(path);
                return !string.IsNullOrEmpty(folder) && CadShareProbe.Shared.Answers(folder) && Directory.Exists(folder)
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

        /// <summary>
        /// Sets <see cref="FileDialog.FileName"/> (and optionally <c>InitialDirectory</c>) from a
        /// user-typed path without throwing on invalid path characters or overly long paths on .NET Framework 4.8.
        /// </summary>
        internal static void ApplyInitialPath(FileDialog dialog, string path, bool setDirectory = false)
        {
            if (dialog == null)
            {
                return;
            }

            dialog.FileName = CadTrueTypeFonts.SafeFileName(path) ?? string.Empty;

            if (setDirectory)
            {
                string folder = SafeExistingDirectory(path);

                if (!string.IsNullOrEmpty(folder))
                {
                    dialog.InitialDirectory = folder;
                }
            }
        }

        /// <summary>
        /// The extensions named, without dots or stars, in the order given, none twice. They part at <c>;</c>, as AutoCAD's list does, and at
        /// <c>|</c>, which the dialog's own filter would take for its separator and refuse.
        /// </summary>
        private static List<string> ExtensionsOf(CadGetFileRequest request)
        {
            var found = new List<string>();

            foreach (string part in (request.Extension ?? string.Empty).Split(';', '|'))
            {
                string extension = part.Trim().TrimStart('*').TrimStart('.');

                if (extension.Length > 0 && !found.Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    found.Add(extension);
                }
            }

            return found;
        }
    }
}
