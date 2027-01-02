using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper;

namespace OpenCAD2D
{
    /// <summary>
    /// PUBLISH and -PUBLISH, as AutoCAD 2021's. PUBLISH hands the window the list of the drawing open (its Model and layouts, each
    /// as the drawing's name and the space's joined by a hyphen) for the Publish dialog, which lists, adds, removes and moves
    /// sheets, sets their page setups, loads and saves the list as a .dsd file and publishes it. -PUBLISH asks "Enter name of
    /// sheet list &lt;&gt;:" (remembering the last sheet list found in the session), repeats on a missing file with "Could not
    /// locate sheet list file.", and has the window publish the list the file holds, with no dialog; the words are those of
    /// AutoCAD's own. With no window to show the dialog, or CMDDIA 0, PUBLISH asks -PUBLISH's question. The window's writers
    /// plot the sheets: the request is <c>PUBLISH</c> for the dialog and <c>-PUBLISH</c> for a list to publish at once, its
    /// payload the <see cref="CadPublishList"/>.
    /// </summary>
    internal static partial class CadCommands
    {
        internal static readonly string NoPlottableSheets = CadTexts.Get(
            "cmd.publish.there-were-no-plottable-sheets-in"
        );

        private static readonly ConditionalWeakTable<CadCommandSession, string> LastSheetList =
            new ConditionalWeakTable<CadCommandSession, string>();

        internal static void AddPublishTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("PUBLISH", PublishDialog));
            registry.Add(new CadCommand("-PUBLISH", PublishTyped));
        }

        /// <summary>The list a publish starts from: empty, given the session's plot stamp where it is on and the PDFSHX text.</summary>
        private static CadPublishList NewPublishList(CadCommandContext c) => NewPublishList(c.Session, c.Document);

        internal static CadPublishList NewPublishList(CadCommandSession session, CadDocument document)
        {
            var list = new CadPublishList(document) { Session = session };
            WithOutputOptions(session, list);
            return list;
        }

        /// <summary>
        /// The sheets the Publish dialog opens on: those of the drawing, and with PUBLISHALLSHEETS 1, as AutoCAD starts, those of
        /// every other open drawing after them.
        /// </summary>
        internal static void AddPublishSheets(CadCommandSession session, CadPublishList list)
        {
            list.AddCurrentDrawing();

            if (Kept(session, "publishallsheets", 1.0) != 0.0)
            {
                foreach (CadDocument open in session.Documents)
                {
                    list.AddOpenDrawing(open);
                }
            }
        }

        private static void WithOutputOptions(CadCommandSession session, CadPublishList list)
        {
            list.PlotStamp = session.PlotStamp.On ? session.PlotStamp.Clone() : null;
            list.PdfShx = Kept(session, "pdfshx", 0.0) != 0.0;
            list.PlotTransparencyOverride = (int)Kept(session, PlotTransparencyOverrideKey, 1.0);
        }

        /// <summary>
        /// PUBLISH: the window's Publish dialog over the sheets of the drawing open. With no window, or CMDDIA 0, the question
        /// of -PUBLISH.
        /// </summary>
        private static IEnumerable<CadPrompt> PublishDialog(CadCommandContext c)
        {
            CadPublishList list = NewPublishList(c);
            AddPublishSheets(c.Session, list);

            if (Kept(c.Session, "cmddia", 1.0) != 0.0 && c.Session.Request("PUBLISH", c.Document, list))
            {
                yield break;
            }

            foreach (CadPrompt prompt in PublishTyped(c))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// -PUBLISH: "Enter name of sheet list &lt;&gt;:" (offering the last .dsd file opened in the session once one has been
        /// located, accepting paths with spaces and defaulting to .dsd); a missing file or empty answer on &lt;&gt; says
        /// "Could not locate sheet list file." and repeats the prompt. Once found, the file is read and its sheets handed to
        /// the window to publish; a list with no plottable sheet says "There were no plottable sheets in the current operation."
        /// </summary>
        private static IEnumerable<CadPrompt> PublishTyped(CadCommandContext c)
        {
            string offered = LastSheetList.TryGetValue(c.Session, out string kept) ? kept : null;
            string file;

            while (true)
            {
                yield return CadPrompt
                    .ForString(CadTexts.Get("cmd.publish.enter-name-of-sheet-list"), offered)
                    .ShowingEmptyDefault()
                    .AllowingSpaces();
                string typed =
                    c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0
                        ? c.Input.Text.Trim().Trim('"')
                        : offered ?? string.Empty;

                file = ResolveSheetListFile(c, typed);

                if (file != null)
                {
                    LastSheetList.Remove(c.Session);
                    LastSheetList.Add(c.Session, file);
                    break;
                }

                c.Write(CadTexts.Get("cmd.publish.could-not-locate-sheet-list-file"));
            }

            CadPublishList list = NewPublishList(c);

            try
            {
                foreach (string note in list.Load(file, false))
                {
                    c.Write(note);
                }
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is FormatException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                GeometryHelperLog.Warn("CadCommands: the sheet list " + file + " could not be read.", exception);
                c.Write(CadTexts.Get("cmd.publish.error-reading-list-file"));
                yield break;
            }

            if (!list.Sheets.Any(s => s.IsLoaded))
            {
                c.Write(NoPlottableSheets);
                yield break;
            }

            if (!c.Session.Request("-PUBLISH", c.Document, list))
            {
                c.Write(CadTexts.Get("cmd.publish.publishing-needs-the-windows-writers-nothing"));
            }
        }

        /// <summary>
        /// Resolves a sheet list path typed at <c>-PUBLISH</c>: exact or with default <c>.dsd</c> extension, as given or
        /// relative to the drawing's folder (or My Documents for an unsaved drawing); null where no file is found.
        /// </summary>
        private static string ResolveSheetListFile(CadCommandContext c, string typed)
        {
            if (!IsUsablePathText(typed))
            {
                return null;
            }

            string folder = c.Document.HasFile
                ? Path.GetDirectoryName(c.Document.FileName)
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string withExt = WithDefaultExtension(typed, ".dsd", ".dsd");

            foreach (string candidate in withExt == typed ? new[] { typed } : new[] { typed, withExt })
            {
                try
                {
                    if (FileThere(c, candidate))
                    {
                        return Path.GetFullPath(candidate);
                    }

                    if (!Path.IsPathRooted(candidate) && !string.IsNullOrEmpty(folder))
                    {
                        string inFolder = Path.Combine(folder, candidate);

                        if (FileThere(c, inFolder))
                        {
                            return Path.GetFullPath(inFolder);
                        }
                    }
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

            return null;
        }
    }
}
