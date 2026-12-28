using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The records of the layers of an external reference (<c>grid|WALL</c>) and what the drawing has changed of them, kept
    /// as AutoCAD 2021 keeps them: the bits of the 1071 of the layer's extended data of the application
    /// <c>AcXRefLayerPropertyOverride</c>, each set when the drawing changes that property. AutoCAD 2021, changing one
    /// property at a time of <c>b|WALL</c> with -LAYER and writing the drawing out, sets 1 for Off, 2 Freeze, 4 Lock, 8 Plot,
    /// 16 and 256 Color, 32 Ltype, 64 LWeight, 128 TRansparency and 1024 Description, and writes 0 for a layer it has not
    /// changed. Under VISRETAIN 1 the record is kept whole on reload, as VISRETAINMODE 0, AutoCAD's default, syncs nothing;
    /// under VISRETAIN 0 the file's properties replace it on reload and the bits go back to 0, and unloading takes it out.
    /// </summary>
    internal static class CadXrefLayers
    {
        internal const string Application = "AcXRefLayerPropertyOverride";
        internal const int Off = 1;
        internal const int Frozen = 2;
        internal const int Locked = 4;
        internal const int Plot = 8;
        internal const int Color = 16 | 256;
        internal const int Linetype = 32;
        internal const int LineWeight = 64;
        internal const int Transparency = 128;
        internal const int Description = 1024;

        /// <summary>The bits a layer of an external reference has, null where it keeps none, as a layer AutoCAD wrote before 2018 keeps none.</summary>
        internal static int? Overrides(DxfLayerTableRecord layer)
        {
            IReadOnlyList<DxfTypedValue> data = layer.GetXDataForApplication(Application);

            for (int i = 1; data != null && i < data.Count; i++)
            {
                if (
                    data[i].TypeCode == 1071
                    && int.TryParse(
                        data[i].Value,
                        System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out int bits
                    )
                )
                {
                    return bits;
                }
            }

            return null;
        }

        /// <summary>
        /// Writes into a drawing the records AutoCAD 2021 writes there for an external reference it loads, or says whether any
        /// is to be written (<paramref name="write"/> false): for each linetype of the drawing referenced but ByBlock, ByLayer
        /// and Continuous, <c>x|DASHED</c> with its description and dashes; for each layer but 0, <c>x|WALL</c> with its colour,
        /// linetype (<c>x|DASHED</c>, or ByLayer, ByBlock and Continuous as they are), lineweight, on, frozen, locked, plotted,
        /// transparency and description, and the 1071 0 of <see cref="Application"/>; each flagged 48, dependent and resolved.
        /// AutoCAD 2021's -XREF Attach of x.dwg, its layer WALL green on DASHED, wrote <c>2 x|DASHED, 70 48</c> and <c>2 x|WALL,
        /// 70 48, 62 3, 6 x|DASHED</c> with <c>1001 AcXRefLayerPropertyOverride, 1071 0</c>. A record the drawing has already
        /// keeps what it has, as AutoCAD 2021's reload keeps it under VISRETAIN 1, and is flagged 48 again; one a reference
        /// nested in the drawing referenced brought (a name with a | in it there) is left out of it, the drawing nested being
        /// brought on its own instead: AutoCAD 2021's console, the host attaching or overlaying na.dwg, which attaches nb.dwg,
        /// wrote <c>na|WALLA</c> and <c>nb|WALLB</c>, <c>nb|ROOFB</c> on <c>nb|DASHED</c> and the linetype <c>nb|DASHED</c>
        /// alike (flag 48, 1071 0), named after the reference they are in and not <c>na|nb|WALLB</c>, down to any depth; one
        /// nb overlaid in na, one no INSERT of na places and one whose file is not found it wrote none for. It wrote the block of
        /// each reference nested too, <c>nb</c> flagged 36 and holding the path na holds for it, and <c>*U1</c> flagged 1 where
        /// na overlays one, placed or not (<c>*U2</c> for one nb overlays, and so on down the references: the block of the
        /// level its drawing stands at, once however many that drawing overlays); the layers and linetypes it wrote only for
        /// those it brought.
        /// </summary>
        /// <param name="host">The drawing that references.</param>
        /// <param name="xref">The name of the reference.</param>
        /// <param name="referenced">The drawing it names.</param>
        /// <param name="write">Whether to write the records; false only says whether any is to be written.</param>
        /// <param name="xrefs">The manager that reads the drawings nested in the one referenced.</param>
        /// <param name="folder">The folder of the file of the drawing referenced, which its nested references are looked for from.</param>
        internal static bool Bring(
            DxfDatabase host,
            string xref,
            DxfDatabase referenced,
            bool write,
            CadXrefManager xrefs,
            string folder
        )
        {
            bool changes = BringOwn(host, xref, referenced, write);
            var overlays = new SortedSet<int>();

            foreach (
                (string name, DxfDatabase nested, string saved) in xrefs.NestedDrawings(
                    referenced,
                    folder,
                    xref,
                    overlays
                )
            )
            {
                changes |= BringBlock(host, name, saved, write);
                changes |= BringOwn(host, name, nested, write);
            }

            foreach (int level in overlays)
            {
                changes |= BringOverlayBlock(host, level, write);
            }

            return changes;
        }

        // The block of a reference nested in the drawing referenced, which AutoCAD 2021 wrote in the host unplaced, with the
        // path the drawing that places it holds for it.
        private static bool BringBlock(DxfDatabase host, string name, string saved, bool write)
        {
            if (host.BlockTable.Has(name) || string.IsNullOrEmpty(saved))
            {
                return false;
            }

            if (write)
            {
                try
                {
                    host.AttachXref(saved, name).SetXrefResolved(true);
                }
                catch (ArgumentException e)
                {
                    GeometryHelperLog.Debug(
                        "CadXrefLayers: no block is written for the nested " + name + ": " + e.Message
                    );
                    return false;
                }
            }

            return true;
        }

        // The anonymous block AutoCAD 2021 wrote for the overlays of the drawing at a level, *U1 for those of the drawing
        // referenced: the library names such a block the first number that is free, so only the next one is written.
        private static bool BringOverlayBlock(DxfDatabase host, int level, bool write)
        {
            string name = "*U" + level.ToString(CultureInfo.InvariantCulture);
            int free = 1;

            while (host.BlockTable.Has("*U" + free.ToString(CultureInfo.InvariantCulture)))
            {
                free++;
            }

            if (host.BlockTable.Has(name) || free != level)
            {
                return false;
            }

            if (write)
            {
                host.BlockTable.Add(new DxfBlockTableRecord { Name = "*U" });
            }

            return true;
        }

        /// <summary>
        /// Gives a drawing as read the records of the text styles and dimension styles of its references, as AutoCAD 2021
        /// makes them on opening it: those of every reference loaded and found, and of the references nested in it. Its file
        /// holds those something is written in alone, so this is part of reading it, done when first looked for
        /// (<see cref="CadDocument.EnsureReferenceStyles"/>): no edit, and nothing to undo.
        /// </summary>
        internal static void BringStyles(CadDocument document)
        {
            DxfDatabase host = document.Database;
            List<DxfBlockTableRecord> blocks = host
                .BlockTable.Where(b => b.IsFromExternalReference && !b.IsLayout && !IsBlockUnloaded(host, b.Name))
                .OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.Name, StringComparer.Ordinal)
                .ToList();

            var brought = new List<KeyValuePair<string, DxfDatabase>>();

            // Each name once: a host holds a block of a reference nested in another (as AutoCAD 2021 writes it), so that it
            // comes both by itself, which counts, and with the reference that places it.
            var nestedBrought = new List<KeyValuePair<string, DxfDatabase>>();

            foreach (DxfBlockTableRecord block in blocks)
            {
                try
                {
                    CadXrefContent content = document.Xrefs.ContentOf(block, document.DrawingFolder, out _);

                    if (content?.Database == null)
                    {
                        continue;
                    }

                    brought.Add(new KeyValuePair<string, DxfDatabase>(block.Name, content.Database));
                    string folder = Path.GetDirectoryName(content.FullPath);

                    foreach (
                        (string name, DxfDatabase nested, string _) in document.Xrefs.NestedDrawings(
                            content.Database,
                            folder,
                            block.Name
                        )
                    )
                    {
                        nestedBrought.Add(new KeyValuePair<string, DxfDatabase>(name, nested));
                    }
                }
                catch (Exception e)
                {
                    // A drawing referenced that cannot be read gives no style; what looked for one goes on all the same.
                    GeometryHelperLog.Warn(
                        "CadXrefLayers: the styles of " + block.Name + " are not read: " + e.Message
                    );
                }
            }

            var taken = new HashSet<string>(brought.Select(r => r.Key), StringComparer.OrdinalIgnoreCase);
            brought.AddRange(nestedBrought.Where(r => taken.Add(r.Key)));
            host.BringReferenceStyles(brought);
        }

        /// <summary>
        /// Flags 16 the layers and linetypes of a DXF named after an external reference it holds, as xr|WALL with the reference
        /// xr, whose flags another program left off. AutoCAD 2021 discards such a DXF, so the record can only be the reference's;
        /// in a DWG it keeps one as the drawing's own, and this is not asked of a DWG.
        /// </summary>
        internal static void FlagUnflagged(DxfDatabase host)
        {
            List<DxfLayerTableRecord> layers = host
                .LayerTable.Where(l => !l.IsDependent && l.Name.IndexOf('|') > 0)
                .ToList();
            List<DxfLinetypeTableRecord> linetypes = host
                .LinetypeTable.Where(l => !l.IsDependent && l.Name.IndexOf('|') > 0)
                .ToList();

            if (layers.Count == 0 && linetypes.Count == 0)
            {
                return;
            }

            var references = new HashSet<string>(
                host.BlockTable.Where(b => b.IsFromExternalReference).Select(b => b.Name),
                StringComparer.OrdinalIgnoreCase
            );
            bool Of(string name) => references.Contains(name.Substring(0, name.LastIndexOf('|')));

            foreach (DxfLinetypeTableRecord linetype in linetypes.Where(l => Of(l.Name)))
            {
                linetype.SetDependent(true, linetype.IsResolved);
            }

            foreach (DxfLayerTableRecord layer in layers.Where(l => Of(l.Name)))
            {
                layer.SetDependent(true, layer.IsResolved);
            }
        }

        // The records of the drawing a reference names, those of the references it places not included.
        private static bool BringOwn(DxfDatabase host, string xref, DxfDatabase referenced, bool write)
        {
            bool changes = Resolve(host, xref, true, write);

            foreach (DxfLinetypeTableRecord linetype in referenced.LinetypeTable)
            {
                string own = linetype.Name;

                if (IsAutoCadsLinetype(own) || own.IndexOf('|') >= 0)
                {
                    continue;
                }

                string name = xref + "|" + own;

                if (host.LinetypeTable.Has(name))
                {
                    DxfLinetypeTableRecord kept = host.LinetypeTable[name];

                    // One of the drawing's own with the reference's name stays its own, as AutoCAD 2021 keeps an own x|zl.
                    if (!kept.IsDependent)
                    {
                        continue;
                    }

                    changes |= !kept.IsResolved;

                    if (write)
                    {
                        kept.SetDependent(true, true);
                    }

                    continue;
                }

                changes = true;

                if (write)
                {
                    var made = new DxfLinetypeTableRecord
                    {
                        Name = name,
                        AsciiDescription = linetype.AsciiDescription,
                        NumDashes = linetype.NumDashes,
                    };

                    // The dashes by their lengths: a shape or a text of a dash is drawn from the drawing referenced, whose text
                    // styles AutoCAD writes no record of here.
                    for (int i = 0; i < made.NumDashes; i++)
                    {
                        made.SetDashLengthAt(i, linetype.DashLengthAt(i));
                    }

                    made.PatternLength = linetype.PatternLength;
                    made.SetDependent(true, true);
                    host.LinetypeTable.Add(made);
                }
            }

            // The text styles and dimension styles after the linetypes, which a dimension style draws by.
            changes |= host.BringReferenceStyles(referenced, xref, write);

            foreach (DxfLayerTableRecord layer in referenced.LayerTable)
            {
                string own = layer.Name;

                // A layer of AutoCAD's own, *ADSK_CONSTRAINTS, is none of the reference's: AutoCAD 2021 writes no x|*ADSK_...
                if (own == "0" || own.StartsWith("*", StringComparison.Ordinal) || own.IndexOf('|') >= 0)
                {
                    continue;
                }

                string name = xref + "|" + own;

                if (host.LayerTable.Has(name))
                {
                    DxfLayerTableRecord kept = host.LayerTable[name];

                    if (!kept.IsDependent)
                    {
                        continue;
                    }

                    changes |= !kept.IsResolved;

                    if (write)
                    {
                        kept.SetDependent(true, true);
                    }

                    // Under VISRETAIN 0 the file's properties replace the drawing's, and nothing stays marked changed, as
                    // AutoCAD 2021's reload wrote x|WALL red in the drawing back as the file's blue with 1071 0.
                    if (!host.Visretain)
                    {
                        changes |= Copy(host, xref, layer, kept, write) || (Overrides(kept) ?? 0) != 0;

                        if (write)
                        {
                            kept.XData = new[] { new DxfTypedValue(1001, Application), new DxfTypedValue(1071, "0") };
                        }
                    }

                    continue;
                }

                changes = true;

                if (write)
                {
                    Add(host, xref, name, layer);
                }
            }

            return changes;
        }

        /// <summary>
        /// Flags the layers and linetypes of an external reference 16 alone, as AutoCAD 2021 flags them once it is unloaded
        /// under VISRETAIN 1; under VISRETAIN 0 takes them out, as it took out x|WALL and x|DASHED. Gives whether anything
        /// changes. The references nested in it, named by <paramref name="nested"/> (those no other reference holds in use),
        /// go the same way: AutoCAD 2021's console, unloading na.dwg that attached nb.dwg, flagged <c>na|WALLA</c>, <c>nb|WALLB</c>,
        /// <c>nb|ROOFB</c> and <c>nb|DASHED</c> 16 alike.
        /// </summary>
        internal static bool Unresolve(DxfDatabase host, string xref, bool write, IEnumerable<string> nested)
        {
            bool changes = UnresolveOwn(host, xref, write, true);

            foreach (string name in nested)
            {
                changes |= UnresolveOwn(host, name, write, false);
            }

            return changes;
        }

        /// <summary>
        /// Takes out the external references nested in one that is detached, with their records (the block <c>nb</c>, the layers
        /// <c>nb|WALLB</c>, the linetype <c>nb|DASHED</c>), as AutoCAD 2021's console took them out with <c>na|WALLA</c>; those named by
        /// <paramref name="nested"/>, which no reference left holds in use. Gives whether any is taken out.
        /// </summary>
        internal static bool Detach(DxfDatabase host, IEnumerable<string> nested, bool write)
        {
            bool changes = false;

            foreach (string name in nested)
            {
                if (host.BlockTable.Has(name) && host.BlockTable[name].IsFromExternalReference)
                {
                    changes = true;

                    if (write)
                    {
                        host.DetachXref(host.BlockTable[name]);
                    }
                }

                changes |= host.DropReferenceStyles(name, write);
                changes |= Remove(host, name + "|", write);
            }

            return changes;
        }

        /// <summary>
        /// Takes out of a reloaded reference's records, and of those of the references nested in it, what its file no longer
        /// holds, as AutoCAD 2021's console did (nb.dwg reloaded after it lost the layer ROOFB, drawn on <c>nb|DASHED</c>, and gained
        /// ROOFNEW: <c>nb|ROOFB</c> gone, <c>nb|ROOFNEW</c> written, <c>nb|DASHED</c> kept flagged 16): a layer is erased, also where
        /// a viewport freezes it, which then freezes nothing; a linetype is flagged 16, as AutoCAD does not erase it. A layer an
        /// object is on is flagged 16 and kept, as no object here may lose its layer.
        /// </summary>
        /// <param name="host">The drawing that references.</param>
        /// <param name="xref">The name of the reference reloaded.</param>
        /// <param name="referenced">The drawing it names, as the file holds it now.</param>
        /// <param name="write">Whether to change the records; false only says whether any is to change.</param>
        /// <param name="xrefs">The manager that reads the drawings nested in the one referenced.</param>
        /// <param name="folder">The folder of the file of the drawing referenced.</param>
        /// <param name="layers">The names of the layers to erase, which a viewport may freeze, in ordinal order.</param>
        internal static bool Prune(
            DxfDatabase host,
            string xref,
            DxfDatabase referenced,
            bool write,
            CadXrefManager xrefs,
            string folder,
            out List<string> layers
        )
        {
            layers = new List<string>();
            bool changes = PruneOwn(host, xref, referenced, write, layers);

            foreach ((string name, DxfDatabase nested, string saved) in xrefs.NestedDrawings(referenced, folder, xref))
            {
                if (!HostHoldsOwn(host, name, xrefs.Locate(saved, folder), folder, xrefs))
                {
                    changes |= PruneOwn(host, name, nested, write, layers);
                }
            }

            layers.Sort(StringComparer.Ordinal);
            return changes;
        }

        // Whether the host holds a reference of the name that is its own and not the record of the nested one: one an INSERT of the
        // host places, or one that names another file than the nested one's (the record of a nested reference holds the path its parent
        // holds, looked for from the parent's folder). Its layers are not those of the nested drawing.
        private static bool HostHoldsOwn(
            DxfDatabase host,
            string name,
            string nestedFile,
            string parentFolder,
            CadXrefManager xrefs
        )
        {
            if (!host.BlockTable.Has(name) || !host.BlockTable[name].IsFromExternalReference)
            {
                return false;
            }

            DxfBlockTableRecord block = host.BlockTable[name];

            if (block.GetBlockReferences(true).Count > 0)
            {
                return true;
            }

            string held = xrefs.Locate(block.PathName, parentFolder);
            return held != null
                && nestedFile != null
                && !string.Equals(
                    Path.GetFullPath(held),
                    Path.GetFullPath(nestedFile),
                    StringComparison.OrdinalIgnoreCase
                );
        }

        // What the drawing a reference names no longer holds, of the records the host has under the reference's name.
        private static bool PruneOwn(
            DxfDatabase host,
            string xref,
            DxfDatabase referenced,
            bool write,
            List<string> layers
        )
        {
            string prefix = xref + "|";
            bool changes = false;

            foreach (DxfLinetypeTableRecord linetype in host.LinetypeTable)
            {
                if (
                    linetype.IsDependent
                    && linetype.IsResolved
                    && linetype.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && IsOwnName(linetype.Name.Substring(prefix.Length))
                    && !referenced.LinetypeTable.Has(linetype.Name.Substring(prefix.Length))
                )
                {
                    changes = true;

                    if (write)
                    {
                        linetype.SetDependent(true, false);
                    }
                }
            }

            var stale = new List<DxfLayerTableRecord>();

            foreach (DxfLayerTableRecord layer in host.LayerTable)
            {
                if (
                    layer.IsDependent
                    && layer.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                    && IsOwnName(layer.Name.Substring(prefix.Length))
                    && !referenced.LayerTable.Has(layer.Name.Substring(prefix.Length))
                )
                {
                    stale.Add(layer);
                }
            }

            // The layers an object is on are told from the rest before any is erased, and the rest are erased together: the
            // drawing is read once for them all, not twice for each (300 layers in a drawing of 200 000 lines, 44 s one by one).
            var erase = new List<DxfLayerTableRecord>();
            var flag = new List<DxfLayerTableRecord>();

            foreach (DxfLayerTableRecord layer in stale)
            {
                if (!layer.IsUsed)
                {
                    erase.Add(layer);
                    layers.Add(layer.Name);
                }
                else if (layer.IsResolved)
                {
                    flag.Add(layer);
                }
            }

            changes |= erase.Count > 0 || flag.Count > 0;

            if (write)
            {
                host.LayerTable.Erase(erase);

                foreach (DxfLayerTableRecord layer in flag)
                {
                    layer.SetDependent(true, false);
                }
            }

            return changes;
        }

        // A name of the drawing a reference names, not one of a reference nested in it (which has a | in it).
        private static bool IsOwnName(string name) => name.Length > 0 && name.IndexOf('|') < 0;

        // The records of a reference unloaded, or of one nested in it, which AutoCAD 2021 flags 4 as it does the unloaded one but
        // without group 71, which only an unload of its own writes (a block nb of an unloaded na: BLOCK 70 4, no 71).
        private static bool UnresolveOwn(DxfDatabase host, string xref, bool write, bool unloaded)
        {
            string prefix = xref + "|";
            bool changes = Resolve(host, xref, false, write, unloaded);
            changes |= host.DropReferenceStyles(xref, write);

            if (!host.Visretain)
            {
                changes |= Remove(host, prefix, write);
            }

            foreach (DxfLinetypeTableRecord linetype in host.LinetypeTable)
            {
                if (
                    linetype.Name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)
                    && linetype.IsDependent
                    && linetype.IsResolved
                )
                {
                    changes = true;

                    if (write)
                    {
                        linetype.SetDependent(true, false);
                    }
                }
            }

            foreach (DxfLayerTableRecord layer in host.LayerTable)
            {
                if (
                    layer.Name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)
                    && layer.IsDependent
                    && layer.IsResolved
                )
                {
                    changes = true;

                    if (write)
                    {
                        layer.SetDependent(true, false);
                    }
                }
            }

            return changes;
        }

        // The groups of AcDbBlockBegin in the order AutoCAD 2021 writes them, with group 71 (unloaded flag) right after 70.
        private static readonly IReadOnlyList<int> BlockHeadOrder = Array.AsReadOnly(
            new[] { 100, 2, 70, 71, 10, 20, 30, 3, 1, 4 }
        );

        // The leading groups of a symbol table record in the order AutoCAD writes them.
        private static readonly IReadOnlyList<int> RecordGroups = Array.AsReadOnly(new[] { 100, 100, 2, 70 });

        private static readonly string[] DependentTables = { "LAYER", "LTYPE", "STYLE", "DIMSTYLE" };

        /// <summary>
        /// Renames every symbol dependent on an external reference (<c>old|*</c> to <c>new|*</c>) across layers, linetypes,
        /// text styles, dimension styles and dependent blocks, updating every reference to them while keeping their xref
        /// dependence flags intact, as AutoCAD 2021's -RENAME Block does.
        /// </summary>
        internal static void RenameDependents(DxfDatabase host, string oldXref, string newXref)
        {
            if (host == null || string.IsNullOrEmpty(oldXref) || string.IsNullOrEmpty(newXref))
            {
                return;
            }

            string oldPrefix = oldXref + "|";
            string newPrefix = newXref + "|";
            DxfFile file = host.File;

            foreach (string table in DependentTables)
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                foreach (DxfItem item in file.TableItems(table).ToArray())
                {
                    if (item.IsRemoved)
                    {
                        continue;
                    }

                    string oldName = DxfReader.NameOf(file.ValueOf(item, 2) ?? string.Empty);

                    if (!oldName.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string newName = newPrefix + oldName.Substring(oldPrefix.Length);

                    if (string.Equals(oldName, newName, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    map[oldName] = newName;
                    file.SetValues(item, new[] { new KeyValuePair<int, string>(2, newName) }, RecordGroups, false);
                }

                if (map.Count == 0)
                {
                    continue;
                }

                if (table == "LAYER")
                {
                    file.Rename(
                        new[] { "TABLES", "ENTITIES", "BLOCKS", "OBJECTS" },
                        (type, code) => code == 8 && type != "XRECORD",
                        1003,
                        map
                    );
                    RenameHeaderSymbol(file, "$CLAYER", 8, map);
                }
                else if (table == "LTYPE")
                {
                    file.Rename(
                        new[] { "TABLES", "ENTITIES", "BLOCKS", "OBJECTS" },
                        (type, code) => code == 6 && type != "XRECORD" && type != "LTYPE" && type != "DIMSTYLE",
                        -1,
                        map
                    );
                }
                else if (table == "STYLE")
                {
                    file.Rename(new[] { "ENTITIES", "BLOCKS", "OBJECTS" }, DxfTextStyleTableRecord.NamesStyle, -1, map);
                    RenameHeaderSymbol(file, "$TEXTSTYLE", 7, map);
                    RenameHeaderSymbol(file, "$DIMTXSTY", 7, map);
                }
                else if (table == "DIMSTYLE")
                {
                    file.Rename(new[] { "ENTITIES", "BLOCKS" }, DxfDimStyleTableRecord.NamesDimStyle, -1, map);
                    RenameHeaderSymbol(file, "$DIMSTYLE", 2, map);
                }
            }

            var blockMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockTableRecord block in host.BlockTable)
            {
                if (
                    block.IsDependent
                    && !block.IsLayout
                    && !block.IsErased
                    && block.Name.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase)
                )
                {
                    string newName = newPrefix + block.Name.Substring(oldPrefix.Length);

                    if (!string.Equals(block.Name, newName, StringComparison.Ordinal))
                    {
                        blockMap[block.Name] = newName;
                    }
                }
            }

            if (blockMap.Count > 0)
            {
                file.Rename(
                    new[] { "TABLES", "ENTITIES", "BLOCKS" },
                    (type, code) =>
                        (
                            code == 2
                            && (DxfBlockTableRecord.NamesBlockEntity(type) || type == "BLOCK" || type == "BLOCK_RECORD")
                        )
                        || (code == 3 && type == "BLOCK")
                        || (type == "DIMSTYLE" && code >= 5 && code <= 7),
                    0,
                    blockMap,
                    true
                );

                foreach (KeyValuePair<string, string> pair in blockMap)
                {
                    if (file.Blocks.TryGetValue(pair.Key, out DxfFileBlock dependentBlock))
                    {
                        file.Renamed(dependentBlock, pair.Value);
                    }
                }

                host.BlockTable.Renamed();
            }
        }

        private static void RenameHeaderSymbol(DxfFile file, string variable, int code, Dictionary<string, string> map)
        {
            IReadOnlyList<DxfTypedValue> groups = file.HeaderOf(variable);

            if (groups == null || groups.Count != 1)
            {
                return;
            }

            string current = DxfReader.NameOf(groups[0].Value ?? string.Empty);

            if (map.TryGetValue(current, out string renamed))
            {
                file.SetHeader(variable, new[] { new DxfTypedValue(code, renamed) });
            }
        }

        /// <summary>Gets whether an external reference's BLOCK carries DXF group 71 != 0 (AutoCAD 2021's unloaded flag).</summary>
        internal static bool IsBlockUnloaded(DxfDatabase host, string xref)
        {
            if (host == null || string.IsNullOrEmpty(xref) || !host.BlockTable.Has(xref))
            {
                return false;
            }

            DxfBlockTableRecord record = host.BlockTable[xref];

            if (!record.IsFromExternalReference || record.IsErased)
            {
                return false;
            }

            if (
                !host.File.Blocks.TryGetValue(record.Name, out DxfFileBlock block)
                || block.Head == null
                || block.Head.IsRemoved
            )
            {
                return false;
            }

            string raw = host.File.ValueOf(block.Head, 71);
            return int.TryParse(raw?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int flag)
                && flag != 0;
        }

        /// <summary>
        /// Writes DXF group 71 = 1 on an external reference's BLOCK when unloaded, or removes group 71 when loaded, as AutoCAD
        /// 2021 does on -XREF Unload and Reload; gives whether the group changed.
        /// </summary>
        internal static bool SetBlockUnloaded(DxfDatabase host, string xref, bool unloaded, bool write)
        {
            if (host == null || string.IsNullOrEmpty(xref) || !host.BlockTable.Has(xref))
            {
                return false;
            }

            DxfBlockTableRecord record = host.BlockTable[xref];

            if (!record.IsFromExternalReference || record.IsErased)
            {
                return false;
            }

            if (
                !host.File.Blocks.TryGetValue(record.Name, out DxfFileBlock block)
                || block.Head == null
                || block.Head.IsRemoved
            )
            {
                return false;
            }

            if (IsBlockUnloaded(host, record.Name) == unloaded)
            {
                return false;
            }

            if (write)
            {
                host.File.SetValues(
                    block.Head,
                    new[] { new KeyValuePair<int, string>(71, unloaded ? "1" : null) },
                    BlockHeadOrder,
                    false
                );
            }

            return true;
        }

        /// <summary>Flags the block of an external reference resolved (70 of 36, no 71) or unloaded (70 of 4, 71 of 1, the 71 left out where <paramref name="unloaded"/> is false: a reference nested in one unloaded), as AutoCAD 2021 writes it; gives whether it changes.</summary>
        private static bool Resolve(DxfDatabase host, string xref, bool resolved, bool write, bool unloaded = true)
        {
            DxfBlockTableRecord block = host.BlockTable.Has(xref) ? host.BlockTable[xref] : null;

            if (block == null || !block.IsFromExternalReference)
            {
                return false;
            }

            bool changes = false;

            if (block.IsResolved != resolved)
            {
                changes = true;

                if (write)
                {
                    block.SetXrefResolved(resolved);
                }
            }

            if (unloaded || resolved)
            {
                changes |= SetBlockUnloaded(host, xref, !resolved, write);
            }

            return changes;
        }

        /// <summary>Adds the record of a layer of a drawing referenced, as <see cref="Bring"/> says.</summary>
        private static void Add(DxfDatabase host, string xref, string name, DxfLayerTableRecord layer)
        {
            string linetype = layer.LinetypeName ?? "Continuous";

            if (!IsAutoCadsLinetype(linetype))
            {
                linetype = host.LinetypeTable.Has(xref + "|" + linetype) ? xref + "|" + linetype : "Continuous";
            }

            var made = new DxfLayerTableRecord
            {
                Name = name,
                ColorIndex = layer.ColorIndex,
                LinetypeName = linetype,
                IsOff = layer.IsOff,
                IsFrozen = layer.IsFrozen,
                IsLocked = layer.IsLocked,
            };
            made.SetDependent(true, true);
            host.LayerTable.Add(made);
            DxfLayerTableRecord record = host.LayerTable[name];
            Copy(host, xref, layer, record, true);
            record.XData = new[] { new DxfTypedValue(1001, Application), new DxfTypedValue(1071, "0") };
        }

        /// <summary>
        /// Gives the record of a layer of a reference the properties of the layer of the drawing referenced, those that differ
        /// alone, or says whether any differs (<paramref name="write"/> false). What a drawing of its version holds, as AutoCAD
        /// and GeometryHelper write it: lineweights and plotting from R2000 (including a DXF without <c>$ACADVER</c>), true
        /// colours from R2004 and in a DWG of R2000, transparency from R2004, and description on every version.
        /// </summary>
        private static bool Copy(
            DxfDatabase host,
            string xref,
            DxfLayerTableRecord layer,
            DxfLayerTableRecord record,
            bool write
        )
        {
            string linetype = layer.LinetypeName ?? "Continuous";

            if (!IsAutoCadsLinetype(linetype))
            {
                linetype = host.LinetypeTable.Has(xref + "|" + linetype) ? xref + "|" + linetype : "Continuous";
            }

            bool r2000 = host.Version == null || string.CompareOrdinal(host.Version, "AC1015") >= 0;
            bool r2004 = host.Version != null && string.CompareOrdinal(host.Version, "AC1018") >= 0;
            bool differs = false;
            Change(ref differs, write, record.ColorIndex != layer.ColorIndex, () =>
                record.ColorIndex = layer.ColorIndex
            );

            if (host.File.TakesTrueColours)
            {
                Change(ref differs, write, record.TrueColor != layer.TrueColor, () =>
                    record.TrueColor = layer.TrueColor
                );
            }

            Change(
                ref differs,
                write,
                !string.Equals(record.LinetypeName, linetype, System.StringComparison.OrdinalIgnoreCase),
                () => record.LinetypeName = linetype
            );
            Change(ref differs, write, record.IsOff != layer.IsOff, () => record.IsOff = layer.IsOff);
            Change(ref differs, write, record.IsFrozen != layer.IsFrozen, () => record.IsFrozen = layer.IsFrozen);
            Change(ref differs, write, record.IsLocked != layer.IsLocked, () => record.IsLocked = layer.IsLocked);
            Change(ref differs, write, record.Description != layer.Description, () =>
                record.Description = layer.Description
            );

            if (r2000)
            {
                Change(ref differs, write, record.LineWeight != layer.LineWeight, () =>
                    record.LineWeight = layer.LineWeight
                );
                Change(ref differs, write, record.IsPlottable != layer.IsPlottable, () =>
                    record.IsPlottable = layer.IsPlottable
                );
            }

            if (r2004)
            {
                Change(ref differs, write, record.Transparency != layer.Transparency, () =>
                    record.Transparency = layer.Transparency
                );
            }

            return differs;
        }

        /// <summary>Takes out the layers, then the linetypes, of a name that begins with a prefix; one AutoCAD keeps, as a layer something is on, is flagged 16 instead.</summary>
        private static bool Remove(DxfDatabase host, string prefix, bool write)
        {
            var layers = new List<DxfLayerTableRecord>();
            var linetypes = new List<DxfLinetypeTableRecord>();

            foreach (DxfLayerTableRecord layer in host.LayerTable)
            {
                if (layer.IsDependent && layer.Name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
                {
                    layers.Add(layer);
                }
            }

            foreach (DxfLinetypeTableRecord linetype in host.LinetypeTable)
            {
                if (linetype.IsDependent && linetype.Name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase))
                {
                    linetypes.Add(linetype);
                }
            }

            if (write)
            {
                // The layers first, as the linetypes they draw with are drawn with no longer; each table read once for all of its
                // records, not twice for each (164 layers and 28 linetypes of a drawing of 608 000 records: 62 s one by one).
                int kept =
                    layers.Count
                    + linetypes.Count
                    - host.LayerTable.EraseUnreferenced(layers)
                    - host.LinetypeTable.EraseUnreferenced(linetypes);

                if (kept > 0)
                {
                    GeometryHelperLog.Debug(
                        "CadXrefLayers: "
                            + kept.ToString(CultureInfo.InvariantCulture)
                            + " records named "
                            + prefix
                            + "* are kept, flagged unresolved."
                    );
                }
            }

            return layers.Count + linetypes.Count > 0;
        }

        private static void Change(ref bool differs, bool write, bool different, System.Action set)
        {
            if (!different)
            {
                return;
            }

            differs = true;

            if (write)
            {
                Try(set, true);
            }
        }

        private static void Try(System.Action set, bool needed)
        {
            if (!needed)
            {
                return;
            }

            try
            {
                set();
            }
            catch (System.InvalidOperationException e)
            {
                GeometryHelperLog.Debug(
                    "CadXrefLayers: a property of a layer of an external reference is not written in a drawing of this version: "
                        + e.Message
                );
            }
        }

        /// <summary>The linetypes every drawing has, which an external reference names as they are.</summary>
        private static bool IsAutoCadsLinetype(string name) =>
            string.Equals(name, "ByBlock", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "ByLayer", System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Continuous", System.StringComparison.OrdinalIgnoreCase);

        /// <summary>Sets the bits of a change made to a layer of an external reference; a layer of the drawing's own is left as it is.</summary>
        internal static void Mark(DxfLayerTableRecord layer, int bits)
        {
            if (!layer.IsDependent)
            {
                return;
            }

            int now = (Overrides(layer) ?? 0) | bits;
            layer.XData = new[]
            {
                new DxfTypedValue(1001, Application),
                new DxfTypedValue(1071, now.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            };
        }
    }
}
