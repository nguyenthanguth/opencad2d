using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// MLSTYLE with its Multiline Style dialog, and MLEDIT with its Multiline Edit Tools dialog; with no window, both ask on the
    /// command line as before (CadCommands.MlineStyle.cs, CadCommands.MlineEdit.cs).
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly ConditionalWeakTable<DxfDatabase, CadMlineStyleRequest> ActiveMlineStyleRequests =
            new ConditionalWeakTable<DxfDatabase, CadMlineStyleRequest>();

        /// <summary>
        /// MLSTYLE: the window's Multiline Style dialog over a <see cref="CadMlineStyleRequest"/>, whose buttons act at once, each
        /// an edit of the command's one undo step; the style Set Current chose is made current when it closes with OK. With
        /// no window, the questions of the typed MLSTYLE.
        /// </summary>
        private static IEnumerable<CadPrompt> MlineStyleDialog(CadCommandContext c)
        {
            var request = new CadMlineStyleRequest(c);
            bool handled;
            ActiveMlineStyleRequests.Remove(c.Database);
            ActiveMlineStyleRequests.Add(c.Database, request);

            try
            {
                handled = c.Session.Request("MLSTYLE", c.Document, request);
            }
            finally
            {
                ActiveMlineStyleRequests.Remove(c.Database);
            }

            if (!handled)
            {
                foreach (CadPrompt prompt in MlineStyleTyped(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            DxfMlineStyle chosen = request.IsAccepted ? MlineStyleFound(c.Database, request.Current) : null;

            if (chosen != null)
            {
                c.Session.TellingVariables(() => SetMlineStyleByName(c, chosen.Name));
            }
        }

        internal static string MlineStyleCurrentName(DxfDatabase database) => CurrentMlineStyleName(database);

        internal static IReadOnlyList<string> MlineStyleNames(DxfDatabase database) =>
            MlineStyles(database).Select(s => s.Name).ToList();

        internal static DxfMlineStyle MlineStyleFound(DxfDatabase database, string name) =>
            string.IsNullOrWhiteSpace(name) ? null : FindOrApartMlineStyle(database, name.Trim());

        internal static bool MlineStyleLocked(DxfDatabase database, string name)
        {
            DxfMlineStyle style = MlineStyleFound(database, name);
            return style != null
                && (
                    string.Equals(style.Name, "STANDARD", StringComparison.OrdinalIgnoreCase)
                    || MlineStyleInUse(database, style)
                );
        }

        internal static string MlineStyleDeleteRefusal(DxfDatabase database, string name)
        {
            DxfMlineStyle style = MlineStyleFound(database, name);

            if (style == null)
            {
                return CadTexts.Format("error.mline-style.cannot-find-multiline-style", name);
            }

            string pendingCurrent =
                ActiveMlineStyleRequests.TryGetValue(database, out CadMlineStyleRequest active)
                && !string.IsNullOrWhiteSpace(active.Current)
                    ? active.Current.Trim()
                    : null;

            return
                string.Equals(style.Name, "STANDARD", StringComparison.OrdinalIgnoreCase)
                || string.Equals(style.Name, CurrentMlineStyleName(database), StringComparison.OrdinalIgnoreCase)
                || (
                    pendingCurrent != null
                    && string.Equals(style.Name, pendingCurrent, StringComparison.OrdinalIgnoreCase)
                )
                || MlineStyleInUse(database, style)
                ? CadTexts.Format("error.mline-style.the-multiline-style-cannot-be-deleted", style.Name)
                : null;
        }

        internal static string MlineStyleNameIsRefused(DxfDatabase database, string name) =>
            string.IsNullOrWhiteSpace(name)
                ? CadTexts.Get("error.mline-style.enter-a-name")
                : MlineStyleNameRefusal(database, name.Trim());

        internal static string MlineStyleAdd(CadCommandContext c, string name, DxfMlineStyleSettings settings)
        {
            string refusal = MlineStyleNameIsRefused(c.Database, name);

            if (refusal != null)
            {
                return refusal;
            }

            string preflight = ValidateMlineStyleSettings(c.Database, settings);

            if (preflight != null)
            {
                return preflight;
            }

            string trimmed = name.Trim();
            return Refusal(
                c.Apply(
                    WithStandardMlineStyleRecord(
                        c.Database,
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Multiline styles", null, trimmed) // not translated: the name of an edit, read by programs
                        {
                            DrawsNothing = !MlineNames(c.Database, trimmed),
                        }
                    ),
                    s =>
                    {
                        EnsureStandardMlineStyle(s.Database);
                        s.Database.AddMlineStyle(trimmed, settings);
                    }
                )
            );
        }

        internal static string MlineStyleModify(CadCommandContext c, string name, DxfMlineStyleSettings settings)
        {
            DxfMlineStyle style = MlineStyleFound(c.Database, name);

            if (style == null)
            {
                return CadTexts.Format("cmd.mline-style.cannot-find-multiline-style", name);
            }

            DxfMlineStyleSettings taken = settings;

            if (MlineStyleLocked(c.Database, name))
            {
                taken = style.GetSettings();
                taken.Description = settings.Description ?? string.Empty;
            }

            string target = style.Name;
            return Refusal(
                c.Apply(
                    WithStandardMlineStyleRecord(
                        c.Database,
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Multiline styles", null, target) // not translated: the name of an edit, read by programs
                    ),
                    s =>
                    {
                        EnsureStandardMlineStyle(s.Database);
                        FindMlineStyle(s.Database, target)?.Apply(taken);
                    }
                )
            );
        }

        internal static string MlineStyleRename(CadCommandContext c, string oldName, string newName)
        {
            DxfMlineStyle style = MlineStyleFound(c.Database, oldName);

            if (style == null)
            {
                return CadTexts.Format("cmd.mline-style.cannot-find-multiline-style", oldName);
            }

            if (string.Equals(style.Name, "STANDARD", StringComparison.OrdinalIgnoreCase))
            {
                return CadTexts.Get("cmd.mline-style.the-standard-multiline-style-cannot-be");
            }

            string name = (newName ?? string.Empty).Trim();
            string refusal = string.Equals(name, style.Name, StringComparison.OrdinalIgnoreCase)
                ? null
                : MlineStyleNameIsRefused(c.Database, name);

            if (refusal != null)
            {
                return refusal;
            }

            string old = c.Database.MLStyleDictionary.NameAt(style);
            return Refusal(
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
                )
            );
        }

        internal static string MlineStyleDelete(CadCommandContext c, string name)
        {
            string refusal = MlineStyleDeleteRefusal(c.Database, name);

            if (refusal != null)
            {
                return refusal;
            }

            string key = c.Database.MLStyleDictionary.NameAt(MlineStyleFound(c.Database, name));
            return Refusal(
                c.Apply(
                    WithStandardMlineStyleRecord(
                        c.Database,
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Multiline styles", key, null) // not translated: the name of an edit, read by programs
                        {
                            DrawsNothing = true,
                        }
                    ),
                    s =>
                    {
                        EnsureStandardMlineStyle(s.Database);
                        s.Database.MLStyleDictionary.Remove(key);
                    }
                )
            );
        }

        internal static IReadOnlyList<string> MlineStyleNamesInFile(
            CadCommandContext c,
            string path,
            out string refusal
        )
        {
            string found = MlineStyleFilePath(c, path);

            if (found == null)
            {
                refusal = CadTexts.Format("error.mline-style.cannot-find-multiline-style-file", path);
                return Array.Empty<string>();
            }

            try
            {
                refusal = null;
                return MlineStyleNamesIn(found);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                refusal = CadTexts.Format("error.mline-style.cannot-read-multiline-style-file", found, e.Message);
                return Array.Empty<string>();
            }
        }

        internal static string MlineStyleLoad(CadCommandContext c, string path, string name)
        {
            string found = MlineStyleFilePath(c, path);

            if (found == null)
            {
                return CadTexts.Format("cmd.mline-style.cannot-find-multiline-style-file", path);
            }

            if (MlineStyleFound(c.Database, name) != null)
            {
                return CadTexts.Format(
                    "cmd.mline-style.multiline-style-already-exists",
                    name.Trim().ToUpperInvariant()
                );
            }

            string loadRefusal = ValidateMlineStyleLoad(c.Database, name, found);

            if (loadRefusal != null)
            {
                return loadRefusal;
            }

            return Refusal(
                c.Apply(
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
                        s.Database.LoadMlineStyleFile(name, found);
                    }
                )
            );
        }

        internal static string MlineStyleSave(CadCommandContext c, string name, string path)
        {
            if (c.Document.RefuseIfDryRun(out string dryRun))
            {
                return dryRun;
            }

            DxfMlineStyle style = MlineStyleFound(c.Database, name);

            if (style == null)
            {
                return CadTexts.Format("cmd.mline-style.cannot-find-multiline-style", name);
            }

            string file = (path ?? string.Empty).Trim().Trim('"');

            if (file.Length == 0)
            {
                return CadTexts.Get("cmd.mline-style.enter-a-file-name");
            }

            if (!IsUsablePathText(file))
            {
                return CadTexts.Format("cmd.mline-style.cannot-save-to-multiline-style-file", file);
            }

            file = MlineStyleFileFor(c, WithDefaultExtension(file, ".mln", ".mln"));

            try
            {
                DxfDatabase source =
                    FindMlineStyle(c.Database, style.Name) != null ? c.Database : StandardMlineStyleApartDatabase();
                source.SaveMlineStyleFile(style.Name, file);
                c.Write(
                    CadTexts.Format("cmd.mline-style.multiline-style-saved-to", style.Name, Path.GetFileName(file))
                );
                return null;
            }
            catch (Exception e)
                when (e is IOException
                    || e is UnauthorizedAccessException
                    || e is FormatException
                    || e is ArgumentException
                    || e is NotSupportedException
                )
            {
                return CadTexts.Format(
                    "cmd.mline-style.cannot-save-to-multiline-style-file-2",
                    file,
                    e.Message.Split('\r', '\n')[0]
                );
            }
        }

        /// <summary>A file of multiline styles named or chosen: as given where it is there, else resolved through <see cref="MlineStyleFileFor"/>.</summary>
        private static string MlineStyleFilePath(CadCommandContext c, string path)
        {
            string file = (path ?? string.Empty).Trim().Trim('"');

            if (file.Length == 0 || !IsUsablePathText(file))
            {
                return null;
            }

            file = WithDefaultExtension(file, ".mln", ".mln");

            if (FileThere(c, file))
            {
                return file;
            }

            string resolved = MlineStyleFileFor(c, file);
            return FileThere(c, resolved) ? resolved : null;
        }

        /// <summary>The first line of why an edit was refused; null where it was made.</summary>
        private static string Refusal(CadEditResult result) =>
            result.Succeeded ? null : (result.Message ?? "Refused.").Split('\r', '\n')[0];

        /// <summary>
        /// MLEDIT: the window's Multiline Edit Tools dialog, the tool picked then asked as the typed option of its letters;
        /// closed with none, nothing is asked. With no window, "Enter mline editing option".
        /// </summary>
        private static IEnumerable<CadPrompt> MlineEditDialog(CadCommandContext c)
        {
            var request = new CadMlineEditRequest();
            IEnumerable<CadPrompt> asked;

            if (c.Session.Request("MLEDIT", c.Document, request))
            {
                if (request.Tool == null || Array.IndexOf(MlineEditOptions, request.Tool) < 0)
                {
                    yield break;
                }

                asked = MlineEditWith(c, request.Tool);
            }
            else
            {
                asked = MlineEdit(c);
            }

            foreach (CadPrompt prompt in asked)
            {
                yield return prompt;
            }
        }
    }
}
