using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The Rename, Delete, Load and Save of MLSTYLE typed: the buttons of AutoCAD 2021's Multiline Style dialog as questions,
    /// which the dialog's rules hold to: STANDARD is neither renamed nor deleted, nor is the current style or one a multiline
    /// is drawn by deleted; Load and Save read and write a file of styles as acad.mln is written.
    /// </summary>
    internal static partial class CadCommands
    {
        private const string MlineStyleFile = "acad.mln";

        /// <summary>Rename: a style of the drawing, then its new name.</summary>
        private static IEnumerable<CadPrompt> RenameMlineStyle(CadCommandContext c)
        {
            yield return CadPrompt.ForString(
                CadTexts.Get("cmd.mline-style-files.enter-name-of-the-style-to"),
                CurrentMlineStyleName(c.Database)
            );
            DxfMlineStyle style = TypedMlineStyle(c, CurrentMlineStyleName(c.Database));

            if (style == null)
            {
                yield break;
            }

            if (string.Equals(style.Name, "STANDARD", StringComparison.OrdinalIgnoreCase))
            {
                c.Write(CadTexts.Get("cmd.mline-style-files.the-standard-multiline-style-cannot-be"));
                yield break;
            }

            yield return CadPrompt.ForString(CadTexts.Format("cmd.mline-style-files.enter-new-name-for", style.Name));
            string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

            if (name.Length == 0)
            {
                yield break;
            }

            string refusal = string.Equals(name, style.Name, StringComparison.OrdinalIgnoreCase)
                ? null
                : MlineStyleNameRefusal(c.Database, name);

            if (refusal != null)
            {
                c.Write(refusal);
                yield break;
            }

            string old = c.Database.MLStyleDictionary.NameAt(style);
            c.Apply(
                WithStandardMlineStyleRecord(
                    c.Database,
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Multiline styles", old, name) // not translated: the name of an edit, read by programs
                    {
                        DrawsNothing = !MlineNames(c.Database, name),
                    }
                ),
                s =>
                {
                    EnsureStandardMlineStyle(s.Database);
                    s.Database.RenameMlineStyle(old, name);
                }
            );
        }

        /// <summary>Delete: a style of the drawing that is not STANDARD, current or drawn by a multiline.</summary>
        private static IEnumerable<CadPrompt> DeleteMlineStyle(CadCommandContext c)
        {
            yield return CadPrompt.ForString(CadTexts.Get("cmd.mline-style-files.enter-name-of-the-style-to-2"));
            DxfMlineStyle style = TypedMlineStyle(c, null);

            if (style == null)
            {
                yield break;
            }

            if (
                string.Equals(style.Name, "STANDARD", StringComparison.OrdinalIgnoreCase)
                || string.Equals(style.Name, CurrentMlineStyleName(c.Database), StringComparison.OrdinalIgnoreCase)
                || MlineStyleInUse(c.Database, style)
            )
            {
                c.Write(CadTexts.Format("cmd.mline-style-files.the-multiline-style-cannot-be-deleted", style.Name));
                yield break;
            }

            string name = c.Database.MLStyleDictionary.NameAt(style);
            c.Apply(
                WithStandardMlineStyleRecord(
                    c.Database,
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Multiline styles", name, null) // not translated: the name of an edit, read by programs
                    {
                        DrawsNothing = true,
                    }
                ),
                s =>
                {
                    EnsureStandardMlineStyle(s.Database);
                    s.Database.MLStyleDictionary.Remove(name);
                }
            );
        }

        /// <summary>Load: a file of styles, then a style of it (? lists them), added to the drawing.</summary>
        private static IEnumerable<CadPrompt> LoadMlineStyle(CadCommandContext c)
        {
            yield return CadPrompt.ForString(
                CadTexts.Get("cmd.mline-style-files.enter-name-of-multiline-style-file"),
                MlineStyleFile
            );
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            string file = typed.Length == 0 ? MlineStyleFile : typed;

            if (!IsUsablePathText(file))
            {
                c.Write(CadTexts.Format("cmd.mline-style-files.cannot-find-multiline-style-file", file));
                yield break;
            }

            string path = MlineStyleFileFor(c, WithDefaultExtension(file, ".mln", ".mln"));

            if (!FileThere(c, path))
            {
                c.Write(CadTexts.Format("cmd.mline-style-files.cannot-find-multiline-style-file", file));
                yield break;
            }

            List<string> names;

            try
            {
                names = MlineStyleNamesIn(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                c.Write(CadTexts.Format("cmd.mline-style-files.cannot-read-multiline-style-file", path, e.Message));
                yield break;
            }

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Prompt("cmd.mline-style-files.enter-name-of-style-to-load", "[?]", null)
                );
                string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                if (name.Length == 0)
                {
                    yield break;
                }

                if (name == "?")
                {
                    c.Write(CadTexts.Format("cmd.mline-style-files.multiline-styles-in", Path.GetFileName(path)));

                    foreach (string each in names)
                    {
                        c.Write("  " + each);
                    }

                    continue;
                }

                if (!names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                {
                    c.Write(
                        CadTexts.Format(
                            "cmd.mline-style-files.cannot-find-multiline-style-in",
                            name,
                            Path.GetFileName(path)
                        )
                    );
                    yield break;
                }

                if (FindOrApartMlineStyle(c.Database, name) != null)
                {
                    c.Write(
                        CadTexts.Format("cmd.mline-style-files.multiline-style-already-exists", name.ToUpperInvariant())
                    );
                    yield break;
                }

                // Validate on a scratch database before c.Apply so missing linetypes or R12 refusal never triggers TakeBack()
                // on earlier edits made in the same MLSTYLE session.
                string loadRefusal = ValidateMlineStyleLoad(c.Database, name, path);

                if (loadRefusal != null)
                {
                    c.Write(loadRefusal);
                    yield break;
                }

                CadEditResult loaded = c.Apply(
                    WithStandardMlineStyleRecord(
                        c.Database,
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Multiline styles", null, name) // not translated: the name of an edit, read by programs
                        {
                            DrawsNothing = !MlineNames(c.Database, name),
                        }
                    ),
                    s =>
                    {
                        EnsureStandardMlineStyle(s.Database);
                        s.Database.LoadMlineStyleFile(name, path);
                    }
                );

                if (!loaded.Succeeded && loaded.Message != null)
                {
                    c.Write(loaded.Message.Split('\r', '\n')[0]);
                }

                yield break;
            }
        }

        /// <summary>Validates that adding or modifying a multiline style with <paramref name="settings"/> will succeed on <paramref name="database"/> before entering <c>c.Apply</c>.</summary>
        private static string ValidateMlineStyleSettings(DxfDatabase database, DxfMlineStyleSettings settings)
        {
            if (string.CompareOrdinal(database.Version, "AC1012") < 0)
            {
                return CadTexts.Get("cmd.mline-style-files.multiline-styles-are-not-supported-in");
            }

            if (
                settings == null
                || settings.Elements.Count == 0
                || settings.Elements.Count > DxfMlineStyleSettings.MostElements
            )
            {
                return CadTexts.Format(
                    "cmd.mline-style-files.a-multiline-style-requires-between-1",
                    DxfMlineStyleSettings.MostElements
                );
            }

            foreach (DxfMlineStyleElement element in settings.Elements)
            {
                string lt = element.Linetype ?? string.Empty;

                if (
                    lt.Length > 0
                    && !string.Equals(lt, "BYLAYER", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(lt, "BYBLOCK", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(lt, "CONTINUOUS", StringComparison.OrdinalIgnoreCase)
                    && !database.LinetypeTable.Has(lt)
                )
                {
                    return CadTexts.Format("cmd.mline-style-files.linetype-is-not-loaded-in-the", lt);
                }
            }

            return null;
        }

        /// <summary>Trial-loads a multiline style from <paramref name="path"/> against <paramref name="database"/>'s linetypes so failures are refused before entering <c>c.Apply</c>.</summary>
        private static string ValidateMlineStyleLoad(DxfDatabase database, string name, string path)
        {
            if (string.CompareOrdinal(database.Version, "AC1012") < 0)
            {
                return CadTexts.Get("cmd.mline-style-files.multiline-styles-are-not-supported-in");
            }

            var probe = new DxfDatabase("AC1027");

            foreach (DxfLinetypeTableRecord lt in database.LinetypeTable)
            {
                if (!probe.LinetypeTable.Has(lt.Name))
                {
                    probe.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = lt.Name });
                }
            }

            try
            {
                probe.LoadMlineStyleFile(name, path);
                return null;
            }
            catch (Exception e)
                when (e is ArgumentException
                    || e is InvalidOperationException
                    || e is IOException
                    || e is UnauthorizedAccessException
                    || e is FormatException
                    || e is NotSupportedException
                )
            {
                return e.Message.Split('\r', '\n')[0];
            }
        }

        /// <summary>
        /// Where a file of styles is, for Load and Save alike: the path as typed where it is a full path, else the name in the
        /// support folders where one has it, else beside the drawing, or where the drawing has no folder yet in the user's
        /// Documents folder; always a full path.
        /// </summary>
        private static string MlineStyleFileFor(CadCommandContext c, string file)
        {
            string found = CadSupportFiles.Find(c.Document, file);

            if (found != null)
            {
                return found;
            }

            string folder = MlineStyleFolder(
                c.Document.DrawingFolder,
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            );

            try
            {
                return Path.GetFullPath(Path.Combine(folder, file));
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException)
            {
                // A name that is no path: left as typed, for the file calls to refuse in their own words.
                return file;
            }
        }

        /// <summary>
        /// The folder a file of styles with no folder is taken in: the drawing's, else the user's Documents, else their profile
        /// folder, else the temporary folder; never the folder the app runs in.
        /// </summary>
        /// <param name="drawingFolder">The folder of the drawing's file; null where it has none yet.</param>
        /// <param name="documents">The user's Documents folder; empty where the system gives none.</param>
        internal static string MlineStyleFolder(string drawingFolder, string documents)
        {
            if (!string.IsNullOrEmpty(drawingFolder))
            {
                return drawingFolder;
            }

            if (!string.IsNullOrEmpty(documents))
            {
                return documents;
            }

            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return string.IsNullOrEmpty(profile) ? Path.GetTempPath() : profile;
        }

        /// <summary>Save: a style of the drawing written to a file of styles, the file's other styles kept.</summary>
        private static IEnumerable<CadPrompt> SaveMlineStyle(CadCommandContext c)
        {
            yield return CadPrompt.ForString(
                CadTexts.Get("cmd.mline-style-files.enter-name-of-the-style-to-3"),
                CurrentMlineStyleName(c.Database)
            );
            DxfMlineStyle style = TypedMlineStyle(c, CurrentMlineStyleName(c.Database));

            if (style == null)
            {
                yield break;
            }

            yield return CadPrompt.ForString(
                CadTexts.Get("cmd.mline-style-files.enter-name-of-multiline-style-file"),
                MlineStyleFile
            );
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;
            string file = typed.Length == 0 ? MlineStyleFile : typed;

            if (!IsUsablePathText(file))
            {
                c.Write(CadTexts.Format("cmd.mline-style-files.cannot-save-to-multiline-style-file", file));
                yield break;
            }

            file = WithDefaultExtension(file, ".mln", ".mln");
            string path = MlineStyleFileFor(c, file);

            try
            {
                DxfDatabase source =
                    FindMlineStyle(c.Database, style.Name) != null ? c.Database : StandardMlineStyleApartDatabase();
                source.SaveMlineStyleFile(style.Name, path);
                c.Write(CadTexts.Format("cmd.mline-style-files.multiline-style-saved-to", style.Name, path));
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is FormatException
                    || e is ArgumentException
                    || e is NotSupportedException
                )
            {
                c.Write(
                    CadTexts.Format(
                        "cmd.mline-style-files.cannot-save-to-multiline-style-file-2",
                        path,
                        e.Message.Split('\r', '\n')[0]
                    )
                );
            }
        }

        /// <summary>The style the answer to a name prompt names, the default where Enter took it; null, said so, where the drawing has none of the name.</summary>
        private static DxfMlineStyle TypedMlineStyle(CadCommandContext c, string fallback)
        {
            string typed =
                c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim()
                : c.Input.IsNone ? fallback ?? string.Empty
                : string.Empty;

            if (typed.Length == 0)
            {
                return null;
            }

            DxfMlineStyle found = FindOrApartMlineStyle(c.Database, typed);

            if (found == null)
            {
                c.Write(CadTexts.Format("cmd.mline-style-files.cannot-find-multiline-style", typed));
            }

            return found;
        }

        /// <summary>The names of the styles a file of them holds, in its order.</summary>
        private static List<string> MlineStyleNamesIn(string path) => ReadMlnNames(path).ToList();

        /// <summary>The value after each group 2 of a file of styles: their names.</summary>
        private static IEnumerable<string> ReadMlnNames(string path)
        {
            string[] lines = File.ReadAllText(path).Replace("\r\n", "\n").Split('\n');

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() == "MLSTYLE")
                {
                    i -= 1;
                    continue;
                }

                if (lines[i].Trim() == "2")
                {
                    yield return lines[i + 1].Trim();
                }
            }
        }
    }
}
