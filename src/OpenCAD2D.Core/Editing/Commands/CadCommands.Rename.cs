using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// RENAME and -RENAME, as AutoCAD 2021 asks them: the kind of thing, its old name, its new name; the layer, block,
    /// linetype, styles, UCS, view and viewport configuration renamed with every reference to them, in one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        // The kinds -RENAME offers in AutoCAD 2021, as its prompt writes them, and the noun its questions use for each.
        private static readonly string[] RenameKinds =
        {
            "Block",
            "dEtailviewstyle",
            "Dimstyle",
            "LAyer",
            "LType",
            "Material",
            "multileadeRstyle",
            "seCtionviewstyle",
            "Style",
            "Tablestyle",
            "Ucs",
            "VIew",
            "VPort",
        };

        private static string RenameNoun(string kind)
        {
            switch (kind)
            {
                case "Block":
                    return "block";
                case "dEtailviewstyle":
                    return "detail view style";
                case "Dimstyle":
                    return "dimension style";
                case "LAyer":
                    return "layer";
                case "LType":
                    return "linetype";
                case "Material":
                    return "material";
                case "multileadeRstyle":
                    return "multileader style";
                case "seCtionviewstyle":
                    return "section view style";
                case "Style":
                    return "text style";
                case "Tablestyle":
                    return "table style";
                case "Ucs":
                    return "ucs";
                case "VIew":
                    return "view";
                default:
                    return "viewport configuration";
            }
        }

        private static bool IsDictionaryRenameKind(string kind) =>
            kind == "Tablestyle"
            || kind == "multileadeRstyle"
            || kind == "Material"
            || kind == "dEtailviewstyle"
            || kind == "seCtionviewstyle";

        // The Named Objects of AutoCAD 2021's Rename dialog and the kind of -RENAME each is, in the dialog's order.
        private static readonly string[][] RenameDialogKinds =
        {
            new[] { "Blocks", "Block" },
            new[] { "Dimension styles", "Dimstyle" },
            new[] { "Layers", "LAyer" },
            new[] { "Linetypes", "LType" },
            new[] { "Multileader styles", "multileadeRstyle" },
            new[] { "Table styles", "Tablestyle" },
            new[] { "Text styles", "Style" },
            new[] { "UCSs", "Ucs" },
            new[] { "Viewports", "VPort" },
            new[] { "Views", "VIew" },
        };

        /// <summary>
        /// RENAME: the window's Rename dialog, the renames it asks for made in order once it closes with OK, each refusal
        /// written, all in one undo step; with no window, -RENAME on the command line.
        /// </summary>
        private static IEnumerable<CadPrompt> RenameDialog(CadCommandContext c)
        {
            var request = new CadRenameRequest(c.Document, RenameNames(c));

            if (!c.Session.Request("RENAME", c.Document, request))
            {
                foreach (CadPrompt prompt in RenameTyped(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (!request.IsAccepted)
            {
                yield break;
            }

            foreach (CadRename rename in request.Renames)
            {
                string kind = RenameDialogKinds.FirstOrDefault(k => k[0] == rename.Kind)?[1];
                string refused =
                    kind == null || !RenameExists(c, kind, rename.OldName)
                        ? "Cannot find " + (kind == null ? "object" : RenameNoun(kind)) + " \"" + rename.OldName + "\"."
                        : Rename(c, kind, rename.OldName, rename.NewName.Trim());

                if (refused != null)
                {
                    c.Write(refused);
                }
            }
        }

        /// <summary>The names the Rename dialog lists for each kind, in the dialog's order: those -RENAME takes, sorted by their letters.</summary>
        private static IReadOnlyDictionary<string, IReadOnlyList<string>> RenameNames(CadCommandContext c)
        {
            DxfDatabase db = c.Database;
            var names = new Dictionary<string, IReadOnlyList<string>>();

            IReadOnlyList<string> Sorted(IEnumerable<string> found) =>
                found
                    .Where(n => !string.IsNullOrEmpty(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(n => n, StringComparer.Ordinal)
                    .ToList();

            bool NotStandard(string n) => !string.Equals(n, "Standard", StringComparison.OrdinalIgnoreCase);

            names["Blocks"] = Sorted(CadBlocks.Renameable(db).Select(b => b.Name));
            names["Dimension styles"] = Sorted(CadDimStyleEditor.Styles(db).Select(s => s.Name));
            names["Layers"] = Sorted(
                db.LayerTable.Where(l => !l.IsDependent && l.Name != "0" && l.Name.IndexOf('|') < 0).Select(l => l.Name)
            );
            names["Linetypes"] = Sorted(
                CadLinetypes.Names(db).Where(n => !string.Equals(n, "Continuous", StringComparison.OrdinalIgnoreCase))
            );
            names["Multileader styles"] = Sorted(CadMLeaderStyleEditor.Styles(db).Where(NotStandard));
            names["Table styles"] = Sorted(CadTableStyleEditor.Styles(db).Where(NotStandard));
            names["Text styles"] = Sorted(CadTextStyleEditor.Styles(db).Select(s => s.Name));
            names["UCSs"] = Sorted(c.Document.Ucs.Named.Select(u => u.Name));
            names["Viewports"] = Sorted(c.Document.TiledViewports.Names);
            names["Views"] = Sorted(db.ViewTable.Select(v => v.Name));

            var ordered = new Dictionary<string, IReadOnlyList<string>>();

            foreach (string[] kind in RenameDialogKinds)
            {
                ordered[kind[0]] = names[kind[0]];
            }

            return ordered;
        }

        /// <summary>
        /// -RENAME: asks the kind (Block, dEtailviewstyle, Dimstyle, LAyer, LType, Material, multileadeRstyle, seCtionviewstyle,
        /// Style, Tablestyle, Ucs, VIew, VPort), the old name, asked again where it is empty (table kinds) or no name, nothing
        /// has it, or it is a protected dictionary name (Standard multileader/table style; Global/ByLayer/ByBlock material;
        /// Imperial24/Metric50 detail/section view style when present), and the new name, asked again where it is empty (table
        /// kinds) or invalid. Empty Enter exits cleanly for dictionary kinds. Layer 0 and Continuous, and a new name another
        /// object has, end the command (with <c>*Invalid*</c> for symbol-table kinds, as measured in AutoCAD 2021, and
        /// for <c>Tablestyle</c> and <c>multileadeRstyle</c>, unmeasured; without <c>*Invalid*</c> for material and
        /// detail/section view style collisions, as AutoCAD 2021 does); the Standard text and dimension styles are
        /// renamed as any other. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> RenameTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword("Enter object type to rename", RenameKinds);

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string kind = RenameKinds.FirstOrDefault(k => c.Input.Is(k));

            if (kind == null)
            {
                yield break;
            }

            string noun = RenameNoun(kind);
            string word = RenameWord(noun);
            bool dictionaryKind = IsDictionaryRenameKind(kind);
            string old;

            while (true)
            {
                yield return CadPrompt.ForString("Enter old " + noun + " name");

                if (c.Input.Kind != CadInputKind.Text && c.Input.Kind != CadInputKind.None)
                {
                    yield break;
                }

                old = (c.Input.Text ?? string.Empty).Trim();

                if (dictionaryKind)
                {
                    // AutoCAD 2021 exits cleanly on empty Enter for dictionary kinds, refuses protected names,
                    // and reports missing names without a trailing period (even for invalid characters/wildcards).
                    if (old.Length == 0)
                    {
                        yield break;
                    }

                    if (
                        (
                            (kind == "multileadeRstyle" || kind == "Tablestyle")
                            && string.Equals(old, "Standard", StringComparison.OrdinalIgnoreCase)
                        )
                        || (
                            kind == "Material"
                            && (
                                string.Equals(old, "Global", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(old, "ByLayer", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(old, "ByBlock", StringComparison.OrdinalIgnoreCase)
                            )
                        )
                    )
                    {
                        c.Write("Cannot rename " + noun + " \"" + old + "\".");
                        continue;
                    }

                    if (!RenameExists(c, kind, old))
                    {
                        c.Write("Cannot find " + word + " \"" + old + "\"");
                        continue;
                    }

                    if ((kind == "dEtailviewstyle" || kind == "seCtionviewstyle") && IsProtectedViewStyle(old))
                    {
                        c.Write("Cannot rename " + noun + " \"" + old + "\".");
                        continue;
                    }

                    break;
                }

                // An empty name, one with a character no name has, a wildcard, and for a linetype ByLayer and ByBlock are no names.
                if (!RenameNameFits(kind, old))
                {
                    c.Write("Invalid " + word + " name.");
                    continue;
                }

                if (!RenameExists(c, kind, old))
                {
                    c.Write("Cannot find " + word + " \"" + old + "\".");
                    continue;
                }

                // Layer 0 and Continuous end the command, as *Invalid* where AutoCAD ends it.
                if ((kind == "LAyer" && old == "0") || (kind == "LType" && IsContinuous(old)))
                {
                    c.Write("Cannot rename " + noun + " \"" + old + "\".");
                    c.Write("*Invalid*");
                    yield break;
                }

                if (kind == "Block")
                {
                    DxfBlockTableRecord found = CadBlocks.FindRenameable(c.Database, old);

                    if (found != null && found.IsFromExternalReference)
                    {
                        c.Write("Caution! \"" + found.Name + "\" is an externally referenced block.");
                        c.Write("Renaming it will also rename its dependent symbols.");
                    }
                }

                break;
            }

            while (true)
            {
                yield return CadPrompt.ForString("Enter new " + noun + " name");

                if (c.Input.Kind != CadInputKind.Text && c.Input.Kind != CadInputKind.None)
                {
                    yield break;
                }

                string wanted = (c.Input.Text ?? string.Empty).Trim();

                if (dictionaryKind)
                {
                    if (wanted.Length == 0)
                    {
                        yield break;
                    }

                    if (!RenameNameFits(kind, wanted))
                    {
                        c.Write("Cannot rename " + noun + " \"" + old + "\" to \"" + wanted + "\".");
                        continue;
                    }
                }
                else if (!RenameNameFits(kind, wanted))
                {
                    c.Write("Invalid " + word + " name.");
                    continue;
                }

                // A name another has, letters of either case alike, is refused and the command ends; the same name again, or
                // the old one in other letters, is the rename itself.
                if (!string.Equals(wanted, old, StringComparison.OrdinalIgnoreCase) && RenameExists(c, kind, wanted))
                {
                    c.Write("A " + noun + " named \"" + wanted + "\" already exists.");

                    if (kind != "Material" && kind != "dEtailviewstyle" && kind != "seCtionviewstyle")
                    {
                        c.Write("*Invalid*");
                    }

                    yield break;
                }

                string refused = Rename(c, kind, old, wanted, true);

                if (refused == null)
                {
                    yield break;
                }

                c.Write(refused);

                if (!refused.StartsWith("Invalid ", StringComparison.Ordinal))
                {
                    c.Write("*Invalid*");
                    yield break;
                }
            }
        }

        /// <summary>The noun AutoCAD 2021 writes in the words "Invalid ... name." and "Cannot find ...": the noun of the prompts, but for UCS in capitals.</summary>
        private static string RenameWord(string noun) => noun == "ucs" ? "UCS" : noun;

        private static bool IsContinuous(string name) =>
            string.Equals(name, "Continuous", StringComparison.OrdinalIgnoreCase);

        private static bool IsProtectedViewStyle(string name) =>
            string.Equals(name, "Imperial24", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Metric50", StringComparison.OrdinalIgnoreCase);

        /// <summary>Whether a name, the spaces round it taken off, can be one of the kind: no name is empty, holds one of &lt; &gt; / \ " : ; ? * | , = ` or is a control character, and ByLayer and ByBlock are no linetypes.</summary>
        private static bool RenameNameFits(string kind, string name) =>
            CadLayerEditor.IsLayerName(name)
            && !(
                kind == "LType"
                && (
                    string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase)
                )
            );

        private static bool RenameExists(CadCommandContext c, string kind, string name)
        {
            DxfDatabase db = c.Database;

            switch (kind)
            {
                case "Block":
                    return CadBlocks.FindRenameable(db, name) != null;
                case "Dimstyle":
                    return db.DimStyleTable.Has(name);
                case "LAyer":
                    return db.LayerTable.Has(name);
                case "LType":
                    return db.LinetypeTable.Has(name);
                case "Material":
                case "dEtailviewstyle":
                case "seCtionviewstyle":
                    DxfDBDictionary dictionary = RenameDictionary(db, kind);
                    return dictionary != null && dictionary.Contains(name);
                case "multileadeRstyle":
                    return CadMLeaderStyleEditor.Find(db, name) != null;
                case "Style":
                    return db.TextStyleTable.Has(name);
                case "Tablestyle":
                    return CadTableStyleEditor.Find(db, name) != null;
                case "Ucs":
                    return c.Document.Ucs.Find(name) != null;
                case "VIew":
                    return CadNamedViews.Find(c, name) != null;
                default:
                    // A configuration the tiles hold; *Active and *Multiple are not renamed, as AutoCAD does not rename them.
                    return c.Document.TiledViewports.Names.Any(n =>
                        string.Equals(n, name, StringComparison.OrdinalIgnoreCase)
                    );
            }
        }

        /// <summary>Renames what the kind names, joining the command's undo step; null where it was done, else the line saying why not.</summary>
        private static string Rename(CadCommandContext c, string kind, string old, string wanted, bool typed = false)
        {
            CadEditResult result;
            c.OpenUndoStep();

            switch (kind)
            {
                case "Block":
                    result = CadBlocks.Rename(c.Document, old, wanted);
                    break;
                case "Dimstyle":
                    result = CadDimStyleEditor.Rename(c.Document, old, wanted, true);
                    break;
                case "LAyer":
                    result = CadLayerEditor.Rename(c.Document, old, wanted);
                    break;
                case "LType":
                    result = CadLinetypes.Rename(c.Document, old, wanted);
                    break;
                case "Material":
                case "dEtailviewstyle":
                case "seCtionviewstyle":
                    return RenameDictionaryObject(c, kind, old, wanted);
                case "multileadeRstyle":
                    result = CadMLeaderStyleEditor.Rename(c.Document, old, wanted);
                    break;
                case "Style":
                    result = CadTextStyleEditor.Rename(c.Document, old, wanted, true);
                    break;
                case "Tablestyle":
                    result = CadTableStyleEditor.Rename(c.Document, old, wanted);
                    break;
                case "Ucs":
                    if (
                        !string.Equals(wanted, old, StringComparison.OrdinalIgnoreCase)
                        && c.Document.Ucs.Find(wanted) != null
                    )
                    {
                        return "A ucs named \"" + wanted + "\" already exists.";
                    }

                    try
                    {
                        c.Document.Ucs.Rename(old, wanted);
                        return null;
                    }
                    catch (ArgumentException)
                    {
                        return "Invalid UCS name.";
                    }

                case "VIew":
                    if (!CadNamedViews.IsName(wanted))
                    {
                        return "Invalid view name.";
                    }

                    DxfViewTableRecord other = CadNamedViews.Find(c, wanted);
                    string was = CadNamedViews.Find(c, old).Name;

                    if (other != null && !string.Equals(other.Name, was, StringComparison.OrdinalIgnoreCase))
                    {
                        return "A view named " + other.Name + " already exists.";
                    }

                    result = c.Apply(
                        new[]
                        {
                            new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename view", was, wanted)
                            {
                                IsLayerLook = true,
                                IsViewOrState = true,
                            },
                        },
                        s => CadNamedViews.Rename(c, was, wanted)
                    );
                    break;
                default:
                    // The configurations the tiles hold, which write the VPORT table at the next save: renamed there, so that the
                    // Viewports dialog and -VPORTS see the new name too.
                    return c.Document.TiledViewports.Rename(old, wanted);
            }

            return result.Succeeded ? null : result.Message;
        }

        private static DxfDBDictionary RenameDictionary(DxfDatabase db, string kind)
        {
            switch (kind)
            {
                case "Material":
                    return db.MaterialDictionary;
                case "dEtailviewstyle":
                    return db.DetailViewStyleDictionary;
                case "seCtionviewstyle":
                    return db.SectionViewStyleDictionary;
                default:
                    return null;
            }
        }

        private static string FindDictionaryEntryKey(DxfDBDictionary dictionary, string name)
        {
            if (dictionary == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (DxfDBDictionaryEntry entry in dictionary)
            {
                if (string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Key;
                }
            }

            return null;
        }

        private static string RenameDictionaryObject(CadCommandContext c, string kind, string old, string wanted)
        {
            DxfDBDictionary dictionary = RenameDictionary(c.Database, kind);
            string actualOld = FindDictionaryEntryKey(dictionary, old);
            string noun = RenameNoun(kind);

            if (actualOld == null)
            {
                return "Cannot find " + noun + " \"" + old + "\"";
            }

            if (string.Equals(actualOld, wanted, StringComparison.Ordinal))
            {
                return null;
            }

            if (!string.Equals(actualOld, wanted, StringComparison.OrdinalIgnoreCase) && dictionary.Contains(wanted))
            {
                return "A " + noun + " named \"" + wanted + "\" already exists.";
            }

            CadEditResult result = c.Apply(
                new[]
                {
                    // A material, a detail view style or a section view style is read by nothing drawn in 2D.
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename " + noun, actualOld, wanted)
                    {
                        DrawsNothing = true,
                    },
                },
                s =>
                {
                    DxfDBDictionary target = RenameDictionary(s.Database, kind);

                    if (target == null)
                    {
                        return;
                    }

                    DxfDBObject entryObject = target.GetAt(actualOld);
                    target.SetName(actualOld, wanted);

                    if (entryObject?.Item != null)
                    {
                        UpdateDictionaryObjectNameGroups(kind, entryObject.Item, actualOld, wanted);
                    }

                    if (
                        kind == "dEtailviewstyle"
                        && string.Equals(s.Database.DetailViewStyle, actualOld, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        s.Database.DetailViewStyle = wanted;
                    }
                    else if (
                        kind == "seCtionviewstyle"
                        && string.Equals(s.Database.SectionViewStyle, actualOld, StringComparison.OrdinalIgnoreCase)
                    )
                    {
                        s.Database.SectionViewStyle = wanted;
                    }
                }
            );

            return result.Succeeded ? null : result.Message;
        }

        private static readonly int[] MaterialNameOrder = { 1 };
        private static readonly int[] ViewStyleNameOrder = { 300 };

        private static void UpdateDictionaryObjectNameGroups(string kind, DxfItem item, string oldName, string newName)
        {
            if (kind == "Material")
            {
                item.File.SetValues(
                    item,
                    new[] { new KeyValuePair<int, string>(1, newName) },
                    MaterialNameOrder,
                    false
                );
                return;
            }

            // AcDbModelDocViewStyle stores the description in group 3 (never overwritten on rename) and the style name in
            // its own group 300 (before AcDbDetailViewStyle / AcDbSectionViewStyle's label-template group 300).
            bool inModelDoc = false;
            bool first300MatchesName = false;

            foreach (DxfTypedValue group in item.Groups)
            {
                if (group.TypeCode == 100)
                {
                    inModelDoc = string.Equals(group.Value, "AcDbModelDocViewStyle", StringComparison.Ordinal);
                }
                else if (inModelDoc && group.TypeCode == 300)
                {
                    first300MatchesName = string.Equals(group.Value, oldName, StringComparison.OrdinalIgnoreCase);
                    break;
                }
            }

            if (first300MatchesName)
            {
                item.File.SetValues(
                    item,
                    new[] { new KeyValuePair<int, string>(300, newName) },
                    ViewStyleNameOrder,
                    false
                );
            }
        }
    }
}
