using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// -PURGE, in AutoCAD's words: the named objects of a kind nothing uses, those whose names match a pattern, each asked
    /// about where the names are to be verified, then deleted in one undo step, again and again until nothing more is, so
    /// that a block holding the only INSERT of another takes that one with it; or the curves (LINE, ARC, CIRCLE, ELLIPSE,
    /// LWPOLYLINE, heavy 2D/3D POLYLINE, SPLINE) of no length and the texts of no content. What AutoCAD keeps is never
    /// purged: layer 0, the linetypes ByLayer, ByBlock and Continuous, the styles Standard (but for the dimension style
    /// Standard, which goes where nothing uses it and it is not current) and the current ones, a dimension style while one
    /// kept for a kind of dimension of it is used, the blocks
    /// of the spaces and layouts and the one the Block Editor has open, the plot style Normal and every visual style. A group is purged when it holds nothing,
    /// named or not: one never given a member, or whose members were all erased.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] PurgeOptions =
        {
            "Blocks",
            "DEtailviewstyles",
            "Dimstyles",
            "Groups",
            "LAyers",
            "LTypes",
            "MAterials",
            "MUltileaderstyles",
            "Plotstyles",
            "SHapes",
            "textSTyles",
            "Mlinestyles",
            "SEctionviewstyles",
            "Tablestyles",
            "Visualstyles",
            "Regapps",
            "Zero-length geometry", // not translated: a keyword
            "Empty text objects", // not translated: a keyword
            "Orphaned data", // not translated: a keyword
            "All",
        };

        // not translated: the names are those of the edits, read by programs; what is said of a kind is a sentence of its own.
        /// <summary>
        /// The named kinds -PURGE All goes through, in the order AutoCAD 2021 says them, each its keyword, its name and its name of
        /// several. MAterials, DEtailviewstyles and SEctionviewstyles are asked and said, and the presenter purges
        /// none of them; Regapps is purged by its own option (left out of All as AutoCAD leaves it), removing registered
        /// applications whose names no extended data in the drawing uses and keeping ACAD.
        /// </summary>
        private static readonly string[][] PurgeKinds =
        {
            new[] { "Blocks", "block", "blocks" },
            new[] { "LAyers", "layer", "layers" },
            new[] { "LTypes", "linetype", "linetypes" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "textSTyles", "text style", "text styles" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "SHapes", "shape file", "shape files" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "Dimstyles", "dimension style", "dimension styles" },
            new[] { "Mlinestyles", "mlinestyle", "mlinestyles" },
            new[] { "Plotstyles", "plotstyle", "plotstyles" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "Tablestyles", "table style", "table styles" },
            new[] { "MAterials", "material", "materials" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "Visualstyles", "visual style", "visual styles" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "MUltileaderstyles", "multileader style", "multileader styles" },
            new[] { "Groups", "group", "groups" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "DEtailviewstyles", "Detail view style", "Detail view styles" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "SEctionviewstyles", "Section view style", "Section view styles" },
            // not translated: the names of the edits; what is said of a kind is a sentence of its own
            new[] { "Regapps", "registered application", "registered applications" },
        };

        // What -PURGE says where nothing of a kind is unused: a sentence for each kind.
        private static string PurgeNone(string kind)
        {
            switch (kind)
            {
                case "Blocks":
                    return CadTexts.Get("cmd.purge.no-unreferenced-block");
                case "LAyers":
                    return CadTexts.Get("cmd.purge.no-unreferenced-layer");
                case "LTypes":
                    return CadTexts.Get("cmd.purge.no-unreferenced-linetype");
                case "textSTyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-text-style");
                case "SHapes":
                    return CadTexts.Get("cmd.purge.no-unreferenced-shape-file");
                case "Dimstyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-dimension-style");
                case "Mlinestyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-mlinestyle");
                case "Plotstyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-plotstyle");
                case "Tablestyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-table-style");
                case "MAterials":
                    return CadTexts.Get("cmd.purge.no-unreferenced-material");
                case "Visualstyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-visual-style");
                case "MUltileaderstyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-multileader-style");
                case "Groups":
                    return CadTexts.Get("cmd.purge.no-unreferenced-group");
                case "DEtailviewstyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-detail-view-style");
                case "SEctionviewstyles":
                    return CadTexts.Get("cmd.purge.no-unreferenced-section-view-style");
                default:
                    return CadTexts.Get("cmd.purge.no-unreferenced-registered-application");
            }
        }

        // What -PURGE asks of one name.
        private static string PurgeAsk(string kind, string name)
        {
            switch (kind)
            {
                case "Blocks":
                    return CadTexts.Format("cmd.purge.purge-block", name);
                case "LAyers":
                    return CadTexts.Format("cmd.purge.purge-layer", name);
                case "LTypes":
                    return CadTexts.Format("cmd.purge.purge-linetype", name);
                case "textSTyles":
                    return CadTexts.Format("cmd.purge.purge-text-style", name);
                case "SHapes":
                    return CadTexts.Format("cmd.purge.purge-shape-file", name);
                case "Dimstyles":
                    return CadTexts.Format("cmd.purge.purge-dimension-style", name);
                case "Mlinestyles":
                    return CadTexts.Format("cmd.purge.purge-mlinestyle", name);
                case "Plotstyles":
                    return CadTexts.Format("cmd.purge.purge-plotstyle", name);
                case "Tablestyles":
                    return CadTexts.Format("cmd.purge.purge-table-style", name);
                case "MAterials":
                    return CadTexts.Format("cmd.purge.purge-material", name);
                case "Visualstyles":
                    return CadTexts.Format("cmd.purge.purge-visual-style", name);
                case "MUltileaderstyles":
                    return CadTexts.Format("cmd.purge.purge-multileader-style", name);
                case "Groups":
                    return CadTexts.Format("cmd.purge.purge-group", name);
                case "DEtailviewstyles":
                    return CadTexts.Format("cmd.purge.purge-detail-view-style", name);
                case "SEctionviewstyles":
                    return CadTexts.Format("cmd.purge.purge-section-view-style", name);
                default:
                    return CadTexts.Format("cmd.purge.purge-registered-application", name);
            }
        }

        // The line -PURGE writes for one name it deletes.
        private static string PurgeDeleting(string kind, string name)
        {
            switch (kind)
            {
                case "Blocks":
                    return CadTexts.Line("cmd.purge.deleting-block", name);
                case "LAyers":
                    return CadTexts.Line("cmd.purge.deleting-layer", name);
                case "LTypes":
                    return CadTexts.Line("cmd.purge.deleting-linetype", name);
                case "textSTyles":
                    return CadTexts.Line("cmd.purge.deleting-text-style", name);
                case "SHapes":
                    return CadTexts.Line("cmd.purge.deleting-shape-file", name);
                case "Dimstyles":
                    return CadTexts.Line("cmd.purge.deleting-dimension-style", name);
                case "Mlinestyles":
                    return CadTexts.Line("cmd.purge.deleting-mlinestyle", name);
                case "Plotstyles":
                    return CadTexts.Line("cmd.purge.deleting-plotstyle", name);
                case "Tablestyles":
                    return CadTexts.Line("cmd.purge.deleting-table-style", name);
                case "MAterials":
                    return CadTexts.Line("cmd.purge.deleting-material", name);
                case "Visualstyles":
                    return CadTexts.Line("cmd.purge.deleting-visual-style", name);
                case "MUltileaderstyles":
                    return CadTexts.Line("cmd.purge.deleting-multileader-style", name);
                case "Groups":
                    return CadTexts.Line("cmd.purge.deleting-group", name);
                case "DEtailviewstyles":
                    return CadTexts.Line("cmd.purge.deleting-detail-view-style", name);
                case "SEctionviewstyles":
                    return CadTexts.Line("cmd.purge.deleting-section-view-style", name);
                default:
                    return CadTexts.Line("cmd.purge.deleting-registered-application", name);
            }
        }

        // How many of a kind -PURGE deleted.
        private static string PurgeDeleted(string kind, int count)
        {
            switch (kind)
            {
                case "Blocks":
                    return CadTexts.Plural("cmd.purge.block-deleted", count);
                case "LAyers":
                    return CadTexts.Plural("cmd.purge.layer-deleted", count);
                case "LTypes":
                    return CadTexts.Plural("cmd.purge.linetype-deleted", count);
                case "textSTyles":
                    return CadTexts.Plural("cmd.purge.text-style-deleted", count);
                case "SHapes":
                    return CadTexts.Plural("cmd.purge.shape-file-deleted", count);
                case "Dimstyles":
                    return CadTexts.Plural("cmd.purge.dimension-style-deleted", count);
                case "Mlinestyles":
                    return CadTexts.Plural("cmd.purge.mlinestyle-deleted", count);
                case "Plotstyles":
                    return CadTexts.Plural("cmd.purge.plotstyle-deleted", count);
                case "Tablestyles":
                    return CadTexts.Plural("cmd.purge.table-style-deleted", count);
                case "MAterials":
                    return CadTexts.Plural("cmd.purge.material-deleted", count);
                case "Visualstyles":
                    return CadTexts.Plural("cmd.purge.visual-style-deleted", count);
                case "MUltileaderstyles":
                    return CadTexts.Plural("cmd.purge.multileader-style-deleted", count);
                case "Groups":
                    return CadTexts.Plural("cmd.purge.group-deleted", count);
                case "DEtailviewstyles":
                    return CadTexts.Plural("cmd.purge.detail-view-style-deleted", count);
                case "SEctionviewstyles":
                    return CadTexts.Plural("cmd.purge.section-view-style-deleted", count);
                default:
                    return CadTexts.Plural("cmd.purge.registered-application-deleted", count);
            }
        }

        /// <summary>
        /// -PURGE, as AutoCAD 2021 asks it: "Nested items = Off    Orphaned data = Off", "Enter type of unused objects to purge
        /// [...]:", then for a named kind "Enter name(s) to purge &lt;*&gt;:" and "Verify each name to be purged? [Yes/No] &lt;Y&gt;:".
        /// With Verify = Yes each unreferenced name is asked <c>Purge layer "X"? &lt;N&gt;</c> in a single pass with inline
        /// "No unreferenced ... found." lines and no "Deleting ..." / count lines; with Verify = No it purges nested passes and
        /// lists what each kind deleted (or that it found none) in alphabetical order. Orphaned data says "No orphaned data found.".
        /// </summary>
        private static IEnumerable<CadPrompt> PurgeTyped(CadCommandContext c)
        {
            c.Write(CadTexts.Get("cmd.purge.nested-items-off-orphaned-data-off"));
            yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.purge.enter-type-of-unused-objects-to"), PurgeOptions);

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;

            if (option == "Orphaned data")
            {
                c.Write(CadTexts.Get("cmd.purge.no-orphaned-data-found"));
                yield break;
            }

            if (option == "Zero-length geometry" || option == "Empty text objects")
            {
                PurgeEntities(c, option == "Zero-length geometry");
                yield break;
            }

            if (option == "All")
            {
                PurgeEntities(c, true);
                PurgeEntities(c, false);
            }

            yield return CadPrompt.ForString(CadTexts.Get("cmd.purge.enter-name-s-to-purge"), "*");
            string pattern =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
            yield return CadPrompt
                .ForKeyword(CadTexts.Get("cmd.purge.verify-each-name-to-be-purged"), new[] { "Yes", "No" }, "Y")
                .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            bool verify = c.Input.Is("Yes");
            var kinds = new List<string[]>();

            foreach (string[] kind in PurgeKinds)
            {
                if (option == kind[0] || (option == "All" && kind[0] != "Regapps"))
                {
                    kinds.Add(kind);
                }
            }

            // In Verify = Yes mode, AutoCAD 2021 runs a single pass over what is unreferenced at the start, prints
            // "No unreferenced ... found." inline per kind, and writes neither "Deleting ..." nor "N ... deleted.". Each
            // name answered Yes is purged at once, all in the command's one undo step, so an Esc at a later question
            // keeps what was confirmed. What is unreferenced is found for every kind before the first question, so that a
            // block purged does not free a layer for the next kind to offer (AutoCAD 2021 offers none: "No unreferenced
            // layers found." after the only block holding LX is purged).
            if (verify)
            {
                List<List<KeyValuePair<string, DxfDBObject>>> unusedByKind = UnusedOfKinds(
                    c.Database,
                    kinds.Select(kind => kind[0]).ToList(),
                    pattern,
                    true,
                    EditedBlockName(c),
                    circles: false
                );

                for (int k = 0; k < kinds.Count; k++)
                {
                    string[] kind = kinds[k];
                    List<KeyValuePair<string, DxfDBObject>> unused = unusedByKind[k];

                    if (unused.Count == 0)
                    {
                        c.Write(PurgeNone(kind[0]));
                        continue;
                    }

                    foreach (KeyValuePair<string, DxfDBObject> item in unused)
                    {
                        yield return CadPrompt
                            .ForKeyword(PurgeAsk(kind[0], item.Key), new string[0], "N")
                            .Hiding("Yes", "No")
                            .WithoutColon()
                            .Refusing(CadTexts.Get("cmd.common.yes-or-no"));

                        if (c.Input.Kind != CadInputKind.Keyword)
                        {
                            yield break;
                        }

                        if (c.Input.Is("Yes"))
                        {
                            ErasePurged(
                                c,
                                new List<KeyValuePair<string[], string>>
                                {
                                    new KeyValuePair<string[], string>(kind, item.Key),
                                }
                            );
                        }
                    }
                }

                yield break;
            }

            // Verify = No: each pass finds what nothing uses and purges it, repeating until a pass purges nothing, so
            // nested blocks and layers referenced only by purged blocks are deleted in the same command.
            var found = new HashSet<string[]>();
            List<KeyValuePair<string[], string>> purged;

            using (CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.purge.purging-unused-objects")))
            {
                purged = PurgePasses(c.Document, c.Apply, kinds, pattern, found);
            }

            WritePurged(c, kinds, purged, found, !verify);
        }

        /// <summary>
        /// Purges what nothing uses of the kinds, pass after pass until a pass purges nothing, so that nested blocks and the
        /// layers only purged blocks named go too; gives what was purged, the kinds that had something in <paramref name="found"/>.
        /// </summary>
        private static List<KeyValuePair<string[], string>> PurgePasses(
            CadDocument document,
            Func<IReadOnlyList<CadEditRecord>, Action<CadEditScope>, CadEditResult> apply,
            List<string[]> kinds,
            string pattern,
            HashSet<string[]> found
        )
        {
            var purged = new List<KeyValuePair<string[], string>>();

            while (true)
            {
                CadProgressMeter.Current?.ThrowIfCancelled();
                var chosen = new List<KeyValuePair<string[], string>>();

                List<List<KeyValuePair<string, DxfDBObject>>> unusedByKind = UnusedOfKinds(
                    document.Database,
                    kinds.Select(kind => kind[0]).ToList(),
                    pattern,
                    true,
                    EditedBlockName(document)
                );

                for (int k = 0; k < kinds.Count; k++)
                {
                    string[] kind = kinds[k];
                    List<KeyValuePair<string, DxfDBObject>> unused = unusedByKind[k];

                    if (unused.Count > 0)
                    {
                        found.Add(kind);
                    }

                    foreach (KeyValuePair<string, DxfDBObject> item in unused)
                    {
                        chosen.Add(new KeyValuePair<string[], string>(kind, item.Key));
                    }
                }

                if (chosen.Count == 0 || !ErasePurged(document, apply, chosen))
                {
                    // Stopped by Esc: the command ends cancelled and the passes made are taken back with it.
                    CadProgressMeter.Current?.Token.ThrowIfCancellationRequested();

                    if (purged.Count > 0)
                    {
                        ForgetErased(document);
                    }

                    return purged;
                }

                purged.AddRange(chosen);
            }
        }

        /// <summary>
        /// Purges every named object nothing uses, as -PURGE All with no verifying does (registered applications and the
        /// geometry of no length left), for the object model's <c>PurgeAll</c>.
        /// </summary>
        internal static void PurgeUnusedNames(
            CadDocument document,
            Func<IReadOnlyList<CadEditRecord>, Action<CadEditScope>, CadEditResult> apply
        ) =>
            PurgePasses(
                document,
                apply,
                PurgeKinds.Where(kind => kind[0] != "Regapps").ToList(),
                "*",
                new HashSet<string[]>()
            );

        /// <summary>Erases named objects, each by its kind and name, as one edit; whether it was made.</summary>
        private static bool ErasePurged(CadCommandContext c, List<KeyValuePair<string[], string>> chosen)
        {
            bool purged = ErasePurged(c.Document, c.Apply, chosen);

            if (purged)
            {
                ForgetErased(c.Document);
            }

            return purged;
        }

        private static bool ErasePurged(
            CadDocument document,
            Func<IReadOnlyList<CadEditRecord>, Action<CadEditScope>, CadEditResult> apply,
            List<KeyValuePair<string[], string>> chosen
        )
        {
            var records = new List<CadEditRecord>();
            List<DxfDBObject> round = TakeCircles(document.Database, chosen, out HashSet<string> together);

            if (chosen.Count == 0)
            {
                return false;
            }

            foreach (KeyValuePair<string[], string> pair in chosen)
            {
                var purge = new CadEditRecord(
                    CadEditRecordKind.TableChanged,
                    null,
                    "Purge " + pair.Key[1], // not translated: the name of an edit, read by programs
                    pair.Value,
                    null
                );

                // No dimension, leader or tolerance is drawn in a dimension style that is purged, so no entity reads one
                // that is purged: nothing is drawn again and no list is dropped (as CadDimStyleEditor.Delete).
                if (pair.Key[0] == "Dimstyles")
                {
                    purge.Redrawn = Array.Empty<CadEditRecord>();
                }

                records.Add(purge);
            }

            bool purged = apply(records, s =>
            {
                // The layers, in the run they come in, are erased together: the drawing is read once for them all.
                var layers = new List<DxfLayerTableRecord>();
                var taken = new HashSet<DxfLayerTableRecord>();

                if (round.Count > 0)
                {
                    s.Database.EraseTogether(round);
                }

                foreach (KeyValuePair<string[], string> pair in chosen)
                {
                    CadProgressMeter.Current?.MeterProgress();
                    CadProgressMeter.Current?.ThrowIfCancelled();

                    if (together.Contains(pair.Key[0] + "|" + pair.Value))
                    {
                        continue;
                    }

                    if (pair.Key[0] == "LAyers" && !IsDefpoints(pair.Value))
                    {
                        layers.Add(LayerNamed(s.Database, pair.Value, taken));
                        continue;
                    }

                    EraseLayers(s.Database, layers);

                    EraseNamed(s.Database, pair.Key[0], pair.Value);
                }

                EraseLayers(s.Database, layers);
            }).Succeeded;

            return purged;
        }

        // AutoCAD takes what a purge deleted as the last objects erased (measured: ERASE an INSERT, -PURGE its block, OOPS
        // brings back neither): nothing comes back of what was erased before.
        private static void ForgetErased(CadDocument document)
        {
            LastErased.Remove(document);
            document.Database.ForgetUnerase(null);
        }

        /// <summary>
        /// The blocks and dimension styles of <paramref name="chosen"/> that only one another use, each of which is refused
        /// alone, with the anonymous blocks that go round with them, to be erased at once; <paramref name="together"/> names
        /// those of <paramref name="chosen"/> as kind|name. A part of such a circle, whose rest was not chosen, stays: it is
        /// taken out of <paramref name="chosen"/>.
        /// </summary>
        private static List<DxfDBObject> TakeCircles(
            DxfDatabase database,
            List<KeyValuePair<string[], string>> chosen,
            out HashSet<string> together
        )
        {
            together = new HashSet<string>(StringComparer.Ordinal);
            var named = new List<KeyValuePair<string, DxfDBObject>>();

            foreach (KeyValuePair<string[], string> pair in chosen)
            {
                DxfDBObject found =
                    pair.Key[0] == "Blocks" && database.BlockTable.Has(pair.Value) ? database.BlockTable[pair.Value]
                    : pair.Key[0] == "Dimstyles" && database.DimStyleTable.Has(pair.Value)
                        ? database.DimStyleTable[pair.Value]
                    : (DxfDBObject)null;

                if (found != null)
                {
                    named.Add(new KeyValuePair<string, DxfDBObject>(pair.Key[0] + "|" + pair.Value, found));
                }
            }

            if (named.Count == 0)
            {
                return new List<DxfDBObject>();
            }

            var alone = new HashSet<DxfDBObject>(database.Purge(named.Select(n => n.Value).ToList(), true));
            List<KeyValuePair<string, DxfDBObject>> used = named.Where(n => !alone.Contains(n.Value)).ToList();

            if (used.Count == 0)
            {
                return new List<DxfDBObject>();
            }

            List<DxfDBObject> asked = used.Select(n => n.Value).ToList();
            asked.AddRange(AnonymousBlocksInUse(database).Where(block => !asked.Contains(block)));
            var round = new HashSet<DxfDBObject>(database.UsedByOneAnotherAlone(asked, true));
            together.UnionWith(used.Where(n => round.Contains(n.Value)).Select(n => n.Key));
            var stays = new HashSet<string>(
                used.Where(n => !round.Contains(n.Value)).Select(n => n.Key),
                StringComparer.Ordinal
            );
            chosen.RemoveAll(pair => stays.Contains(pair.Key[0] + "|" + pair.Value));

            // With nothing named going round, the anonymous blocks stay as they are.
            return together.Count == 0 ? new List<DxfDBObject>() : asked.Where(round.Contains).ToList();
        }

        // The anonymous blocks something uses, as *D2 of a dimension in a block: they go round with the circle it is in.
        private static IEnumerable<DxfDBObject> AnonymousBlocksInUse(DxfDatabase database)
        {
            List<DxfDBObject> anonymous = database
                .BlockTable.Cast<DxfBlockTableRecord>()
                .Where(block => !block.IsLayout && block.Name.StartsWith("*", StringComparison.Ordinal))
                .Cast<DxfDBObject>()
                .ToList();
            var loose = new HashSet<DxfDBObject>(anonymous.Count == 0 ? anonymous : database.Purge(anonymous, true));
            return anonymous.Where(block => !loose.Contains(block));
        }

        /// <summary>
        /// "Deleting layer "TMP"." for each object purged, then "2 layers deleted." for each kind (omitted when
        /// <paramref name="reportDeleted"/> is false, as AutoCAD 2021 does for <c>-PURGE</c> with Verify = Yes), in the
        /// order of the kinds; where <paramref name="found"/> is given, "No unreferenced layers found." for a kind none
        /// of whose objects was found unused.
        /// </summary>
        private static void WritePurged(
            CadCommandContext c,
            IEnumerable<string[]> kinds,
            List<KeyValuePair<string[], string>> purged,
            HashSet<string[]> found = null,
            bool reportDeleted = true
        )
        {
            foreach (string[] kind in kinds)
            {
                var names = new List<string>();

                foreach (KeyValuePair<string[], string> pair in purged)
                {
                    if (pair.Key == kind)
                    {
                        names.Add(pair.Value);
                    }
                }

                if (names.Count > 0)
                {
                    if (kind[0] == "Regapps")
                    {
                        names.Sort(CompareRegAppNames);
                    }
                    else
                    {
                        names.Sort(
                            (a, b) =>
                            {
                                int byName = StringComparer.OrdinalIgnoreCase.Compare(a, b);
                                return byName != 0 ? byName : string.CompareOrdinal(a, b);
                            }
                        );
                    }

                    if (reportDeleted)
                    {
                        foreach (string name in names)
                        {
                            c.Write(PurgeDeleting(kind[0], name));
                        }

                        c.Write(PurgeDeleted(kind[0], names.Count));
                    }
                }
                else if (found != null && !found.Contains(kind))
                {
                    c.Write(PurgeNone(kind[0]));
                }
            }
        }

        private static readonly string[] AllDxfTables =
        {
            "VPORT",
            "LTYPE",
            "LAYER",
            "STYLE",
            "VIEW",
            "UCS",
            "APPID",
            "DIMSTYLE",
            "BLOCK_RECORD",
        };

        /// <summary>The objects of a kind nothing uses in <paramref name="db"/> whose names match a pattern, in ordinal order of their names, those AutoCAD keeps left out.</summary>
        private static List<KeyValuePair<string, DxfDBObject>> Unused(
            DxfDatabase db,
            string kind,
            string pattern,
            bool includeAnonymousBlocks = true
        ) => UnusedOfKinds(db, new[] { kind }, pattern, includeAnonymousBlocks)[0];

        /// <summary>
        /// What <see cref="Unused(DxfDatabase,string,string,bool)"/> gives for each of the kinds, in their order, the uses of the drawing
        /// counted once for all of them: counting is a walk of every record of the file, and one pass of -PURGE All asks about
        /// eleven kinds. The block the Block Editor has open (<paramref name="editedBlock"/>) is never one of the blocks.
        /// </summary>
        private static List<List<KeyValuePair<string, DxfDBObject>>> UnusedOfKinds(
            DxfDatabase db,
            IReadOnlyList<string> kinds,
            string pattern,
            bool includeAnonymousBlocks,
            string editedBlock = null,
            bool circles = true
        )
        {
            var candidatesOfKind = new List<List<KeyValuePair<string, DxfDBObject>>>(kinds.Count);
            var objects = new List<DxfDBObject>();

            foreach (string kind in kinds)
            {
                List<KeyValuePair<string, DxfDBObject>> candidates =
                    kind == "Regapps" ? null : CandidatesOf(db, kind, includeAnonymousBlocks, editedBlock);
                candidatesOfKind.Add(candidates);

                // A group is used by nothing; it is purged for holding nothing.
                if (candidates != null && kind != "Groups")
                {
                    foreach (KeyValuePair<string, DxfDBObject> candidate in candidates)
                    {
                        objects.Add(candidate.Value);
                    }
                }
            }

            var free = new HashSet<DxfDBObject>(objects.Count == 0 ? objects : db.Purge(objects, true));

            // Blocks and dimension styles that only one another use go too where both kinds are asked about, as AutoCAD 2021's
            // -PURGE All takes them and -PURGE Blocks or Dimstyles does not: D1, whose arrow is A, A holding B and B a
            // dimension in D1.
            if (circles && kinds.Contains("Blocks") && kinds.Contains("Dimstyles"))
            {
                var round = new List<DxfDBObject>();

                for (int i = 0; i < kinds.Count; i++)
                {
                    if (kinds[i] == "Blocks" || kinds[i] == "Dimstyles")
                    {
                        round.AddRange(
                            candidatesOfKind[i]
                                .Where(c => CadWildcard.IsMatch(c.Key, pattern, true))
                                .Select(c => c.Value)
                        );
                    }
                }

                // Those free on their own are left out: a block inside one of them would else come with it, which a later
                // pass takes. The dialog lists no anonymous block, but the circle goes through them.
                round.RemoveAll(free.Contains);

                if (!includeAnonymousBlocks)
                {
                    round.AddRange(AnonymousBlocksInUse(db));
                }

                free.UnionWith(db.UsedByOneAnotherAlone(round, true));
            }

            var unusedOfKind = new List<List<KeyValuePair<string, DxfDBObject>>>(kinds.Count);

            for (int i = 0; i < kinds.Count; i++)
            {
                unusedOfKind.Add(
                    kinds[i] == "Regapps"
                        ? UnusedRegApps(db, pattern)
                        : UnusedAmong(db, kinds[i], candidatesOfKind[i], pattern, free)
                );
            }

            return unusedOfKind;
        }

        /// <summary>
        /// The objects of a kind that could be purged, each with its name: those the drawing keeps by name (the current layer, the
        /// current text style, the block the Block Editor has open, <paramref name="editedBlock"/>) left out, whatever uses them.
        /// </summary>
        private static List<KeyValuePair<string, DxfDBObject>> CandidatesOf(
            DxfDatabase db,
            string kind,
            bool includeAnonymousBlocks,
            string editedBlock
        )
        {
            var candidates = new List<KeyValuePair<string, DxfDBObject>>();

            void Dictionary(DxfDBDictionary dictionary, string current)
            {
                if (dictionary == null)
                {
                    return;
                }

                foreach (DxfDBDictionaryEntry entry in dictionary)
                {
                    if (entry.Value != null && !string.Equals(entry.Key, current, StringComparison.OrdinalIgnoreCase))
                    {
                        candidates.Add(new KeyValuePair<string, DxfDBObject>(entry.Key, entry.Value));
                    }
                }
            }

            switch (kind)
            {
                case "Blocks":
                    foreach (DxfBlockTableRecord block in db.BlockTable)
                    {
                        if (
                            !block.IsLayout
                            && (includeAnonymousBlocks || !block.Name.StartsWith("*", StringComparison.Ordinal))
                            && !string.Equals(block.Name, editedBlock, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            candidates.Add(new KeyValuePair<string, DxfDBObject>(block.Name, block));
                        }
                    }

                    break;
                case "Dimstyles":
                    // The style the drawing draws by, where $DIMSTYLE names one it has not too: the last is never purged.
                    string drawnBy = CadDimStyleEditor.Current(db);

                    foreach (DxfDimStyleTableRecord style in db.DimStyleTable)
                    {
                        if (!string.Equals(style.Name, drawnBy, StringComparison.OrdinalIgnoreCase))
                        {
                            candidates.Add(new KeyValuePair<string, DxfDBObject>(style.Name, style));
                        }
                    }

                    break;
                case "LAyers":
                    foreach (DxfLayerTableRecord layer in db.LayerTable)
                    {
                        if (!string.Equals(layer.Name, db.Clayer, StringComparison.OrdinalIgnoreCase))
                        {
                            candidates.Add(new KeyValuePair<string, DxfDBObject>(layer.Name, layer));
                        }
                    }

                    break;
                case "LTypes":
                    foreach (DxfLinetypeTableRecord linetype in db.LinetypeTable)
                    {
                        if (!string.Equals(linetype.Name, db.Celtype, StringComparison.OrdinalIgnoreCase))
                        {
                            candidates.Add(new KeyValuePair<string, DxfDBObject>(linetype.Name, linetype));
                        }
                    }

                    break;
                case "textSTyles":
                    foreach (DxfTextStyleTableRecord style in db.TextStyleTable)
                    {
                        // A style of a file of shapes is purged as a shape file, by SHapes, which AutoCAD keeps while loaded.
                        if (
                            !style.IsShapeFile
                            && !string.IsNullOrEmpty(style.Name)
                            && !string.Equals(style.Name, db.Textstyle, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            candidates.Add(new KeyValuePair<string, DxfDBObject>(style.Name, style));
                        }
                    }

                    break;
                case "Mlinestyles":
                    Dictionary(db.MLStyleDictionary, CurrentMlineStyleName(db));
                    break;
                case "MUltileaderstyles":
                    Dictionary(db.MLeaderStyleDictionary, db.MLeaderstyle);
                    break;
                case "Tablestyles":
                    Dictionary(db.TableStyleDictionary, db.Tablestyle);
                    break;
                case "Plotstyles":
                    Dictionary(db.PlotStyleNameDictionary, null);
                    break;
                case "Groups":
                    if (db.GroupDictionary != null)
                    {
                        foreach (DxfDBDictionaryEntry entry in db.GroupDictionary)
                        {
                            if (entry.Value is DxfGroup group && !group.IsErased && group.NumEntities == 0)
                            {
                                candidates.Add(new KeyValuePair<string, DxfDBObject>(group.Name, group));
                            }
                        }
                    }

                    break;
            }

            return candidates;
        }

        /// <summary>The candidates of a kind that nothing uses (<paramref name="free"/> holds those the drawing found free) and whose names match a pattern, in ordinal order of their names.</summary>
        private static List<KeyValuePair<string, DxfDBObject>> UnusedAmong(
            DxfDatabase db,
            string kind,
            List<KeyValuePair<string, DxfDBObject>> candidates,
            string pattern,
            HashSet<DxfDBObject> free
        )
        {
            var unused = new List<KeyValuePair<string, DxfDBObject>>();

            if (candidates.Count == 0)
            {
                return unused;
            }

            bool empty = kind == "Groups";

            if (kind == "Dimstyles")
            {
                FreeDimensionStyles(db, candidates, pattern, free);
            }

            if (kind == "LAyers")
            {
                foreach (KeyValuePair<string, DxfDBObject> candidate in candidates)
                {
                    if (
                        candidate.Value is DxfLayerTableRecord layer
                        && string.Equals(layer.Name, "Defpoints", StringComparison.OrdinalIgnoreCase)
                        && !free.Contains(layer)
                        && CanPurgeDefpoints(db, layer)
                    )
                    {
                        free.Add(layer);
                    }
                }
            }

            foreach (KeyValuePair<string, DxfDBObject> candidate in candidates)
            {
                if ((empty || free.Contains(candidate.Value)) && CadWildcard.IsMatch(candidate.Key, pattern, true))
                {
                    unused.Add(candidate);
                }
            }

            unused.Sort(
                (a, b) =>
                {
                    int byName = StringComparer.OrdinalIgnoreCase.Compare(a.Key, b.Key);
                    return byName != 0 ? byName : string.CompareOrdinal(a.Value.Handle, b.Value.Handle);
                }
            );
            return unused;
        }

        /// <summary>
        /// Which dimension styles nothing uses, of what the library found free, as AutoCAD 2021's -PURGE takes a style with
        /// those it keeps for a kind of dimension of it (FOO$0 of FOO; $0, $2, $3, $4, $6 and $7), measured in accoreconsole:
        /// a parent stays while it or such a child is drawn in (or is current); a child stays only while it is drawn in itself
        /// (or current), so that FOO$0 goes where dimensions are drawn in FOO alone. FOO$1, $5, $8 and $9 are styles of their
        /// own and keep no FOO. Standard goes too where nothing uses it (a new drawing of acadiso.dwt: Deleting dimension style
        /// "Standard".), which the library is asked for with the rest. A dimension, leader or tolerance that names no style is
        /// drawn in Standard, which the library does not count. The entities are read only where a name matching the pattern is
        /// Standard or has a kind's child: of any other style the library says.
        /// </summary>
        private static void FreeDimensionStyles(
            DxfDatabase db,
            List<KeyValuePair<string, DxfDBObject>> candidates,
            string pattern,
            HashSet<DxfDBObject> free
        )
        {
            // The parents that have a kind's child, the names read once.
            Dictionary<string, string> names = CadDimStyleEditor.StyleNames(db.DimStyleTable);
            var parents = new HashSet<string>(
                names.Keys.Select(n => CadDimStyleEditor.KindParent(names, n)).Where(p => p != null),
                StringComparer.OrdinalIgnoreCase
            );
            List<KeyValuePair<string, DxfDBObject>> asked = candidates
                .Where(c =>
                    CadWildcard.IsMatch(c.Key, pattern, true)
                    && (string.Equals(c.Key, "Standard", StringComparison.OrdinalIgnoreCase) || parents.Contains(c.Key))
                )
                .ToList();

            if (asked.Count == 0)
            {
                return;
            }

            // What is drawn in and the current style keep themselves, and a kind's child its parent; worked out once.
            HashSet<string> kept = CadDimStyleEditor.NamesDrawn(db);
            string current = CadDimStyleEditor.Current(db);

            if (current != null)
            {
                kept.Add(current);
            }

            kept.UnionWith(kept.Select(n => CadDimStyleEditor.KindParent(names, n)).Where(p => p != null).ToList());

            foreach (KeyValuePair<string, DxfDBObject> candidate in asked)
            {
                string name = candidate.Key;

                if (kept.Contains(name))
                {
                    free.Remove(candidate.Value);
                }
            }
        }

        /// <summary>
        /// Purges unreferenced named symbols, empty groups, mline/table/multileader/plot styles and registered
        /// applications from <paramref name="db"/> in nested passes, and keeps the dimension styles of
        /// <see cref="WrittenDimensionStyles"/> whether anything uses them or not, matching AutoCAD 2021's <c>-WBLOCK *</c>.
        /// </summary>
        private static void PurgeAllUnusedSymbols(DxfDatabase db)
        {
            while (true)
            {
                bool erasedAny = false;

                foreach (string[] kind in PurgeKinds)
                {
                    if (kind[0] == "Dimstyles")
                    {
                        // Asked in each pass: an unused block erased takes its dimensions' styles with it.
                        HashSet<string> written = WrittenDimensionStyles(db, CadDimStyleEditor.NamesDrawn(db));

                        // A record of a kept one's handle stays too: taking it out would unlist the kept one with it.
                        var held = new HashSet<string>(
                            db.DimStyleTable.Cast<DxfDimStyleTableRecord>()
                                .Where(s => s.Handle != null && written.Contains(s.Name))
                                .Select(s => s.Handle),
                            StringComparer.OrdinalIgnoreCase
                        );
                        List<DxfDBObject> others = db
                            .DimStyleTable.Cast<DxfDimStyleTableRecord>()
                            .Where(s =>
                                !written.Contains(s.Name)
                                && !s.IsDependent
                                && (s.Handle == null || !held.Contains(s.Handle))
                            )
                            .ToList<DxfDBObject>();

                        // One count for all of them. A style an XRECORD or other data points at stays, its handle not left
                        // dangling.
                        var uses = new int[others.Count];
                        db.CountHardReferences(others, uses);

                        for (int i = 0; i < others.Count; i++)
                        {
                            if (uses[i] == 0)
                            {
                                RemoveDimensionStyle(db, (DxfDimStyleTableRecord)others[i]);
                                erasedAny = true;
                            }
                        }

                        continue;
                    }

                    List<KeyValuePair<string, DxfDBObject>> unused = Unused(db, kind[0], "*");

                    foreach (KeyValuePair<string, DxfDBObject> item in unused)
                    {
                        EraseNamed(db, kind[0], item.Key);
                        erasedAny = true;
                    }
                }

                if (!erasedAny)
                {
                    break;
                }
            }
        }

        private static bool IsDefpoints(string name) =>
            string.Equals(name, "Defpoints", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The layer of a name that is not yet taken: two layers of a file may differ only in the case of their names, which the table
        /// finds by the first of them for both.
        /// </summary>
        internal static DxfLayerTableRecord LayerNamed(DxfDatabase db, string name, HashSet<DxfLayerTableRecord> taken)
        {
            DxfLayerTableRecord found = db.LayerTable.Cast<DxfLayerTableRecord>()
                .FirstOrDefault(l =>
                    !taken.Contains(l) && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
                )
                ?? db.LayerTable[name];
            taken.Add(found);
            return found;
        }

        /// <summary>Erases the layers gathered together, and clears the list.</summary>
        private static void EraseLayers(DxfDatabase db, List<DxfLayerTableRecord> layers)
        {
            if (layers.Count > 0)
            {
                db.LayerTable.Erase(layers);
                layers.Clear();
            }
        }

        /// <summary>Takes a dimension style's record out of its table, its handle out of the table's list.</summary>
        private static void RemoveDimensionStyle(DxfDatabase db, DxfDimStyleTableRecord style)
        {
            string handle = style.Handle;
            db.File.RemoveTableRecord(style.Item, "DIMSTYLE");
            DxfDimStyleTable.ListHandle(db.File, handle, false);
        }

        /// <summary>Erases a named object of a kind, found again by its name in the drawing as it stands.</summary>
        private static void EraseNamed(DxfDatabase db, string kind, string name)
        {
            switch (kind)
            {
                case "Blocks":
                    db.BlockTable[name].Erase();
                    break;
                case "Dimstyles":
                    DxfDimStyleTableRecord style = db.DimStyleTable[name];

                    if (string.Equals(style.Name, "Standard", StringComparison.OrdinalIgnoreCase))
                    {
                        // Its Erase refuses Standard, so the record is taken out as Erase takes out any other.
                        RemoveDimensionStyle(db, style);
                    }
                    else
                    {
                        style.Erase();
                    }

                    break;
                case "LAyers":
                    DxfLayerTableRecord layer = db.LayerTable[name];

                    if (string.Equals(layer.Name, "Defpoints", StringComparison.OrdinalIgnoreCase))
                    {
                        db.File.RemoveTableRecord(layer.Item, "LAYER");
                    }
                    else
                    {
                        layer.Erase();
                    }

                    break;
                case "LTypes":
                    db.LinetypeTable[name].Erase();
                    break;
                case "Mlinestyles":
                    db.MLStyleDictionary.Remove(name);
                    break;
                case "textSTyles":
                    db.TextStyleTable[name].Erase();
                    break;
                case "MUltileaderstyles":
                    db.MLeaderStyleDictionary.Remove(name);
                    break;
                case "Tablestyles":
                    db.TableStyleDictionary.Remove(name);
                    break;
                case "Plotstyles":
                    db.PlotStyleNameDictionary.Remove(name);
                    break;
                case "Groups":
                    db.GroupDictionary.GetAt(name).Erase();
                    break;
                case "Regapps":
                    EraseRegApp(db, name);
                    break;
            }
        }

        /// <summary>
        /// Registered applications whose names no extended data (group 1001) in the drawing uses, matching
        /// <paramref name="pattern"/>, in AutoCAD 2021's <c>-PURGE Regapps</c> order (<see cref="CompareRegAppNames"/>);
        /// ACAD and xref-dependent applications are always kept.
        /// </summary>
        private static List<KeyValuePair<string, DxfDBObject>> UnusedRegApps(DxfDatabase db, string pattern)
        {
            DxfFile file = db.File;
            var unused = new List<KeyValuePair<string, DxfDBObject>>();
            List<DxfItem> apps = file.TableItems("APPID");

            if (apps.Count == 0)
            {
                return unused;
            }

            HashSet<string> used = UsedRegApps(file);

            // Those the extended data of what the DWG holds unread names, which the file's records do not show.
            HashSet<ulong> unread = file.UnreadUses();

            foreach (DxfItem item in apps)
            {
                if (item.IsRemoved)
                {
                    continue;
                }

                string name = Lisp.LispDrawing.NameOfRecord(item);

                if (
                    name.Length == 0
                    || string.Equals(name, "ACAD", StringComparison.OrdinalIgnoreCase)
                    || IsDependentRecord(item)
                    || name.IndexOf('|') >= 0
                    || used.Contains(name)
                    || (
                        ulong.TryParse(
                            file.HandleOf(item),
                            NumberStyles.HexNumber,
                            CultureInfo.InvariantCulture,
                            out ulong handle
                        ) && unread.Contains(handle)
                    )
                    || !CadWildcard.IsMatch(name, pattern, true)
                )
                {
                    continue;
                }

                unused.Add(new KeyValuePair<string, DxfDBObject>(name, null));
            }

            unused.Sort((a, b) => CompareRegAppNames(a.Key, b.Key));
            return unused;
        }

        /// <summary>Adds every application name referenced by a 1001 group in <paramref name="xdata"/> into <paramref name="target"/>.</summary>
        private static void CollectXDataApps(IReadOnlyList<DxfTypedValue> xdata, HashSet<string> target)
        {
            if (xdata == null)
            {
                return;
            }

            foreach (DxfTypedValue group in xdata)
            {
                if (group.TypeCode == 1001 && !string.IsNullOrWhiteSpace(group.Value))
                {
                    target.Add(group.Value.Trim());
                }
            }
        }

        /// <summary>
        /// Every application name referenced by a 1001 group in extended data across the drawing: entities (and their
        /// follower records such as VERTEX and ATTRIB) in model space, paper space and every block, BLOCK/ENDBLK records,
        /// every table and table record, and every object in the OBJECTS section (layouts, dictionaries, xrecords, groups).
        /// </summary>
        private static HashSet<string> UsedRegApps(DxfFile file)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void CollectItem(DxfItem item)
            {
                if (item == null || item.IsRemoved)
                {
                    return;
                }

                int records = file.RecordCount(item);

                for (int r = 0; r < records; r++)
                {
                    CollectXDataApps(file.XDataOf(item, r), used);
                }
            }

            void CollectSingle(DxfItem item)
            {
                if (item != null && !item.IsRemoved)
                {
                    CollectXDataApps(file.XDataOf(item), used);
                }
            }

            foreach (DxfItem item in file.ModelSpace)
            {
                CollectItem(item);
            }

            foreach (DxfItem item in file.PaperSpace)
            {
                CollectItem(item);
            }

            foreach (DxfFileBlock block in file.Blocks.Values)
            {
                CollectSingle(block.Head);
                CollectSingle(block.Tail);

                if (
                    block.Items != null
                    && !ReferenceEquals(block.Items, file.ModelSpace)
                    && !ReferenceEquals(block.Items, file.PaperSpace)
                )
                {
                    foreach (DxfItem item in block.Items)
                    {
                        CollectItem(item);
                    }
                }
            }

            foreach (string table in AllDxfTables)
            {
                CollectSingle(file.TableItem(table));

                foreach (DxfItem record in file.TableItems(table))
                {
                    CollectSingle(record);
                }
            }

            if (file.HoldsObjects)
            {
                foreach (var entry in file.ReadObjects())
                {
                    if (!entry.Value.Value)
                    {
                        CollectSingle(file.ObjectItem(entry.Key.ToString("X", CultureInfo.InvariantCulture)));
                    }
                }
            }

            return used;
        }

        /// <summary>Live APPID table records indexed by application name (case-insensitive), keeping the first record per name.</summary>
        private static Dictionary<string, DxfItem> RegAppsByName(DxfDatabase db)
        {
            var map = new Dictionary<string, DxfItem>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfItem item in db.File.TableItems("APPID"))
            {
                if (item.IsRemoved)
                {
                    continue;
                }

                string name = Lisp.LispDrawing.NameOfRecord(item);

                if (name.Length > 0 && !map.ContainsKey(name))
                {
                    map[name] = item;
                }
            }

            return map;
        }

        /// <summary>Finds a live APPID record by name (case-insensitive), using <paramref name="byName"/> when supplied.</summary>
        private static DxfItem FindRegApp(DxfDatabase db, string name, Dictionary<string, DxfItem> byName = null)
        {
            if (byName != null)
            {
                return byName.TryGetValue(name, out DxfItem found) && !found.IsRemoved ? found : null;
            }

            foreach (DxfItem item in db.File.TableItems("APPID"))
            {
                if (
                    !item.IsRemoved
                    && string.Equals(Lisp.LispDrawing.NameOfRecord(item), name, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>Erases a registered application by name from the APPID table.</summary>
        private static void EraseRegApp(DxfDatabase db, string name)
        {
            DxfItem item = FindRegApp(db, name);

            if (item != null)
            {
                db.File.RemoveTableRecord(item, "APPID");
            }
        }

        private static bool IsDependentRecord(DxfItem item)
        {
            foreach (DxfTypedValue group in item.Groups)
            {
                if (
                    group.TypeCode == 70
                    && int.TryParse(
                        group.Value.Trim(),
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int flags
                    )
                )
                {
                    return (flags & 16) != 0;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether layer Defpoints has no references and can be purged (AutoCAD 2021 purges Defpoints when nothing in
        /// the drawing references it, even though GeometryHelper's <see cref="DxfDatabase.Purge(IReadOnlyList{DxfDBObject})"/> keeps it).
        /// </summary>
        private static bool CanPurgeDefpoints(DxfDatabase db, DxfLayerTableRecord layer)
        {
            if (
                layer == null
                || layer.IsErased
                || layer.IsDependent
                || string.Equals(layer.Name, db.Clayer, StringComparison.OrdinalIgnoreCase)
                || db.File.PointedAt(layer.Handle)
            )
            {
                return false;
            }

            var counts = new int[1];
            db.CountHardReferences(new DxfDBObject[] { layer }, counts);
            return counts[0] == 0;
        }

        /// <summary>-PURGE Zero-length geometry and Empty text objects: the entities of every space and block of no length, or of no text, erased.</summary>
        private static void PurgeEntities(CadCommandContext c, bool geometry)
        {
            List<string> found = FoundEntities(c, geometry);
            string what = geometry ? "zero-length geometry object" : "empty text object"; // not translated: the name of the edit

            if (found.Count > 0 && EraseEntities(c, found, what))
            {
                c.Write(
                    geometry
                        ? CadTexts.Plural("cmd.purge.zero-length-deleted", found.Count)
                        : CadTexts.Plural("cmd.purge.empty-text-deleted", found.Count)
                );
            }
        }

        /// <summary>The handles of the entities of every space and block of no length, or of no text, in ordinal order.</summary>
        private static List<string> FoundEntities(CadCommandContext c, bool geometry)
        {
            double tolerance = c.Session.Tolerance.EqualPoint;
            var found = new List<string>();

            foreach (DxfBlockTableRecord block in c.Database.BlockTable)
            {
                if (block.IsFromExternalReference)
                {
                    continue;
                }

                foreach (DxfEntity entity in block)
                {
                    if (
                        entity.Handle != null
                        && !CadLayerEditor.IsLocked(c.Database, entity.Layer)
                        && (geometry ? IsZeroLength(entity, tolerance) : IsEmptyText(entity))
                    )
                    {
                        found.Add(entity.Handle);
                    }
                }
            }

            found.Sort(StringComparer.OrdinalIgnoreCase);
            return found;
        }

        /// <summary>Erases entities found by <see cref="FoundEntities"/>, one edit; whether it was made, true where there were none.</summary>
        private static bool EraseEntities(CadCommandContext c, List<string> found, string what)
        {
            if (found.Count > 0)
            {
                var records = new List<CadEditRecord>();

                foreach (string handle in found)
                {
                    // An entity of a block is no entity of a space, which the gate asks about; it goes as a change of the tables.
                    records.Add(
                        c.Document.FindEntity(handle) != null
                            ? new CadEditRecord(CadEditRecordKind.Erased, handle)
                            // not translated: the name of an edit, read by programs
                            : new CadEditRecord(CadEditRecordKind.TableChanged, null, "Purge " + what, handle, null)
                    );
                }

                CadEditResult result = c.Apply(records, s =>
                {
                    foreach (string handle in found)
                    {
                        if (s.IsHandled(handle))
                        {
                            continue;
                        }

                        if (
                            s.Database.TryGetObject(handle, out DxfDBObject value)
                            && value is DxfEntity entity
                            && !entity.IsErased
                        )
                        {
                            entity.Erase();
                        }
                    }
                });

                return result.Succeeded;
            }

            return true;
        }

        private static bool IsZeroLength(DxfEntity entity, double tolerance)
        {
            switch (entity)
            {
                case DxfLine line:
                    return line.StartPoint.DistanceTo(line.EndPoint) <= tolerance;
                case DxfArc arc:
                    return arc.Radius <= 0.0 || arc.Length <= tolerance;
                case DxfCircle circle:
                    return circle.Radius <= 0.0 || 2.0 * Math.PI * circle.Radius <= tolerance;
                case DxfEllipse ellipse:
                    return IsZeroLengthEllipse(ellipse, tolerance);
                case DxfPolyline polyline:
                    return polyline.Length <= tolerance;
                case DxfPolyline2d polyline2d:
                    return polyline2d.Length <= tolerance;
                case DxfPolyline3d polyline3d:
                    return polyline3d.Length <= tolerance;
                case DxfSpline spline:
                    return IsZeroLengthSpline(spline, tolerance);
                default:
                    return false;
            }
        }

        private static bool IsZeroLengthEllipse(DxfEllipse ellipse, double tolerance)
        {
            const double Turn = 2.0 * Math.PI;
            double major;
            double ratio;
            double start;
            double end;

            if (ellipse.Item != null)
            {
                // Read 11/21/31 (major axis), 40 (ratio), 41 (start) and 42 (end) in one pass instead of five property scans.
                double mx = 1.0;
                double my = 0.0;
                double mz = 0.0;
                ratio = 1.0;
                start = 0.0;
                end = Turn;

                foreach (DxfTypedValue group in ellipse.Item.Groups)
                {
                    int code = group.TypeCode;

                    if (code == 1001)
                    {
                        break;
                    }

                    switch (code)
                    {
                        case 11:
                            mx = ParseDxfDouble(group.Value, 1.0);
                            break;
                        case 21:
                            my = ParseDxfDouble(group.Value, 0.0);
                            break;
                        case 31:
                            mz = ParseDxfDouble(group.Value, 0.0);
                            break;
                        case 40:
                            ratio = ParseDxfDouble(group.Value, 1.0);
                            break;
                        case 41:
                            start = ParseDxfDouble(group.Value, 0.0);
                            break;
                        case 42:
                            end = ParseDxfDouble(group.Value, Turn);
                            break;
                    }
                }

                major = Math.Sqrt(mx * mx + my * my + mz * mz);

                if (end <= start)
                {
                    double turns = Math.Floor((start - end) / Turn) + 1.0;
                    end += turns * Turn;

                    if (end <= start)
                    {
                        end += Turn;
                    }
                }
            }
            else
            {
                major = ellipse.MajorRadius;
                ratio = ellipse.RadiusRatio;
                start = ellipse.StartParam;
                end = ellipse.EndParam;
            }

            if (major <= 0.0 || ratio <= 0.0)
            {
                return true;
            }

            double swept = end - start;

            if (swept <= 0.0)
            {
                return true;
            }

            // Arc length is at least min(major, minor) * swept; reject non-zero ellipses in O(1) before trig or integration.
            double minor = major * ratio;

            if (Math.Min(major, minor) * swept > tolerance)
            {
                return false;
            }

            GeoPoint3 startPoint = ellipse.GetPointAtParameter(start);

            if (
                startPoint.DistanceTo(ellipse.GetPointAtParameter(end)) > tolerance
                || startPoint.DistanceTo(ellipse.GetPointAtParameter(start + 0.5 * swept)) > tolerance
                || startPoint.DistanceTo(ellipse.GetPointAtParameter(start + 0.25 * swept)) > tolerance
            )
            {
                return false;
            }

            return ellipse.GetDistanceAtParameter(end) <= tolerance;
        }

        private static double ParseDxfDouble(string text, double fallback) =>
            double.TryParse(
                text,
                NumberStyles.Float | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out double value
            )
                ? value
                : fallback;

        private static bool IsZeroLengthSpline(DxfSpline spline, double tolerance)
        {
            // Fast clamped-endpoint reject in one scan of the DXF groups (avoids building DxfNurbs for open non-rational
            // control-point splines whose start and end control points are already farther apart than tolerance).
            if (spline.Item != null && FastRejectOpenClampedSpline(spline.Item, tolerance))
            {
                return false;
            }

            try
            {
                double start = spline.StartParam;
                double end = spline.EndParam;

                if (end > start)
                {
                    // A curve is at least as long as the straight distance between any two of its points:
                    // reject open splines by start/end chord and closed or returning splines by interior samples
                    // before calling numerical arc-length integration.
                    GeoPoint3 startPoint = spline.GetPointAtParameter(start);

                    if (startPoint.DistanceTo(spline.GetPointAtParameter(end)) > tolerance)
                    {
                        return false;
                    }

                    double span = end - start;

                    if (
                        startPoint.DistanceTo(spline.GetPointAtParameter(start + 0.5 * span)) > tolerance
                        || startPoint.DistanceTo(spline.GetPointAtParameter(start + 0.25 * span)) > tolerance
                        || startPoint.DistanceTo(spline.GetPointAtParameter(start + 0.75 * span)) > tolerance
                    )
                    {
                        return false;
                    }

                    return spline.GetDistanceAtParameter(end) <= tolerance;
                }
            }
            catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
            {
                // Fall back to control/fit point collapse for degenerate splines with unusable knots.
            }

            return PointsWithinTolerance(spline.ControlPoints, spline.FitPoints, tolerance);
        }

        /// <summary>
        /// Returns true when the raw SPLINE record is a valid clamped, non-periodic, non-rational control-point B-spline
        /// with no fit points whose first and last control points (= exact curve endpoints) are farther apart than
        /// <paramref name="tolerance"/>. This hand parser only ever answers "not zero-length" (true); any other spline
        /// returns false and falls through to the NURBS path.
        /// </summary>
        private static bool FastRejectOpenClampedSpline(DxfItem item, double tolerance)
        {
            int flags = 0;
            bool sawFlags = false;
            int degree = 3;
            bool sawDegree = false;
            int controlCount = 0;
            double firstX = 0.0;
            double firstY = 0.0;
            double firstZ = 0.0;
            string lastXText = null;
            string lastYText = null;
            string lastZText = null;
            int knotCount = 0;
            double firstKnot = 0.0;
            double prevKnot = double.NegativeInfinity;
            int startKnotMult = 0;
            bool inStartKnotRun = true;
            double lastKnot = 0.0;
            int endKnotMult = 0;

            foreach (DxfTypedValue group in item.Groups)
            {
                int code = group.TypeCode;

                if (code == 1001)
                {
                    break;
                }

                switch (code)
                {
                    case 70:
                        if (!sawFlags)
                        {
                            sawFlags = true;

                            if (
                                int.TryParse(
                                    group.Value.Trim(),
                                    NumberStyles.Integer,
                                    CultureInfo.InvariantCulture,
                                    out int parsedFlags
                                )
                            )
                            {
                                flags = parsedFlags;
                            }

                            // Periodic (2), rational (4) or fit-by-knots (1024): fall through to exact NURBS path.
                            if ((flags & (2 | 4 | 1024)) != 0)
                            {
                                return false;
                            }
                        }

                        break;
                    case 71:
                        if (!sawDegree)
                        {
                            sawDegree = true;

                            if (
                                int.TryParse(
                                    group.Value.Trim(),
                                    NumberStyles.Integer,
                                    CultureInfo.InvariantCulture,
                                    out int parsedDegree
                                )
                            )
                            {
                                degree = parsedDegree;
                            }
                        }

                        break;
                    case 11:
                    case 41:
                        // Fit points or explicit weights: fall through to exact NURBS path.
                        return false;
                    case 10:
                        controlCount++;
                        lastXText = group.Value;
                        lastYText = null;
                        lastZText = null;

                        if (controlCount == 1)
                        {
                            firstX = ParseDxfDouble(group.Value, 0.0);
                        }

                        break;
                    case 20:
                        if (controlCount > 0)
                        {
                            lastYText = group.Value;

                            if (controlCount == 1)
                            {
                                firstY = ParseDxfDouble(group.Value, 0.0);
                            }
                        }

                        break;
                    case 30:
                        if (controlCount > 0)
                        {
                            lastZText = group.Value;

                            if (controlCount == 1)
                            {
                                firstZ = ParseDxfDouble(group.Value, 0.0);
                            }
                        }

                        break;
                    case 40:
                        double knot = ParseDxfDouble(group.Value, double.NaN);

                        if (double.IsNaN(knot) || double.IsInfinity(knot) || knot < prevKnot)
                        {
                            return false;
                        }

                        if (knotCount == 0)
                        {
                            firstKnot = knot;
                            startKnotMult = 1;
                            lastKnot = knot;
                            endKnotMult = 1;
                        }
                        else
                        {
                            if (inStartKnotRun)
                            {
                                if (knot == firstKnot)
                                {
                                    startKnotMult++;
                                }
                                else
                                {
                                    inStartKnotRun = false;
                                }
                            }

                            if (knot == lastKnot)
                            {
                                endKnotMult++;
                            }
                            else
                            {
                                lastKnot = knot;
                                endKnotMult = 1;
                            }
                        }

                        prevKnot = knot;
                        knotCount++;
                        break;
                }
            }

            if (
                degree < 1
                || controlCount < degree + 1
                || knotCount != controlCount + degree + 1
                || startKnotMult < degree + 1
                || endKnotMult < degree + 1
                || lastKnot <= firstKnot
            )
            {
                return false;
            }

            double dx = ParseDxfDouble(lastXText, 0.0) - firstX;
            double dy = (lastYText != null ? ParseDxfDouble(lastYText, 0.0) : 0.0) - firstY;
            double dz = (lastZText != null ? ParseDxfDouble(lastZText, 0.0) : 0.0) - firstZ;
            return dx * dx + dy * dy + dz * dz > tolerance * tolerance;
        }

        private static bool PointsWithinTolerance(
            IReadOnlyList<GeoPoint3> firstSet,
            IReadOnlyList<GeoPoint3> secondSet,
            double tolerance
        )
        {
            bool hasFirst = false;
            GeoPoint3 first = default;

            foreach (GeoPoint3 point in firstSet)
            {
                if (!hasFirst)
                {
                    first = point;
                    hasFirst = true;
                }
                else if (first.DistanceTo(point) > tolerance)
                {
                    return false;
                }
            }

            foreach (GeoPoint3 point in secondSet)
            {
                if (!hasFirst)
                {
                    first = point;
                    hasFirst = true;
                }
                else if (first.DistanceTo(point) > tolerance)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsEmptyText(DxfEntity entity)
        {
            switch (entity)
            {
                case DxfAttributeDefinition _:
                    return false;
                case DxfDBText text:
                    return string.IsNullOrWhiteSpace(text.TextString);
                case DxfMText mtext:
                    return string.IsNullOrWhiteSpace(mtext.Text);
                default:
                    return false;
            }
        }
    }
}
