using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The handles of a selection set of the object model, in the order they were added; each change counts in
    /// <see cref="Version"/>, so that what is worked out from them is made again only after one.
    /// </summary>
    internal sealed class LispAxHandles : IEnumerable<string>
    {
        private readonly List<string> _items = new List<string>();

        /// <summary>Gets how many times the handles changed.</summary>
        internal int Version { get; private set; }

        /// <summary>Gets how many handles there are.</summary>
        internal int Count => _items.Count;

        /// <summary>Adds a handle.</summary>
        /// <param name="handle">The handle.</param>
        internal void Add(string handle)
        {
            _items.Add(handle);
            Version++;
        }

        /// <summary>Adds handles.</summary>
        /// <param name="handles">The handles.</param>
        internal void AddRange(IEnumerable<string> handles)
        {
            _items.AddRange(handles);
            Version++;
        }

        /// <summary>Takes every handle out.</summary>
        internal void Clear()
        {
            _items.Clear();
            Version++;
        }

        /// <summary>Takes out the handles a test passes.</summary>
        /// <param name="match">The test.</param>
        internal void RemoveAll(Predicate<string> match)
        {
            if (_items.RemoveAll(match) > 0)
            {
                Version++;
            }
        }

        /// <summary>Tells whether a handle passes a test.</summary>
        /// <param name="match">The test.</param>
        /// <returns>True where one does.</returns>
        internal bool Exists(Predicate<string> match) => _items.Exists(match);

        /// <inheritdoc/>
        public IEnumerator<string> GetEnumerator() => _items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>The handles a selection set of the object model holds, and whether <c>Delete</c> took it out of the collection.</summary>
    internal sealed class LispAxSet
    {
        /// <summary>Gets or sets the name; empty for the active and the pick-first sets, which are no member of the collection.</summary>
        internal string Name { get; set; }

        /// <summary>Gets the handles in the order they were added.</summary>
        internal LispAxHandles Handles { get; } = new LispAxHandles();

        /// <summary>Gets or sets whether <c>Delete</c> was called.</summary>
        internal bool Deleted { get; set; }

        /// <summary>Gets or sets the handles of the set that are in the drawing, as last worked out; null before.</summary>
        internal List<string> Live { get; set; }

        /// <summary>Gets or sets the <see cref="LispAxHandles.Version"/> the <see cref="Live"/> list was worked out at.</summary>
        internal int LiveVersion { get; set; }

        /// <summary>Gets or sets the database the <see cref="Live"/> list was worked out in: an undo loads a new one, whose versions start again.</summary>
        internal DxfDatabase LiveDatabase { get; set; }

        /// <summary>Gets or sets the state of the drawing's spaces the <see cref="Live"/> list was worked out at.</summary>
        internal long LiveStamp { get; set; }
    }

    /// <summary>The color an AcCmColor object holds: a copy of the color of an entity or a layer, changed through its own members.</summary>
    internal sealed class LispAxColor
    {
        /// <summary>Makes a holder.</summary>
        /// <param name="color">The color it starts as.</param>
        internal LispAxColor(DxfColor color)
        {
            Color = color;
        }

        /// <summary>Gets or sets the color.</summary>
        internal DxfColor Color { get; set; }
    }

    /// <summary>
    /// The application, the document, the collections (blocks, layers, text styles, linetypes, dimension styles, selection
    /// sets), the blocks and table records, the selection sets, the AcCmColor and the undo marks of the object model
    /// (D219 to D222, D225).
    /// </summary>
    internal sealed partial class LispActiveX
    {
        private static readonly string[][] Collections =
        {
            new[] { "Blocks", "IAcadBlocks" },
            new[] { "Layers", "IAcadLayers" },
            new[] { "TextStyles", "IAcadTextStyles" },
            new[] { "Linetypes", "IAcadLineTypes" },
            new[] { "DimStyles", "IAcadDimStyles" },
            new[] { "SelectionSets", "IAcadSelectionSets" },
            new[] { "Layouts", "IAcadLayouts" },
            new[] { "Documents", "IAcadDocuments" },
            new[] { "Dictionaries", "IAcadDictionaries" },
        };

        private readonly List<LispAxSet> _sets = new List<LispAxSet>();
        private DxfDatabase _indexed;
        private Dictionary<string, DxfSymbolTableRecord> _records;

        #region Identity

        /// <summary>
        /// A new value for an object, at every read: <c>eq</c> of two values of one object is nil and <c>equal</c> T (AutoCAD 2021,
        /// GUI g2).
        /// </summary>
        internal LispVlaObject Make(LispVlaKind kind, string interfaceName, string key) =>
            new LispVlaObject(kind, interfaceName, key);

        /// <summary>Lets a value go (<c>vlax-release-object</c>): it is marked released, prints as zeros and cannot be used again.</summary>
        internal void Release(LispVlaObject target) => target.IsReleased = true;

        /// <summary>Gets the application: one per interpreter.</summary>
        internal LispVlaObject Application => Make(LispVlaKind.Application, "IAcadApplication", "");

        /// <summary>Gets the document of the session.</summary>
        internal LispVlaObject DocumentObject => Make(LispVlaKind.Document, "IAcadDocument", "");

        /// <summary>Gets a collection of the document by its name: <c>Blocks</c>, <c>Layers</c>, ...</summary>
        internal LispVlaObject Collection(string name)
        {
            foreach (string[] known in Collections)
            {
                if (string.Equals(known[0], name, StringComparison.OrdinalIgnoreCase))
                {
                    return Make(LispVlaKind.Collection, known[1], known[0]);
                }
            }

            throw UnknownName(name);
        }

        /// <summary>
        /// Gives an error where a value is of an object that is released (<c>null interface pointer: #&lt;VLA-OBJECT 000...&gt;</c>,
        /// AutoCAD 2021, GUI g2), erased (<c>Automation Error. Object was erased</c>) or a selection set taken out of its collection.
        /// </summary>
        internal void EnsureLive(LispVlaObject target)
        {
            if (target.IsReleased)
            {
                throw Released();
            }

            switch (target.Kind)
            {
                case LispVlaKind.DynamicProperty:
                case LispVlaKind.Entity:
                case LispVlaKind.Object:
                    ItemOf(target);
                    break;
                case LispVlaKind.Block:
                case LispVlaKind.Record:
                    RecordOf(target);
                    break;
                case LispVlaKind.SelectionSet:
                    if (SetOf(target).Deleted)
                    {
                        throw Automation("Selection Set was deleted");
                    }

                    break;
                case LispVlaKind.Layout:
                    SpaceOf(target);
                    break;
            }
        }

        /// <summary>Whether the object of a value is erased: an entity or a record that is not in the drawing, or a selection set that was deleted.</summary>
        internal bool IsErased(LispVlaObject target)
        {
            switch (target.Kind)
            {
                case LispVlaKind.DynamicProperty:
                case LispVlaKind.Entity:
                case LispVlaKind.Object:
                    return FindItemOf(target) == null;
                case LispVlaKind.Block:
                case LispVlaKind.Record:
                    return FindRecordOf(target) == null;
                case LispVlaKind.SelectionSet:
                    return SetOf(target).Deleted;
                case LispVlaKind.Layout:
                    return FindSpace(target.Key) == null;
                default:
                    return false;
            }
        }

        #endregion

        #region Records and blocks

        /// <summary>The record of a handle in one of the tables: null where none holds it, or it is erased.</summary>
        internal DxfSymbolTableRecord FindRecord(string handle)
        {
            DxfDatabase database = Document.Database;

            for (int round = 0; round < 2; round++)
            {
                if (round == 1 || _records == null || !ReferenceEquals(_indexed, database))
                {
                    _records = new Dictionary<string, DxfSymbolTableRecord>(StringComparer.OrdinalIgnoreCase);
                    _indexed = database;

                    foreach (DxfSymbolTableRecord record in database.LayerTable)
                    {
                        Index(record);
                    }

                    foreach (DxfSymbolTableRecord record in database.TextStyleTable)
                    {
                        Index(record);
                    }

                    foreach (DxfSymbolTableRecord record in database.LinetypeTable)
                    {
                        Index(record);
                    }

                    foreach (DxfSymbolTableRecord record in database.DimStyleTable)
                    {
                        Index(record);
                    }

                    foreach (DxfSymbolTableRecord record in database.BlockTable)
                    {
                        Index(record);
                    }
                }

                if (_records.TryGetValue(handle, out DxfSymbolTableRecord found) && !found.IsErased)
                {
                    return found;
                }
            }

            return null;
        }

        private void Index(DxfSymbolTableRecord record)
        {
            if (!string.IsNullOrEmpty(record.Handle))
            {
                _records[record.Handle] = record;
            }
        }

        private DxfSymbolTableRecord FindRecordOf(LispVlaObject target) => FindRecord(target.Key);

        /// <summary>The record a value stands for; <c>Automation Error. Object was erased</c> where it is gone.</summary>
        internal DxfSymbolTableRecord RecordOf(LispVlaObject target) =>
            FindRecordOf(target) ?? throw Automation("Object was erased");

        /// <summary>The block a value stands for.</summary>
        internal DxfBlockTableRecord BlockOf(LispVlaObject target) =>
            RecordOf(target) as DxfBlockTableRecord ?? throw Automation("Object was erased");

        /// <summary>The value of a record of a table or a block: its interface follows its kind (model space, a layout's block, a block).</summary>
        internal LispVlaObject WrapRecord(DxfSymbolTableRecord record)
        {
            string handle = record.Handle ?? "";

            switch (record)
            {
                case DxfBlockTableRecord block:
                    string name = block.Name ?? "";
                    string face =
                        string.Equals(name, DxfBlockTableRecord.ModelSpace, StringComparison.OrdinalIgnoreCase)
                            ? "IAcadModelSpace"
                        : block.IsLayout ? "IAcadPaperSpace"
                        : "IAcadBlock";
                    return Make(LispVlaKind.Block, face, handle);
                case DxfLayerTableRecord _:
                    return Make(LispVlaKind.Record, "IAcadLayer", handle);
                case DxfTextStyleTableRecord _:
                    return Make(LispVlaKind.Record, "IAcadTextStyle", handle);
                case DxfLinetypeTableRecord _:
                    return Make(LispVlaKind.Record, "IAcadLineType", handle);
                case DxfDimStyleTableRecord _:
                    return Make(LispVlaKind.Record, "IAcadDimStyle", handle);
                default:
                    return Make(LispVlaKind.Record, "IAcadObject", handle);
            }
        }

        private static string ObjectNameOfRecord(DxfSymbolTableRecord record)
        {
            switch (record)
            {
                case DxfBlockTableRecord _:
                    return "AcDbBlockTableRecord";
                case DxfLayerTableRecord _:
                    return "AcDbLayerTableRecord";
                case DxfTextStyleTableRecord _:
                    return "AcDbTextStyleTableRecord";
                case DxfLinetypeTableRecord _:
                    return "AcDbLinetypeTableRecord";
                case DxfDimStyleTableRecord _:
                    return "AcDbDimStyleTableRecord";
                default:
                    return "AcDbSymbolTableRecord";
            }
        }

        #endregion

        #region Collections

        /// <summary>The records of the table a collection stands for, in the table's order.</summary>
        private List<DxfSymbolTableRecord> RecordsOf(string collection)
        {
            DxfDatabase database = Document.Database;
            var records = new List<DxfSymbolTableRecord>();

            switch (collection)
            {
                case "Blocks":
                    foreach (DxfSymbolTableRecord record in database.BlockTable)
                    {
                        records.Add(record);
                    }

                    break;
                case "Layers":
                    foreach (DxfSymbolTableRecord record in database.LayerTable)
                    {
                        records.Add(record);
                    }

                    break;
                case "TextStyles":
                    foreach (DxfSymbolTableRecord record in database.TextStyleTable)
                    {
                        records.Add(record);
                    }

                    break;
                case "Linetypes":
                    foreach (DxfSymbolTableRecord record in database.LinetypeTable)
                    {
                        records.Add(record);
                    }

                    break;
                case "DimStyles":
                    foreach (DxfSymbolTableRecord record in database.DimStyleTable)
                    {
                        records.Add(record);
                    }

                    break;
            }

            return records;
        }

        /// <summary>The members of a collection as values, in <c>Item</c> order (D220); what <c>vlax-for</c> and <c>vlax-map-collection</c> walk.</summary>
        internal List<LispVlaObject> ItemsOfCollection(LispVlaObject target)
        {
            var items = new List<LispVlaObject>();

            switch (target.Kind)
            {
                case LispVlaKind.Collection when target.Key == "Layouts":
                    foreach (CadSpace space in Document.Spaces)
                    {
                        items.Add(WrapLayout(space));
                    }

                    break;
                case LispVlaKind.Collection when target.Key == "SelectionSets":
                    foreach (LispAxSet set in _sets)
                    {
                        if (!set.Deleted)
                        {
                            items.Add(SetValue(set));
                        }
                    }

                    break;
                case LispVlaKind.Collection when target.Key == "Documents":
                    items.Add(DocumentObject);
                    break;
                case LispVlaKind.Collection when target.Key == "Dictionaries":
                case LispVlaKind.Object when target.InterfaceName == "IAcadDictionary":
                    foreach (
                        KeyValuePair<string, string> entry in DictionaryEntries(
                            target.Kind == LispVlaKind.Object ? HandleOf(target) : RootDictionary
                        )
                    )
                    {
                        LispVlaObject named = Wrap(entry.Value);

                        if (named != null)
                        {
                            items.Add(named);
                        }
                    }

                    break;
                case LispVlaKind.Collection:
                    foreach (DxfSymbolTableRecord record in RecordsOf(target.Key))
                    {
                        items.Add(WrapRecord(record));
                    }

                    break;
                case LispVlaKind.Block:
                    foreach (DxfItem item in LispDrawing.Items(BlockOf(target)))
                    {
                        items.Add(WrapEntity(item));
                    }

                    break;
                case LispVlaKind.SelectionSet:
                    foreach (string handle in LiveHandles(SetOf(target)))
                    {
                        LispVlaObject wrapped = Wrap(handle);

                        if (wrapped != null)
                        {
                            items.Add(wrapped);
                        }
                    }

                    break;
                default:
                    throw LispInterpreter.TypeError("VLA-object collection:", target);
            }

            return items;
        }

        private int CountOf(LispVlaObject target)
        {
            switch (target.Kind)
            {
                case LispVlaKind.Collection when target.Key == "Layouts":
                    return Document.Spaces.Count;
                case LispVlaKind.Collection when target.Key == "SelectionSets":
                    return ItemsOfCollection(target).Count;
                case LispVlaKind.Collection when target.Key == "Documents":
                    return 1;
                case LispVlaKind.Collection when target.Key == "Dictionaries":
                    return DictionaryEntries(RootDictionary).Count;
                case LispVlaKind.Collection:
                    return RecordsOf(target.Key).Count;
                case LispVlaKind.Block:
                    return LispDrawing.IndexOf(BlockOf(target)).Live.Count;
                default:
                    return LiveHandles(SetOf(target)).Count;
            }
        }

        /// <summary>
        /// <c>Item</c> of a collection, a block or a selection set: an integer, a real or a variant index from 0, or, for a
        /// collection, a name (any case for the tables, as written for the selection sets). Past the end (AutoCAD 2021, GUI g2,
        /// g3): <c>Automation Error. Description was not provided.</c>, for the selection sets <c>Automation Error. Invalid
        /// argument index in Item</c>; a name that is not there <c>Automation Error. Key not found</c>.
        /// </summary>
        private object CollectionItem(LispVlaObject target, object index)
        {
            object held = index is LispVariant variant ? variant.Value : index;

            if (target.Kind == LispVlaKind.Collection && target.Key == "Layouts")
            {
                return LayoutItem(held);
            }

            if (target.Kind == LispVlaKind.Collection && target.Key == "Dictionaries")
            {
                return DictionaryItem(RootDictionary, held);
            }

            if (target.Kind == LispVlaKind.Collection && target.Key == "Documents")
            {
                if (held is string title)
                {
                    return string.Equals(title, DocumentName, StringComparison.OrdinalIgnoreCase)
                        ? DocumentObject
                        : throw Automation("Key not found");
                }

                return IntOf(held) == 0 ? DocumentObject : throw Automation("Description was not provided.");
            }

            if (held is string name)
            {
                if (target.Kind != LispVlaKind.Collection)
                {
                    throw Automation("Key not found");
                }

                if (target.Key == "SelectionSets")
                {
                    foreach (LispVlaObject set in ItemsOfCollection(target))
                    {
                        if (string.Equals(SetOf(set).Name, name, StringComparison.Ordinal))
                        {
                            return set;
                        }
                    }

                    throw Automation("Key not found");
                }

                foreach (DxfSymbolTableRecord record in RecordsOf(target.Key))
                {
                    if (string.Equals(record.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        return WrapRecord(record);
                    }
                }

                throw Automation("Key not found");
            }

            int at = IntOf(held);
            bool sets = target.Kind == LispVlaKind.Collection && target.Key == "SelectionSets";
            LispException past = Automation(sets ? "Invalid argument index in Item" : "Description was not provided.");

            if (at < 0)
            {
                throw past;
            }

            if (target.Kind == LispVlaKind.Collection && !sets)
            {
                List<DxfSymbolTableRecord> records = RecordsOf(target.Key);
                return at < records.Count ? WrapRecord(records[at]) : throw past;
            }

            if (target.Kind == LispVlaKind.Block)
            {
                // The member by its place in the list the block's index keeps, and only that one wrapped: a loop over the index
                // reads each in no time that grows with the block.
                List<DxfItem> live = LispDrawing.IndexOf(BlockOf(target)).Live;
                return at < live.Count ? WrapEntity(live[at]) : throw past;
            }

            if (target.Kind == LispVlaKind.SelectionSet)
            {
                List<string> handles = LiveHandles(SetOf(target));

                if (at >= handles.Count)
                {
                    throw past;
                }

                LispVlaObject member = Wrap(handles[at]);

                if (member != null)
                {
                    return member;
                }
            }

            List<LispVlaObject> items = ItemsOfCollection(target);
            return at < items.Count ? items[at] : throw past;
        }

        private string DocumentName =>
            Path.GetFileName(Document.FileName ?? "") is string n && n.Length > 0 ? n : "Drawing1.dwg";

        #endregion

        #region Selection sets

        /// <summary>The state of a selection set value.</summary>
        internal static LispAxSet SetOf(LispVlaObject target) => (LispAxSet)target.State;

        /// <summary>
        /// The handles of a set that are still entities of the drawing, by the handle they have now, each once, in the order the
        /// set has them. Worked out again only where the set changed or an entity was put in a space or taken out of one since,
        /// so that a loop of <c>Item</c> over a set of 20 000 reads each by its place. Not to be changed by the caller.
        /// </summary>
        internal List<string> LiveHandles(LispAxSet set)
        {
            long stamp = SpacesStamp();

            if (
                set.Live != null
                && set.LiveVersion == set.Handles.Version
                && set.LiveStamp == stamp
                && ReferenceEquals(set.LiveDatabase, Document.Database)
            )
            {
                return set.Live;
            }

            var live = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string handle in set.Handles)
            {
                string now = State.Resolve(handle);

                if (Document.FindEntity(now) != null && seen.Add(now))
                {
                    live.Add(now);
                }
            }

            set.Live = live;
            set.LiveVersion = set.Handles.Version;
            set.LiveStamp = stamp;
            set.LiveDatabase = Document.Database;
            return live;
        }

        /// <summary>
        /// Stands for the entities of the drawing's spaces: it differs after an entity was put into a space or taken out of one
        /// (undo and an erase included), so that a list worked out from them can be told to be old.
        /// </summary>
        private long SpacesStamp()
        {
            long stamp = Document.UndoPosition;

            foreach (CadSpace space in Document.Spaces)
            {
                DxfSpace entities = space.Block.EntitySpace;
                stamp = unchecked(stamp * 31 + (entities == null ? -1 : entities.Version));
                stamp = unchecked(stamp * 31 + (entities == null ? -1 : entities.Count));
            }

            return stamp;
        }

        /// <summary>A new value of a selection set: every read gives one, all of the same set.</summary>
        private static LispVlaObject SetValue(LispAxSet set) =>
            new LispVlaObject(LispVlaKind.SelectionSet, "IAcadSelectionSet", set.Name) { State = set };

        /// <summary>
        /// A selection set of the collection, made empty, kept by the interpreter under its name; names are case-sensitive
        /// (AutoCAD 2021, GUI g2): <c>Automation Error. The named selection set exists</c> for one that is there.
        /// </summary>
        private LispVlaObject AddSet(string name)
        {
            foreach (LispAxSet set in _sets)
            {
                if (!set.Deleted && string.Equals(set.Name, name, StringComparison.Ordinal))
                {
                    throw Automation("The named selection set exists");
                }
            }

            var made = new LispAxSet { Name = name };
            _sets.Add(made);
            return SetValue(made);
        }

        /// <summary>
        /// The set the application keeps under a name of its own, <c>CURRENT</c> for the last selection and <c>PICKFIRST</c> for
        /// the pick-first one: made at the first read and added to the collection, its objects set at each read (GUI g2).
        /// </summary>
        private LispVlaObject NamedSet(string name, IEnumerable<string> handles)
        {
            LispAxSet found = null;

            foreach (LispAxSet set in _sets)
            {
                if (!set.Deleted && string.Equals(set.Name, name, StringComparison.Ordinal))
                {
                    found = set;
                    break;
                }
            }

            if (found == null)
            {
                found = new LispAxSet { Name = name };
                _sets.Add(found);
            }

            found.Handles.Clear();
            found.Handles.AddRange(handles);
            return SetValue(found);
        }

        /// <summary>The handles of the entities an argument holds: a variant or a safearray of objects, or, for the old functions, a list.</summary>
        private List<string> HandlesOfObjects(object argument)
        {
            object held = argument is LispVariant variant ? variant.Value : argument;
            var objects = new List<object>();

            if (held is LispSafeArray array)
            {
                if (array.Rank != 1)
                {
                    throw Mismatch();
                }

                objects.AddRange(array.Items);
            }
            else if (held is LispCons)
            {
                objects.AddRange(ProperListOrMismatch(held));
            }
            else if (held is LispVlaObject)
            {
                objects.Add(held);
            }
            else
            {
                throw Mismatch();
            }

            var handles = new List<string>();

            foreach (object item in objects)
            {
                object one = item is LispVariant inner ? inner.Value : item;

                if (!(one is LispVlaObject entity) || entity.Kind != LispVlaKind.Entity)
                {
                    throw Mismatch();
                }

                EnsureLive(entity);
                handles.Add(ItemOf(entity).Handle);
            }

            return handles;
        }

        /// <summary>
        /// <c>Select</c> (D222): mode 0 window, 1 crossing, 3 previous, 4 last, 5 all (of every space), the corners in the
        /// WCS, with an ssget-style filter from two arrays; the objects found are added to the set.
        /// </summary>
        private void Select(LispAxSet set, object[] a)
        {
            int mode = (int)a[0];
            var request = new LispDrawing.Request();
            Tolerance tolerance = Session.Tolerance;
            LispSelectionFilter filter = FilterOf(a, 3, tolerance);
            request.Filter = filter;
            List<string> found;

            switch (mode)
            {
                case 0:
                case 1:
                    if (a.Length < 3 || a[1] == null || a[2] == null)
                    {
                        throw new LispException("too few arguments");
                    }

                    request.Mode = mode == 0 ? "W" : "C";
                    request.Point = UcsPoint(a[1]);
                    request.Corner = UcsPoint(a[2]);
                    found = LispDrawing.Find(Session, request);
                    break;
                case 3:
                    request.Mode = "P";
                    found = LispDrawing.Find(Session, request);
                    break;
                case 4:
                    request.Mode = "L";
                    found = LispDrawing.Find(Session, request);
                    break;
                case 5:
                    found = new List<string>();

                    foreach (CadSpace space in Document.Spaces)
                    {
                        foreach (DxfItem item in LispDrawing.Items(space.Block))
                        {
                            if (filter == null || LispDrawing.Accepted(Session, filter, item.Handle))
                            {
                                found.Add(item.Handle);
                            }
                        }
                    }

                    break;
                default:
                    throw Automation("Invalid argument");
            }

            AddHandles(set, found);
        }

        /// <summary>The filter of two arrays, the codes and the values, given as the arguments from <paramref name="at"/>; null for none.</summary>
        private static LispSelectionFilter FilterOf(object[] a, int at, Tolerance tolerance)
        {
            List<object> codeItems = a.Length > at ? (List<object>)a[at] : null;
            List<object> valueItems = a.Length > at + 1 ? (List<object>)a[at + 1] : null;

            if (codeItems == null && valueItems == null)
            {
                return null;
            }

            if (codeItems == null || valueItems == null)
            {
                throw Mismatch();
            }

            if (codeItems.Count != valueItems.Count)
            {
                throw Automation("Invalid argument");
            }

            var pairs = new List<object>();

            for (int i = 0; i < codeItems.Count; i++)
            {
                pairs.Add(new LispCons(codeItems[i], valueItems[i]));
            }

            if (!LispSelectionFilter.TryParse(LispInterpreter.ListOf(pairs), tolerance, out LispSelectionFilter filter))
            {
                throw Automation("Invalid argument");
            }

            return filter;
        }

        /// <summary>A point of the WCS, as the object model gives it, in the current UCS, where the selection finds it.</summary>
        private GeoPoint2 UcsPoint(object value)
        {
            var point = (double[])value;
            return Session.Ucs.ToUcs(new GeoPoint2(point[0], point[1]));
        }

        private static void AddHandles(LispAxSet set, IEnumerable<string> handles)
        {
            foreach (string handle in handles)
            {
                if (!set.Handles.Exists(h => string.Equals(h, handle, StringComparison.OrdinalIgnoreCase)))
                {
                    set.Handles.Add(handle);
                }
            }
        }

        /// <summary><c>SelectAtPoint</c> (D222): the object a pick at the point finds in the current space, as <c>nentselp</c> picks, with a filter; added to the set.</summary>
        private void SelectAtPoint(LispAxSet set, object[] a)
        {
            var request = new LispDrawing.Request
            {
                Mode = "PICK",
                Point = UcsPoint(a[0]),
                Filter = FilterOf(a, 1, Session.Tolerance),
            };
            AddHandles(set, LispDrawing.Find(Session, request));
        }

        #endregion

        #region Registration

        private static readonly LispAxType[] NoParameters = Array.Empty<LispAxType>();

        private void RegisterDocumentMembers()
        {
            Func<LispVlaObject, bool> app = OfKinds(LispVlaKind.Application);
            Func<LispVlaObject, bool> doc = OfKinds(LispVlaKind.Document);
            Func<LispVlaObject, bool> everything = OfKinds(
                LispVlaKind.Application,
                LispVlaKind.Document,
                LispVlaKind.Collection,
                LispVlaKind.Block,
                LispVlaKind.Record,
                LispVlaKind.Entity,
                LispVlaKind.Object,
                LispVlaKind.SelectionSet,
                LispVlaKind.Layout
            );

            Property("Application", everything, o => Application);
            Property("ActiveDocument", app, o => DocumentObject);
            Method("Update", app, 0, NoParameters, (o, a) => null);

            Property(
                "ActiveSpace",
                doc,
                o => Document.WorkingSpace.IsModel ? 1 : 0,
                LispAxType.Int,
                (o, value) => SetActiveSpace((int)value)
            );
            Property(
                "ActiveLayer",
                doc,
                o => WrapRecord(Document.Database.LayerTable[Document.Database.Clayer]),
                LispAxType.Object,
                (o, value) => SetActiveLayer((LispVlaObject)value)
            );
            Property("ModelSpace", doc, o => WrapRecord(Document.ModelSpace.Block));
            Property("PaperSpace", doc, o => WrapRecord(PaperSpaceBlock()));
            Property("Blocks", doc, o => Collection("Blocks"));
            Property("Layers", doc, o => Collection("Layers"));
            Property("TextStyles", doc, o => Collection("TextStyles"));
            Property("Linetypes", doc, o => Collection("Linetypes"));
            Property("DimStyles", doc, o => Collection("DimStyles"));
            Property("SelectionSets", doc, o => Collection("SelectionSets"));
            Property("Layouts", doc, o => Collection("Layouts"));
            Property(
                "ActiveLayout",
                doc,
                o => WrapLayout(Document.CurrentSpace),
                LispAxType.Object,
                (o, value) => SetActiveLayout((LispVlaObject)value)
            );
            Method("GetVariable", doc, 1, new[] { LispAxType.String }, (o, a) => GetVariable((string)a[0]));
            Method("SetVariable", doc, 2, new[] { LispAxType.String, LispAxType.Any }, (o, a) =>
            {
                SetVariable((string)a[0], a[1]);
                return null;
            });

            // The window draws every change as it is made, so a regeneration has nothing left to do (as Update, above).
            Method("Regen", doc, 1, new[] { LispAxType.Int }, (o, a) => null);
            Method("ZoomExtents", app, 0, NoParameters, (o, a) =>
            {
                Session.Editor.ZoomExtents();
                return null;
            });
            Func<LispVlaObject, bool> layout = OfKinds(LispVlaKind.Layout);
            Property("Name", layout, o => SpaceOf(o).Name);
            Property("TabOrder", layout, o => TabOrderOf(SpaceOf(o)));
            Property("ModelType", layout, o => SpaceOf(o).IsModel);
            Property("Block", layout, o => WrapRecord(SpaceOf(o).Block));
            Property("ActiveSelectionSet", doc, o => NamedSet("CURRENT", LivePrevious()));
            Property("PickfirstSelectionSet", doc, o => NamedSet("PICKFIRST", LispDrawing.PickFirstHandles(Session)));
            Property("Name", doc, o => DocumentName);
            Property("FullName", doc, o => Document.FileName ?? "");
            Property("ReadOnly", doc, o => Document.IsReadOnly);
            Property("Path", doc, o =>
                string.IsNullOrEmpty(Document.FileName) ? "" : Path.GetDirectoryName(Document.FileName) ?? ""
            );
            Method("StartUndoMark", doc, 0, NoParameters, (o, a) =>
            {
                Session.CloseLispStep();
                Document.BeginUndoGroup();
                return null;
            });
            Method("EndUndoMark", doc, 0, NoParameters, (o, a) =>
            {
                Session.CloseLispStep();
                Document.EndUndoGroup(stepWhereEmpty: true);
                return null;
            });

            Func<LispVlaObject, bool> holder = OfKinds(
                LispVlaKind.Collection,
                LispVlaKind.Block,
                LispVlaKind.SelectionSet
            );
            Property("Count", holder, o => CountOf(o));
            Method("Item", holder, 1, new[] { LispAxType.Any }, (o, a) => CollectionItem(o, a[0]));
            Method("Add", OfInterfaces("IAcadSelectionSets"), 1, new[] { LispAxType.String }, (o, a) =>
                AddSet((string)a[0])
            );
            Method("Add", OfInterfaces("IAcadLayers"), 1, new[] { LispAxType.String }, (o, a) =>
                AddLayer((string)a[0])
            );
            Method("Add", OfInterfaces("IAcadLayouts"), 1, new[] { LispAxType.String }, (o, a) =>
                AddLayout((string)a[0])
            );
            Method("Add", OfInterfaces("IAcadBlocks"), 2, new[] { LispAxType.Point, LispAxType.String }, (o, a) =>
                AddBlock(ToPoint(a[0]), (string)a[1])
            );
            Method("Add", OfInterfaces("IAcadTextStyles"), 1, new[] { LispAxType.String }, (o, a) =>
                AddTextStyle((string)a[0])
            );
            Method("Add", OfInterfaces("IAcadLineTypes"), 1, new[] { LispAxType.String }, (o, a) =>
                AddLinetype((string)a[0])
            );
            Method("Add", OfInterfaces("IAcadDimStyles"), 1, new[] { LispAxType.String }, (o, a) =>
                AddDimStyle((string)a[0])
            );

            // A table has an ObjectName and a Handle; a document and the selection sets have none (AutoCAD 2021, GUI g2).
            Func<LispVlaObject, bool> table = OfInterfaces(
                "IAcadBlocks",
                "IAcadLayers",
                "IAcadTextStyles",
                "IAcadLineTypes",
                "IAcadDimStyles"
            );
            Property("ObjectName", table, o => ObjectNameOfTable(o));
            Property("Handle", table, o => TableOf(o).Handle ?? "");

            Property(
                "Name",
                OfInterfaces("IAcadLayer"),
                o => RecordOf(o).Name,
                LispAxType.String,
                (o, v) => RunTableEdit(() => CadLayerEditor.Rename(Document, RecordOf(o).Name, (string)v))
            );
            Property(
                "Name",
                OfKinds(LispVlaKind.Block),
                o => RecordOf(o).Name,
                LispAxType.String,
                (o, v) => RunTableEdit(() => CadBlocks.Rename(Document, RecordOf(o).Name, (string)v))
            );
            Property(
                "Name",
                OfInterfaces("IAcadLineType"),
                o => RecordOf(o).Name,
                LispAxType.String,
                (o, v) => RunTableEdit(() => CadLinetypes.Rename(Document, RecordOf(o).Name, (string)v))
            );
            Property(
                "Name",
                OfInterfaces("IAcadDimStyle"),
                o => RecordOf(o).Name,
                LispAxType.String,
                (o, v) => RunTableEdit(() => CadDimStyleEditor.Rename(Document, RecordOf(o).Name, (string)v))
            );
            Property("Name", OfKinds(LispVlaKind.Record), o => RecordOf(o).Name);
            Property("Name", OfKinds(LispVlaKind.SelectionSet), o => SetOf(o).Name);

            RegisterBlockMembers();
            RegisterRecordMembers();
            RegisterSetMembers();
            RegisterColorMembers();
            RegisterOfficeMembers();
            RegisterAddMembers();
        }

        private DxfSymbolTable TableOf(LispVlaObject target)
        {
            DxfDatabase database = Document.Database;

            switch (target.Key)
            {
                case "Blocks":
                    return database.BlockTable;
                case "Layers":
                    return database.LayerTable;
                case "TextStyles":
                    return database.TextStyleTable;
                case "Linetypes":
                    return database.LinetypeTable;
                default:
                    return database.DimStyleTable;
            }
        }

        private static string ObjectNameOfTable(LispVlaObject target)
        {
            switch (target.Key)
            {
                case "Blocks":
                    return "AcDbBlockTable";
                case "Layers":
                    return "AcDbLayerTable";
                case "TextStyles":
                    return "AcDbTextStyleTable";
                case "Linetypes":
                    return "AcDbLinetypeTable";
                default:
                    return "AcDbDimStyleTable";
            }
        }

        private void RegisterBlockMembers()
        {
            Func<LispVlaObject, bool> block = OfKinds(LispVlaKind.Block);
            Property("IsLayout", block, o => BlockOf(o).IsLayout);
            Property("IsXRef", block, o => BlockOf(o).IsFromExternalReference);
            Property("IsDynamicBlock", block, o => BlockOf(o).IsDynamicBlock);
            Property(
                "Origin",
                block,
                o =>
                {
                    GeoPoint3 origin = BlockOf(o).Origin;
                    return LispVariant.Point(origin.X, origin.Y, origin.Z);
                },
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 origin = ToPoint(v);
                    ChangeBlockRecord(o, "Block", b => b.Origin = origin);
                }
            );

            Method("AddLine", block, 2, new[] { LispAxType.Point, LispAxType.Point }, (o, a) =>
                AddLine(o, ToPoint(a[0]), ToPoint(a[1]))
            );
            Method("AddCircle", block, 2, new[] { LispAxType.Point, LispAxType.Double }, (o, a) =>
                AddCircle(o, ToPoint(a[0]), Positive(a[1]))
            );
            Method(
                "AddArc",
                block,
                4,
                new[] { LispAxType.Point, LispAxType.Double, LispAxType.Double, LispAxType.Double },
                (o, a) => AddArc(o, ToPoint(a[0]), Positive(a[1]), Finite(a[2]), Finite(a[3]))
            );
            Method("AddLightWeightPolyline", block, 1, new[] { LispAxType.Coordinates }, (o, a) =>
                AddLightWeightPolyline(o, (double[])a[0])
            );
            Method("AddText", block, 3, new[] { LispAxType.String, LispAxType.Point, LispAxType.Double }, (o, a) =>
                AddText(o, (string)a[0], ToPoint(a[1]), Positive(a[2]))
            );
            Method("AddMText", block, 3, new[] { LispAxType.Point, LispAxType.Double, LispAxType.String }, (o, a) =>
                AddMText(o, ToPoint(a[0]), NonNegative(a[1]), (string)a[2])
            );
            Method("AddPoint", block, 1, new[] { LispAxType.Point }, (o, a) => AddPoint(o, ToPoint(a[0])));
            Method(
                "InsertBlock",
                block,
                6,
                new[]
                {
                    LispAxType.Point,
                    LispAxType.String,
                    LispAxType.Double,
                    LispAxType.Double,
                    LispAxType.Double,
                    LispAxType.Double,
                    LispAxType.Any,
                },
                (o, a) =>
                    InsertBlock(
                        o,
                        ToPoint(a[0]),
                        (string)a[1],
                        NonZeroFinite(a[2]),
                        NonZeroFinite(a[3]),
                        NonZeroFinite(a[4]),
                        Finite(a[5])
                    )
            );
        }

        private static double NonZeroFinite(object value)
        {
            double number = Finite(value);

            if (number == 0.0)
            {
                throw Automation("Invalid argument");
            }

            return number;
        }

        private static CadSpace SpaceOfBlock(CadDocument document, DxfBlockTableRecord block)
        {
            foreach (CadSpace space in document.Spaces)
            {
                if (ReferenceEquals(space.Block, block))
                {
                    return space;
                }
            }

            return null;
        }

        private LispVlaObject AppendToBlock<T>(
            LispVlaObject target,
            Func<DxfDatabase, T> create,
            Action<CadEditScope, CadSpace, T> afterAppend = null
        )
            where T : DxfEntity
        {
            DxfBlockTableRecord block = BlockOf(target);
            string blockName = block.Name;
            CadSpace space = SpaceOfBlock(Document, block);
            string addedHandle = null;
            string failure = null;

            Session.OpenLispStep();
            CadEditResult result = Session.Apply(
                "ACTIVEX",
                space == null ? new[] { BlockWritten(blockName) } : null,
                s =>
                {
                    DxfBlockTableRecord liveBlock = s.Database.BlockTable[blockName];
                    CadSpace liveSpace = SpaceOfBlock(s.Document, liveBlock);

                    try
                    {
                        T entity = create(s.Database);

                        if (liveSpace != null)
                        {
                            s.Append(liveSpace, entity);
                        }
                        else
                        {
                            using (CadDefinitionWords.Measuring(Document, s.Database, new DxfEntity[] { entity }))
                            {
                                liveBlock.AppendEntity(entity);
                            }
                        }

                        afterAppend?.Invoke(s, liveSpace, entity);
                        addedHandle = entity.Handle;
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is InvalidOperationException
                            || exception is KeyNotFoundException
                        )
                    {
                        failure = exception.Message;
                    }
                }
            );

            if (failure != null)
            {
                throw Automation(failure);
            }

            if (!result.Succeeded)
            {
                throw Automation(result.Message);
            }

            return WrapEntity(LispDrawing.FindItem(Document, addedHandle));
        }

        private static T WithDefaults<T>(T entity, DxfDatabase database)
            where T : DxfEntity => CadCommands.CurrentIn(database, entity);

        private LispVlaObject AddLine(LispVlaObject target, GeoPoint3 start, GeoPoint3 end) =>
            AppendToBlock(target, db => WithDefaults(new DxfLine(start, end), db));

        private LispVlaObject AddCircle(LispVlaObject target, GeoPoint3 center, double radius) =>
            AppendToBlock(target, db => WithDefaults(new DxfCircle(center, new GeoVector3(0.0, 0.0, 1.0), radius), db));

        private LispVlaObject AddArc(
            LispVlaObject target,
            GeoPoint3 center,
            double radius,
            double startAngle,
            double endAngle
        ) => AppendToBlock(target, db => WithDefaults(new DxfArc(center, radius, startAngle, endAngle), db));

        private LispVlaObject AddLightWeightPolyline(LispVlaObject target, double[] coordinates) =>
            AppendToBlock(target, db =>
            {
                DxfPolyline polyline = WithDefaults(new DxfPolyline(), db);
                SetCoordinates(polyline, coordinates);
                return polyline;
            });

        private LispVlaObject AddText(LispVlaObject target, string words, GeoPoint3 position, double height) =>
            AppendToBlock(
                target,
                db =>
                {
                    DxfDBText text = WithDefaults(new DxfDBText(), db);
                    text.Position = position;
                    text.Height = height;

                    if (!string.IsNullOrEmpty(db.Textstyle) && db.TextStyleTable.Has(db.Textstyle))
                    {
                        text.TextStyleName = db.TextStyleTable[db.Textstyle].Name;
                    }

                    return text;
                },
                (s, sp, text) =>
                    CadFields.Set(
                        text,
                        words ?? string.Empty,
                        CadCommands.FieldContext(Session, CadFieldContexts.Demand)
                    )
            );

        private LispVlaObject AddMText(LispVlaObject target, GeoPoint3 location, double width, string words) =>
            AppendToBlock(
                target,
                db =>
                {
                    DxfMText mtext = WithDefaults(new DxfMText(), db);
                    mtext.Location = location;
                    mtext.Width = width;
                    mtext.TextHeight = db.Textsize > 0.0 ? db.Textsize : 2.5;
                    mtext.Attachment = DxfAttachmentPoint.TopLeft;

                    if (!string.IsNullOrEmpty(db.Textstyle) && db.TextStyleTable.Has(db.Textstyle))
                    {
                        mtext.TextStyleName = db.TextStyleTable[db.Textstyle].Name;
                    }

                    return mtext;
                },
                (s, sp, mtext) =>
                    CadFields.Set(
                        mtext,
                        words ?? string.Empty,
                        CadCommands.FieldContext(Session, CadFieldContexts.Demand)
                    )
            );

        private LispVlaObject AddPoint(LispVlaObject target, GeoPoint3 position) =>
            AppendToBlock(target, db => WithDefaults(new DxfDBPoint(position), db));

        /// <summary>The name of the block a reference in the block of a value may place: it exists, is no layout and does not place that block itself.</summary>
        private string InsertableBlock(LispVlaObject target, string name)
        {
            DxfDatabase database = Document.Database;

            if (string.IsNullOrEmpty(name) || !database.BlockTable.Has(name))
            {
                throw Automation("Key not found");
            }

            DxfBlockTableRecord source = database.BlockTable[name];

            if (source.IsLayout)
            {
                throw Automation("Invalid argument");
            }

            DxfBlockTableRecord destination = BlockOf(target);

            if (
                CadCommands.Places(
                    database,
                    source.Name,
                    destination.Name,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                )
            )
            {
                throw Automation("Block references itself");
            }

            return source.Name;
        }

        private LispVlaObject InsertBlock(
            LispVlaObject target,
            GeoPoint3 position,
            string name,
            double xScale,
            double yScale,
            double zScale,
            double rotation
        )
        {
            string sourceName = InsertableBlock(target, name);
            return AppendToBlock(
                target,
                db => WithDefaults(new DxfBlockReference(position, db.BlockTable[sourceName]), db),
                (s, sp, insert) =>
                {
                    DxfBlockTableRecord liveSource = s.Database.BlockTable[sourceName];
                    insert.ScaleFactors = new GeoVector3(xScale, yScale, zScale);
                    insert.Rotation = rotation;
                    CadCommands.FillInsert(s, sp ?? s.Document.ModelSpace, insert, liveSource, null);
                }
            );
        }

        private void RegisterRecordMembers()
        {
            Func<LispVlaObject, bool> layer = OfInterfaces("IAcadLayer");
            DxfLayerTableRecord Layer(LispVlaObject o) => (DxfLayerTableRecord)RecordOf(o);

            Property(
                "Color",
                layer,
                o => Layer(o).ColorIndex,
                LispAxType.Int,
                (o, v) => RunTableEdit(() => CadLayerEditor.SetColor(Document, Layer(o).Name, (int)v))
            );
            Property(
                "TrueColor",
                layer,
                o => ColorObject(Layer(o).Color),
                LispAxType.Object,
                (o, v) =>
                {
                    var given = (LispVlaObject)v;

                    if (given.Kind != LispVlaKind.Color)
                    {
                        throw Mismatch();
                    }

                    EnsureLive(given);
                    DxfColor color = ((LispAxColor)given.State).Color;
                    RunTableEdit(() => CadLayerEditor.SetColor(Document, Layer(o).Name, color));
                }
            );
            Property(
                "Linetype",
                layer,
                o => Layer(o).LinetypeName,
                LispAxType.String,
                (o, v) => RunTableEdit(() => CadLayerEditor.SetLinetype(Document, Layer(o).Name, (string)v))
            );
            Property(
                "Lineweight",
                layer,
                o => (int)Layer(o).LineWeight,
                LispAxType.Int,
                (o, v) =>
                    RunTableEdit(() => CadLayerEditor.SetLineWeight(Document, Layer(o).Name, (DxfLineWeight)(int)v))
            );
            Property(
                "LayerOn",
                layer,
                o => !Layer(o).IsOff,
                LispAxType.Bool,
                (o, v) => RunTableEdit(() => CadLayerEditor.SetOn(Document, Layer(o).Name, (bool)v))
            );
            Property(
                "Freeze",
                layer,
                o => Layer(o).IsFrozen,
                LispAxType.Bool,
                (o, v) => RunTableEdit(() => CadLayerEditor.SetFrozen(Document, Layer(o).Name, (bool)v))
            );
            Property(
                "Lock",
                layer,
                o => Layer(o).IsLocked,
                LispAxType.Bool,
                (o, v) => RunTableEdit(() => CadLayerEditor.SetLocked(Document, Layer(o).Name, (bool)v))
            );
            Property(
                "Plottable",
                layer,
                o => Layer(o).IsPlottable,
                LispAxType.Bool,
                (o, v) => RunTableEdit(() => CadLayerEditor.SetPlottable(Document, Layer(o).Name, (bool)v))
            );
            Property(
                "Description",
                layer,
                o => Layer(o).Description ?? "",
                LispAxType.String,
                (o, v) => RunTableEdit(() => CadLayerEditor.SetDescription(Document, Layer(o).Name, (string)v))
            );

            Func<LispVlaObject, bool> style = OfInterfaces("IAcadTextStyle");
            DxfTextStyleTableRecord Style(LispVlaObject o) => (DxfTextStyleTableRecord)RecordOf(o);
            Property(
                "FontFile",
                style,
                o => Style(o).FileName ?? "",
                LispAxType.String,
                (o, v) =>
                {
                    string file = ((string)v ?? string.Empty).Trim();

                    if (file.Length == 0)
                    {
                        throw Automation("Invalid argument");
                    }

                    ChangeTextStyle(o, s =>
                    {
                        s.FileName = file;
                        s.Font = default;
                    });
                }
            );
            Property(
                "Height",
                style,
                o => Style(o).TextSize,
                LispAxType.Double,
                (o, v) =>
                {
                    double height = NonNegative(v);
                    ChangeTextStyle(o, s => s.Height = height);
                }
            );
            Property(
                "Width",
                style,
                o => Style(o).XScale,
                LispAxType.Double,
                (o, v) =>
                {
                    double width = Positive(v);
                    ChangeTextStyle(o, s => s.WidthFactor = width);
                }
            );
            Property(
                "ObliqueAngle",
                style,
                o => Style(o).ObliquingAngle,
                LispAxType.Double,
                (o, v) =>
                {
                    double angle = Finite(v);
                    ChangeTextStyle(o, s => s.ObliqueAngle = angle);
                }
            );

            Property(
                "Description",
                OfInterfaces("IAcadLineType"),
                o => ((DxfLinetypeTableRecord)RecordOf(o)).AsciiDescription ?? "",
                LispAxType.String,
                (o, v) =>
                {
                    string name = RecordOf(o).Name;
                    string description = (string)v ?? string.Empty;
                    ApplyTableChange("Linetype", name, s =>
                        s.Database.LinetypeTable[name].AsciiDescription = description
                    );
                }
            );
        }

        private void RunTableEdit(Func<CadEditResult> edit)
        {
            Session.OpenLispStep();
            CadEditResult result = edit();

            if (!result.Succeeded)
            {
                throw Automation(result.Message);
            }
        }

        private void ApplyTableChange(string label, string name, Action<CadEditScope> action)
        {
            string failure = null;
            Session.OpenLispStep();
            CadEditResult result = Session.Apply(
                "ACTIVEX",
                new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, label, null, name) },
                s =>
                {
                    try
                    {
                        action(s);
                    }
                    catch (Exception exception)
                        when (exception is ArgumentException
                            || exception is InvalidOperationException
                            || exception is KeyNotFoundException
                        )
                    {
                        failure = exception.Message;
                    }
                }
            );

            if (failure != null)
            {
                throw Automation(failure);
            }

            if (!result.Succeeded)
            {
                throw Automation(result.Message);
            }
        }

        private void ChangeBlockRecord(LispVlaObject target, string label, Action<DxfBlockTableRecord> change)
        {
            string name = BlockOf(target).Name;
            ApplyTableChange(label, name, s => change(s.Database.BlockTable[name]));
        }

        private void ChangeTextStyle(LispVlaObject target, Action<CadTextStyleSettings> change)
        {
            var style = (DxfTextStyleTableRecord)RecordOf(target);
            CadTextStyleSettings settings = CadTextStyleSettings.Of(style);
            change(settings);
            RunTableEdit(() => CadTextStyleEditor.Apply(Document, style.Name, settings));
        }

        private static string ValidSymbolName(string name)
        {
            string trimmed = (name ?? string.Empty).Trim();

            if (!CadLayerEditor.IsLayerName(trimmed))
            {
                throw Automation("Invalid input");
            }

            return trimmed;
        }

        private LispVlaObject AddLayer(string name)
        {
            string trimmed = ValidSymbolName(name);

            if (!Document.Database.LayerTable.Has(trimmed))
            {
                RunTableEdit(() => CadLayerEditor.Add(Document, trimmed));
            }

            return WrapRecord(Document.Database.LayerTable[trimmed]);
        }

        private LispVlaObject AddBlock(GeoPoint3 origin, string name)
        {
            string trimmed = ValidSymbolName(name);
            DxfBlockTable blocks = Document.Database.BlockTable;

            if (blocks.Has(trimmed))
            {
                DxfBlockTableRecord existing = blocks[trimmed];

                if (existing.IsLayout)
                {
                    throw Automation("Invalid argument");
                }

                // ActiveX reference (unmeasured in AutoCAD GUI): Blocks.Add on an existing name returns that block unchanged.
                return WrapRecord(existing);
            }

            ApplyTableChange("New block", trimmed, s =>
                s.Database.BlockTable.Add(new DxfBlockTableRecord { Name = trimmed, Origin = origin })
            );
            return WrapRecord(Document.Database.BlockTable[trimmed]);
        }

        private LispVlaObject AddTextStyle(string name)
        {
            string trimmed = ValidSymbolName(name);

            if (!Document.Database.TextStyleTable.Has(trimmed))
            {
                RunTableEdit(() => CadTextStyleEditor.Add(Document, trimmed, null));
            }

            return WrapRecord(Document.Database.TextStyleTable[trimmed]);
        }

        private LispVlaObject AddLinetype(string name)
        {
            string trimmed = ValidSymbolName(name);

            if (
                string.Equals(trimmed, "ByLayer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(trimmed, "ByBlock", StringComparison.OrdinalIgnoreCase)
            )
            {
                throw Automation("Invalid input");
            }

            if (!Document.Database.LinetypeTable.Has(trimmed))
            {
                ApplyTableChange("New linetype", trimmed, s =>
                    s.Database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = trimmed })
                );
            }

            return WrapRecord(Document.Database.LinetypeTable[trimmed]);
        }

        private LispVlaObject AddDimStyle(string name)
        {
            string trimmed = ValidSymbolName(name);

            if (trimmed.IndexOf('$') >= 0)
            {
                throw Automation("Invalid input");
            }

            if (!Document.Database.DimStyleTable.Has(trimmed))
            {
                DxfDatabase database = Document.Database;
                string source =
                    !string.IsNullOrEmpty(database.Dimstyle) && database.DimStyleTable.Has(database.Dimstyle)
                        ? database.Dimstyle
                        : null;

                if (source == null)
                {
                    foreach (DxfDimStyleTableRecord candidate in database.DimStyleTable)
                    {
                        source = candidate.Name;
                        break;
                    }
                }

                if (source != null)
                {
                    RunTableEdit(() => CadDimStyleEditor.Add(Document, trimmed, source, null));
                }
                else
                {
                    ApplyTableChange("New dimension style", trimmed, s =>
                        s.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = trimmed })
                    );
                }
            }

            return WrapRecord(Document.Database.DimStyleTable[trimmed]);
        }

        private void RegisterSetMembers()
        {
            Func<LispVlaObject, bool> set = OfKinds(LispVlaKind.SelectionSet);
            Method("Clear", set, 0, NoParameters, (o, a) =>
            {
                SetOf(o).Handles.Clear();
                return null;
            });
            Method("Delete", set, 0, NoParameters, (o, a) =>
            {
                LispAxSet state = SetOf(o);
                state.Deleted = true;
                state.Handles.Clear();
                state.Live = null;
                state.LiveDatabase = null;
                _sets.Remove(state);
                return null;
            });
            Method("AddItems", set, 1, new[] { LispAxType.Any }, (o, a) =>
            {
                AddHandles(SetOf(o), HandlesOfObjects(a[0]));
                return null;
            });
            Method("RemoveItems", set, 1, new[] { LispAxType.Any }, (o, a) =>
            {
                LispAxSet state = SetOf(o);

                foreach (string handle in HandlesOfObjects(a[0]))
                {
                    state.Handles.RemoveAll(h =>
                        string.Equals(State.Resolve(h), handle, StringComparison.OrdinalIgnoreCase)
                    );
                }

                return null;
            });
            Method(
                "Select",
                set,
                1,
                new[]
                {
                    LispAxType.Int,
                    LispAxType.OptionalPoint,
                    LispAxType.OptionalPoint,
                    LispAxType.OptionalArray,
                    LispAxType.OptionalArray,
                },
                (o, a) =>
                {
                    Select(SetOf(o), a);
                    return null;
                }
            );
            Method(
                "SelectAtPoint",
                set,
                1,
                new[] { LispAxType.Point, LispAxType.OptionalArray, LispAxType.OptionalArray },
                (o, a) =>
                {
                    SelectAtPoint(SetOf(o), a);
                    return null;
                }
            );
            Method("Highlight", set, 1, new[] { LispAxType.Bool }, (o, a) => null);
            Method("Update", set, 0, NoParameters, (o, a) => null);
        }

        private void RegisterColorMembers()
        {
            Func<LispVlaObject, bool> color = OfKinds(LispVlaKind.Color);
            LispAxColor Held(LispVlaObject o) => (LispAxColor)o.State;

            Property(
                "ColorIndex",
                color,
                o => (int)Held(o).Color.ColorIndex,
                LispAxType.Int,
                (o, v) => Held(o).Color = ColorOfIndex((int)v)
            );
            Property(
                "ColorMethod",
                color,
                o => (int)Held(o).Color.ColorMethod,
                LispAxType.Int,
                (o, v) => Held(o).Color = ColorOfMethod(Held(o).Color, (int)v)
            );
            Property("Red", color, o => Held(o).Color.IsByColor ? (int)Held(o).Color.Red : 0);
            Property("Green", color, o => Held(o).Color.IsByColor ? (int)Held(o).Color.Green : 0);
            Property("Blue", color, o => Held(o).Color.IsByColor ? (int)Held(o).Color.Blue : 0);
            Property(
                "EntityColor",
                color,
                o => EntityColorOf(Held(o).Color),
                LispAxType.Int,
                (o, v) => Held(o).Color = ColorOfEntityColor((int)v)
            );
            Method("SetRGB", color, 3, new[] { LispAxType.Int, LispAxType.Int, LispAxType.Int }, (o, a) =>
            {
                int red = (int)a[0];
                int green = (int)a[1];
                int blue = (int)a[2];

                if (red < 0 || red > 255 || green < 0 || green > 255 || blue < 0 || blue > 255)
                {
                    throw Automation("Invalid argument");
                }

                Held(o).Color = DxfColor.FromRgb((byte)red, (byte)green, (byte)blue);
                return null;
            });
        }

        #endregion

        #region Colors

        /// <summary>An AcCmColor holding a copy of a color: a new value at each read, as COM gives a copy (D211).</summary>
        internal static LispVlaObject ColorObject(DxfColor color) =>
            new LispVlaObject(LispVlaKind.Color, "IAcadAcCmColor", "") { State = new LispAxColor(color) };

        private static DxfColor ColorOfIndex(int index)
        {
            if (index < 0 || index > 256)
            {
                throw Automation("Invalid argument");
            }

            return DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)index);
        }

        private static DxfColor ColorOfMethod(DxfColor current, int method)
        {
            switch ((DxfColorMethod)method)
            {
                case DxfColorMethod.ByLayer:
                    return DxfColor.ByLayer;
                case DxfColorMethod.ByBlock:
                    return DxfColor.ByBlock;
                case DxfColorMethod.ByAci:
                    return DxfColor.FromColorIndex(DxfColorMethod.ByAci, current.ColorIndex);
                case DxfColorMethod.ByColor:
                    return DxfColor.FromRgb(current.Red, current.Green, current.Blue);
                default:
                    throw Automation("Invalid argument");
            }
        }

        /// <summary>The EntityColor of a color: the method in the top byte (0xC0 by layer, 0xC1 by block, 0xC2 true color, 0xC3 index) and the index or the red, green and blue below it.</summary>
        private static int EntityColorOf(DxfColor color)
        {
            switch (color.ColorMethod)
            {
                case DxfColorMethod.ByLayer:
                    return unchecked((int)0xC0000000);
                case DxfColorMethod.ByBlock:
                    return unchecked((int)0xC1000000);
                case DxfColorMethod.ByColor:
                    return unchecked((int)(0xC2000000 | (uint)color.ColorValue));
                default:
                    return unchecked((int)(0xC3000000 | (uint)(color.ColorIndex & 0xFF)));
            }
        }

        private static DxfColor ColorOfEntityColor(int value)
        {
            uint bits = unchecked((uint)value);
            int low = (int)(bits & 0xFFFFFF);

            switch (bits >> 24)
            {
                case 0xC0:
                    return DxfColor.ByLayer;
                case 0xC1:
                    return DxfColor.ByBlock;
                case 0xC2:
                    return DxfColor.FromRgb((byte)(low >> 16), (byte)(low >> 8), (byte)low);
                case 0xC3:
                    if (low > 255)
                    {
                        throw Automation("Invalid argument");
                    }

                    return ColorOfIndex(low);
                default:
                    throw Automation("Invalid argument");
            }
        }

        #endregion

        #region Document

        /// <summary>The block of the current layout; the last shown layout's while model space is current (D219).</summary>
        private DxfBlockTableRecord PaperSpaceBlock() =>
            Document.ActivePaperSpace()?.Block ?? Document.Database.PaperSpace;

        private void SetActiveSpace(int space)
        {
            if (space != 0 && space != 1)
            {
                throw Automation("Invalid argument");
            }

            CadSystemVariable variable = LispDrawing.Named(Session, "TILEMODE");

            if (variable == null)
            {
                throw Automation("Invalid argument");
            }

            Session.OpenLispStep();

            if (!variable.SetFromLisp(Session, space))
            {
                throw Automation("Invalid argument");
            }

            if (
                space == 0
                && Document.CurrentSpace != null
                && !Document.CurrentSpace.IsModel
                && Document.CurrentSpace.Through != null
            )
            {
                Document.WorkThrough(null, "PSPACE");
            }
        }

        private CadSpace FindSpace(string name)
        {
            foreach (CadSpace space in Document.Spaces)
            {
                if (string.Equals(space.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return space;
                }
            }

            return null;
        }

        /// <summary>The space a layout value stands for; <c>Automation Error. Object was erased</c> where the layout is gone.</summary>
        private CadSpace SpaceOf(LispVlaObject target) =>
            FindSpace(target.Key) ?? throw Automation("Object was erased");

        /// <summary>The place of a layout among the tabs, Model 0, the first layout 1.</summary>
        private int TabOrderOf(CadSpace space)
        {
            for (int i = 0; i < Document.Spaces.Count; i++)
            {
                if (ReferenceEquals(Document.Spaces[i], space))
                {
                    return i;
                }
            }

            return 0;
        }

        private LispVlaObject WrapLayout(CadSpace space) => Make(LispVlaKind.Layout, "IAcadLayout", space.Name);

        /// <summary>
        /// <c>Item</c> of the Layouts collection: a name, in any case, or an index from 0 in the order of the tabs with Model at 0.
        /// A name that is not there is <c>Key not found</c>, an index past the end <c>Description was not provided.</c>.
        /// </summary>
        private LispVlaObject LayoutItem(object held)
        {
            if (held is string name)
            {
                CadSpace named = FindSpace(name);
                return named != null ? WrapLayout(named) : throw Automation("Key not found");
            }

            int at = IntOf(held);

            if (at < 0 || at >= Document.Spaces.Count)
            {
                throw Automation("Description was not provided.");
            }

            return WrapLayout(Document.Spaces[at]);
        }

        /// <summary>A layout made at the end of the tabs, as <c>Layouts.Add</c> makes one; it is not shown.</summary>
        private LispVlaObject AddLayout(string name)
        {
            Session.OpenLispStep();

            try
            {
                CadLayouts.Add(Document, name, null, true);

                // As LAYOUT New: the sheet of an imperial drawing is Letter in inches.
                if (CadLayoutWizard.IsImperial(Document))
                {
                    CadSpace sheet = FindSpace(name.Trim());
                    CadPlotSettings settings = CadPlotSettings.Read(Document, sheet);
                    CadLayouts.SetInchSheet(settings);
                    CadLayouts.Written(settings.ApplyTo(Document, sheet));
                }
            }
            catch (ArgumentException exception)
            {
                throw Automation(exception.Message);
            }

            return WrapLayout(FindSpace(name.Trim()));
        }

        /// <summary>Shows a layout, or Model, as setting CTAB does.</summary>
        private void SetActiveLayout(LispVlaObject layout)
        {
            EnsureLive(layout);
            CadSystemVariable variable = LispDrawing.Named(Session, "CTAB");
            Session.OpenLispStep();

            if (variable == null || !variable.SetFromLisp(Session, SpaceOf(layout).Name))
            {
                throw Automation("Invalid argument");
            }
        }

        /// <summary>
        /// <c>GetVariable</c>: the value of a system variable as a variant: an integer 2 (3 where it does not fit), a real 5, a text
        /// 8, a point an array of doubles. A name no variable has is <c>Invalid argument</c>.
        /// </summary>
        private object GetVariable(string name)
        {
            if (LispDrawing.Named(Session, name) == null)
            {
                throw Automation("Invalid argument");
            }

            switch (LispDrawing.GetVar(Session.Lisp, Session, name))
            {
                case int whole:
                    return LispVariantConversion.Scalar(
                        whole >= short.MinValue && whole <= short.MaxValue ? 2 : 3,
                        whole
                    );
                case double real:
                    return LispVariantConversion.Scalar(5, real);
                case string text:
                    return LispVariantConversion.Scalar(8, text);
                case LispCons point:
                    var coordinates = new List<double>();

                    for (object cell = point; cell is LispCons item; cell = item.Cdr)
                    {
                        coordinates.Add(Convert.ToDouble(item.Car, CultureInfo.InvariantCulture));
                    }

                    return LispVariant.OfArray(LispSafeArray.Doubles(coordinates.ToArray()));
                default:
                    return LispVariantConversion.Scalar(0, null);
            }
        }

        /// <summary><c>SetVariable</c>: a system variable set as <c>setvar</c> sets it, to a number or a text or the variant of one.</summary>
        private void SetVariable(string name, object value)
        {
            object given = value is LispVariant variant ? variant.Value : value;

            try
            {
                LispDrawing.SetVar(Session.Lisp, Session, name, name, given);
            }
            catch (LispException)
            {
                throw Automation("Invalid argument");
            }
        }

        private void SetActiveLayer(LispVlaObject layer)
        {
            EnsureLive(layer);

            if (layer.Kind != LispVlaKind.Record || layer.InterfaceName != "IAcadLayer")
            {
                throw Mismatch();
            }

            string name = RecordOf(layer).Name;
            CadSystemVariable variable = LispDrawing.Named(Session, "CLAYER");

            if (variable == null)
            {
                throw Automation("Invalid argument");
            }

            Session.OpenLispStep();

            if (!variable.SetFromLisp(Session, name))
            {
                throw Automation("Invalid argument");
            }
        }

        private List<string> LivePrevious()
        {
            var live = new List<string>();

            foreach (string handle in Session.PreviousSelection)
            {
                if (Document.FindEntity(handle) != null)
                {
                    live.Add(handle);
                }
            }

            return live;
        }

        #endregion
    }
}
