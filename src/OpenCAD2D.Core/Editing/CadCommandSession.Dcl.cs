using System;
using System.Collections.Generic;
using System.IO;
using OpenCAD2D.Dcl;
using OpenCAD2D.Lisp;

namespace OpenCAD2D
{
    /// <summary>The dialogs of AutoLISP's DCL functions: what shows them for this session.</summary>
    public sealed partial class CadCommandSession
    {
        private DclLibrary _dclLibrary;

        /// <summary>
        /// Gets or sets what shows the DCL dialogs of this session's routines: the window, or a test's script. Null, as it is
        /// until set, is a session with no window: <c>new_dialog</c> gives nil, as AutoCAD's console does.
        /// </summary>
        internal IDclHost DclHost { get; set; }

        /// <summary>Gets whether a routine of this session waits in <c>start_dialog</c>: a dialog is up, from before its window opens to after it closes.</summary>
        internal bool HasDclDialogUp => _lisp != null && _lisp.RunningDialogs > 0;

        /// <summary>Gets the DCL files this document's routines loaded, by the ids <c>load_dialog</c> gave.</summary>
        internal DclLibrary DclLibrary => _dclLibrary ?? (_dclLibrary = new DclLibrary(DclSearchFolders));

        // Where load_dialog and LispStartup look for a bare name, as findfile does for a file of code: the support folders, and
        // before them the current folder and the drawing's while LEGACYCODESEARCH is on.
        internal IEnumerable<string> DclSearchFolders()
        {
            LispInterpreter lisp = Lisp;

            if (LoadSecurity.LegacyCodeSearch)
            {
                yield return lisp.CurrentFolder?.Invoke();
                yield return lisp.DrawingFolder?.Invoke();
            }

            foreach (string folder in lisp.SupportFolders)
            {
                yield return folder;
            }
        }

        /// <summary>
        /// The file of code a name typed points at, as AutoCAD 2021 looks for one: a full path as it is; any other in the
        /// support folders, and before them the current folder and the drawing's where LEGACYCODESEARCH is on
        /// (<see cref="DclSearchFolders"/>). Null where no folder of those has it, however near it lies.
        /// </summary>
        /// <param name="name">The name with its extension.</param>
        internal string FindCodeFile(string name)
        {
            try
            {
                if (Path.IsPathRooted(name))
                {
                    return name;
                }

                foreach (string folder in DclSearchFolders())
                {
                    if (string.IsNullOrEmpty(folder))
                    {
                        continue;
                    }

                    string candidate = Path.Combine(folder, name);

                    if (
                        CadShareProbe.Shared.Answers(candidate)
                        && (File.Exists(candidate) || Directory.Exists(candidate))
                    )
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException)
            {
                return null;
            }

            return null;
        }
    }
}
