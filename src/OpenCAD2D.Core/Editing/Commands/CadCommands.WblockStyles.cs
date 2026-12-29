using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// The styles of the file WBLOCK writes of objects or of a block: the drawing's own, in place of those of the new
    /// drawing the file is made in, as AutoCAD 2021 writes them (accoreconsole, WBLOCK of one LINE and of every kind of
    /// object, of drawings with their styles changed and with them purged).
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>
        /// Copies entities of a drawing into a space of a new one with what WBLOCK brings: the drawing's records and
        /// text and dimension styles, names bound from external references made plain; the entities stay where they stand.
        /// </summary>
        internal static void CopyAsWblock(
            DxfDatabase target,
            DxfDatabase source,
            IReadOnlyList<DxfEntity> entities,
            DxfBlockTableRecord space
        )
        {
            TakeDrawingRecords(target, source, StylesNamed.Of(entities));

            if (entities.Count > 0)
            {
                source.WblockCloneObjects(entities, space);
            }

            TakeDrawingStyles(target, source);
            NameAsBound(target);
        }

        /// <summary>
        /// Before the objects are copied, which keeps a record the new drawing has of a name: layer 0 and the text style
        /// Standard take the drawing's values in their own records, so that they keep their handles and their plot style;
        /// the current layer is the drawing's; the text style Annotative comes only where an object is in it or it is
        /// current; the multiline styles Standard and those the objects are drawn in are the drawing's, and the multileader
        /// and table styles the objects are drawn in are there for the copies to point at; the dimension styles are those of
        /// <see cref="TakeDimensionStyles"/>, and MEASUREMENT is the drawing's.
        /// </summary>
        private static void TakeDrawingRecords(DxfDatabase target, DxfDatabase source, StylesNamed named)
        {
            TakeLayerZero(target, source);
            TakeCurrentLayer(target, source);
            target.Measurement = CadHeaderDefaults.MeasurementOf(source);

            TakeStandardTextStyle(target, source);

            target.File.RemoveTableRecord(target.TextStyleTable["Annotative"].Item, "STYLE");

            if (string.Equals(source.Textstyle, "Annotative", StringComparison.OrdinalIgnoreCase))
            {
                target.File.CopyTableRecords(source.File, "STYLE", new List<string> { "Annotative" });
            }

            // Before the copy too: a MLINE, a multileader or a table copied into a drawing that has not its style would
            // name none, which AutoCAD 2021 refuses of a MLINE in a DXF.
            TakeMlineStyles(target, source, named.Mlines);
            TakeTableStyles(target, source, named.Tables);

            foreach (string name in named.MLeaders)
            {
                if (
                    CadMLeaderStyleEditor.Find(source, name) != null
                    && CadMLeaderStyleEditor.Find(target, name) == null
                )
                {
                    target.MLeaderStyleDictionary.SetAt(name, new DxfMLeaderStyle());
                }
            }

            TakeDimensionStyles(target, source);
        }

        /// <summary>
        /// Before objects are copied into the new drawing a picture of them is drawn in, which would keep its own records:
        /// layer 0, the text style Standard and the dimension styles of the drawing's names are the drawing's, so that a
        /// block with a word in Standard, a line on layer 0 and a leader in Standard is drawn in Times, red and with the
        /// arrow the drawing gives them. Layer 0 is shown though the drawing has it off or frozen, as a block is shown
        /// whatever layer is current.
        /// </summary>
        /// <param name="target">The new drawing, with nothing copied into it yet.</param>
        /// <param name="source">The drawing the objects are copied from.</param>
        internal static void TakeRecordsForPicture(DxfDatabase target, DxfDatabase source)
        {
            TakeLayerZero(target, source);
            target.LayerTable["0"].IsOff = false;
            target.LayerTable["0"].IsFrozen = false;
            TakeStandardTextStyle(target, source);

            // Without its own of a name the new drawing takes the drawing's with the objects that are in it.
            foreach (DxfDimStyleTableRecord style in target.DimStyleTable.Cast<DxfDimStyleTableRecord>().ToList())
            {
                if (source.DimStyleTable.Has(style.Name))
                {
                    RemoveDimensionStyle(target, style);
                }
            }
        }

        /// <summary>Layer 0 of the new drawing takes the drawing's values, in its own record.</summary>
        private static void TakeLayerZero(DxfDatabase target, DxfDatabase source)
        {
            if (!source.LayerTable.Has("0"))
            {
                return;
            }

            DxfLayerTableRecord from = source.LayerTable["0"];
            CadSymbolCopy.Linetype(target, source, from.LinetypeName);
            TakeRecord(source, from, target, target.LayerTable["0"], new[] { 70, 62, 420, 430, 6, 290, 370 }, 7);
        }

        /// <summary>The text style Standard of the new drawing takes the drawing's values, in its own record.</summary>
        private static void TakeStandardTextStyle(DxfDatabase target, DxfDatabase source)
        {
            if (!source.TextStyleTable.Has("Standard"))
            {
                return;
            }

            DxfTextStyleTableRecord from = source.TextStyleTable["Standard"];
            DxfTextStyleTableRecord made = target.TextStyleTable["Standard"];
            TakeRecord(source, from, target, made, new[] { 70, 40, 41, 50, 71, 42, 3, 4 }, 5);

            // The extended data of the record replaces an application's; a TrueType font the drawing has not goes.
            if (made.Font != from.Font)
            {
                made.Font = from.Font;
            }
        }

        /// <summary>
        /// Writes the values one drawing's table record has of the codes given, and its extended data, into another's record
        /// of the same name, which keeps its handle and every group the drawing's record has not: a record of R12 names no
        /// plot style. Flags (70) are those of <paramref name="flags"/>; a linetype the other drawing has not is left.
        /// </summary>
        private static void TakeRecord(
            DxfDatabase source,
            DxfSymbolTableRecord from,
            DxfDatabase target,
            DxfSymbolTableRecord made,
            int[] codes,
            int flags
        )
        {
            var groups = new List<KeyValuePair<int, string>>();

            foreach (DxfTypedValue group in source.File.ObjectGroupsOf(from.Item))
            {
                int code = group.TypeCode;
                string value = group.Value;

                if (!codes.Contains(code) || (code == 6 && !target.LinetypeTable.Has(value)))
                {
                    continue;
                }

                if (code == 70 && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int set))
                {
                    value = (set & flags).ToString(CultureInfo.InvariantCulture);
                }

                groups.Add(new KeyValuePair<int, string>(code, value));
            }

            var taken = new HashSet<int>(groups.Select(g => g.Key));
            target.File.ReplaceOwn(made.Item, 0, taken, groups, codes, false);
            made.WriteXData(from.XData, false);
        }

        /// <summary>The drawing's current layer is the file's, as AutoCAD 2021 writes it; a frozen one is not taken.</summary>
        private static void TakeCurrentLayer(DxfDatabase target, DxfDatabase source)
        {
            string name = source.Clayer;

            if (string.IsNullOrEmpty(name) || !source.LayerTable.Has(name) || source.LayerTable[name].IsFrozen)
            {
                return;
            }

            CadSymbolCopy.Linetype(target, source, source.LayerTable[name].LinetypeName);
            target.File.CopyTableRecords(source.File, "LAYER", new List<string> { name });
            target.Clayer = name;
        }

        /// <summary>The names of the multiline, multileader and table styles that objects are drawn in.</summary>
        private sealed class StylesNamed
        {
            public List<string> Mlines { get; } = new List<string>();

            public List<string> MLeaders { get; } = new List<string>();

            public List<string> Tables { get; } = new List<string>();

            /// <summary>Reads the objects and those of every block they place, in the order they stand.</summary>
            public static StylesNamed Of(IEnumerable<DxfEntity> entities)
            {
                var named = new StylesNamed();
                var waiting = new Queue<DxfEntity>(entities);
                var blocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                while (waiting.Count > 0)
                {
                    switch (waiting.Dequeue())
                    {
                        case DxfBlockReference insert:
                            if (blocks.Add(insert.Name) && insert.BlockTableRecord != null)
                            {
                                foreach (DxfEntity entity in insert.BlockTableRecord)
                                {
                                    waiting.Enqueue(entity);
                                }
                            }

                            break;
                        case DxfMLeader multileader:
                            Add(named.MLeaders, multileader.MLeaderStyle);
                            break;
                        case DxfTable table:
                            Add(named.Tables, table.TableStyleName);
                            break;
                        case DxfUnknownEntity mline when mline.DxfName == "MLINE":
                            Add(named.Mlines, DxfMline.Read(mline.MlineGroups()).StyleName);
                            break;
                    }
                }

                return named;
            }

            private static void Add(List<string> names, string name)
            {
                if (!string.IsNullOrEmpty(name) && !names.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    names.Add(name);
                }
            }
        }

        private static void TakeMlineStyles(DxfDatabase target, DxfDatabase source, List<string> drawn)
        {
            foreach (string name in new[] { "Standard" }.Concat(drawn).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                DxfMlineStyle from = FindMlineStyle(source, name);

                if (from == null)
                {
                    continue;
                }

                DxfMlineStyleSettings settings = from.GetSettings();

                foreach (DxfMlineStyleElement element in settings.Elements)
                {
                    CadSymbolCopy.Linetype(target, source, element.Linetype);
                }

                EnsureStandardMlineStyle(target);
                DxfMlineStyle made = FindMlineStyle(target, name);

                if (made != null)
                {
                    made.Apply(settings);
                }
                else
                {
                    target.AddMlineStyle(name, settings);
                }
            }
        }

        private static void TakeTableStyles(DxfDatabase target, DxfDatabase source, List<string> drawn)
        {
            foreach (string name in new[] { "Standard" }.Concat(drawn).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                DxfTableStyle from = CadTableStyleEditor.Find(source, name);

                if (from == null)
                {
                    continue;
                }

                CadTableStyleSettings settings = CadTableStyleSettings.Of(from);

                foreach (DxfRowType kind in CadTableStyleSettings.Kinds)
                {
                    CadSymbolCopy.TextStyle(target, source, settings.Cell(kind).TextStyle);
                }

                DxfTableStyle made = CadTableStyleEditor.Find(target, name);

                if (made != null)
                {
                    CadTableStyleEditor.Write(made, settings, CadTableStyleSettings.Of(made));
                }
                else
                {
                    CadTableStyleEditor.WriteNew(target, name, settings);
                }
            }
        }

        /// <summary>
        /// The names of the dimension styles the head of a drawing's DIMSTYLE table lists (340), in its order. AutoCAD 2021
        /// keeps six there, of the styles made or drawn in last (the parent of a child style, not the child), and its WBLOCK
        /// writes them whether anything uses them or not. The library lists every style made in a drawing; a style that an
        /// inserted file or a bound external reference brings is not listed, as in AutoCAD.
        /// </summary>
        private static List<string> ListedDimensionStyles(DxfDatabase database)
        {
            DxfItem head = database.File.TableItem("DIMSTYLE");

            if (head == null)
            {
                return new List<string>();
            }

            var byHandle = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimStyleTableRecord record in database.DimStyleTable)
            {
                // A record of R12 has no handle, and its table lists none; of two records of one handle, the first.
                if (record.Handle != null && !byHandle.ContainsKey(record.Handle))
                {
                    byHandle.Add(record.Handle, record.Name);
                }
            }

            return database
                .File.ObjectGroupsOf(head)
                .Where(g => g.TypeCode == 340 && byHandle.ContainsKey(g.Value.Trim()))
                .Select(g => byHandle[g.Value.Trim()])
                .ToList();
        }

        /// <summary>
        /// The dimension styles AutoCAD 2021's WBLOCK writes of a drawing (accoreconsole): those its DIMSTYLE table lists, the
        /// current one, and those what is written is drawn in (<paramref name="drawn"/>, where the caller knows them). A child
        /// style the library lists beside its parent is left out where nothing is drawn in it, as AutoCAD lists the parent
        /// alone; a child drawn in comes without its parent where the parent is not listed. ISO-25 and Annotative stay too,
        /// which AutoCAD's new drawings list and the library's do not. A
        /// drawing of R12 lists none, and AutoCAD writes its current style alone.
        /// </summary>
        private static HashSet<string> WrittenDimensionStyles(DxfDatabase database, IEnumerable<string> drawn)
        {
            Dictionary<string, string> names = CadDimStyleEditor.StyleNames(database.DimStyleTable);
            var written = new HashSet<string>(
                ListedDimensionStyles(database).Where(n => CadDimStyleEditor.KindParent(names, n) == null),
                StringComparer.OrdinalIgnoreCase
            );
            written.UnionWith(drawn);
            string current = CadDimStyleEditor.Current(database);

            if (current != null)
            {
                written.Add(current);
            }

            if (!IsR12(database))
            {
                written.Add("ISO-25");
                written.Add("Annotative");
            }

            return written;
        }

        /// <summary>
        /// Whether a name is one with a |, which AutoCAD 2021 takes from no one typing it. A record of such a name is a
        /// reference's only where it says it is (<see cref="DxfSymbolTableRecord.IsDependent"/>): a drawing can have its own.
        /// </summary>
        internal static bool IsOfReference(string name) => name.IndexOf('|') >= 0;

        /// <summary>
        /// The records named after an external reference that a copy brought into a drawing without it (an object drawn in
        /// <c>xr|XD</c>), bound as XBIND binds them, <c>xr$0$XD</c>. AutoCAD 2021 refuses a DXF with the bar in the name of a
        /// record not marked dependent on a reference, and of a dimension style however it is marked; the layers, linetypes and
        /// text styles of a reference that is attached in the drawing keep their names.
        /// </summary>
        private static void NameAsBound(DxfDatabase target)
        {
            Bind("LAYER", target.LayerTable);
            Bind("LTYPE", target.LinetypeTable);
            Bind("STYLE", target.TextStyleTable);
            Bind("DIMSTYLE", target.DimStyleTable);

            void Bind(string name, DxfSymbolTable table) =>
                target.BindDependentSymbols(
                    name,
                    table
                        .Cast<DxfSymbolTableRecord>()
                        .Where(r => r.IsDependent && IsOfReference(r.Name))
                        .Select(r => r.Name)
                        .Where(n => name == "DIMSTYLE" || !IsAttached(n))
                        .ToList()
                );

            bool IsAttached(string record)
            {
                string reference = record.Substring(0, record.IndexOf('|'));
                return target.BlockTable.Has(reference) && target.BlockTable[reference].IsFromExternalReference;
            }
        }

        private static bool IsR12(DxfDatabase database) =>
            string.Equals(database.Version, "AC1009", StringComparison.OrdinalIgnoreCase);

        private static void TakeDimensionStyles(DxfDatabase target, DxfDatabase source)
        {
            string current = CadDimStyleEditor.Current(source);
            var records = new List<DxfDimStyleTableRecord>();

            // A style of an external reference goes in no file of objects, not as the current one either: the file's name
            // for it would be refused, by AutoCAD in a DXF.
            if (current != null && source.DimStyleTable.Has(current) && source.DimStyleTable[current].IsDependent)
            {
                current = source.DimStyleTable.Has("Standard")
                    ? "Standard"
                    : source.DimStyleTable.FirstOrDefault(s => !s.IsDependent)?.Name;
            }

            if (current != null)
            {
                // Those the written objects are drawn in come with the copies.
                HashSet<string> written = WrittenDimensionStyles(source, Array.Empty<string>());
                written.Add(current);

                // AutoCAD lists Standard once something is drawn in it.
                if (CadDimStyleEditor.NamesDrawn(source).Any(n => CadDimStyleEditor.IsStyleOrChild(n, "Standard")))
                {
                    written.Add("Standard");
                }

                // In the order of the table, so that the file's handles do not follow the set's; of two of one name, the first.
                var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                records = source
                    .DimStyleTable.Cast<DxfDimStyleTableRecord>()
                    .Where(r => written.Contains(r.Name) && !r.IsDependent && taken.Add(r.Name))
                    .ToList();

                foreach (DxfDimStyleTableRecord style in target.DimStyleTable.Cast<DxfDimStyleTableRecord>().ToList())
                {
                    RemoveDimensionStyle(target, style);
                }
            }

            // The drawing's dimension variables, its overrides of the current style among them.
            DxfDimStyleTableRecord variables = source.GetDimstyleData();

            // What the styles and the variables point at first, so that their copies point at the copies.
            var textStyles = new List<string>();

            foreach (DxfDimStyleTableRecord style in records.Concat(new[] { variables }))
            {
                if (style.Dimtxsty != null)
                {
                    textStyles.Add(style.Dimtxsty.Name);
                }

                foreach (DxfLinetypeTableRecord linetype in new[] { style.Dimltype, style.Dimltex1, style.Dimltex2 })
                {
                    CadSymbolCopy.Linetype(target, source, linetype?.Name);
                }

                foreach (
                    DxfBlockTableRecord arrow in new[] { style.Dimblk, style.Dimblk1, style.Dimblk2, style.Dimldrblk }
                )
                {
                    CadSymbolCopy.BlockDefinition(target, source, arrow?.Name);
                }
            }

            target.File.CopyTableRecords(source.File, "STYLE", textStyles);

            if (current != null)
            {
                if (IsR12(source))
                {
                    // The library copies no dimension style out of a drawing of R12 into a later one: each is made anew.
                    foreach (DxfDimStyleTableRecord from in records)
                    {
                        var made = new DxfDimStyleTableRecord { Name = from.Name };

                        foreach (DxfDimVariable variable in DxfDimVariable.All)
                        {
                            made.Keep(variable, from.Get(variable));
                        }

                        Repoint(made);
                        target.DimStyleTable.Add(made);
                    }
                }
                else
                {
                    target.File.CopyTableRecords(source.File, "DIMSTYLE", records.Select(r => r.Name).ToList());
                }

                target.Dimstyle = current;
            }

            Repoint(variables);
            target.SetDimstyleData(variables);

            // What a record or the header points at of the drawing, as the file's records of the same names.
            void Repoint(DxfDimStyleTableRecord record)
            {
                DxfTextStyleTableRecord text = record.Dimtxsty;
                record.Dimtxsty =
                    text != null && target.TextStyleTable.Has(text.Name) ? target.TextStyleTable[text.Name] : null;
                record.Dimltype = Linetype(record.Dimltype);
                record.Dimltex1 = Linetype(record.Dimltex1);
                record.Dimltex2 = Linetype(record.Dimltex2);
                record.Dimblk = Arrow(record.Dimblk);
                record.Dimblk1 = Arrow(record.Dimblk1);
                record.Dimblk2 = Arrow(record.Dimblk2);
                record.Dimldrblk = Arrow(record.Dimldrblk);
            }

            DxfLinetypeTableRecord Linetype(DxfLinetypeTableRecord record) =>
                record != null && target.LinetypeTable.Has(record.Name) ? target.LinetypeTable[record.Name] : null;

            DxfBlockTableRecord Arrow(DxfBlockTableRecord record) =>
                record != null && target.BlockTable.Has(record.Name) ? target.BlockTable[record.Name] : null;
        }

        /// <summary>
        /// After the objects are copied: the file's DIMSTYLE table lists what the drawing's lists of the styles written; a
        /// multileader style that a multileader of the file is in is the drawing's; where none is in it, Standard is the new
        /// drawing's and there is no Annotative.
        /// </summary>
        private static void TakeDrawingStyles(DxfDatabase target, DxfDatabase source)
        {
            foreach (DxfDimStyleTableRecord style in target.DimStyleTable)
            {
                DxfDimStyleTable.ListHandle(target.File, style.Handle, false);
            }

            // By name once: a search of the table for each grows with the square of their number.
            var handles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimStyleTableRecord style in target.DimStyleTable)
            {
                handles[style.Name] = style.Handle;
            }

            // The head of the table written once: a write for each grows with the square of their number too.
            var listed = new List<string>();

            foreach (string name in ListedDimensionStyles(source))
            {
                if (handles.TryGetValue(name, out string handle))
                {
                    listed.Add(handle);
                }
            }

            DxfDimStyleTable.ListHandles(target.File, listed, true);

            var drawn = new HashSet<string>(
                target.BlockTable.SelectMany(b => b.OfType<DxfMLeader>()).Select(m => m.MLeaderStyle),
                StringComparer.OrdinalIgnoreCase
            );

            foreach (
                string name in new[] { "Standard", "Annotative" }
                    .Concat(drawn.OrderBy(n => n, StringComparer.Ordinal))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList()
            )
            {
                DxfMLeaderStyle from = CadMLeaderStyleEditor.Find(source, name);
                DxfMLeaderStyle made = CadMLeaderStyleEditor.Find(target, name);

                if (made == null)
                {
                    continue;
                }

                if (drawn.Contains(name))
                {
                    if (from != null)
                    {
                        CopyMLeaderStyle(source, from, target, made);
                    }
                }
                else if (name == "Annotative")
                {
                    target.MLeaderStyleDictionary.Remove(name);
                }
            }
        }

        /// <summary>
        /// Writes the record of one drawing's multileader style into another's, every group of it, its linetype, text style
        /// and blocks copied where the other has none of their names.
        /// </summary>
        private static void CopyMLeaderStyle(
            DxfDatabase source,
            DxfMLeaderStyle from,
            DxfDatabase target,
            DxfMLeaderStyle made
        )
        {
            var pointed = new Dictionary<int, string>();
            string linetype = from.LeaderLineLinetype?.Name;

            if (linetype != null)
            {
                CadSymbolCopy.Linetype(target, source, linetype);

                if (target.LinetypeTable.Has(linetype))
                {
                    pointed[340] = target.LinetypeTable[linetype].Handle;
                }
            }

            string text = from.TextStyle?.Name;

            if (text != null)
            {
                CadSymbolCopy.TextStyle(target, source, text);

                if (target.TextStyleTable.Has(text))
                {
                    pointed[342] = target.TextStyleTable[text].Handle;
                }
            }

            foreach ((int code, string block) in new[] { (341, from.ArrowSymbol?.Name), (343, from.Block?.Name) })
            {
                if (block != null)
                {
                    CadSymbolCopy.BlockDefinition(target, source, block);

                    if (target.BlockTable.Has(block))
                    {
                        pointed[code] = target.BlockTable[block].Handle;
                    }
                }
            }

            List<KeyValuePair<int, string>> groups = source
                .File.ObjectGroupsOf(from.Item)
                .Where(g => g.TypeCode != 100)
                .Select(g => new KeyValuePair<int, string>(
                    g.TypeCode,
                    g.TypeCode >= 340 && g.TypeCode <= 343
                        ? (pointed.TryGetValue(g.TypeCode, out string handle) ? handle : "0")
                        : Convert.ToString(g.Value, CultureInfo.InvariantCulture)
                ))
                .ToList();
            var codes = new HashSet<int>(groups.Select(g => g.Key));
            codes.UnionWith(
                target.File.ObjectGroupsOf(made.Item).Where(g => g.TypeCode != 100).Select(g => (int)g.TypeCode)
            );
            target.File.ReplaceOwn(made.Item, 0, codes, groups, groups.Select(g => g.Key).ToList(), false);
            made.Annotative = from.Annotative;
        }
    }
}
