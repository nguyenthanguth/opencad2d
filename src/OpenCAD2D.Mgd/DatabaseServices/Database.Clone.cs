using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <content>Copies between drawings.</content>
    public partial class Database
    {
        /// <summary>
        /// Copies objects of this drawing into an owner of another: entities into a block, blocks into the block table, layers,
        /// linetypes and text styles into their tables, records of a dictionary into a dictionary, each with what it draws by.
        /// </summary>
        /// <remarks>
        /// As AutoCAD 2021. With <see cref="DuplicateRecordCloning.Ignore"/> (and UnmangleName) a name the other drawing has
        /// keeps its own record; with Replace that record keeps its id and takes this drawing's content; with MangleName every
        /// record brought is named <c>$0$name</c>. An owner of a wrong kind copies nothing. Dimension styles that are there
        /// already are not replaced.
        /// </remarks>
        /// <param name="identifiers">The objects, of this drawing.</param>
        /// <param name="id">The owner, of another drawing.</param>
        /// <param name="mapping">Where the pairs are noted.</param>
        /// <param name="cloning">What is done with a name the other drawing has.</param>
        /// <param name="deferTranslation">Ignored: the pointers of a copy are translated at once.</param>
        public void WblockCloneObjects(
            ObjectIdCollection identifiers,
            ObjectId id,
            IdMapping mapping,
            DuplicateRecordCloning cloning,
            bool deferTranslation
        )
        {
            ArgumentNullException.ThrowIfNull(identifiers);
            ArgumentNullException.ThrowIfNull(mapping);

            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            if (cloning == DuplicateRecordCloning.RefMangleName || cloning == DuplicateRecordCloning.NotApplicable)
            {
                mapping.DuplicateRecordCloning = cloning;
                throw new Exception(ErrorStatus.InvalidInput);
            }

            var originals = new List<(ObjectId Id, DxfDBObject Object)>(identifiers.Count);
            var seen = new HashSet<ObjectId>();

            foreach (ObjectId one in identifiers)
            {
                if (one.IsNull)
                {
                    throw new Exception(ErrorStatus.NullObjectId);
                }

                if (!ReferenceEquals(one.Database, this))
                {
                    throw new Exception(ErrorStatus.WrongDatabase);
                }

                if (IsErased(one.Number))
                {
                    throw new Exception(ErrorStatus.WasErased);
                }

                if (seen.Add(one))
                {
                    originals.Add((one, Find(one.Number)));
                }
            }

            // As AutoCAD 2021, nothing asked is nothing refused, whatever the owner is of.
            if (originals.Count == 0)
            {
                return;
            }

            Database target = id.Database;

            if (ReferenceEquals(target, this))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            target.RefuseIfOver();
            DxfDBObject owner = target.Find(id.Number, out bool gone);

            if (owner == null || gone || owner.IsErased)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            mapping.OriginalDatabase = this;
            mapping.DestinationDatabase = target;
            mapping.DeepCloneContext = DeepCloneType.WblockObjects;
            mapping.DuplicateRecordCloning = cloning;

            target.Bulk(() => new Cloning(this, target, cloning, mapping).Copy(originals, owner));
        }

        // A change of many objects at once through the library: one undo step of a document's drawing, told as a change of its
        // tables, the entities added to a space noted one by one by what calls.
        internal void Bulk(Action change) =>
            OnOwner(() =>
            {
                if (_document == null)
                {
                    Refusals.Run(change);
                    return;
                }

                CadDocument.CadOpenLevel together = _document.OpenForEdit("Database");

                try
                {
                    Edit.Table(
                        new CadEditRecord(CadEditRecordKind.TableChanged, null) { AddsLayer = true, AddsBlock = true }
                    );
                    Refusals.Run(change);
                    together?.Commit();
                    together = null;
                }
                finally
                {
                    together?.Abort();
                }
            });

        // An entity the library appended, told to the open edit.
        internal void Noted(DxfBlockTableRecord block, DxfEntity entity) => Edit?.Added(block, entity);

        // The names objects draw by: what a copy of them brings.
        private sealed class Needed
        {
            private readonly DxfDatabase _source;
            private readonly Func<string, bool> _enters;

            public Needed(DxfDatabase source, Func<string, bool> enters)
            {
                _source = source;
                _enters = enters;
            }

            public List<string> Layers { get; } = new List<string>();

            public List<string> Linetypes { get; } = new List<string>();

            public List<string> TextStyles { get; } = new List<string>();

            public List<string> DimStyles { get; } = new List<string>();

            // Nested blocks before those that hold them.
            public List<string> Blocks { get; } = new List<string>();

            private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            private void Add(List<string> list, string kind, string name)
            {
                if (!string.IsNullOrEmpty(name) && _seen.Add(kind + name))
                {
                    list.Add(name);
                }
            }

            public void Layer(string name)
            {
                if (name != null && _source.LayerTable.Has(name))
                {
                    Add(Layers, "l|", _source.LayerTable[name].Name);
                    Linetype(_source.LayerTable[name].LinetypeName);
                }
            }

            public void Linetype(string name)
            {
                if (name != null && _source.LinetypeTable.Has(name))
                {
                    Add(Linetypes, "t|", _source.LinetypeTable[name].Name);
                }
            }

            public void TextStyle(string name)
            {
                if (name != null && _source.TextStyleTable.Has(name))
                {
                    Add(TextStyles, "s|", _source.TextStyleTable[name].Name);
                }
            }

            public void Block(DxfBlockTableRecord block)
            {
                if (block == null || block.IsLayout || !_seen.Add("b|" + block.Name))
                {
                    return;
                }

                if (_enters(block.Name))
                {
                    foreach (DxfEntity entity in block)
                    {
                        Entity(entity);
                    }
                }

                Blocks.Add(block.Name);
            }

            public void Entity(DxfEntity entity)
            {
                Layer(entity.Layer);
                Linetype(entity.Linetype);

                switch (entity)
                {
                    case DxfDBText text:
                        TextStyle(text.TextStyleName);
                        break;
                    case DxfMText words:
                        TextStyle(words.TextStyleName);
                        break;
                    case DxfDimension dimension:
                        Add(DimStyles, "d|", dimension.DimensionStyleName);
                        TextStyle(dimension.TextStyle?.Name);
                        break;
                    case DxfBlockReference reference:
                        Block(reference.BlockTableRecord);

                        foreach (DxfAttributeReference attribute in reference.AttributeCollection)
                        {
                            Entity(attribute);
                        }

                        break;
                }
            }
        }

        // One WblockCloneObjects.
        private sealed class Cloning
        {
            private static readonly string[] Standard = { "0", "Defpoints", "ByLayer", "ByBlock", "Continuous" };
            private readonly Database _from;
            private readonly Database _to;
            private readonly DuplicateRecordCloning _how;
            private readonly IdMapping _map;

            public Cloning(Database from, Database to, DuplicateRecordCloning how, IdMapping map)
            {
                _from = from;
                _to = to;
                _how = how;
                _map = map;
            }

            private DxfDatabase Source => _from.Drawing;

            private DxfDatabase Target => _to.Drawing;

            private bool Replaces => _how == DuplicateRecordCloning.Replace;

            private bool Mangles => _how == DuplicateRecordCloning.MangleName;

            public void Copy(List<(ObjectId Id, DxfDBObject Object)> originals, DxfDBObject owner)
            {
                var space = owner as DxfBlockTableRecord;
                var entities = new List<(ObjectId Id, DxfEntity Entity)>();
                var needed = new Needed(Source, name => Replaces || Mangles || !Target.BlockTable.Has(name));
                var records = new List<(ObjectId Id, DxfDBObject Record, DxfDBDictionary Into)>();

                foreach ((ObjectId id, DxfDBObject original) in originals)
                {
                    switch (original)
                    {
                        case DxfAttributeReference:
                        case DxfVertex:
                            throw new Exception(
                                ErrorStatus.NotImplementedYet,
                                "An attribute or a vertex goes with its owner."
                            );
                        case DxfEntity entity when space != null:
                            entities.Add((id, entity));
                            needed.Entity(entity);
                            break;
                        case DxfBlockTableRecord block when Is(owner, Target.BlockTable):
                            needed.Block(block);
                            break;
                        case DxfLayerTableRecord layer when Is(owner, Target.LayerTable):
                            needed.Layer(layer.Name);
                            break;
                        case DxfLinetypeTableRecord linetype when Is(owner, Target.LinetypeTable):
                            needed.Linetype(linetype.Name);
                            break;
                        case DxfTextStyleTableRecord style when Is(owner, Target.TextStyleTable):
                            needed.TextStyle(style.Name);
                            break;
                        case DxfXrecord when owner is DxfDBDictionary dictionary:
                        case DxfDBDictionary when owner is DxfDBDictionary:
                            records.Add((id, original, (DxfDBDictionary)owner));
                            break;
                        case DxfEntity:
                        case DxfSymbolTableRecord:
                            // As AutoCAD 2021, an owner of another kind takes nothing, and says nothing.
                            break;
                        default:
                            throw new Exception(
                                ErrorStatus.NotImplementedYet,
                                "Entities, blocks, layers, linetypes, text styles, dictionaries and xrecords are copied; not this object."
                            );
                    }
                }

                Standards();

                var layers = Plan(needed.Layers, Target.LayerTable.Has);
                var linetypes = Plan(needed.Linetypes, Target.LinetypeTable.Has);
                var styles = Plan(needed.TextStyles, Target.TextStyleTable.Has);
                var dimensionStyles = Plan(needed.DimStyles, Target.DimStyleTable.Has);
                var blocks = Plan(needed.Blocks, Target.BlockTable.Has);

                // With MangleName what the drawing has of a name steps aside while the copies come, and takes its name back.
                var aside = new List<Action>();

                if (Mangles)
                {
                    Aside(layers, n => Target.LayerTable[n], aside);
                    Aside(linetypes, n => Target.LinetypeTable[n], aside);
                    Aside(styles, n => Target.TextStyleTable[n], aside);
                    Aside(dimensionStyles, n => Target.DimStyleTable[n], aside);
                    Aside(blocks, n => Target.BlockTable[n], aside);
                }

                var copies = new List<DxfEntity>();

                try
                {
                    // As they are: the library brings what the entities draw by in one walk, and only the rest is left.
                    if (!Replaces && !Mangles)
                    {
                        Cloned(entities, space, copies);
                    }

                    foreach ((string name, bool there) in linetypes)
                    {
                        if (!there || Mangles)
                        {
                            CadSymbolCopy.Linetype(Target, Source, name);
                        }
                    }

                    foreach ((string name, bool there) in layers)
                    {
                        if (!Target.LayerTable.Has(name))
                        {
                            CadDesignCenter.CopyLayer(Target, Source, name);
                        }
                        else if (Replaces)
                        {
                            Relayer(Source.LayerTable[name], Target.LayerTable[name], Target);
                        }
                    }

                    foreach ((string name, bool there) in styles)
                    {
                        if (!there || Mangles)
                        {
                            CadSymbolCopy.TextStyle(Target, Source, name);
                        }
                        else if (Replaces)
                        {
                            Restyle(Source.TextStyleTable[name], Target.TextStyleTable[name]);
                        }
                    }

                    foreach ((string name, bool there) in blocks)
                    {
                        if (there && Replaces)
                        {
                            CadCommands.Redefine(Target.BlockTable[name], Source, Source.BlockTable[name]);
                            CadCommands.CopyBlockProperties(Source.BlockTable[name], Target.BlockTable[name]);
                        }
                        else if (!Target.BlockTable.Has(name))
                        {
                            CadSymbolCopy.BlockDefinition(Target, Source, name);
                        }
                    }

                    if (Replaces || Mangles)
                    {
                        Cloned(entities, space, copies);
                    }

                    if (Mangles)
                    {
                        Mangle(layers, n => Target.LayerTable[n]);
                        Mangle(linetypes, n => Target.LinetypeTable[n]);
                        Mangle(styles, n => Target.TextStyleTable[n]);
                        Mangle(dimensionStyles, n => Target.DimStyleTable[n]);
                        Mangle(blocks, n => Target.BlockTable[n]);
                    }
                }
                finally
                {
                    for (int i = aside.Count - 1; i >= 0; i--)
                    {
                        aside[i]();
                    }
                }

                Pairs(layers, n => Source.LayerTable[n], n => Target.LayerTable[n]);
                Pairs(linetypes, n => Source.LinetypeTable[n], n => Target.LinetypeTable[n]);
                Pairs(styles, n => Source.TextStyleTable[n], n => Target.TextStyleTable[n]);
                Pairs(dimensionStyles, n => Source.DimStyleTable[n], n => Target.DimStyleTable[n]);

                foreach ((string name, bool there) in blocks)
                {
                    string made = Final(name, there);
                    bool filled = !there || Replaces || Mangles;
                    Pair(Source.BlockTable[name], Target.BlockTable[made], !there || Mangles, false);

                    if (filled)
                    {
                        Held(Source.BlockTable[name].ToList(), Target.BlockTable[made].ToList());
                    }
                }

                for (int i = 0; i < copies.Count; i++)
                {
                    _map.Add(new IdPair(entities[i].Id, _to.IdOf(copies[i]), true, true, true));
                    Attributes(entities[i].Entity, copies[i]);
                }

                foreach ((ObjectId id, DxfDBObject record, DxfDBDictionary into) in records)
                {
                    DxfDictionaryEntry(id, record, into);
                }
            }

            private void Cloned(
                List<(ObjectId Id, DxfEntity Entity)> entities,
                DxfBlockTableRecord space,
                List<DxfEntity> copies
            )
            {
                if (entities.Count == 0)
                {
                    return;
                }

                copies.AddRange(Source.WblockCloneObjects(entities.Select(e => e.Entity).ToList(), space));

                foreach (DxfEntity copy in copies)
                {
                    _to.Noted(space, copy);
                }
            }

            private static bool Is(DxfDBObject owner, DxfDBObject table) => owner.Handle == table.Handle;

            // Each name with whether the drawing copied into had it before.
            private static List<(string Name, bool There)> Plan(List<string> names, Func<string, bool> has) =>
                names
                    .Where(n =>
                        !Standard.Contains(n, StringComparer.OrdinalIgnoreCase)
                        && !string.Equals(n, "Standard", StringComparison.OrdinalIgnoreCase)
                        && !n.StartsWith('*')
                    )
                    .Select(n => (n, has(n)))
                    .ToList();

            private static void Aside(
                List<(string Name, bool There)> plan,
                Func<string, DxfSymbolTableRecord> record,
                List<Action> back
            )
            {
                foreach ((string name, bool there) in plan)
                {
                    if (there)
                    {
                        DxfSymbolTableRecord own = record(name);
                        string kept = own.Name;
                        own.Name = "M14$ASIDE$" + kept;
                        back.Add(() => own.Name = kept);
                    }
                }
            }

            private readonly Dictionary<string, string> _mangled = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );

            private void Mangle(List<(string Name, bool There)> plan, Func<string, DxfSymbolTableRecord> record)
            {
                foreach ((string name, bool _) in plan)
                {
                    DxfSymbolTableRecord made = record(name);
                    string free = null;

                    for (int i = 0; free == null; i++)
                    {
                        string next = "$" + i + "$" + name;

                        try
                        {
                            made.Name = next;
                            free = next;
                        }
                        catch (ArgumentException) when (i < 1000)
                        {
                            // The name is taken.
                        }
                    }

                    _mangled[made.GetType().Name + "|" + name] = free;
                }
            }

            private string Final(string name, bool there) =>
                Mangles && _mangled.TryGetValue(nameof(DxfBlockTableRecord) + "|" + name, out string made)
                    ? made
                    : name;

            private void Pairs(
                List<(string Name, bool There)> plan,
                Func<string, DxfSymbolTableRecord> source,
                Func<string, DxfSymbolTableRecord> target
            )
            {
                foreach ((string name, bool there) in plan)
                {
                    DxfSymbolTableRecord original = source(name);
                    string made =
                        Mangles && _mangled.TryGetValue(original.GetType().Name + "|" + name, out string mangled)
                            ? mangled
                            : name;
                    Pair(original, target(made), !there || Mangles, false);
                }
            }

            private void Pair(DxfDBObject original, DxfDBObject copy, bool cloned, bool primary)
            {
                ObjectId key = _from.IdOf(original);

                if (!key.IsNull)
                {
                    _map.Add(new IdPair(key, _to.IdOf(copy), cloned, primary, true));
                }
            }

            private void Held(List<DxfEntity> originals, List<DxfEntity> copies)
            {
                for (int i = 0; i < originals.Count && i < copies.Count; i++)
                {
                    Pair(originals[i], copies[i], true, false);
                    Attributes(originals[i], copies[i]);
                }
            }

            private void Attributes(DxfEntity original, DxfEntity copy)
            {
                if (original is DxfBlockReference one && copy is DxfBlockReference other)
                {
                    List<DxfAttributeReference> from = one.AttributeCollection.ToList();
                    List<DxfAttributeReference> to = other.AttributeCollection.ToList();

                    for (int i = 0; i < from.Count && i < to.Count; i++)
                    {
                        Pair(from[i], to[i], true, false);
                    }
                }
            }

            // The tables and the records every drawing has, paired as AutoCAD pairs them, cloned none.
            private void Standards()
            {
                DxfDatabase from = Source;
                DxfDatabase to = Target;
                Both(from.BlockTable, to.BlockTable);
                Both(from.LayerTable, to.LayerTable);
                Both(from.LinetypeTable, to.LinetypeTable);
                Both(from.TextStyleTable, to.TextStyleTable);
                Both(from.DimStyleTable, to.DimStyleTable);
                Both(from.ModelSpace, to.ModelSpace);
                Both(from.PaperSpace, to.PaperSpace);

                if (from.LayerTable.Has("0") && to.LayerTable.Has("0"))
                {
                    Both(from.LayerTable["0"], to.LayerTable["0"]);
                }

                foreach (string name in new[] { "ByBlock", "ByLayer", "Continuous" })
                {
                    if (from.LinetypeTable.Has(name) && to.LinetypeTable.Has(name))
                    {
                        Both(from.LinetypeTable[name], to.LinetypeTable[name]);
                    }
                }

                if (from.TextStyleTable.Has("Standard") && to.TextStyleTable.Has("Standard"))
                {
                    Both(from.TextStyleTable["Standard"], to.TextStyleTable["Standard"]);
                }
            }

            private void Both(DxfDBObject original, DxfDBObject copy)
            {
                if (original != null && copy != null)
                {
                    ObjectId key = _from.IdOf(original);
                    ObjectId value = _to.IdOf(copy);

                    if (!key.IsNull)
                    {
                        _map.Add(new IdPair(key, value, false, false, false));
                    }
                }
            }

            private static void Relayer(DxfLayerTableRecord from, DxfLayerTableRecord to, DxfDatabase database)
            {
                to.Color = from.Color;
                to.LineWeight = from.LineWeight;
                to.IsOff = from.IsOff;
                to.IsLocked = from.IsLocked;
                to.IsPlottable = from.IsPlottable;

                if (database.LinetypeTable.Has(from.LinetypeName ?? "Continuous"))
                {
                    to.LinetypeName = from.LinetypeName ?? "Continuous";
                }
            }

            private static void Restyle(DxfTextStyleTableRecord from, DxfTextStyleTableRecord to)
            {
                to.FileName = from.FileName;
                to.BigFontFileName = from.BigFontFileName;
                to.TextSize = from.TextSize;
                to.XScale = from.XScale;
                to.ObliquingAngle = from.ObliquingAngle;
                to.FlagBits = from.FlagBits;
                to.Font = from.Font;
            }

            // An xrecord or a dictionary of a dictionary, under its name, with what it holds.
            private void DxfDictionaryEntry(ObjectId id, DxfDBObject record, DxfDBDictionary into)
            {
                string name =
                    Source.TryGetObject(record.OwnerHandle, out DxfDBObject home) && home is DxfDBDictionary dictionary
                        ? dictionary.FirstOrDefault(e => ReferenceEquals(e.Value, record)).Key
                        : null;

                if (name != null && (Replaces || !into.Contains(name)))
                {
                    Enter(id, record, into, name, true);
                }
            }

            private void Enter(ObjectId id, DxfDBObject record, DxfDBDictionary into, string name, bool primary)
            {
                switch (record)
                {
                    case DxfXrecord data:
                        var made = new DxfXrecord();
                        into.SetAt(name, made);
                        made.Data = data.Data?.ToList();
                        _map.Add(new IdPair(id, _to.IdOf(made), true, primary, true));
                        break;
                    case DxfDBDictionary held:
                        var within = new DxfDBDictionary();
                        into.SetAt(name, within);
                        _map.Add(new IdPair(id, _to.IdOf(within), true, primary, true));

                        foreach (DxfDBDictionaryEntry entry in held.ToList())
                        {
                            if (entry.Value != null)
                            {
                                Enter(_from.IdOf(entry.Value), entry.Value, within, entry.Key, false);
                            }
                        }

                        break;
                }
            }
        }
    }
}
