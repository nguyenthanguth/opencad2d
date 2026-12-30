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
        /// record brought is named <c>$0$name</c>. Layer 0, the linetypes ByLayer, ByBlock and Continuous and the styles
        /// Standard are never replaced or renamed. An owner of a wrong kind copies nothing. An xrecord or a dictionary is
        /// entered as <c>*A1</c> unless Replace is asked, and a dictionary brings its entries only where it treats them as hard
        /// (<see cref="DBDictionary.TreatElementsAsHard"/>).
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

            // Told of the drawing copied from, with the pairs filled as the copies are made.
            _wblocking = true;

            try
            {
                TellDeepCloneBegins(mapping);
                TellWblockObjects(mapping);
                target.Bulk(() => new Cloning(this, target, cloning, mapping).Copy(originals, owner));
                TellTranslation(mapping);
                TellDeepCloneEnded();
                Tell(() => Raise(_wblockEnded));
            }
            finally
            {
                _wblocking = false;
            }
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

            public void DimStyle(string name)
            {
                if (name == null || !_source.DimStyleTable.Has(name))
                {
                    return;
                }

                DxfDimStyleTableRecord style = _source.DimStyleTable[name];
                TextStyle(style.Dimtxsty?.Name);
                Linetype(style.Dimltype?.Name);
                Linetype(style.Dimltex1?.Name);
                Linetype(style.Dimltex2?.Name);
                Block(style.Dimblk);
                Block(style.Dimblk1);
                Block(style.Dimblk2);
                Block(style.Dimldrblk);
                Add(DimStyles, "d|", style.Name);
            }

            public void Block(DxfBlockTableRecord block)
            {
                if (block == null || block.IsLayout || !_seen.Add("b|" + block.Name))
                {
                    return;
                }

                // An anonymous block is its own copy's, whatever the drawing has of the name.
                if (block.Name.StartsWith('*') || _enters(block.Name))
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
                        DimStyle(dimension.DimensionStyleName);
                        TextStyle(dimension.TextStyle?.Name);

                        // What draws it, its points on Defpoints among them.
                        foreach (DxfEntity drawn in dimension.DimBlock?.ToList() ?? new List<DxfEntity>())
                        {
                            Entity(drawn);
                        }

                        break;
                    case DxfLeader leader:
                        DimStyle(leader.DimensionStyleName);
                        break;
                    case DxfTolerance tolerance:
                        DimStyle(tolerance.DimensionStyleName);
                        break;
                    case DxfBlockReference reference:
                        // An anonymous copy of a dynamic block brings the block it is of.
                        Block(reference.DynamicBlockTableRecord);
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
            // The records every drawing has, by table: never replaced or renamed, as in AutoCAD 2021, which does both to
            // the dimension style Standard.
            private static readonly string[] FixedLayers = { "0", "Defpoints" };
            private static readonly string[] FixedLinetypes = { "ByLayer", "ByBlock", "Continuous" };
            private static readonly string[] FixedStyles = { "Standard" };
            private static readonly string[] None = Array.Empty<string>();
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
                        case DxfDimStyleTableRecord dimensions when Is(owner, Target.DimStyleTable):
                            needed.DimStyle(dimensions.Name);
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
                                "Entities, blocks, layers, linetypes, text and dimension styles, dictionaries and xrecords are copied; not this object."
                            );
                    }
                }

                Standards();

                var layers = Plan(needed.Layers, Target.LayerTable.Has, FixedLayers);
                var linetypes = Plan(needed.Linetypes, Target.LinetypeTable.Has, FixedLinetypes);
                var styles = Plan(needed.TextStyles, Target.TextStyleTable.Has, FixedStyles);
                var dimensionStyles = Plan(needed.DimStyles, Target.DimStyleTable.Has, None);
                var blocks = Plan(needed.Blocks, Target.BlockTable.Has, None);

                // With MangleName what the drawing has of a name steps aside while the copies come, and takes its name back.
                var aside =
                    new List<(Func<string, DxfSymbolTableRecord> Table, string Name, DxfSymbolTableRecord Own)>();
                var copies = new List<DxfEntity>();

                try
                {
                    if (Mangles)
                    {
                        Aside(layers, Layer, aside);
                        Aside(linetypes, Linetype, aside);
                        Aside(styles, TextStyle, aside);
                        Aside(dimensionStyles, DimStyle, aside);
                        Aside(blocks, Block, aside);
                    }

                    // As they are: the library brings what the entities draw by in one walk, and only the rest is left.
                    if (!Replaces && !Mangles)
                    {
                        Cloned(entities, space, copies);
                    }

                    foreach ((string name, bool there, bool kept) in linetypes)
                    {
                        if (!there || (Mangles && !kept))
                        {
                            CadSymbolCopy.Linetype(Target, Source, name);
                        }
                    }

                    foreach ((string name, bool there, bool kept) in layers)
                    {
                        if (!Target.LayerTable.Has(name))
                        {
                            CadDesignCenter.CopyLayer(Target, Source, name);
                        }
                        else if (Replaces && !kept)
                        {
                            Relayer(Source.LayerTable[name], Target.LayerTable[name], Target);
                        }
                    }

                    foreach ((string name, bool there, bool kept) in styles)
                    {
                        if (!Target.TextStyleTable.Has(name))
                        {
                            CadSymbolCopy.TextStyle(Target, Source, name);
                        }
                        else if (Replaces && !kept)
                        {
                            Restyle(Source.TextStyleTable[name], Target.TextStyleTable[name]);
                        }
                    }

                    foreach ((string name, bool there, bool kept) in dimensionStyles)
                    {
                        if (!Target.DimStyleTable.Has(name) || (Replaces && !kept))
                        {
                            CadSymbolCopy.DimensionStyle(Target, Source, name);
                        }
                    }

                    foreach ((string name, bool there, bool kept) in blocks)
                    {
                        if (!Target.BlockTable.Has(name))
                        {
                            Define(name);
                        }
                        else if (there && Replaces && Redefines(Source.BlockTable[name], Target.BlockTable[name]))
                        {
                            CadCommands.Redefine(Target.BlockTable[name], Source, Source.BlockTable[name]);
                            CadCommands.CopyBlockProperties(Source.BlockTable[name], Target.BlockTable[name]);
                        }
                    }

                    if (Replaces || Mangles)
                    {
                        Cloned(entities, space, copies);
                    }
                }
                finally
                {
                    // Also where a copy failed halfway: what came under a name steps on, and the drawing's own is given back.
                    for (int i = aside.Count - 1; i >= 0; i--)
                    {
                        TakeBack(aside[i].Table, aside[i].Name, aside[i].Own);
                    }
                }

                if (Mangles)
                {
                    // What the drawing had not comes under the new name too.
                    Mangle(layers, Layer);
                    Mangle(linetypes, Linetype);
                    Mangle(styles, TextStyle);
                    Mangle(dimensionStyles, DimStyle);
                    Mangle(blocks, Block);
                }

                Pairs(layers, n => Source.LayerTable[n], Layer);
                Pairs(linetypes, n => Source.LinetypeTable[n], Linetype);
                Pairs(styles, n => Source.TextStyleTable[n], TextStyle);
                Pairs(dimensionStyles, n => Source.DimStyleTable[n], DimStyle);

                foreach ((string name, bool there, bool kept) in blocks)
                {
                    string made = Final(name);
                    bool filled =
                        !there || Mangles || (Replaces && Redefines(Source.BlockTable[name], Target.BlockTable[made]));
                    Pair(Source.BlockTable[name], Target.BlockTable[made], !there || Mangles, false);

                    if (filled)
                    {
                        Held(Source.BlockTable[name].ToList(), Target.BlockTable[made].ToList());
                    }
                }

                for (int i = 0; i < copies.Count; i++)
                {
                    _map.Add(new IdPair(entities[i].Id, _to.IdOf(copies[i]), true, true, true));
                    Owned(entities[i].Entity, copies[i]);
                }

                foreach ((ObjectId id, DxfDBObject record, DxfDBDictionary into) in records)
                {
                    DxfDictionaryEntry(id, record, into);
                }
            }

            // The source once more, for a carrier INSERT to be put into: the source itself is not touched.
            private DxfDatabase _working;

            // A block the drawing has not. A dynamic one comes with an INSERT of it, so that it stays dynamic.
            private void Define(string name)
            {
                if (Source.BlockTable[name].IsDynamicBlock)
                {
                    CadSymbolCopy.Block(Target, _working ??= CadDrawingFile.StateOf(Source), name);
                }
                else
                {
                    CadSymbolCopy.BlockDefinition(Target, Source, name);
                }
            }

            // Whether Replace writes a block over the drawing's own. A dynamic block over a dynamic one is left as it is:
            // what makes it dynamic cannot be written into a record that is there, and a plain copy would take it away.
            private static bool Redefines(DxfBlockTableRecord from, DxfBlockTableRecord to) =>
                !to.IsFromExternalReference && !(from.IsDynamicBlock && to.IsDynamicBlock);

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

            private DxfSymbolTableRecord Layer(string name) =>
                Target.LayerTable.Has(name) ? Target.LayerTable[name] : null;

            private DxfSymbolTableRecord Linetype(string name) =>
                Target.LinetypeTable.Has(name) ? Target.LinetypeTable[name] : null;

            private DxfSymbolTableRecord TextStyle(string name) =>
                Target.TextStyleTable.Has(name) ? Target.TextStyleTable[name] : null;

            private DxfSymbolTableRecord DimStyle(string name) =>
                Target.DimStyleTable.Has(name) ? Target.DimStyleTable[name] : null;

            private DxfSymbolTableRecord Block(string name) =>
                Target.BlockTable.Has(name) ? Target.BlockTable[name] : null;

            // Each name with whether the drawing copied into had it before and whether it is one every drawing has. A name
            // AutoCAD gives itself (*U, *D, *T, *ADSK_CONSTRAINTS) goes with what draws by it.
            private static List<(string Name, bool There, bool Kept)> Plan(
                List<string> names,
                Func<string, bool> has,
                string[] built
            ) =>
                names
                    .Where(n => !n.StartsWith('*'))
                    .Select(n => (n, has(n), built.Contains(n, StringComparer.OrdinalIgnoreCase)))
                    .ToList();

            private static void Aside(
                List<(string Name, bool There, bool Kept)> plan,
                Func<string, DxfSymbolTableRecord> record,
                List<(Func<string, DxfSymbolTableRecord>, string, DxfSymbolTableRecord)> aside
            )
            {
                foreach ((string name, bool there, bool kept) in plan)
                {
                    if (there && !kept)
                    {
                        DxfSymbolTableRecord own = record(name);
                        string was = own.Name;
                        // Short, whatever the length of the name.
                        own.Name = "M14$ASIDE$" + aside.Count;
                        aside.Add((record, was, own));
                    }
                }
            }

            private void TakeBack(Func<string, DxfSymbolTableRecord> record, string name, DxfSymbolTableRecord own)
            {
                if (record(name) is DxfSymbolTableRecord came && !ReferenceEquals(came, own))
                {
                    Rename(came, name);
                }

                own.Name = name;
            }

            private void Rename(DxfSymbolTableRecord record, string name)
            {
                string free = null;

                for (int i = 0; free == null; i++)
                {
                    string next = "$" + i + "$" + name;

                    // A name of 255 characters at most.
                    next = next.Length > 255 ? next.Substring(0, 255) : next;

                    try
                    {
                        record.Name = next;
                        free = next;
                    }
                    catch (ArgumentException) when (i < 1000)
                    {
                        // The name is taken.
                    }
                }

                _mangled[record.GetType().Name + "|" + name] = free;
            }

            private readonly Dictionary<string, string> _mangled = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase
            );

            private void Mangle(
                List<(string Name, bool There, bool Kept)> plan,
                Func<string, DxfSymbolTableRecord> record
            )
            {
                foreach ((string name, bool there, bool kept) in plan)
                {
                    // One the drawing had is renamed already, when it gave the name back.
                    if (!there && !kept && record(name) is DxfSymbolTableRecord made)
                    {
                        Rename(made, name);
                    }
                }
            }

            // The name a block is copied under.
            private string Final(string name) =>
                Mangles && _mangled.TryGetValue(nameof(DxfBlockTableRecord) + "|" + name, out string made)
                    ? made
                    : name;

            private void Pairs(
                List<(string Name, bool There, bool Kept)> plan,
                Func<string, DxfSymbolTableRecord> source,
                Func<string, DxfSymbolTableRecord> target
            )
            {
                foreach ((string name, bool there, bool kept) in plan)
                {
                    DxfSymbolTableRecord original = source(name);
                    string made =
                        Mangles && _mangled.TryGetValue(original.GetType().Name + "|" + name, out string mangled)
                            ? mangled
                            : name;

                    if (target(made) is DxfSymbolTableRecord copy)
                    {
                        Pair(original, copy, !there || (Mangles && !kept), false);
                    }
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
                    Owned(originals[i], copies[i]);
                }
            }

            // What an entity's copy came with: its attributes, and the anonymous block that draws it.
            private void Owned(DxfEntity original, DxfEntity copy)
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

                DxfBlockTableRecord drawn = Drawn(original);
                DxfBlockTableRecord made = Drawn(copy);

                if (
                    drawn != null
                    && made != null
                    && drawn.Name.StartsWith('*')
                    && !drawn.IsLayout
                    && _paired.Add(drawn)
                )
                {
                    Pair(drawn, made, true, false);
                    Held(drawn.ToList(), made.ToList());
                }
            }

            private static DxfBlockTableRecord Drawn(DxfEntity entity) =>
                entity switch
                {
                    DxfTable table => table.BlockTableRecord,
                    DxfBlockReference reference => reference.BlockTableRecord,
                    DxfDimension dimension => dimension.DimBlock,
                    _ => null,
                };

            private readonly HashSet<DxfBlockTableRecord> _paired = new HashSet<DxfBlockTableRecord>();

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

                foreach (string name in FixedLayers)
                {
                    if (from.LayerTable.Has(name) && to.LayerTable.Has(name))
                    {
                        Both(from.LayerTable[name], to.LayerTable[name]);
                    }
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

            // An xrecord or a dictionary put into a dictionary. As AutoCAD 2021 it is entered as *A1, *A2 and so on, whether
            // its name is taken or not; with Replace it takes its own name, in place of what is there.
            private void DxfDictionaryEntry(ObjectId id, DxfDBObject record, DxfDBDictionary into)
            {
                string name =
                    Replaces
                    && Source.TryGetObject(record.OwnerHandle, out DxfDBObject home)
                    && home is DxfDBDictionary dictionary
                        ? dictionary.FirstOrDefault(e => ReferenceEquals(e.Value, record)).Key
                        : null;

                for (int i = 1; name == null; i++)
                {
                    name = into.Contains("*A" + i) ? null : "*A" + i;
                }

                Enter(id, record, into, name, true);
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
                        within.TreatElementsAsHard = held.TreatElementsAsHard;
                        _map.Add(new IdPair(id, _to.IdOf(within), true, primary, true));

                        // As AutoCAD 2021, a dictionary brings only what it owns hard.
                        foreach (
                            DxfDBDictionaryEntry entry in held.TreatElementsAsHard
                                ? held.ToList()
                                : new List<DxfDBDictionaryEntry>()
                        )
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
