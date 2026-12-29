using System;
using Forms = System.Windows.Forms;

namespace OpenCAD2D.Windows
{
    // The file dialog of a tool is Windows' own, as getfiled's: its flags are the ones getfiled reads (4 any extension,
    // 16 the default is a folder, 32 no question before writing over), with 2048 folders and 4096 several files besides.
    internal sealed class FileQuestion
    {
        private const int AllowFoldersOnly = 2048;
        private const int AllowMultiple = 4096;

        private readonly string _title;
        private readonly string _defaultName;
        private readonly string _extension;
        private readonly int _flags;

        internal FileQuestion(string title, string defaultName, string extension, int flags)
        {
            _title = title ?? string.Empty;
            _defaultName = defaultName ?? string.Empty;
            _extension = extension ?? string.Empty;
            _flags = flags;
        }

        // The files chosen by the last Show: none before it, and none after Cancel.
        internal string[] Chosen { get; private set; } = Array.Empty<string>();

        internal bool Show(bool save)
        {
            var request = new CadGetFileRequest(_title, _defaultName, _extension, save ? _flags | 1 : _flags & ~1)
            {
                AllowsMultiple = !save && (_flags & AllowMultiple) != 0,
                FoldersOnly = !save && (_flags & AllowFoldersOnly) != 0,
            };
            Chosen = Array.Empty<string>();
            return AppDialog.Ask(
                document => document.Session.Ask("GETFILED", document.Session.Document, request),
                asked =>
                {
                    if (string.IsNullOrEmpty(asked.Answer))
                    {
                        return false;
                    }

                    Chosen = asked.Answer.Split('|');
                    return true;
                }
            );
        }
    }

    /// <summary>
    /// The dialog that asks for files to open, as a tool shows it: <c>new OpenFileDialog("Open a list", folder, "txt;csv",
    /// "ListDialog", OpenFileDialog.OpenFileDialogFlags.AllowMultiple)</c>, shown, and where it was closed with OK read
    /// <see cref="GetFilenames"/>. It opens nothing itself.
    /// </summary>
    public sealed partial class OpenFileDialog
    {
        private readonly FileQuestion _question;

        /// <summary>Makes the dialog.</summary>
        /// <param name="title">Its title.</param>
        /// <param name="defaultName">The file or folder it starts at.</param>
        /// <param name="extension">The extensions offered, without dots, parted by semicolons; empty or "*" for any.</param>
        /// <param name="dialogName">A name of the dialog; OpenCAD2D keeps nothing by it.</param>
        /// <param name="flags">What it offers.</param>
        public OpenFileDialog(
            string title,
            string defaultName,
            string extension,
            string dialogName,
            OpenFileDialogFlags flags
        ) => _question = new FileQuestion(title, defaultName, extension, (int)flags);

        /// <summary>Gets the file chosen, the first where there are several; empty before OK.</summary>
        public string Filename => _question.Chosen.Length == 0 ? string.Empty : _question.Chosen[0];

        /// <summary>Gives the files chosen; none before OK.</summary>
        /// <returns>Their paths.</returns>
        public string[] GetFilenames() => (string[])_question.Chosen.Clone();

        /// <summary>Shows the dialog over the app's window and waits until it is closed.</summary>
        /// <returns>OK or Cancel.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
        public Forms.DialogResult ShowDialog() => AppDialog.Result(_question.Show(false));

        /// <summary>Shows the dialog, as <see cref="ShowDialog"/>.</summary>
        /// <returns>True for OK.</returns>
        public bool? ShowModal() => _question.Show(false);
    }

    /// <summary>
    /// The dialog that asks for the file to write, as a tool shows it: shown, and where it was closed with OK read
    /// <see cref="Filename"/>. It asks before a file is written over, and writes nothing itself.
    /// </summary>
    public sealed partial class SaveFileDialog
    {
        private readonly FileQuestion _question;

        /// <summary>Makes the dialog.</summary>
        /// <param name="title">Its title.</param>
        /// <param name="defaultName">The file or folder it starts at.</param>
        /// <param name="extension">The extensions offered, without dots, parted by semicolons; empty or "*" for any.</param>
        /// <param name="dialogName">A name of the dialog; OpenCAD2D keeps nothing by it.</param>
        /// <param name="flags">What it offers.</param>
        public SaveFileDialog(
            string title,
            string defaultName,
            string extension,
            string dialogName,
            SaveFileDialogFlags flags
        ) => _question = new FileQuestion(title, defaultName, extension, (int)flags);

        /// <summary>Gets the file chosen; empty before OK.</summary>
        public string Filename => _question.Chosen.Length == 0 ? string.Empty : _question.Chosen[0];

        /// <summary>Shows the dialog over the app's window and waits until it is closed.</summary>
        /// <returns>OK or Cancel.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
        public Forms.DialogResult ShowDialog() => AppDialog.Result(_question.Show(true));

        /// <summary>Shows the dialog, as <see cref="ShowDialog"/>.</summary>
        /// <returns>True for OK.</returns>
        public bool? ShowModal() => _question.Show(true);
    }
}
