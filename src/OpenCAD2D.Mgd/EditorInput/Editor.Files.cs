using System;
using System.IO;
using System.Linq;
using Path = System.IO.Path;

namespace OpenCAD2D.EditorInput
{
    // The names of files: the window's own dialog, else the command line's question, as AutoCAD 2021 asks it with FILEDIA 0.
    public sealed partial class Editor
    {
        /// <summary>Asks for the name of a file to read.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptFileNameResult GetFileNameForOpen(string message) =>
            GetFileNameForOpen(new PromptOpenFileOptions(message));

        /// <summary>
        /// Asks for the name of a file to read. The file need not exist; the first kind's extension is added to a name
        /// with none.
        /// </summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer: Cancel for Esc and for "~", which asks for the dialog where there is none.</returns>
        /// <exception cref="ArgumentException">Thrown when the filter is badly made.</exception>
        public PromptFileNameResult GetFileNameForOpen(PromptOpenFileOptions options) =>
            AskFile(options, false, options.TransferRemoteFiles);

        /// <summary>Asks for the name of a file to write.</summary>
        /// <param name="message">The words asked.</param>
        /// <returns>The answer.</returns>
        public PromptFileNameResult GetFileNameForSave(string message) =>
            GetFileNameForSave(new PromptSaveFileOptions(message));

        /// <summary>Asks for the name of a file to write, and before a file is written over.</summary>
        /// <param name="options">The question.</param>
        /// <returns>The answer.</returns>
        /// <exception cref="ArgumentException">Thrown when the filter is badly made.</exception>
        public PromptFileNameResult GetFileNameForSave(PromptSaveFileOptions options) => AskFile(options, true, true);

        // The extensions of the filter's kinds, "Text (*.txt)|*.txt|Any|*.*", without their dots.
        private static string[] Extensions(string filter)
        {
            if (string.IsNullOrEmpty(filter))
            {
                return Array.Empty<string>();
            }

            string[] parts = filter.Split('|');

            if (parts.Length % 2 != 0 || parts.Any(p => p.Length == 0))
            {
                throw new ArgumentException("Bad filter string");
            }

            return parts
                .Where((_, i) => i % 2 == 1)
                .SelectMany(p => p.Split(';'))
                .Select(p => p.Substring(p.LastIndexOf('.') + 1))
                .ToArray();
        }

        private PromptFileNameResult AskFile(PromptFileOptions options, bool save, bool remote)
        {
            string[] extensions = Extensions(options.Filter);
            string added = extensions.Length > 0 && extensions[0].IndexOf('*') < 0 ? "." + extensions[0] : null;
            string fallback = string.IsNullOrEmpty(options.InitialFileName) ? null : options.InitialFileName;

            if (fallback != null && !string.IsNullOrEmpty(options.InitialDirectory))
            {
                fallback = Path.Combine(options.InitialDirectory, fallback);
            }

            string message = (options.Message ?? string.Empty).Replace("\r\n", "\n");

            if (!options.PreferCommandLine && Document.OnOwner(() => Session.FileDialogs))
            {
                var request = new CadGetFileRequest(
                    options.DialogCaption ?? string.Empty,
                    fallback ?? options.InitialDirectory ?? string.Empty,
                    string.Join(";", extensions.Where(e => e.IndexOf('*') < 0)),
                    save ? 1
                        : string.IsNullOrEmpty(options.InitialFileName) && fallback == null ? 16
                        : 0
                );
                CadUiRequestEventArgs asked = Document.OnOwner(() =>
                    Session.Ask("GETFILED", Session.Document, request)
                );

                if (asked.Handled)
                {
                    return string.IsNullOrEmpty(asked.Answer)
                        ? new PromptFileNameResult(PromptStatus.Cancel, null)
                        : new PromptFileNameResult(PromptStatus.OK, asked.Answer);
                }
            }

            // The lines before the last of the message are written once.
            int end = message.LastIndexOf('\n');

            if (end > 0)
            {
                string before = message.Substring(0, end);
                Document.OnOwner(() => Session.Write(before));
            }

            message = message.Substring(end + 1);
            string text = fallback == null ? message.TrimEnd(' ', ':') : message + " <" + fallback + ">";

            while (true)
            {
                CadInput input = Ask(CadPrompt.ForString(text).AllowingSpaces().TakingTextLiterally());

                if (input.IsEscape)
                {
                    return new PromptFileNameResult(PromptStatus.Cancel, null);
                }

                string name = input.Kind == CadInputKind.Text ? input.Text : null;

                if (string.IsNullOrEmpty(name))
                {
                    if (fallback == null)
                    {
                        Document.OnOwner(() => Session.Write("Filename cannot be blank"));
                        continue;
                    }

                    name = fallback;
                }

                if (name == "~")
                {
                    return new PromptFileNameResult(PromptStatus.Cancel, name);
                }

                if (name.Contains("://", StringComparison.Ordinal))
                {
                    // AutoCAD 2021 downloads it; nothing is fetched here.
                    string refused =
                        options.AllowUrls && remote
                            ? "Remote files are not transferred: give a file of this computer."
                            : "Invalid file name.";
                    Document.OnOwner(() => Session.Write(refused));
                    continue;
                }

                if (extensions.Length > 0)
                {
                    if (added != null && !Path.HasExtension(name))
                    {
                        name += added;
                    }

                    name = name.Replace('/', '\\');
                }

                if (save && Path.IsPathRooted(name) && File.Exists(name) && !Replaces(name))
                {
                    return new PromptFileNameResult(PromptStatus.Cancel, name);
                }

                return new PromptFileNameResult(PromptStatus.OK, name);
            }
        }

        private bool Replaces(string name)
        {
            CadInput input = Ask(
                CadPrompt
                    .ForKeyword(name + " already exists, do you want to replace it?", new[] { "Yes", "No" }, "N")
                    .WithoutOr()
            );
            return !input.IsEscape && input.Kind == CadInputKind.Keyword && input.Text == "Yes";
        }
    }
}
