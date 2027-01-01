using System;
using System.Collections.Generic;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// Files dropped on the window, as AutoCAD 2021 takes them: a drawing is inserted as a block (opened where dropped on the
    /// DRAWINGS list), an AutoLISP,
    /// compiled or script file runs the line a drafter would type, and any other file gets a box that says no program is
    /// associated with it.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private static readonly string[] LoadedByDrop = { ".lsp", ".fas", ".vlx" };

        /// <summary>
        /// Gets or sets how the window shows a message with OK alone, under a title, when a file is dropped that nothing can
        /// take: the title is <c>Drag and Drop</c> and the text <c>No association..D:\x\notes.txt</c> (two dots, as AutoCAD
        /// writes it). Null where no window does, when the file is passed over.
        /// </summary>
        public Action<string, string> ShowDropMessage { get; set; }

        /// <summary>
        /// Takes the files dropped on the window, each in the order given. A drawing dropped on the DRAWINGS list opens. One
        /// dropped on the drawing area, where a drawing is open, is inserted as a block as AutoCAD 2021 inserts it: the typed
        /// <c>_-INSERT</c> with the path in quotes, the Units line, and then the insertion point, the scale and the rotation
        /// asked as ever (Esc cancels). AutoCAD inserts one drawing at a time, so with several dropped the first is inserted
        /// and the others are passed over without a word, as a drop is while a command waits. With no drawing open the
        /// drawing opens, as AutoCAD opens it then. A <c>.lsp</c>,
        /// <c>.fas</c> or <c>.vlx</c> runs <c>(LOAD "D:/x/tools.lsp")</c> as if typed at the command
        /// line of the drawing shown, so that the echo, the SECURELOAD question and the <c>; error:</c> line are those of a typed
        /// load; a folder with a <c>requirements.txt</c> (a Python tool) or a <c>.csproj</c> (a C# plugin), a <c>.dll</c> and a
        /// <c>.csproj</c> are loaded as the Load button of Load/Unload Applications loads them (<see cref="LoadApplication"/>: a
        /// plugin outside the trusted folders is asked about; no typed line, a tool writes <c>Tools loaded: C1, DOT.</c>, or the
        /// error), and a <c>.py</c> is refused with the line that says how to make it a tool; a <c>.scr</c> runs SCRIPT and answers its prompt with the path in quotes; a <c>.arx</c>, <c>.dbx</c> or
        /// <c>.dvb</c> is refused as APPLOAD refuses it; any other file, a <c>.ghplugin</c> too, gets the Drag and Drop box (see
        /// <see cref="ShowDropMessage"/>). While a command or a routine waits, and with no drawing open, those files are
        /// passed over without a word, as AutoCAD passes them over.
        /// </summary>
        /// <param name="files">The full paths, in the order of the drop.</param>
        /// <param name="onDrawingList">Whether the drop fell on the DRAWINGS list (or the title bar), where a drawing opens;
        /// false for the drawing area and the rest of the window.</param>
        internal void DropFiles(IReadOnlyList<string> files, bool onDrawingList = false)
        {
            // Decided before the first file, so that a drawing opened by this drop is not the one the next is inserted in.
            bool insert = !onDrawingList && _current != null;

            foreach (string file in files)
            {
                if (string.IsNullOrWhiteSpace(file))
                {
                    continue;
                }

                string full;

                try
                {
                    full = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(file));
                }
                catch (Exception ex)
                    when (ex is ArgumentException || ex is NotSupportedException || ex is System.IO.PathTooLongException
                    )
                {
                    ShowDropMessage?.Invoke(
                        CadTexts.Get("ui.main.drag-and-drop"),
                        CadTexts.Format("ui.main.no-association", file)
                    );
                    continue;
                }

                // Dropped from a share that no longer answers: said, not looked for.
                string silent = CadShareProbe.Shared.Silence(full);

                if (silent != null)
                {
                    Say(CadTexts.Line("ui.main.was-not-opened", System.IO.Path.GetFileName(full), silent));
                    continue;
                }

                bool waiting = _current != null && (_current.Session.IsRunning || _current.Session.IsLispWaiting);

                if (System.IO.Directory.Exists(CadSettingsFile.LongDirectoryIfNeeded(full)))
                {
                    if (_current != null && !waiting)
                    {
                        if (AppLoadViewModel.IsToolFolder(full))
                        {
                            LoadApplication(full);
                        }
                        else
                        {
                            ShowDropMessage?.Invoke(
                                CadTexts.Get("ui.main.drag-and-drop"),
                                CadTexts.Format("ui.main.no-association", full)
                            );
                        }
                    }

                    continue;
                }

                if (CadDrawingFile.IsDrawingName(full))
                {
                    if (!insert)
                    {
                        Open(full);
                    }
                    else if (!waiting)
                    {
                        // The typed line of AutoCAD's echo (rows 13 and 14 of the measurements): -INSERT, then its name in quotes.
                        Execute("_-INSERT");
                        Execute("\"" + full + "\"");
                    }
                }
                else if (_current != null && !waiting)
                {
                    DropFile(full);
                }
            }
        }

        // One file that is not a drawing, dropped with the command prompt showing.
        private void DropFile(string full)
        {
            string extension = System.IO.Path.GetExtension(full).ToLowerInvariant();

            if (Array.IndexOf(LoadedByDrop, extension) >= 0)
            {
                // The typed line of AutoCAD's echo: LOAD in capitals, the path in quotes with forward slashes.
                // not translated: AutoLISP
                Execute("(LOAD \"" + full.Replace('\\', '/') + "\")");
            }
            else if (
                extension == ".py"
                || extension == ".dll"
                || extension == ".csproj"
                || PythonToolFolder.Resolve(full) != null
            )
            {
                // Loaded as the Load button of APPLOAD loads it, its security question with it: no typed line, the tools write
                // their own; a lone .py is refused with its line.
                LoadApplication(full);
            }
            else if (extension == ".scr")
            {
                // The file is given by the drop, so SCRIPT must not open the Select Script File dialog to ask for it: a
                // program-fed session answers on the command line, as a Remote client's SCRIPT does.
                _current.Session.FeedForProgram(() =>
                {
                    Execute("_SCRIPT");
                    Execute("\"" + full + "\"");
                    return true;
                });
            }
            else if (Array.IndexOf(RefusedApplicationTypes, extension) >= 0)
            {
                LoadApplication(full);
            }
            else
            {
                ShowDropMessage?.Invoke(
                    CadTexts.Get("ui.main.drag-and-drop"),
                    CadTexts.Format("ui.main.no-association", full)
                );
            }
        }
    }
}
