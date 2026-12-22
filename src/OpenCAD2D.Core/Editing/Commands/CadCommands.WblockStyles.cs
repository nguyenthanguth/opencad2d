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
        /// Before the objects are copied, which keeps a record the new drawing has of a name: layer 0 and the text style
        /// Standard take the drawing's values in their own records, so that they keep their handles and their plot style;
        /// the current layer is the drawing's; the text style Annotative comes only where an object is in it or it is
        /// current; the multiline styles Standard and those the objects are drawn in are the drawing's, and the multileader
        /// and table styles the objects are drawn in are there for the copies to point at; the dimension styles Annotative,
        /// ISO-25 and the current one are the drawing's where it has them, Standard too where something is drawn in it or
        /// it is current, and the current one and the dimension variables are the file's.
        /// </summary>
        private static void TakeDrawingRecords(DxfDatabase target, DxfDatabase source, StylesNamed named)
        {
            if (source.LayerTable.Has("0"))
            {
                DxfLayerTableRecord from = source.LayerTable["0"];
                CadSymbolCopy.Linetype(target, source, from.LinetypeName);
                TakeRecord(source, from, target, target.LayerTable["0"], new[] { 70, 62, 420, 430, 6, 290, 370 }, 7);
            }

            TakeCurrentLayer(target, source);

            if (source.TextStyleTable.Has("Standard"))
            {
                DxfTextStyleTableRecord from = source.TextStyleTable["Standard"];
                DxfTextStyleTableRecord made = target.TextStyleTable["Standard"];
                TakeRecord(source, from, target, made, new[] { 70, 40, 41, 50, 71, 42, 3, 4 }, 5);

                // The extended data of the record replaces an application's; a TrueType font the drawing has not goes.
                if (made.Font != from.Font)
                {
                    made.Font = from.Font;
                }
            }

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
                    CadTableStyleEditor.Write(made, settings);
                }
                else
                {
                    CadTableStyleEditor.WriteNew(target, name, settings);
                }
            }
        }

        private static void TakeDimensionStyles(DxfDatabase target, DxfDatabase source)
        {
            string current = CadDimStyleEditor.Current(source);

            // The library copies no dimension style out of a drawing of R12 into a later one.
            bool styles =
                current != null && !string.Equals(source.Version, "AC1009", StringComparison.OrdinalIgnoreCase);
            var names = new List<string>();

            if (styles)
            {
                names.AddRange(new[] { "Annotative", "ISO-25", current });

                // AutoCAD leaves a Standard -PURGE would delete out of the file.
                if (CadDimStyleEditor.NamesDrawn(source).Any(n => CadDimStyleEditor.IsStyleOrChild(n, "Standard")))
                {
                    names.Add("Standard");
                }

                names = names.Where(source.DimStyleTable.Has).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

                foreach (DxfDimStyleTableRecord style in target.DimStyleTable.Cast<DxfDimStyleTableRecord>().ToList())
                {
                    RemoveDimensionStyle(target, style);
                }
            }

            // The drawing's dimension variables, its overrides of the current style among them.
            DxfDimStyleTableRecord variables = source.GetDimstyleData();

            // What the styles and the variables point at first, so that their copies point at the copies.
            var textStyles = new List<string>();

            foreach (
                DxfDimStyleTableRecord style in names.Select(n => source.DimStyleTable[n]).Concat(new[] { variables })
            )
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

            if (styles)
            {
                target.File.CopyTableRecords(source.File, "DIMSTYLE", names);
                target.Dimstyle = current;
            }

            DxfTextStyleTableRecord text = variables.Dimtxsty;
            variables.Dimtxsty =
                text != null && target.TextStyleTable.Has(text.Name) ? target.TextStyleTable[text.Name] : null;
            variables.Dimltype = Linetype(variables.Dimltype);
            variables.Dimltex1 = Linetype(variables.Dimltex1);
            variables.Dimltex2 = Linetype(variables.Dimltex2);
            variables.Dimblk = Arrow(variables.Dimblk);
            variables.Dimblk1 = Arrow(variables.Dimblk1);
            variables.Dimblk2 = Arrow(variables.Dimblk2);
            variables.Dimldrblk = Arrow(variables.Dimldrblk);
            target.SetDimstyleData(variables);

            DxfLinetypeTableRecord Linetype(DxfLinetypeTableRecord record) =>
                record != null && target.LinetypeTable.Has(record.Name) ? target.LinetypeTable[record.Name] : null;

            DxfBlockTableRecord Arrow(DxfBlockTableRecord record) =>
                record != null && target.BlockTable.Has(record.Name) ? target.BlockTable[record.Name] : null;
        }

        /// <summary>
        /// After the objects are copied: a multileader style that a multileader of the file is in is the drawing's; where
        /// none is in it, Standard is the new drawing's and there is no Annotative.
        /// </summary>
        private static void TakeDrawingStyles(DxfDatabase target, DxfDatabase source)
        {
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
