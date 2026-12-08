using System;
using System.Collections.Generic;
using System.Globalization;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// -PURGE, in AutoCAD's words: the named objects of a kind nothing uses, those whose names match a pattern, each asked
    /// about where the names are to be verified, then deleted in one undo step, again and again until nothing more is, so
    /// that a block holding the only INSERT of another takes that one with it; or the lines, arcs and polylines of no length
    /// and the texts of no content. What AutoCAD keeps is never purged: layer 0 and Defpoints, the linetypes ByLayer, ByBlock
    /// and Continuous, the styles Standard and the current ones, the blocks of the spaces and layouts, the plot style Normal
    /// and every visual style, as <see cref="DxfDatabase.Purge"/> keeps them. A group is purged when it holds nothing, named
    /// or not: one never given a member, or whose members were all erased.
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
            "Zero-length geometry",
            "Empty text objects",
            "Orphaned data",
            "All",
        };

        /// <summary>
        /// The named kinds -PURGE All goes through, in the order AutoCAD 2021 says them, each its keyword, its name and its name of
        /// several. Mlinestyles, MAterials, DEtailviewstyles and SEctionviewstyles are asked and said, and the presenter purges
        /// none of them; Regapps is purged by its own option (left out of All as AutoCAD leaves it), removing registered
        /// applications whose names no extended data in the drawing uses and keeping ACAD.
        /// </summary>
        private static readonly string[][] PurgeKinds =
        {
            new[] { "Blocks", "block", "blocks" },
            new[] { "LAyers", "layer", "layers" },
            new[] { "LTypes", "linetype", "linetypes" },
            new[] { "textSTyles", "text style", "text styles" },
            new[] { "SHapes", "shape file", "shape files" },
            new[] { "Dimstyles", "dimension style", "dimension styles" },
            new[] { "Mlinestyles", "mlinestyle", "mlinestyles" },
            new[] { "Plotstyles", "plotstyle", "plotstyles" },
            new[] { "Tablestyles", "table style", "table styles" },
            new[] { "MAterials", "material", "materials" },
            new[] { "Visualstyles", "visual style", "visual styles" },
            new[] { "MUltileaderstyles", "multileader style", "multileader styles" },
            new[] { "Groups", "group", "groups" },
            new[] { "DEtailviewstyles", "Detail view style", "Detail view styles" },
            new[] { "SEctionviewstyles", "Section view style", "Section view styles" },
            new[] { "Regapps", "registered application", "registered applications" },
        };

        /// <summary>
        /// -PURGE, as AutoCAD 2021 asks it: "Nested items = Off    Orphaned data = Off", "Enter type of unused objects to purge
        /// [...]:", then for a named kind "Enter name(s) to purge &lt;*&gt;:" and "Verify each name to be purged? [Yes/No] &lt;Y&gt;:",
        /// each name then asked <c>Purge layer "X"? &lt;N&gt;</c>; at the end each kind says what it deleted, or that it found none.
        /// Orphaned data says "No orphaned data found.".
        /// </summary>
        private static IEnumerable<CadPrompt> PurgeTyped(CadCommandContext c)
        {
            c.Write("Nested items = Off    Orphaned data = Off");
            yield return CadPrompt.ForKeyword("Enter type of unused objects to purge", PurgeOptions);

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;

            if (option == "Orphaned data")
            {
                c.Write("No orphaned data found.");
                yield break;
            }

            if (option == "Zero-length geometry" || option == "Empty text objects")
            {
                PurgeEntities(c, option == "Zero-length geometry");
                yield break;
            }

            yield return CadPrompt.ForString("Enter name(s) to purge", "*");
            string pattern =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim() : "*";
            yield return CadPrompt.ForKeyword("Verify each name to be purged?", new[] { "Yes", "No" }, "Y");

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

            // Each name purged, its kind and its name, over every pass; and the names the user kept, not asked again. A pass
            // finds what nothing uses, asks, and purges it; the next finds what that purge left unused, as a block holding the
            // only INSERT of another, until a pass purges nothing.
            var purged = new List<KeyValuePair<string[], string>>();
            var declined = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var found = new HashSet<string[]>();

            while (true)
            {
                var chosen = new List<KeyValuePair<string[], string>>();

                foreach (string[] kind in kinds)
                {
                    List<KeyValuePair<string, DxfDBObject>> unused = Unused(c, kind[0], pattern);

                    if (unused.Count > 0)
                    {
                        found.Add(kind);
                    }

                    foreach (KeyValuePair<string, DxfDBObject> item in unused)
                    {
                        if (declined.Contains(kind[0] + "|" + item.Key))
                        {
                            continue;
                        }

                        if (verify)
                        {
                            yield return CadPrompt
                                .ForKeyword("Purge " + kind[1] + " \"" + item.Key + "\"?", new string[0], "N")
                                .Hiding("Yes", "No")
                                .WithoutColon();

                            if (c.Input.Kind != CadInputKind.Keyword)
                            {
                                yield break;
                            }

                            if (!c.Input.Is("Yes"))
                            {
                                declined.Add(kind[0] + "|" + item.Key);
                                continue;
                            }
                        }

                        chosen.Add(new KeyValuePair<string[], string>(kind, item.Key));
                    }
                }

                if (chosen.Count == 0 || !ErasePurged(c, chosen))
                {
                    break;
                }

                purged.AddRange(chosen);
            }

            WritePurged(c, kinds, purged, found, !verify);
        }

        /// <summary>Erases named objects, each by its kind and name, as one edit; whether it was made.</summary>
        private static bool ErasePurged(CadCommandContext c, List<KeyValuePair<string[], string>> chosen)
        {
            var records = new List<CadEditRecord>();

            foreach (KeyValuePair<string[], string> pair in chosen)
            {
                records.Add(
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Purge " + pair.Key[1], pair.Value, null)
                );
            }

            return c.Apply(records, s =>
            {
                foreach (KeyValuePair<string[], string> pair in chosen)
                {
                    EraseNamed(s.Database, pair.Key[0], pair.Value);
                }
            }).Succeeded;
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
                int count = 0;

                foreach (KeyValuePair<string[], string> pair in purged)
                {
                    if (pair.Key == kind)
                    {
                        if (reportDeleted)
                        {
                            c.Write("Deleting " + kind[1] + " \"" + pair.Value + "\".");
                        }

                        count++;
                    }
                }

                if (count > 0)
                {
                    if (reportDeleted)
                    {
                        c.Write(
                            count.ToString(CultureInfo.InvariantCulture)
                                + " "
                                + (count == 1 ? kind[1] : kind[2])
                                + " deleted."
                        );
                    }
                }
                else if (found != null && !found.Contains(kind))
                {
                    c.Write("No unreferenced " + kind[2] + " found.");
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

        /// <summary>The objects of a kind nothing uses whose names match a pattern, in ordinal order of their names, those AutoCAD keeps left out.</summary>
        private static List<KeyValuePair<string, DxfDBObject>> Unused(CadCommandContext c, string kind, string pattern)
        {
            if (kind == "Regapps")
            {
                return UnusedRegApps(c.Database, pattern);
            }

            DxfDatabase db = c.Database;
            var candidates = new List<KeyValuePair<string, DxfDBObject>>();

            // A group is used by nothing; it is purged for holding nothing.
            bool empty = kind == "Groups";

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
                        if (!block.IsLayout && !block.Name.StartsWith("*", StringComparison.Ordinal))
                        {
                            candidates.Add(new KeyValuePair<string, DxfDBObject>(block.Name, block));
                        }
                    }

                    break;
                case "Dimstyles":
                    foreach (DxfDimStyleTableRecord style in db.DimStyleTable)
                    {
                        if (!string.Equals(style.Name, db.Dimstyle, StringComparison.OrdinalIgnoreCase))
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
                    foreach (DxfGroup group in c.Document.Groups())
                    {
                        if (group.NumEntities == 0)
                        {
                            candidates.Add(new KeyValuePair<string, DxfDBObject>(group.Name, group));
                        }
                    }

                    break;
            }

            var unused = new List<KeyValuePair<string, DxfDBObject>>();

            if (candidates.Count == 0)
            {
                return unused;
            }

            var objects = new List<DxfDBObject>();

            foreach (KeyValuePair<string, DxfDBObject> candidate in candidates)
            {
                objects.Add(candidate.Value);
            }

            var free = new HashSet<DxfDBObject>(empty ? objects : db.Purge(objects));

            foreach (KeyValuePair<string, DxfDBObject> candidate in candidates)
            {
                if (free.Contains(candidate.Value) && CadWildcard.IsMatch(candidate.Key, pattern, true))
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

        /// <summary>Erases a named object of a kind, found again by its name in the drawing as it stands.</summary>
        private static void EraseNamed(DxfDatabase db, string kind, string name)
        {
            switch (kind)
            {
                case "Blocks":
                    db.BlockTable[name].Erase();
                    break;
                case "Dimstyles":
                    db.DimStyleTable[name].Erase();
                    break;
                case "LAyers":
                    db.LayerTable[name].Erase();
                    break;
                case "LTypes":
                    db.LinetypeTable[name].Erase();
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

        /// <summary>-PURGE Zero-length geometry and Empty text objects: the entities of every space and block of no length, or of no text, erased.</summary>
        private static void PurgeEntities(CadCommandContext c, bool geometry)
        {
            List<string> found = FoundEntities(c, geometry);
            string what = geometry ? "zero-length geometry object" : "empty text object";

            if (EraseEntities(c, found, what))
            {
                c.Write(
                    found.Count.ToString(CultureInfo.InvariantCulture)
                        + " "
                        + what
                        + (found.Count == 1 ? string.Empty : "s")
                        + " deleted."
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
                    if (entity.Handle != null && (geometry ? IsZeroLength(entity, tolerance) : IsEmptyText(entity)))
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
                    return arc.Radius <= tolerance || arc.Length <= tolerance;
                case DxfCircle circle:
                    return circle.Radius <= tolerance;
                case DxfPolyline polyline:
                    return polyline.Length <= tolerance;
                default:
                    return false;
            }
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
